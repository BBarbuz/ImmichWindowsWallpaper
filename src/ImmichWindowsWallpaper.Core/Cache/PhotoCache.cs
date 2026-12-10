using System.Text.Json;
using System.Text.RegularExpressions;
using ImmichWindowsWallpaper.Core.IO;
using ImmichWindowsWallpaper.Core.Logging;

namespace ImmichWindowsWallpaper.Core.Cache;

/// <summary>
/// Trwały bufor zdjęć (CACHE-1–6). Każde zdjęcie trafia najpierw do pliku <c>.part</c>, jest sprawdzane
/// (rozmiar, format, dekodowanie) i dopiero potem dostaje docelową nazwę. Indeks jest zapisywany atomowo,
/// a uszkodzony lub nieaktualny indeks jest odbudowywany z plików, nigdy kasowany razem ze zdjęciami.
/// </summary>
public sealed partial class PhotoCache
{
    public const string IndexFileName = "index.json";
    public const string PartExtension = ".part";

    private readonly string _directory;
    private readonly IImageValidator _validator;
    private readonly IImageConverter? _converter;
    private readonly TimeProvider _time;
    private readonly IAppLog _log;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, CacheEntry> _entries = new(StringComparer.Ordinal);

    private PhotoCache(string directory, IImageValidator validator, IImageConverter? converter, TimeProvider time, IAppLog log)
    {
        _directory = directory;
        _validator = validator;
        _converter = converter;
        _time = time;
        _log = log;
    }

    public string Directory => _directory;

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    public long TotalBytes
    {
        get
        {
            lock (_gate)
            {
                return _entries.Values.Sum(e => e.SizeBytes);
            }
        }
    }

    private string IndexPath => Path.Combine(_directory, IndexFileName);

    /// <summary>Otwiera bufor: sprząta przerwane zapisy i uzgadnia indeks z plikami na dysku.</summary>
    /// <param name="converter">DL-2: konwersja innych formatów do JPEG; bez niej takie pliki są pomijane.</param>
    public static PhotoCache Open(string directory, IImageValidator validator, TimeProvider time, IAppLog log, IImageConverter? converter = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        System.IO.Directory.CreateDirectory(directory);
        var cache = new PhotoCache(directory, validator, converter, time, log);
        cache.Initialize();
        return cache;
    }

    public static bool IsValidId(string? id) => id is not null && IdPattern().IsMatch(id);

    public IReadOnlyList<CacheEntry> Snapshot()
    {
        lock (_gate)
        {
            return [.. _entries.Values.OrderBy(e => e.AddedUtc).ThenBy(e => e.Id, StringComparer.Ordinal)];
        }
    }

    public bool Contains(string id)
    {
        lock (_gate)
        {
            return _entries.ContainsKey(id);
        }
    }

    public bool TryGet(string id, out CacheEntry entry)
    {
        lock (_gate)
        {
            return _entries.TryGetValue(id, out entry!);
        }
    }

    public string GetFilePath(CacheEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Path.Combine(_directory, entry.FileName);
    }

    /// <summary>
    /// CACHE-4: zapisuje zdjęcie przez plik <c>.part</c>. Zwraca null (i loguje powód), gdy plik jest pusty,
    /// ma inny rozmiar niż oczekiwany, nieobsługiwany format albo nie daje się zdekodować.
    /// </summary>
    public async Task<CacheEntry?> AddAsync(
        string id,
        Func<Stream, CancellationToken, Task> writeContent,
        long? expectedSize,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(writeContent);
        if (!IsValidId(id))
        {
            throw new ArgumentException($"Invalid photo id '{id}'.", nameof(id));
        }

        var partPath = Path.Combine(_directory, id + PartExtension);
        try
        {
            await using (var stream = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await writeContent(stream, cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            var size = new FileInfo(partPath).Length;
            var rejection = size == 0 ? "file is empty"
                : expectedSize is { } expected && expected != size ? $"size {size} B differs from expected {expected} B"
                : null;

            var format = rejection is null ? ImageFormatSniffer.Detect(partPath) : ImageFormat.Unknown;
            if (rejection is null && format == ImageFormat.Unknown)
            {
                if (TryConvert(id, partPath))
                {
                    format = ImageFormat.Jpeg;
                    size = new FileInfo(partPath).Length;
                }
                else
                {
                    rejection = _converter is null ? "unsupported image format" : "unsupported image format (conversion to JPEG failed)";
                }
            }

            if (rejection is null && !_validator.CanDecode(partPath))
            {
                rejection = "image cannot be decoded";
            }

            if (rejection is not null)
            {
                _log.Warn($"Photo {id} skipped: {rejection}.");
                AtomicFile.TryDelete(partPath);
                return null;
            }

            var fileName = id + ImageFormatSniffer.GetExtension(format);
            File.Move(partPath, Path.Combine(_directory, fileName), overwrite: true);

            var entry = new CacheEntry { Id = id, FileName = fileName, SizeBytes = size, AddedUtc = _time.GetUtcNow() };
            lock (_gate)
            {
                if (_entries.TryGetValue(id, out var previous) && previous.FileName != fileName)
                {
                    AtomicFile.TryDelete(Path.Combine(_directory, previous.FileName));
                }

                _entries[id] = entry;
                SaveIndexLocked();
            }

            return entry;
        }
        catch
        {
            AtomicFile.TryDelete(partPath);
            throw;
        }
    }

    /// <summary>DL-2: zamienia plik <c>.part</c> na JPEG. Plik pośredni też kończy się na <c>.part</c>, więc po awarii jest sprzątany.</summary>
    private bool TryConvert(string id, string partPath)
    {
        if (_converter is null)
        {
            return false;
        }

        var convertedPath = Path.Combine(_directory, id + ".jpeg" + PartExtension);
        try
        {
            if (_converter.TryConvertToJpeg(partPath, convertedPath)
                && File.Exists(convertedPath)
                && ImageFormatSniffer.Detect(convertedPath) == ImageFormat.Jpeg)
            {
                File.Move(convertedPath, partPath, overwrite: true);
                _log.Info($"Photo {id} converted to JPEG.");
                return true;
            }

            return false;
        }
        finally
        {
            AtomicFile.TryDelete(convertedPath);
        }
    }

    /// <summary>ALB-4: oznacza zdjęcia usunięte ze źródła, których pliku nie wolno jeszcze skasować (bieżąca tapeta).</summary>
    public void MarkRemovedFromSource(IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        lock (_gate)
        {
            var changed = false;
            foreach (var id in ids)
            {
                if (_entries.TryGetValue(id, out var entry) && !entry.RemovedFromSource)
                {
                    _entries[id] = entry with { RemovedFromSource = true };
                    changed = true;
                }
            }

            if (changed)
            {
                SaveIndexLocked();
            }
        }
    }

    /// <summary>Usuwa zdjęcia z bufora i z dysku. O tym, co wolno usunąć, decyduje wywołujący (CACHE-5).</summary>
    public int Remove(IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        lock (_gate)
        {
            var removed = 0;
            foreach (var id in ids)
            {
                if (_entries.Remove(id, out var entry))
                {
                    AtomicFile.TryDelete(Path.Combine(_directory, entry.FileName));
                    removed++;
                }
            }

            if (removed > 0)
            {
                SaveIndexLocked();
            }

            return removed;
        }
    }

    /// <summary>Usuwa wpis, którego plik zniknął z dysku (np. skasowany ręcznie).</summary>
    public void ForgetMissingFile(string id)
    {
        lock (_gate)
        {
            if (_entries.TryGetValue(id, out var entry) && !File.Exists(GetFilePath(entry)))
            {
                _entries.Remove(id);
                SaveIndexLocked();
            }
        }
    }

    private void Initialize()
    {
        AtomicFile.DeleteLeftovers(_directory, PartExtension);
        AtomicFile.DeleteLeftovers(_directory);

        var (indexed, needsSave) = ReadIndex();
        var onDisk = new Dictionary<string, FileInfo>(StringComparer.Ordinal);
        foreach (var file in new DirectoryInfo(_directory).EnumerateFiles())
        {
            var match = PhotoFilePattern().Match(file.Name);
            if (match.Success)
            {
                onDisk[match.Groups["id"].Value] = file;
            }
        }

        foreach (var (id, file) in onDisk)
        {
            if (indexed.TryGetValue(id, out var entry) && entry.FileName == file.Name)
            {
                if (entry.SizeBytes != file.Length)
                {
                    entry = entry with { SizeBytes = file.Length };
                    needsSave = true;
                }

                _entries[id] = entry;
            }
            else
            {
                // Plik bez wpisu: np. awaria między zmianą nazwy a zapisem indeksu.
                _entries[id] = new CacheEntry
                {
                    Id = id,
                    FileName = file.Name,
                    SizeBytes = file.Length,
                    AddedUtc = new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero),
                };
                needsSave = true;
            }
        }

        if (indexed.Keys.Any(id => !_entries.ContainsKey(id)))
        {
            needsSave = true;
        }

        if (needsSave)
        {
            _log.Info($"Cache index reconciled with files on disk: {_entries.Count} photos.");
            lock (_gate)
            {
                SaveIndexLocked();
            }
        }
    }

    private (Dictionary<string, CacheEntry> Entries, bool NeedsSave) ReadIndex()
    {
        var result = new Dictionary<string, CacheEntry>(StringComparer.Ordinal);
        if (!File.Exists(IndexPath))
        {
            return (result, true);
        }

        try
        {
            var index = JsonSerializer.Deserialize(File.ReadAllBytes(IndexPath), CoreJsonContext.Default.CacheIndex)
                ?? throw new JsonException("Index is null.");

            foreach (var entry in index.Entries)
            {
                if (IsValidId(entry?.Id) && entry!.FileName is not null)
                {
                    result[entry.Id] = entry;
                }
            }

            return (result, false);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            _log.Warn("Cache index is corrupted; rebuilding it from photo files.", ex);
            return (result, true);
        }
    }

    private void SaveIndexLocked()
    {
        var index = new CacheIndex { Entries = [.. _entries.Values.OrderBy(e => e.Id, StringComparer.Ordinal)] };
        AtomicFile.WriteAllBytes(IndexPath, JsonSerializer.SerializeToUtf8Bytes(index, CoreJsonContext.Default.CacheIndex));
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{1,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^(?<id>[A-Za-z0-9_-]{1,128})\.(?:jpg|png)$", RegexOptions.CultureInvariant)]
    private static partial Regex PhotoFilePattern();
}
