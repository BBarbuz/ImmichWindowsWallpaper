namespace ImmichWindowsWallpaper.Core.Immich;

/// <summary>ALB-1: album do wyboru, własny albo udostępniony przez innego użytkownika.</summary>
/// <param name="OwnerName">Nazwa właściciela, jeśli serwer ją podaje.</param>
/// <param name="CoverAssetId">Zdjęcie okładki (<c>albumThumbnailAssetId</c>), do miniatury w kreatorze; null dla pustego albumu.</param>
public sealed record ImmichAlbum(string Id, string Name, int AssetCount, bool Shared, string? OwnerName, string? CoverAssetId = null);

/// <summary>DL-1: rozmiar obrazu pobieranego z serwera.</summary>
public enum ImmichImageSize
{
    /// <summary>Podgląd generowany przez serwer (domyślnie ok. 1440 px).</summary>
    Preview,

    /// <summary>Pełny rozmiar wygenerowany przez serwer; gdy go nie ma, pobierany jest podgląd.</summary>
    FullSize,
}

/// <summary>Zbiór zdjęć do pokazywania: album albo ulubione użytkownika.</summary>
public sealed record ImmichPhotoScope
{
    private ImmichPhotoScope(string? albumId) => AlbumId = albumId;

    /// <summary>Ulubione zdjęcia właściciela klucza.</summary>
    public static ImmichPhotoScope Favorites { get; } = new((string?)null);

    /// <summary>null oznacza ulubione.</summary>
    public string? AlbumId { get; }

    public bool IsFavorites => AlbumId is null;

    public static ImmichPhotoScope Album(string albumId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(albumId);
        return new ImmichPhotoScope(albumId);
    }

    public override string ToString() => AlbumId is null ? "favorites" : "album " + AlbumId;
}
