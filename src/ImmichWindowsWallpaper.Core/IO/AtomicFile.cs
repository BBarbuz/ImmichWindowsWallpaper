namespace ImmichWindowsWallpaper.Core.IO;

/// <summary>
/// Zapis atomowy (CACHE-4, CACHE-6): dane trafiają do pliku tymczasowego w tym samym folderze,
/// są zrzucane na dysk, a potem plik docelowy jest podmieniany jedną operacją zmiany nazwy.
/// Po awarii zasilania na dysku jest albo stara, albo nowa wersja pliku, nigdy połowa.
/// </summary>
public static class AtomicFile
{
    /// <summary>Rozszerzenie plików tymczasowych; takie pliki są sprzątane przy starcie.</summary>
    public const string TempExtension = ".tmp";

    public static void WriteAllBytes(string path, ReadOnlySpan<byte> data)
    {
        var tempPath = CreateTempPath(path);
        try
        {
            using (var stream = OpenTempStream(tempPath))
            {
                stream.Write(data);
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    public static async Task WriteAsync(string path, Func<Stream, CancellationToken, Task> write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        var tempPath = CreateTempPath(path);
        try
        {
            await using (var stream = OpenTempStream(tempPath))
            {
                await write(stream, cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    /// <summary>Usuwa pozostałości po przerwanych zapisach w podanym folderze.</summary>
    public static void DeleteLeftovers(string directory, string extension = TempExtension)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(directory, "*" + extension))
        {
            TryDelete(file);
        }
    }

    internal static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string CreateTempPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, $"{Path.GetFileName(path)}.{Guid.NewGuid():N}{TempExtension}");
    }

    private static FileStream OpenTempStream(string tempPath) =>
        new(tempPath, new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            Options = FileOptions.Asynchronous,
        });
}
