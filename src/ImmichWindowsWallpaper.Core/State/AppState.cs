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
