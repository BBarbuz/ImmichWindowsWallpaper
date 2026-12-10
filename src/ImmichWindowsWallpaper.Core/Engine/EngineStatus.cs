using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.State;
using ImmichWindowsWallpaper.Core.Wallpaper;

namespace ImmichWindowsWallpaper.Core.Engine;

/// <summary>Stan do pokazania w UI (podpowiedź ikony, menu).</summary>
public sealed record EngineStatus(
    int CachedPhotos,
    string? CurrentPhotoId,
    PauseState Pause,
    bool IsPaused,
    DateTimeOffset? LastSuccessfulSyncUtc,
    bool HasSource,
    bool SyncInProgress)
{
    /// <summary>OFF-1: ostatni kontakt z serwerem (lista zdjęć pobrana).</summary>
    public DateTimeOffset? LastServerContactUtc { get; init; }

    public SourceHealth Health { get; init; } = SourceHealth.Healthy;

    /// <summary>WP-9.</summary>
    public WallpaperConflict Conflict { get; init; }

    /// <summary>WP-9: harmonogram wstrzymany, bo użytkownik włączył pokaz slajdów albo Spotlight.</summary>
    public bool ConflictPaused { get; init; }
}

/// <summary>Migawka problemu źródła z ostatniej synchronizacji (tabela trybu offline).</summary>
public sealed record SourceHealth(
    SourceProblem Problem,
    string? Detail,
    int ConsecutiveAuthFailures,
    IReadOnlyList<string> UnavailableCollections,
    DateTimeOffset? ProblemSinceUtc)
{
    public static SourceHealth Healthy { get; } = new(SourceProblem.None, null, 0, [], null);

    internal static SourceHealth From(SourceHealthState state) =>
        new(state.Problem, state.Detail, state.ConsecutiveAuthFailures, [.. state.UnavailableCollections], state.ProblemSinceUtc);
}

/// <summary>WP-8: warianty pauzy z menu zasobnika.</summary>
public enum PauseRequest
{
    OneHour,
    UntilTomorrow,
    Indefinitely,
}
