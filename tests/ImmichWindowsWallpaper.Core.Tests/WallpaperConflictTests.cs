using ImmichWindowsWallpaper.Core.Tests.Support;
using ImmichWindowsWallpaper.Core.Wallpaper;

namespace ImmichWindowsWallpaper.Core.Tests;

/// <summary>M5, WP-9: pokaz slajdów, Spotlight, zasady grupy i nieskuteczna zmiana tapety.</summary>
public sealed class WallpaperConflictTests : IAsyncDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(30);
    private readonly EngineHarness _h = new();
    private readonly FakeWallpaperEnvironment _env = new();

    public WallpaperConflictTests()
    {
        _h.Environment = _env;
    }

    public ValueTask DisposeAsync() => _h.DisposeAsync();

    [Theory]
    [InlineData(DesktopBackgroundMode.Spotlight)]
    [InlineData(DesktopBackgroundMode.Slideshow)]
    public async Task WP9_FirstChangeAfterSetup_OverridesSpotlightOrSlideshow(DesktopBackgroundMode mode)
    {
        _env.Mode = mode;
        await _h.SeedCacheAsync(5);

        await _h.StartAsync();

        Assert.Equal(1, _h.Changes);
        Assert.False(_h.Engine!.Status.ConflictPaused);
        Assert.Equal(WallpaperConflict.None, _h.Engine.Status.Conflict);
    }

    [Theory]
    [InlineData(DesktopBackgroundMode.Slideshow, WallpaperConflict.Slideshow)]
    [InlineData(DesktopBackgroundMode.Spotlight, WallpaperConflict.Spotlight)]
    public async Task WP9_UserSwitchesToSlideshowOrSpotlight_ScheduleStopsChanging(DesktopBackgroundMode mode, WallpaperConflict expected)
    {
        await _h.SeedCacheAsync(5);
        await _h.StartAsync();

        _env.Mode = mode;
        await _h.AdvanceAsync(Interval);
        await _h.AdvanceAsync(Interval * 4);

        Assert.Equal(1, _h.Changes);
        Assert.True(_h.Engine!.Status.ConflictPaused);
        Assert.Equal(expected, _h.Engine.Status.Conflict);
    }

    [Fact]
    public async Task WP9_PauseSurvivesRestart_AndSwitchingBackInWindows()
    {
        await _h.SeedCacheAsync(5);
        await _h.StartAsync();
        _env.Mode = DesktopBackgroundMode.Slideshow;
        await _h.AdvanceAsync(Interval);

        await _h.RestartAsync();
        _env.Mode = DesktopBackgroundMode.Picture;
        await _h.AdvanceAsync(Interval * 2);

        Assert.Equal(1, _h.Changes);
        Assert.True(_h.Engine!.Status.ConflictPaused);
    }

    [Fact]
    public async Task WP9_ResumeFromConflict_ChangesNow_AndScheduleContinues()
    {
        await _h.SeedCacheAsync(5);
        await _h.StartAsync();
        _env.Mode = DesktopBackgroundMode.Spotlight;
        await _h.AdvanceAsync(Interval);

        Assert.True(await _h.Engine!.ResumeFromConflictAsync());
        _env.Mode = DesktopBackgroundMode.Picture;

        Assert.Equal(2, _h.Changes);
        Assert.False(_h.Engine.Status.ConflictPaused);
        Assert.Equal(WallpaperConflict.None, _h.Engine.Status.Conflict);
        await _h.AdvanceAsync(Interval);
        Assert.Equal(3, _h.Changes);
    }

    [Fact]
    public async Task WP9_ManualNext_OverridesSlideshowAndResumes()
    {
        await _h.SeedCacheAsync(5);
        await _h.StartAsync();
        _env.Mode = DesktopBackgroundMode.Slideshow;
        await _h.AdvanceAsync(Interval);

        Assert.True(await _h.Engine!.NextAsync());

        Assert.Equal(2, _h.Changes);
        Assert.False(_h.Engine.Status.ConflictPaused);
    }

    [Fact]
    public async Task WP9_MonitorChange_DoesNotOverrideTheUsersSlideshow()
    {
        await _h.SeedCacheAsync(5);
        await _h.StartAsync();
        _env.Mode = DesktopBackgroundMode.Slideshow;
        await _h.AdvanceAsync(Interval);

        await _h.Engine!.ReapplyAsync();

        Assert.Equal(1, _h.Changes);
    }

    [Fact]
    public async Task WP9_LockedByPolicy_NeverChanges_EvenManually_UntilUnlocked()
    {
        await _h.SeedCacheAsync(5);
        _env.Locked = true;
        await _h.StartAsync();

        Assert.Equal(0, _h.Changes);
        Assert.Equal(WallpaperConflict.PolicyLocked, _h.Engine!.Status.Conflict);
        Assert.False(await _h.Engine.NextAsync());
        await _h.AdvanceAsync(Interval);
        Assert.Equal(0, _h.Changes);

        _env.Locked = false;
        await _h.AdvanceAsync(WallpaperEngineRetry);

        Assert.Equal(1, _h.Changes);
        Assert.Equal(WallpaperConflict.None, _h.Engine.Status.Conflict);
    }

    [Fact]
    public async Task WP9_WindowsDoesNotApplyTheWallpaper_IsReported_ThenClearedBySuccess()
    {
        await _h.SeedCacheAsync(5);
        _h.Setter.NotApplied = true;
        await _h.StartAsync();

        Assert.Equal(WallpaperConflict.NotApplied, _h.Engine!.Status.Conflict);
        Assert.Null(_h.Engine.Status.CurrentPhotoId);

        _h.Setter.NotApplied = false;
        await _h.AdvanceAsync(WallpaperEngineRetry);

        Assert.Equal(WallpaperConflict.None, _h.Engine.Status.Conflict);
        Assert.NotNull(_h.Engine.Status.CurrentPhotoId);
    }

    [Fact]
    public async Task WP9_StaleSlideshowValueAfterOurOwnChange_IsNotAConflict()
    {
        // Windows nie odświeżył rodzaju tła po zmianie tapety przez aplikację: wciąż „pokaz slajdów”.
        _env.Mode = DesktopBackgroundMode.Slideshow;
        await _h.SeedCacheAsync(5);
        await _h.StartAsync();

        await _h.AdvanceAsync(Interval);
        await _h.AdvanceAsync(Interval);

        Assert.Equal(3, _h.Changes);
        Assert.False(_h.Engine!.Status.ConflictPaused);
    }

    [Fact]
    public async Task WP9_StateFromBeforeThisVersion_DoesNotPauseOnTheFirstCheck()
    {
        await _h.SeedCacheAsync(5);
        _h.Environment = null;
        await _h.StartAsync();
        await _h.StopAsync();

        _h.Environment = _env;
        _env.Mode = DesktopBackgroundMode.Spotlight;
        await _h.StartAsync();
        await _h.AdvanceAsync(Interval);

        Assert.Equal(2, _h.Changes);
        Assert.False(_h.Engine!.Status.ConflictPaused);
    }

    [Fact]
    public async Task WP9_SettingsUnreadable_DoNotBlockTheWallpaper()
    {
        await _h.SeedCacheAsync(5);
        await _h.StartAsync();
        _env.Throw = true;

        await _h.AdvanceAsync(Interval);

        Assert.Equal(2, _h.Changes);
    }

    private static TimeSpan WallpaperEngineRetry => Core.Engine.WallpaperEngine.ChangeRetryInterval;
}
