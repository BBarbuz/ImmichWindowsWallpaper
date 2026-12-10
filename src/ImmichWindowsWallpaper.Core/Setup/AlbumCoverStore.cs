using ImmichWindowsWallpaper.Core.Cache;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.IO;
using ImmichWindowsWallpaper.Core.Logging;

namespace ImmichWindowsWallpaper.Core.Setup;

/// <summary>
/// ALB-1: miniatury okładek albumów dla kreatora i ustawień, w folderze danych aplikacji (nie w %TEMP%).
/// Immich zwraca miniatury jako WebP, których WinForms nie wyświetli: są konwertowane do JPEG,
/// a gdy Windows nie ma kodeka WebP, pobierany jest podgląd JPEG.
/// </summary>
public sealed class AlbumCoverStore(string directory, IImageConverter converter, IAppLog log)
{
    /// <summary>Ścieżka pliku JPEG/PNG z okładką albo null (pusty album, brak sieci, nieznany format).</summary>
    public async Task<string?> GetAsync(ImmichClient client, ImmichAlbum album, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(album);
        if (album.CoverAssetId is not { } id || !ImmichClient.IsValidId(id))
        {
            return null;
        }

        foreach (var extension in new[] { ".jpg", ".png" })
        {
            var existing = Path.Combine(directory, id + extension);
            if (File.Exists(existing))
            {
                return existing;
            }
        }

        Directory.CreateDirectory(directory);
        var download = Path.Combine(directory, id + ".download");
        try
        {
            await DownloadAsync(download, stream => client.DownloadSmallThumbnailAsync(id, stream, cancellationToken)).ConfigureAwait(false);
            if (KeepIfSupported(download, id) is { } thumbnail)
            {
                return thumbnail;
            }

            var converted = Path.Combine(directory, id + ".jpg");
            if (converter.TryConvertToJpeg(download, converted))
            {
                return converted;
            }

            await DownloadAsync(download, stream => client.DownloadImageAsync(id, ImmichImageSize.Preview, stream, cancellationToken)).ConfigureAwait(false);
            return KeepIfSupported(download, id);
        }
        catch (ImmichException ex)
        {
            log.Warn($"Album cover {id} could not be downloaded: {ex.Message}");
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warn($"Album cover {id} could not be saved.", ex);
            return null;
        }
        finally
        {
            AtomicFile.TryDelete(download);
        }
    }

    private static async Task DownloadAsync(string path, Func<Stream, Task> download)
    {
        var stream = File.Create(path);
        await using (stream.ConfigureAwait(false))
        {
            await download(stream).ConfigureAwait(false);
        }
    }

    private string? KeepIfSupported(string download, string id)
    {
        var format = ImageFormatSniffer.Detect(download);
        if (format == ImageFormat.Unknown)
        {
            return null;
        }

        var path = Path.Combine(directory, id + ImageFormatSniffer.GetExtension(format));
        File.Move(download, path, overwrite: true);
        return path;
    }
}
