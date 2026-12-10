using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.Wallpaper;

namespace ImmichWindowsWallpaper.Core.State;

/// <summary>
/// Stan działania aplikacji (<c>state.json</c>): harmonogram, rotacja, pauza, synchronizacja.
/// Zapisywany atomowo po każdej zmianie, więc przetrwa uśpienie, restart i utratę zasilania (CACHE-6).
/// </summary>
public sealed class AppState
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>Czas ostatniej zmiany tapety (UTC): podstawa harmonogramu (WP-2).</summary>
    public DateTimeOffset? LastChangeUtc { get; set; }

    /// <summary>Identyfikator zdjęcia, które jest teraz tapetą. Tego pliku bufor nigdy nie usuwa (CACHE-5).</summary>
    public string? CurrentPhotoId { get; set; }

    public PauseState Pause { get; set; } = PauseState.None;

    public RotationState Rotation { get; set; } = new();

    public DateTimeOffset? LastSyncAttemptUtc { get; set; }

    /// <summary>OFF-1: czas ostatniej udanej synchronizacji, liczony mimo restartów.</summary>
    public DateTimeOffset? LastSuccessfulSyncUtc { get; set; }

    /// <summary>
    /// OFF-1: ostatni kontakt z serwerem (lista zdjęć pobrana), także gdy pobieranie przerwały warunki
    /// (np. połączenie taryfowe). Od niego liczony jest czas „bez połączenia”, więc restarty go nie zerują.
    /// </summary>
    public DateTimeOffset? LastServerContactUtc { get; set; }

    /// <summary>Wynik ostatniej synchronizacji (tabela trybu offline).</summary>
    public SourceHealthState Health { get; set; } = new();

    /// <summary>WP-9: wykryty konflikt z ustawieniami tła Windows.</summary>
    public WallpaperConflict Conflict { get; set; }

    /// <summary>
    /// WP-9: użytkownik włączył w Windows pokaz slajdów albo Spotlight, więc harmonogram nie zmienia tapety,
    /// dopóki nie wybierze „Wróć do zdjęć z Immich” (albo ręcznie „Następne zdjęcie”).
    /// </summary>
    public bool ConflictPaused { get; set; }

    /// <summary>
    /// WP-9: rodzaj tła odczytany zaraz po ostatniej zmianie tapety przez aplikację. Konfliktem jest dopiero późniejsza
    /// zmiana na pokaz slajdów albo Spotlight, więc nieodświeżony przez Windows wpis nie wstrzymuje rotacji.
    /// </summary>
    public DesktopBackgroundMode? BackgroundModeAfterChange { get; set; }

    /// <summary>WP-10: tapeta sprzed pierwszego uruchomienia.</summary>
    public OriginalWallpaper? OriginalWallpaper { get; set; }

    /// <summary>WP-11: ostatnio pokazane zdjęcia (najstarsze pierwsze), do „Poprzednie zdjęcie”.</summary>
#pragma warning disable CA2227 // Kolekcja jest serializowana do JSON.
    public List<string> History { get; set; } = [];
#pragma warning restore CA2227

    /// <summary>
    /// Pozycja w <see cref="History"/> po cofnięciu („Poprzednie zdjęcie”); null = na końcu historii.
    /// Kolejne zmiany idą najpierw naprzód po historii, a potem dalej w cyklu.
    /// </summary>
    public int? HistoryCursor { get; set; }
}

/// <summary>Problem źródła z ostatniej synchronizacji; zerowany po udanym kontakcie z serwerem.</summary>
public sealed class SourceHealthState
{
    public SourceProblem Problem { get; set; }

    /// <summary>Szczegół do komunikatu (np. wersja serwera).</summary>
    public string? Detail { get; set; }

    /// <summary>Tabela trybu offline: klucz API odrzucony tyle razy z rzędu.</summary>
    public int ConsecutiveAuthFailures { get; set; }

    /// <summary>Wybrane albumy, których serwer już nie udostępnia.</summary>
#pragma warning disable CA2227 // Kolekcja jest serializowana do JSON.
    public List<string> UnavailableCollections { get; set; } = [];
#pragma warning restore CA2227

    /// <summary>Od kiedy trwa bieżący problem (pierwsza nieudana próba po ostatnim kontakcie).</summary>
    public DateTimeOffset? ProblemSinceUtc { get; set; }
}

/// <summary>WP-4: kolejność bieżącego cyklu. Zdjęcia przed <see cref="Position"/> są już pokazane.</summary>
public sealed class RotationState
{
#pragma warning disable CA2227 // Kolekcja jest serializowana do JSON.
    public List<string> Order { get; set; } = [];
#pragma warning restore CA2227

    public int Position { get; set; }

    public int CycleNumber { get; set; }
}

/// <summary>WP-10: zapamiętana tapeta użytkownika sprzed pierwszego uruchomienia aplikacji.</summary>
public sealed record OriginalWallpaper
{
    /// <summary>Ścieżka oryginalnego pliku (może już nie istnieć).</summary>
    public string? SourcePath { get; init; }

    /// <summary>Kopia pliku w folderze danych aplikacji, gdyby oryginał zniknął.</summary>
    public string? BackupPath { get; init; }

    public string? Fit { get; init; }

    public string? BackgroundColor { get; init; }

    public DateTimeOffset CapturedUtc { get; init; }
}
