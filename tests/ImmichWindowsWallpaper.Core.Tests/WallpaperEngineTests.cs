using ImmichWindowsWallpaper.Core.Engine;
using ImmichWindowsWallpaper.Core.Scheduling;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.Tests.Support;

namespace ImmichWindowsWallpaper.Core.Tests;

public sealed class WallpaperEngineTests : IAsyncDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(30);
    private readonly EngineHarness _h = new();

    public ValueTask DisposeAsync() => _h.DisposeAsync();

    [Fact]
    public async Task WP2_FirstRun_SetsWallpaperFromCache_AndThenFollowsInterval()
    {
        await _h.SeedCacheAsync(5);
        await _h.StartAsync();
        Assert.Equal(1, _h.Changes);

        await _h.AdvanceAsync(TimeSpan.FromMinutes(29));
        Assert.Equal(1, _h.Changes);

        await _h.AdvanceAsync(TimeSpan.FromMinutes(1));
        Assert.Equal(2, _h.Changes);

        await _h.AdvanceAsync(Interval);
        Assert.Equal(3, _h.Changes);
    }

    [Fact]
    public async Task WP2_SleepForThreeDays_ChangesExactlyOnceAfterWake()
    {
        await _h.SeedCacheAsync(5);
        var engine = await _h.StartAsync();

        await _h.AdvanceAsync(TimeSpan.FromDays(3));
        await engine.NotifyAsync(ScheduleTrigger.Resume);
        await _h.IdleAsync();

        Assert.Equal(2, _h.Changes);
    }

    [Fact]
    public async Task WP2_RestartBeforeDue_KeepsWallpaper_ThenChangesOnSchedule()
    {
        await _h.SeedCacheAsync(5);
        await _h.StartAsync();
        await _h.AdvanceAsync(TimeSpan.FromMinutes(10));

        await _h.RestartAsync();
        Assert.Equal(1, _h.Changes);

        await _h.AdvanceAsync(TimeSpan.FromMinutes(20));
        Assert.Equal(2, _h.Changes);
    }

    [Fact]
    public async Task WP2_StartAfterLongShutdown_ChangesOnceOnStartup()
    {
        await _h.SeedCacheAsync(5);
        await _h.StartAsync();
        await _h.StopAsync();

        _h.Time.Advance(TimeSpan.FromDays(2));
        await _h.StartAsync();

        Assert.Equal(2, _h.Changes);
    }

    [Fact]
    public async Task WP1_ChangeOnStartup_ChangesEvenBeforeDue()
    {
        _h.Settings = new AppSettings { ChangeOnStartup = true };
        await _h.SeedCacheAsync(5);
        await _h.StartAsync();
        await _h.AdvanceAsync(TimeSpan.FromMinutes(1));

        await _h.RestartAsync();

        Assert.Equal(2, _h.Changes);
    }

    [Fact]
    public async Task WP1_ChangeOnUnlock_ChangesOnUnlockOnlyWhenEnabled()
    {
        await _h.SeedCacheAsync(5);
        var engine = await _h.StartAsync();

        await engine.NotifyAsync(ScheduleTrigger.Unlock);
        Assert.Equal(1, _h.Changes);

        await engine.UpdateSettingsAsync(new AppSettings { ChangeOnUnlock = true });
        await engine.NotifyAsync(ScheduleTrigger.Unlock);
        Assert.Equal(2, _h.Changes);
    }

    [Fact]
    public async Task WP8_PauseUntilTomorrow_SurvivesRestart_AndEndsAtLocalMidnight()
    {
        _h.Time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw"));
        await _h.SeedCacheAsync(5);
        var engine = await _h.StartAsync();

        await engine.PauseAsync(PauseRequest.UntilTomorrow);
        await _h.RestartAsync();
        Assert.True(_h.Engine!.Status.IsPaused);

        // 08:00 UTC + 14:59 = 22:59 UTC = 23:59 w Warszawie: wciąż pauza.
        await _h.AdvanceAsync(new TimeSpan(14, 59, 0));
        Assert.Equal(1, _h.Changes);

        // Północ w Warszawie: pauza się kończy, termin dawno minął, więc jedna zmiana.
        await _h.AdvanceAsync(TimeSpan.FromMinutes(1));
        Assert.Equal(2, _h.Changes);
        Assert.False(_h.Engine.Status.IsPaused);
    }

    [Fact]
    public async Task WP8_PauseOneHour_ResumesAutomatically()
    {
        await _h.SeedCacheAsync(5);
        var engine = await _h.StartAsync();

        await engine.PauseAsync(PauseRequest.OneHour);
        await _h.AdvanceAsync(TimeSpan.FromMinutes(59));
        Assert.Equal(1, _h.Changes);

        await _h.AdvanceAsync(TimeSpan.FromMinutes(1));
        Assert.Equal(2, _h.Changes);
    }

    [Fact]
    public async Task WP8_PausedIndefinitely_ManualNextStillWorks_AndResumeChangesWhenOverdue()
    {
        await _h.SeedCacheAsync(5);
        var engine = await _h.StartAsync();

        await engine.PauseAsync(PauseRequest.Indefinitely);
        await _h.AdvanceAsync(TimeSpan.FromHours(2));
        Assert.Equal(1, _h.Changes);

        Assert.True(await engine.NextAsync());
        Assert.Equal(2, _h.Changes);
        Assert.True(engine.Status.IsPaused);

        await _h.AdvanceAsync(TimeSpan.FromHours(1));
        Assert.Equal(2, _h.Changes);

        await engine.ResumeAsync();
        Assert.Equal(3, _h.Changes);
    }

    [Fact]
    public async Task WP4_NoRepeatsWithinCycle_AcrossRestart()
    {
        await _h.SeedCacheAsync(10);
        var engine = await _h.StartAsync();
        for (var i = 0; i < 4; i++)
        {
            await engine.NextAsync();
        }

        await _h.RestartAsync();
        for (var i = 0; i < 5; i++)
        {
            await _h.Engine!.NextAsync();
        }

        Assert.Equal(10, _h.Setter.SetPhotoIds.Count);
        Assert.Equal(10, _h.Setter.SetPhotoIds.Distinct().Count());
    }

    [Fact]
    public async Task WP2_TimeZoneChange_DoesNotMoveDueTime()
    {
        await _h.SeedCacheAsync(5);
        var engine = await _h.StartAsync();

        _h.Time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("Test/Plus10", TimeSpan.FromHours(10), "Plus10", "Plus10"));
        await _h.AdvanceAsync(TimeSpan.FromMinutes(10));
        await engine.NotifyAsync(ScheduleTrigger.TimeChanged);
        Assert.Equal(1, _h.Changes);

        await _h.AdvanceAsync(TimeSpan.FromMinutes(20));
        Assert.Equal(2, _h.Changes);
    }

    [Fact]
    public async Task WP2_ClockMovedBackTwoDays_RotationDoesNotFreeze()
    {
        await _h.SeedCacheAsync(5);
        await _h.StartAsync();
        await _h.StopAsync();

        _h.Time = new(EngineHarness.T0.AddDays(-2));
        await _h.StartAsync();
        Assert.Equal(1, _h.Changes);

        await _h.AdvanceAsync(Interval);
        Assert.Equal(2, _h.Changes);
        Assert.Contains(_h.Log.Lines, l => l.Contains("clock moved back", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EmptyCache_NeverTouchesWallpaper()
    {
        var engine = await _h.StartAsync();
        await _h.AdvanceAsync(TimeSpan.FromDays(1));

        Assert.False(await engine.NextAsync());
        Assert.Equal(0, _h.Changes);
    }

    [Fact]
    public async Task SetterFailure_IsLogged_AndRetriedLater()
    {
        await _h.SeedCacheAsync(3);
        _h.Setter.Fail = true;
        await _h.StartAsync();
        Assert.Equal(0, _h.Changes);
        Assert.Contains(_h.Log.Lines, l => l.StartsWith("Error: Setting the wallpaper failed", StringComparison.Ordinal));

        _h.Setter.Fail = false;
        await _h.AdvanceAsync(Interval);
        Assert.Equal(1, _h.Changes);
    }

    [Fact]
    public async Task MissingPhotoFile_IsSkipped()
    {
        await _h.SeedCacheAsync(2);
        File.Delete(Path.Combine(_h.CacheFolder, "photo-000.jpg"));

        await _h.StartAsync();
        await _h.Engine!.NextAsync();

        Assert.All(_h.Setter.SetPhotoIds, id => Assert.Equal("photo-001", id));
        Assert.False(_h.Cache!.Contains("photo-000"));
    }

    [Fact]
    public async Task WP7_Reapply_SetsCurrentPhotoAgain()
    {
        await _h.SeedCacheAsync(3);
        var engine = await _h.StartAsync();

        await engine.ReapplyAsync();

        Assert.Equal(2, _h.Changes);
        Assert.Equal(_h.Setter.SetPhotoIds[0], _h.Setter.SetPhotoIds[1]);
    }

    [Fact]
    public async Task WP5_FitAndBackground_ArePassedToSetter()
    {
        _h.Settings = new AppSettings { Fit = WallpaperFit.Span, BackgroundColor = "#112233" };
        await _h.SeedCacheAsync(1);

        await _h.StartAsync();

        var request = Assert.Single(_h.Setter.Requests);
        Assert.Equal(WallpaperFit.Span, request.Fit);
        Assert.Equal(new RgbColor(0x11, 0x22, 0x33), request.Background);
    }

    [Fact]
    public async Task WP10_OriginalWallpaper_IsCapturedOnlyBeforeFirstChange()
    {
        await _h.SeedCacheAsync(3);
        await _h.StartAsync();
        await _h.RestartAsync();

        Assert.Equal(1, _h.Setter.CaptureCalls);
        Assert.Contains("img0.jpg", await File.ReadAllTextAsync(_h.StateFile, TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALB3_FirstRunWithEmptyCache_SyncsAndSetsFirstPhotoRightAway()
    {
        _h.UseSource = true;
        _h.AddSourcePhotos(5);

        var engine = await _h.StartAsync();

        Assert.Equal(5, _h.Cache!.Count);
        Assert.Equal(1, _h.Changes);
        Assert.NotNull(engine.Status.LastSuccessfulSyncUtc);
    }

    [Fact]
    public async Task ALB4_PhotoRemovedFromSource_LeavesCache_ButCurrentWallpaperFileStaysUntilNextChange()
    {
        _h.UseSource = true;
        _h.AddSourcePhotos(3);
        var engine = await _h.StartAsync();
        var items = await new LocalFolderPhotoSource(_h.SourceFolder).ListAsync(TestContext.Current.CancellationToken);
        var current = engine.Status.CurrentPhotoId!;
        var other = items.First(i => i.Id != current);

        File.Delete(Path.Combine(_h.SourceFolder, items.Single(i => i.Id == current).SourceRef));
        File.Delete(Path.Combine(_h.SourceFolder, other.SourceRef));
        engine.RequestSync();
        await _h.IdleAsync();

        Assert.False(_h.Cache!.Contains(other.Id));
        Assert.True(_h.Cache.TryGet(current, out var currentEntry));
        Assert.True(currentEntry.RemovedFromSource);
        Assert.True(File.Exists(_h.Cache.GetFilePath(currentEntry)));

        await engine.NextAsync();

        Assert.NotEqual(current, engine.Status.CurrentPhotoId);
        Assert.False(_h.Cache.Contains(current));
        Assert.False(File.Exists(_h.Cache.GetFilePath(currentEntry)));
    }

    [Fact]
    public async Task CACHE5_SourceOffline_NothingIsDeleted_AndRotationContinues()
    {
        _h.UseSource = true;
        _h.AddSourcePhotos(3);
        var engine = await _h.StartAsync();

        Directory.Delete(_h.SourceFolder, recursive: true);
        engine.RequestSync();
        await _h.IdleAsync();
        await _h.AdvanceAsync(Interval);

        Assert.Equal(3, _h.Cache!.Count);
        Assert.Equal(2, _h.Changes);
        Assert.Contains(_h.Log.Lines, l => l.Contains("source unavailable", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task CACHE2_CacheLimit_IsRespected()
    {
        _h.UseSource = true;
        _h.Settings = new AppSettings { CacheMaxPhotos = 10 };
        _h.AddSourcePhotos(25);

        await _h.StartAsync();

        Assert.Equal(10, _h.Cache!.Count);
    }

    [Fact]
    public async Task ALB3_SyncRunsEverySixHours_AndPicksUpNewPhotos()
    {
        _h.UseSource = true;
        _h.AddSourcePhotos(3);
        await _h.StartAsync();

        _h.AddSourcePhotos(2, prefix: "new");
        await _h.AdvanceAsync(TimeSpan.FromHours(5));
        Assert.Equal(3, _h.Cache!.Count);

        await _h.AdvanceAsync(TimeSpan.FromHours(1));
        Assert.Equal(5, _h.Cache.Count);
    }
}
