using ImmichWindowsWallpaper.Core.Engine;
using ImmichWindowsWallpaper.Core.Notifications;
using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.Wallpaper;

namespace ImmichWindowsWallpaper.Core.Tests;

/// <summary>M5: reguły OFF-2 w czystej polityce powiadomień (bez silnika).</summary>
public sealed class AlertPolicyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);

    private static AlertInputs Inputs(
        WallpaperConflict conflict = WallpaperConflict.None,
        bool conflictPaused = false,
        string? update = null,
        SourceProblem problem = SourceProblem.None) =>
        new(
            HasSource: true,
            LastServerContactUtc: T0,
            Health: SourceHealth.Healthy with { Problem = problem },
            CachedPhotos: 10,
            Conflict: conflict,
            ConflictPaused: conflictPaused,
            OfflineNotifyDays: 7,
            AvailableUpdateVersion: update);

    private static IReadOnlyList<Alert> Evaluate(AlertState state, AlertInputs inputs, DateTimeOffset now) =>
        AlertPolicy.Evaluate(state, inputs, now, out _);

    [Fact]
    public void WP9_PausedBySlideshow_ShownOnce_NotRepeatedWhileItLasts()
    {
        var state = new AlertState();
        var paused = Inputs(WallpaperConflict.Slideshow, conflictPaused: true);

        var alert = Assert.Single(Evaluate(state, paused, T0));
        Assert.Equal(AlertKind.WallpaperPausedByWindows, alert.Kind);
        Assert.Equal(WallpaperConflict.Slideshow, alert.Conflict);
        Assert.Empty(Evaluate(state, paused, T0.AddDays(30)));
    }

    [Fact]
    public void OFF2_NewEpisodeWithin7Days_IsNotShownAgain_ButAfter7DaysItIs()
    {
        var state = new AlertState();
        var paused = Inputs(WallpaperConflict.Spotlight, conflictPaused: true);
        Assert.Single(Evaluate(state, paused, T0));

        Assert.Empty(Evaluate(state, Inputs(), T0.AddDays(1)));
        Assert.Empty(Evaluate(state, paused, T0.AddDays(2)));
        Assert.Empty(Evaluate(state, Inputs(), T0.AddDays(3)));

        Assert.Single(Evaluate(state, paused, T0.AddDays(8)));
    }

    [Fact]
    public void UPD1_UpdateAlert_OncePerVersion()
    {
        var state = new AlertState();

        Assert.Equal("0.2.0", Assert.Single(Evaluate(state, Inputs(update: "0.2.0"), T0)).Detail);
        Assert.Empty(Evaluate(state, Inputs(update: "0.2.0"), T0.AddDays(10)));
        Assert.Equal("0.3.0", Assert.Single(Evaluate(state, Inputs(update: "0.3.0"), T0.AddDays(11))).Detail);
    }

    [Fact]
    public void OFF2_ClockMovedBack_DoesNotBlockNotificationsForever()
    {
        var state = new AlertState();
        var locked = Inputs(WallpaperConflict.PolicyLocked);
        Assert.Single(Evaluate(state, locked, T0.AddYears(1)));

        // Zegar cofnięty o rok: zapisany czas pokazania jest „w przyszłości”.
        Assert.Empty(Evaluate(state, locked, T0));
        Assert.Empty(Evaluate(state, locked, T0.AddDays(6)));
        Assert.Single(Evaluate(state, locked, T0.AddDays(7)));
    }

    [Fact]
    public void OFF2_DismissBeforeShown_SilencesTheCurrentEpisode()
    {
        var state = new AlertState();
        Assert.True(AlertPolicy.Dismiss(state, "conflict-policy"));
        Assert.False(AlertPolicy.Dismiss(state, "conflict-policy"));

        Assert.Empty(Evaluate(state, Inputs(WallpaperConflict.PolicyLocked), T0));
    }

    [Fact]
    public void OldInactiveEntries_AreForgotten()
    {
        var state = new AlertState();
        Evaluate(state, Inputs(update: "0.2.0"), T0);
        Assert.Contains("update:0.2.0", state.Alerts.Keys);

        Evaluate(state, Inputs(), T0.AddDays(90));

        Assert.DoesNotContain("update:0.2.0", state.Alerts.Keys);
    }

    [Fact]
    public void WP9_NotAppliedAndPolicyLock_AreReported()
    {
        Assert.Equal(AlertKind.WallpaperNotApplied, Assert.Single(Evaluate(new AlertState(), Inputs(WallpaperConflict.NotApplied), T0)).Kind);
        Assert.Equal(AlertKind.WallpaperLockedByPolicy, Assert.Single(Evaluate(new AlertState(), Inputs(WallpaperConflict.PolicyLocked), T0)).Kind);
    }

    [Fact]
    public void WP9_SlideshowWithoutPause_IsNotReported()
    {
        // Pokaz slajdów przed pierwszą zmianą (kreator ma pierwszeństwo): nie ma czego zgłaszać.
        Assert.Empty(Evaluate(new AlertState(), Inputs(WallpaperConflict.Slideshow, conflictPaused: false), T0));
    }
}
