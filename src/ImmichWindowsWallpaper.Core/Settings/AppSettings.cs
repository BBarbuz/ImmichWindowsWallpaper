using System.Text.Json.Serialization;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Network;

namespace ImmichWindowsWallpaper.Core.Settings;

/// <summary>
/// Ustawienia użytkownika zapisywane w <c>settings.json</c>. Wartości spoza zakresu są poprawiane przez <see cref="Normalize"/>.
/// </summary>
public sealed record AppSettings
{
    /// <summary>Wersja formatu pliku; zmiana wymaga migracji w <see cref="SettingsStore"/> (UPD-3).</summary>
    public const int CurrentSchemaVersion = 2;

    public const int MinIntervalMinutes = 1;
    public const int MaxIntervalMinutes = 24 * 60;
    public const int DefaultIntervalMinutes = 30;
    public const int DefaultCacheMaxPhotos = 300;
    public const long DefaultCacheMaxBytes = 1024L * 1024 * 1024;
    public const int MinCacheMaxPhotos = 10;
    public const long MinCacheMaxBytes = 50L * 1024 * 1024;

    /// <summary>Tabela trybu offline: powiadomienie po tylu dniach bez połączenia (1–30, 0 = wyłączone).</summary>
    public const int DefaultOfflineNotifyDays = 7;
    public const int MaxOfflineNotifyDays = 30;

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

    /// <summary>
    /// NET-1: adresy jednego serwera Immich w kolejności priorytetu (np. LAN, Tailscale, domena).
    /// Wersja 1 pliku miała jedno pole <c>serverUrl</c>; migracja w <see cref="SettingsStore"/>.
    /// </summary>
    public IReadOnlyList<ServerAddress> ServerAddresses { get; init; } = [];

    /// <summary>NET-7: „Nie pobieraj nowych zdjęć na połączeniu taryfowym” (domyślnie włączone).</summary>
    public bool SkipDownloadsOnMeteredConnection { get; init; } = true;

    /// <summary>ALB-1: wybrane albumy (identyfikatory Immich).</summary>
    public IReadOnlyList<string> AlbumIds { get; init; } = [];

    /// <summary>Także ulubione zdjęcia właściciela klucza (zbiór, który w Immich nie jest albumem).</summary>
    public bool IncludeFavorites { get; init; }

    /// <summary>DL-1: jakość pobieranych zdjęć.</summary>
    public DownloadQuality DownloadQuality { get; init; } = DownloadQuality.Auto;

    /// <summary>WP-11: „Pomiń to zdjęcie na zawsze”: lokalna lista wykluczeń (identyfikatory Immich).</summary>
    public IReadOnlyList<string> ExcludedPhotoIds { get; init; } = [];

    /// <summary>Język interfejsu; zmiana działa po ponownym uruchomieniu aplikacji.</summary>
    public UiLanguage Language { get; init; } = UiLanguage.System;

    /// <summary>
    /// Tabela trybu offline: po ilu dniach bez połączenia z serwerem pokazać powiadomienie (1–30), 0 = nigdy.
    /// </summary>
    public int OfflineNotifyDays { get; init; } = DefaultOfflineNotifyDays;

    /// <summary>UPD-1: sprawdzaj raz dziennie, czy w GitHub Releases jest nowa wersja.</summary>
    public bool CheckForUpdates { get; init; } = true;

    /// <summary>CON-6: certyfikaty zaakceptowane przez użytkownika (TOFU).</summary>
    public IReadOnlyList<TrustedCertificate> TrustedCertificates { get; init; } = [];

    /// <summary>Czy skonfigurowano serwer Immich i co najmniej jeden zbiór zdjęć.</summary>
    [JsonIgnore]
    public bool HasImmichSource =>
        ServerAddresses.Count > 0 && !string.IsNullOrEmpty(ProtectedApiKey) && (AlbumIds.Count > 0 || IncludeFavorites);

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
        ServerAddresses = [.. (ServerAddresses ?? [])
            .Where(a => a is not null)
            .Select(a => a.Normalize())
            .OfType<ServerAddress>()
            .DistinctBy(a => a.Url, StringComparer.OrdinalIgnoreCase)],
        AlbumIds = [.. (AlbumIds ?? []).Where(ImmichClient.IsValidId).Distinct(StringComparer.OrdinalIgnoreCase)],
        DownloadQuality = Enum.IsDefined(DownloadQuality) ? DownloadQuality : DownloadQuality.Auto,
        ExcludedPhotoIds = [.. (ExcludedPhotoIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.OrdinalIgnoreCase)],
        Language = Enum.IsDefined(Language) ? Language : UiLanguage.System,
        OfflineNotifyDays = Math.Clamp(OfflineNotifyDays, 0, MaxOfflineNotifyDays),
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
        && (ServerAddresses ?? []).SequenceEqual(other.ServerAddresses ?? [])
        && SkipDownloadsOnMeteredConnection == other.SkipDownloadsOnMeteredConnection
        && (AlbumIds ?? []).SequenceEqual(other.AlbumIds ?? [], StringComparer.Ordinal)
        && IncludeFavorites == other.IncludeFavorites
        && DownloadQuality == other.DownloadQuality
        && (ExcludedPhotoIds ?? []).SequenceEqual(other.ExcludedPhotoIds ?? [], StringComparer.Ordinal)
        && Language == other.Language
        && OfflineNotifyDays == other.OfflineNotifyDays
        && CheckForUpdates == other.CheckForUpdates
        && (TrustedCertificates ?? []).SequenceEqual(other.TrustedCertificates ?? []);

    public override int GetHashCode() => HashCode.Combine(IntervalMinutes, ServerAddresses.Count, ProtectedApiKey, LocalFolderPath, IncludeFavorites);
}

/// <summary>Język interfejsu (polski i angielski).</summary>
public enum UiLanguage
{
    /// <summary>Według języka Windows: polski dla polskiego, angielski dla pozostałych.</summary>
    System,
    English,
    Polish,
}
