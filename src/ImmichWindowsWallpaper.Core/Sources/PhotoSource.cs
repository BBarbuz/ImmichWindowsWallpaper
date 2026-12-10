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

    /// <summary>
    /// Wybrane kolekcje (albumy), których ostatnie <see cref="ListAsync"/> nie znalazło: usunięte albo już nieudostępnione.
    /// </summary>
    IReadOnlyList<string> UnavailableCollections => [];
}

/// <summary>Rodzaj problemu ze źródłem: od niego zależy, czy i jak aplikacja powiadamia użytkownika (tabela trybu offline).</summary>
public enum SourceProblem
{
    None,

    /// <summary>Serwer nie odpowiada albo chwilowo zwraca błędy: zwykły tryb offline, który zwykle sam mija.</summary>
    Unreachable,

    /// <summary>Klucz API odrzucony albo bez wymaganych uprawnień.</summary>
    AuthRejected,

    /// <summary>CON-5: wersja serwera starsza niż wspierana.</summary>
    UnsupportedVersion,

    /// <summary>CON-6: certyfikat niezaufany albo inny niż zaakceptowany.</summary>
    Certificate,
}

/// <summary>Źródło chwilowo nieosiągalne (brak sieci, odłączony dysk). Bufor nie jest wtedy zmieniany.</summary>
public sealed class PhotoSourceUnavailableException : Exception
{
    public PhotoSourceUnavailableException(SourceProblem problem, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Problem = problem;
    }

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

    public SourceProblem Problem { get; } = SourceProblem.Unreachable;

    /// <summary>Szczegół do komunikatu, np. wersja serwera przy <see cref="SourceProblem.UnsupportedVersion"/>.</summary>
    public string? Detail { get; init; }
}

/// <summary>Nie udało się pobrać jednego zdjęcia (np. podgląd jeszcze niewygenerowany). Pozostałe są pobierane dalej.</summary>
public sealed class PhotoDownloadException : Exception
{
    public PhotoDownloadException()
    {
    }

    public PhotoDownloadException(string message)
        : base(message)
    {
    }

    public PhotoDownloadException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// DL-4, NET-7: warunki pobierania nowych zdjęć (bateria, połączenie taryfowe). Rotacja z bufora działa zawsze.
/// </summary>
public interface IDownloadConditions
{
    /// <summary>null, gdy wolno pobierać; w przeciwnym razie powód do logu.</summary>
    string? GetBlockingReason();
}
