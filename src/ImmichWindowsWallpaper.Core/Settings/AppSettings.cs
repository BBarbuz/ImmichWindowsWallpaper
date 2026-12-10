using System.Text.Json.Serialization;
using ImmichWindowsWallpaper.Core.Immich;

namespace ImmichWindowsWallpaper.Core.Settings;

/// <summary>
/// Ustawienia użytkownika zapisywane w <c>settings.json</c>. Wartości spoza zakresu są poprawiane przez <see cref="Normalize"/>.
/// </summary>
public sealed record AppSettings
{
    /// <summary>Wersja formatu pliku; zmiana wymaga migracji w <see cref="SettingsStore"/> (UPD-3).</summary>
    public const int CurrentSchemaVersion = 1;

    public const int MinIntervalMinutes = 1;
    public const int MaxIntervalMinutes = 24 * 60;
    public const int DefaultIntervalMinutes = 30;
    public const int DefaultCacheMaxPhotos = 300;
    public const long DefaultCacheMaxBytes = 1024L * 1024 * 1024;
    public const int MinCacheMaxPhotos = 10;
    public const long MinCacheMaxBytes = 50L * 1024 * 1024;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>WP-1: interwał zmiany tapety w minutach (1 min – 24 h, domyślnie 30 min).</summary>
    public int IntervalMinutes { get; init; } = DefaultIntervalMinutes;

    /// <summary>WP-1: „Zmień przy uruchomieniu”.</summary>
    public bool ChangeOnStartup { get; init; }

    /// <summary>WP-1: „Zmień po odblokowaniu komputera”.</summary>
    public bool ChangeOnUnlock { get; init; }

    /// <summary>WP-5: dopasowanie zdjęcia (domyślnie Wypełnij).</summary>
    public WallpaperFit Fit { get; init; } = WallpaperFit.Fill;

    /// <summary>WP-5: kolor tła wokół zdjęcia, <c>#RRGGBB</c>.</summary>
    public string BackgroundColor { get; init; } = RgbColor.Black.ToString();

    /// <summary>CACHE-2: maksymalna liczba zdjęć w buforze.</summary>
    public int CacheMaxPhotos { get; init; } = DefaultCacheMaxPhotos;

    /// <summary>CACHE-2: maksymalny rozmiar bufora w bajtach.</summary>
    public long CacheMaxBytes { get; init; } = DefaultCacheMaxBytes;

    /// <summary>
    /// Tylko do testów i rozwoju (M1): lokalny folder ze zdjęciami jako źródło zamiast serwera Immich.
    /// </summary>
    public string? LocalFolderPath { get; init; }

    /// <summary>CON-7: klucz API zaszyfrowany DPAPI (Base64). Nigdy jawnym tekstem.</summary>
    public string? ProtectedApiKey { get; init; }

    /// <summary>Adres serwera Immich, np. <c>https://photos.example.com/</c>. W M3 zastąpi go lista adresów (NET-1).</summary>
    public string? ServerUrl { get; init; }

    /// <summary>ALB-1: wybrane albumy (identyfikatory Immich).</summary>
    public IReadOnlyList<string> AlbumIds { get; init; } = [];

    /// <summary>Także ulubione zdjęcia właściciela klucza (zbiór, który w Immich nie jest albumem).</summary>
    public bool IncludeFavorites { get; init; }

    /// <summary>DL-1: jakość pobieranych zdjęć.</summary>
    public DownloadQuality DownloadQuality { get; init; } = DownloadQuality.Auto;

    /// <summary>CON-6: certyfikaty zaakceptowane przez użytkownika (TOFU).</summary>
    public IReadOnlyList<TrustedCertificate> TrustedCertificates { get; init; } = [];

    /// <summary>Czy skonfigurowano serwer Immich i co najmniej jeden zbiór zdjęć.</summary>
    [JsonIgnore]
    public bool HasImmichSource =>
        !string.IsNullOrEmpty(ServerUrl) && !string.IsNullOrEmpty(ProtectedApiKey) && (AlbumIds.Count > 0 || IncludeFavorites);

    [JsonIgnore]
    public TimeSpan Interval => TimeSpan.FromMinutes(IntervalMinutes);

    [JsonIgnore]
    public RgbColor BackgroundRgb => RgbColor.ParseOrDefault(BackgroundColor);

    /// <summary>Zwraca kopię z wartościami poprawionymi do dozwolonych zakresów.</summary>
    public AppSettings Normalize() => this with
    {
        SchemaVersion = CurrentSchemaVersion,
        IntervalMinutes = Math.Clamp(IntervalMinutes, MinIntervalMinutes, MaxIntervalMinutes),
        Fit = Enum.IsDefined(Fit) ? Fit : WallpaperFit.Fill,
        BackgroundColor = BackgroundRgb.ToString(),
        CacheMaxPhotos = Math.Max(CacheMaxPhotos, MinCacheMaxPhotos),
        CacheMaxBytes = Math.Max(CacheMaxBytes, MinCacheMaxBytes),
        LocalFolderPath = string.IsNullOrWhiteSpace(LocalFolderPath) ? null : LocalFolderPath,
        ServerUrl = string.IsNullOrWhiteSpace(ServerUrl) ? null : ServerUrl.Trim(),
        AlbumIds = [.. (AlbumIds ?? []).Where(ImmichClient.IsValidId).Distinct(StringComparer.OrdinalIgnoreCase)],
        DownloadQuality = Enum.IsDefined(DownloadQuality) ? DownloadQuality : DownloadQuality.Auto,
        TrustedCertificates = [.. (TrustedCertificates ?? [])
            .Where(c => c is not null && !string.IsNullOrWhiteSpace(c.Endpoint) && !string.IsNullOrWhiteSpace(c.Sha256))
            .DistinctBy(c => c.Endpoint, StringComparer.OrdinalIgnoreCase)],
    };

    /// <summary>Porównanie po wartościach, także list (domyślne porównanie rekordu porównuje referencje list).</summary>
    public bool Equals(AppSettings? other) =>
        other is not null
        && SchemaVersion == other.SchemaVersion
        && IntervalMinutes == other.IntervalMinutes
        && ChangeOnStartup == other.ChangeOnStartup
        && ChangeOnUnlock == other.ChangeOnUnlock
        && Fit == other.Fit
        && BackgroundColor == other.BackgroundColor
        && CacheMaxPhotos == other.CacheMaxPhotos
        && CacheMaxBytes == other.CacheMaxBytes
        && LocalFolderPath == other.LocalFolderPath
        && ProtectedApiKey == other.ProtectedApiKey
        && ServerUrl == other.ServerUrl
        && (AlbumIds ?? []).SequenceEqual(other.AlbumIds ?? [], StringComparer.Ordinal)
        && IncludeFavorites == other.IncludeFavorites
        && DownloadQuality == other.DownloadQuality
        && (TrustedCertificates ?? []).SequenceEqual(other.TrustedCertificates ?? []);

    public override int GetHashCode() => HashCode.Combine(IntervalMinutes, ServerUrl, ProtectedApiKey, LocalFolderPath, IncludeFavorites);
}
