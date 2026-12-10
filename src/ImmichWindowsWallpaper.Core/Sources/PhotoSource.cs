namespace ImmichWindowsWallpaper.Core.Sources;

/// <summary>Zdjęcie dostępne w źródle (serwer Immich, w M1 lokalny folder testowy).</summary>
/// <param name="Id">Stały identyfikator używany jako nazwa pliku w buforze: tylko litery, cyfry, '-' i '_'.</param>
/// <param name="SizeBytes">Oczekiwany rozmiar pliku, jeśli źródło go zna.</param>
/// <param name="SourceRef">Odnośnik wewnętrzny źródła (np. ścieżka względna).</param>
public sealed record PhotoSourceItem(string Id, long? SizeBytes, string SourceRef);

/// <summary>Źródło zdjęć, z którego bufor jest uzupełniany.</summary>
public interface IPhotoSource
{
    string Name { get; }

    /// <summary>Pełna lista zdjęć. Rzuca <see cref="PhotoSourceUnavailableException"/>, gdy źródło jest nieosiągalne.</summary>
    Task<IReadOnlyList<PhotoSourceItem>> ListAsync(CancellationToken cancellationToken);

    Task CopyToAsync(PhotoSourceItem item, Stream destination, CancellationToken cancellationToken);
}

/// <summary>Źródło chwilowo nieosiągalne (brak sieci, odłączony dysk). Bufor nie jest wtedy zmieniany.</summary>
public sealed class PhotoSourceUnavailableException : Exception
{
    public PhotoSourceUnavailableException()
    {
    }

    public PhotoSourceUnavailableException(string message)
        : base(message)
    {
    }

    public PhotoSourceUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
