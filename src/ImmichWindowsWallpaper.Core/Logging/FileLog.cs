using System.Globalization;
using System.Text;

namespace ImmichWindowsWallpaper.Core.Logging;

/// <summary>
/// Log w plikach dziennych w <c>%LOCALAPPDATA%\ImmichWindowsWallpaper\logs</c> (NFR „Logi”):
/// pliki starsze niż 7 dni są usuwane, a łączny rozmiar nie przekracza 5 MB. Sekrety są maskowane.
/// Zapis nigdy nie rzuca wyjątku: błąd logowania nie może zatrzymać aplikacji.
/// </summary>
public sealed class FileLog : IAppLog
{
    public const long DefaultMaxTotalBytes = 5 * 1024 * 1024;
    public static readonly TimeSpan DefaultRetention = TimeSpan.FromDays(7);

    private const string FilePrefix = "log-";
    private const string FileExtension = ".txt";

    /// <summary>Wzorzec nazw plików logu (eksport logów).</summary>
    internal const string FilePattern = FilePrefix + "*" + FileExtension;

    private readonly string _directory;
    private readonly TimeProvider _time;
    private readonly SecretMasker _masker;
    private readonly long _maxTotalBytes;
    private readonly long _maxFileBytes;
    private readonly TimeSpan _retention;
    private readonly LogLevel _minimumLevel;
    private readonly Lock _gate = new();
    private string? _currentFile;

    public FileLog(
        string directory,
        TimeProvider time,
        SecretMasker masker,
        LogLevel minimumLevel = LogLevel.Info,
        long maxTotalBytes = DefaultMaxTotalBytes,
        TimeSpan? retention = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = directory;
        _time = time;
        _masker = masker;
        _minimumLevel = minimumLevel;
        _maxTotalBytes = maxTotalBytes;
        _maxFileBytes = Math.Max(1024, maxTotalBytes / 5);
        _retention = retention ?? DefaultRetention;
    }

    public void Write(LogLevel level, string message, Exception? exception = null)
    {
        if (level < _minimumLevel)
        {
            return;
        }

        try
        {
            var now = _time.GetLocalNow();
            var builder = new StringBuilder()
                .Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture))
                .Append(' ')
                .Append(LevelName(level))
                .Append(' ')
                .Append(message);

            if (exception is not null)
            {
                builder.AppendLine().Append(exception);
            }

            var line = _masker.Apply(builder.ToString()) + Environment.NewLine;

            lock (_gate)
            {
                var file = GetFileForWrite(now, Encoding.UTF8.GetByteCount(line));
                File.AppendAllText(file, line, Encoding.UTF8);
            }
        }
#pragma warning disable CA1031 // Logowanie nie może przerwać działania aplikacji.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }

    private string GetFileForWrite(DateTimeOffset now, int bytesToWrite)
    {
        var day = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var needsNewFile = _currentFile is null
            || !Path.GetFileName(_currentFile).StartsWith(FilePrefix + day, StringComparison.Ordinal)
            || (File.Exists(_currentFile) && new FileInfo(_currentFile).Length + bytesToWrite > _maxFileBytes);

        if (needsNewFile)
        {
            Directory.CreateDirectory(_directory);
            _currentFile = NextFileName(day);
            Prune(now);
        }

        return _currentFile!;
    }

    private string NextFileName(string day)
    {
        for (var part = 0; ; part++)
        {
            var name = part == 0 ? $"{FilePrefix}{day}{FileExtension}" : $"{FilePrefix}{day}-{part}{FileExtension}";
            var path = Path.Combine(_directory, name);
            if (!File.Exists(path) || new FileInfo(path).Length < _maxFileBytes)
            {
                return path;
            }
        }
    }

    private void Prune(DateTimeOffset now)
    {
        var files = new DirectoryInfo(_directory)
            .GetFiles(FilePrefix + "*" + FileExtension)
            .OrderBy(f => f.LastWriteTimeUtc)
            .ToList();

        foreach (var file in files.ToList())
        {
            if (now.UtcDateTime - file.LastWriteTimeUtc > _retention && file.FullName != _currentFile)
            {
                file.Delete();
                files.Remove(file);
            }
        }

        var total = files.Sum(f => f.Length);
        foreach (var file in files)
        {
            if (total <= _maxTotalBytes - _maxFileBytes || file.FullName == _currentFile)
            {
                break;
            }

            total -= file.Length;
            file.Delete();
        }
    }

    private static string LevelName(LogLevel level) => level switch
    {
        LogLevel.Debug => "DBG",
        LogLevel.Info => "INF",
        LogLevel.Warning => "WRN",
        _ => "ERR",
    };
}
