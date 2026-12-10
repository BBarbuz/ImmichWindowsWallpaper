using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using ImmichWindowsWallpaper.Core.Logging;

namespace ImmichWindowsWallpaper.Core.IO;

public enum JsonLoadStatus
{
    /// <summary>Plik odczytany poprawnie.</summary>
    Loaded,

    /// <summary>Plik nie istniał; użyto wartości domyślnych.</summary>
    Missing,

    /// <summary>Plik był uszkodzony; skopiowano go jako <c>.bak</c> i użyto wartości domyślnych.</summary>
    RecoveredFromCorruption,

    /// <summary>Plik pochodzi z nowszej wersji aplikacji; wczytano go, ale nie należy go nadpisywać.</summary>
    FromNewerVersion,
}

public sealed record JsonLoadResult<T>(T Value, JsonLoadStatus Status, string? BackupPath = null);

/// <summary>
/// Odczyt i atomowy zapis pliku JSON z wersjonowaniem i migracjami. Uszkodzony plik nie jest kasowany,
/// tylko kopiowany jako <c>.bak</c> (NFR „Odporność”).
/// </summary>
public sealed class JsonFileStore<T>
    where T : class
{
    private readonly string _path;
    private readonly JsonTypeInfo<T> _typeInfo;
    private readonly Func<T> _createDefault;
    private readonly int _currentVersion;
    private readonly IReadOnlyDictionary<int, Action<JsonObject>> _migrations;
    private readonly IAppLog _log;

    /// <param name="migrations">Klucz = wersja źródłowa; akcja przekształca dokument do wersji o jeden wyższej.</param>
    public JsonFileStore(
        string path,
        JsonTypeInfo<T> typeInfo,
        Func<T> createDefault,
        int currentVersion,
        IAppLog log,
        IReadOnlyDictionary<int, Action<JsonObject>>? migrations = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        _typeInfo = typeInfo;
        _createDefault = createDefault;
        _currentVersion = currentVersion;
        _log = log;
        _migrations = migrations ?? new Dictionary<int, Action<JsonObject>>();
    }

    public const string VersionProperty = "schemaVersion";

    /// <summary>Pliki bywają edytowane ręcznie: komentarze i przecinek na końcu nie są błędem.</summary>
    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    public string Path => _path;

    public JsonLoadResult<T> Load()
    {
        if (!File.Exists(_path))
        {
            return new(_createDefault(), JsonLoadStatus.Missing);
        }

        try
        {
            var node = JsonNode.Parse(File.ReadAllBytes(_path), documentOptions: ReadOptions) as JsonObject
                ?? throw new JsonException("Root is not a JSON object.");

            var version = ReadVersion(node);
            var status = JsonLoadStatus.Loaded;
            if (version > _currentVersion)
            {
                _log.Warn($"{System.IO.Path.GetFileName(_path)}: schema version {version} is newer than supported {_currentVersion}.");
                status = JsonLoadStatus.FromNewerVersion;
            }

            for (var v = version; v < _currentVersion; v++)
            {
                if (_migrations.TryGetValue(v, out var migrate))
                {
                    migrate(node);
                }

                node[VersionProperty] = v + 1;
            }

            var value = WithDefaults(node).Deserialize(_typeInfo) ?? throw new JsonException("Document deserialized to null.");
            return new(value, status);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or FormatException)
        {
            var backupPath = _path + ".bak";
            try
            {
                File.Copy(_path, backupPath, overwrite: true);
            }
            catch (IOException copyError)
            {
                _log.Warn($"Could not back up corrupted file {_path}.", copyError);
            }

            _log.Error($"{System.IO.Path.GetFileName(_path)} is corrupted; backed up as {System.IO.Path.GetFileName(backupPath)} and replaced with defaults.", ex);
            var value = _createDefault();
            Save(value);
            return new(value, JsonLoadStatus.RecoveredFromCorruption, backupPath);
        }
    }

    /// <summary>
    /// Pola, których brak w pliku (starsza wersja, ręczna edycja), dostają wartości domyślne typu. Bez tego
    /// generowany serializator ustawia brakujące właściwości <c>init</c> na 0/false/null zamiast wartości domyślnych.
    /// </summary>
    private JsonObject WithDefaults(JsonObject node)
    {
        if (JsonSerializer.SerializeToNode(_createDefault(), _typeInfo) is not JsonObject merged)
        {
            return node;
        }

        foreach (var (name, value) in node)
        {
            merged[name] = value?.DeepClone();
        }

        return merged;
    }

    public void Save(T value)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, _typeInfo);
        AtomicFile.WriteAllBytes(_path, bytes);
    }

    private static int ReadVersion(JsonObject node)
    {
        // Brak pola = pierwsza wersja formatu.
        if (node[VersionProperty] is not JsonValue value)
        {
            return 1;
        }

        return value.TryGetValue<int>(out var version) ? Math.Max(version, 1) : throw new JsonException("Invalid schema version.");
    }
}
