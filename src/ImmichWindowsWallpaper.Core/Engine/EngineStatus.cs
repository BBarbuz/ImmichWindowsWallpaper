using ImmichWindowsWallpaper.Core.State;

namespace ImmichWindowsWallpaper.Core.Engine;

/// <summary>Stan do pokazania w UI (podpowiedź ikony, menu).</summary>
public sealed record EngineStatus(
    int CachedPhotos,
    string? CurrentPhotoId,
    PauseState Pause,
    bool IsPaused,
    DateTimeOffset? LastSuccessfulSyncUtc,
    bool HasSource,
    bool SyncInProgress);

/// <summary>WP-8: warianty pauzy z menu zasobnika.</summary>
public enum PauseRequest
{
    OneHour,
    UntilTomorrow,
    Indefinitely,
}
