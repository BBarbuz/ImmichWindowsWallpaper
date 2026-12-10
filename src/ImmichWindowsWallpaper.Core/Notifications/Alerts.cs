using ImmichWindowsWallpaper.Core.Engine;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.Wallpaper;

namespace ImmichWindowsWallpaper.Core.Notifications;

/// <summary>Rodzaje powiadomień (tabela trybu offline, WP-9, UPD-1).</summary>
public enum AlertKind
{
    /// <summary>Brak połączenia z serwerem dłużej niż ustawiony próg (domyślnie 7 dni).</summary>
    OfflineLong,

    /// <summary>Klucz API odrzucony 2 razy z rzędu.</summary>
    ApiKeyRejected,

    /// <summary>Wybrany album usunięty albo już nieudostępniony.</summary>
    AlbumUnavailable,

    /// <summary>CON-5: niezgodna wersja serwera.</summary>
    UnsupportedServerVersion,

    /// <summary>CON-6: certyfikat serwera niezaufany albo zmieniony.</summary>
    CertificateProblem,

    /// <summary>WP-9: użytkownik włączył pokaz slajdów albo Spotlight; zmiany tapety wstrzymane.</summary>
    WallpaperPausedByWindows,

    /// <summary>WP-9: tapeta zablokowana zasadami.</summary>
    WallpaperLockedByPolicy,

    /// <summary>WP-9: Windows nie zmienił tapety (np. bez aktywacji).</summary>
    WallpaperNotApplied,

    /// <summary>UPD-1: jest nowa wersja aplikacji.</summary>
    UpdateAvailable,
}

/// <summary>Powiadomienie do pokazania. <see cref="Key"/> identyfikuje je dla OFF-2 i „Nie przypominaj”.</summary>
public sealed record Alert(AlertKind Kind, string Key)
{
    /// <summary><see cref="AlertKind.OfflineLong"/>: pełne dni bez połączenia.</summary>
    public int Days { get; init; }

    /// <summary><see cref="AlertKind.OfflineLong"/>: liczba zdjęć w buforze.</summary>
    public int CachedPhotos { get; init; }

    /// <summary>Wersja serwera, nowa wersja aplikacji albo liczba albumów, zależnie od rodzaju.</summary>
    public string? Detail { get; init; }

    /// <summary><see cref="AlertKind.WallpaperPausedByWindows"/>: co włączył użytkownik.</summary>
    public WallpaperConflict Conflict { get; init; }
}

/// <summary>Dane, z których <see cref="AlertPolicy"/> wylicza powiadomienia.</summary>
public sealed record AlertInputs(
    bool HasSource,
    DateTimeOffset? LastServerContactUtc,
    SourceHealth Health,
    int CachedPhotos,
    WallpaperConflict Conflict,
    bool ConflictPaused,
    int OfflineNotifyDays,
    string? AvailableUpdateVersion)
{
    public static AlertInputs From(EngineStatus status, AppSettings settings, string? availableUpdateVersion)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(settings);
        return new AlertInputs(
            status.HasSource,
            status.LastServerContactUtc ?? status.LastSuccessfulSyncUtc,
            status.Health,
            status.CachedPhotos,
            status.Conflict,
            status.ConflictPaused,
            settings.OfflineNotifyDays,
            availableUpdateVersion);
    }
}

/// <summary>Stan powiadomień w <c>alerts.json</c>: przetrwa restart, więc OFF-2 działa także po ponownym uruchomieniu.</summary>
public sealed class AlertState
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>OFF-4: tajny token w adresach przycisków powiadomień (<see cref="NotificationLinks"/>).</summary>
    public string? ActivationToken { get; set; }

#pragma warning disable CA2227 // Kolekcja jest serializowana do JSON.
    public Dictionary<string, AlertRecord> Alerts { get; set; } = new(StringComparer.Ordinal);
#pragma warning restore CA2227
}

public sealed class AlertRecord
{
    public DateTimeOffset? LastShownUtc { get; set; }

    /// <summary>„Nie przypominaj”: do końca bieżącego epizodu (np. do odzyskania połączenia).</summary>
    public bool Dismissed { get; set; }

    /// <summary>Czy powiadomienie pokazano już w bieżącym epizodzie.</summary>
    public bool ShownInEpisode { get; set; }

    /// <summary>Czy problem nadal trwa (epizod); jego koniec zeruje <see cref="Dismissed"/>.</summary>
    public bool Active { get; set; }
}
