using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ImmichWindowsWallpaper.Core.Sources;

/// <summary>
/// M1: lokalny folder jako źródło zdjęć (do testów i rozwoju, zanim powstanie klient Immich).
/// Zmieniony plik dostaje nowy identyfikator, więc trafia do bufora jako nowe zdjęcie.
/// </summary>
public sealed class LocalFolderPhotoSource : IPhotoSource
{
    private static readonly string[] Extensions = [".jpg", ".jpeg", ".png"];

    private readonly string _folder;

    public LocalFolderPhotoSource(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        _folder = Path.GetFullPath(folder);
    }

    public string Name => "Local folder";

    public Task<IReadOnlyList<PhotoSourceItem>> ListAsync(CancellationToken cancellationToken) =>
        Task.Run<IReadOnlyList<PhotoSourceItem>>(
            () =>
            {
                if (!Directory.Exists(_folder))
                {
                    throw new PhotoSourceUnavailableException($"Folder not found: {_folder}");
                }

                var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
                var items = new List<PhotoSourceItem>();
                foreach (var file in new DirectoryInfo(_folder).EnumerateFiles("*", options))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!Extensions.Contains(file.Extension, StringComparer.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var relativePath = Path.GetRelativePath(_folder, file.FullName);
                    items.Add(new PhotoSourceItem(CreateId(relativePath, file.Length, file.LastWriteTimeUtc), file.Length, relativePath));
                }

                return items;
            },
            cancellationToken);

    public async Task CopyToAsync(PhotoSourceItem item, Stream destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        var path = Path.GetFullPath(Path.Combine(_folder, item.SourceRef));
        var root = Path.TrimEndingDirectorySeparator(_folder) + Path.DirectorySeparatorChar;
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Photo path is outside the source folder.");
        }

        await using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
    }

    private static string CreateId(string relativePath, long length, DateTime lastWriteUtc)
    {
        var key = string.Create(CultureInfo.InvariantCulture, $"{relativePath.ToUpperInvariant()}|{length}|{lastWriteUtc.Ticks}");
        return "local-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..32];
    }
}
