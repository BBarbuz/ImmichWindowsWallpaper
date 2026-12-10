using ImmichWindowsWallpaper.Core.Engine;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.Tests.Support;

namespace ImmichWindowsWallpaper.Core.Tests;

/// <summary>WP-11 (poprzednie, pomiń na zawsze) i WP-10 (przywrócenie tapety).</summary>
public sealed class EngineHistoryTests : IAsyncDisposable
{
    private readonly EngineHarness _h = new();

    public ValueTask DisposeAsync() => _h.DisposeAsync();

    [Fact]
    public async Task WP11_Previous_GoesBack_ThenNextReplaysHistoryForward()
    {
        await _h.SeedCacheAsync(6);
        var engine = await _h.StartAsync();
        await engine.NextAsync();
        await engine.NextAsync();
        await engine.NextAsync();
        var shown = _h.Setter.SetPhotoIds.ToList();

        Assert.True(await engine.PreviousAsync());
        Assert.True(await engine.PreviousAsync());
        Assert.Equal(shown[1], engine.Status.CurrentPhotoId);

        await engine.NextAsync();
        Assert.Equal(shown[2], engine.Status.CurrentPhotoId);
        await engine.NextAsync();
        Assert.Equal(shown[3], engine.Status.CurrentPhotoId);

        // Koniec historii: dalej zwykła rotacja, bez powtórek w cyklu.
        await engine.NextAsync();
        Assert.DoesNotContain(engine.Status.CurrentPhotoId, shown);
    }

    [Fact]
    public async Task WP11_Previous_AtStartOfHistory_DoesNothing()
    {
        await _h.SeedCacheAsync(3);
        var engine = await _h.StartAsync();

        Assert.False(await engine.PreviousAsync());
        Assert.Equal(1, _h.Changes);
    }

    [Fact]
    public async Task WP11_Previous_SkipsPhotosNoLongerInCache()
    {
        await _h.SeedCacheAsync(5);
        var engine = await _h.StartAsync();
        await engine.NextAsync();
        await engine.NextAsync();
        var shown = _h.Setter.SetPhotoIds.ToList();

        _h.Cache!.Remove([shown[1]]);

        Assert.True(await engine.PreviousAsync());
        Assert.Equal(shown[0], engine.Status.CurrentPhotoId);
    }

    [Fact]
    public async Task WP11_Previous_AfterRestart_StillWorks()
    {
        await _h.SeedCacheAsync(5);
        var engine = await _h.StartAsync();
        await engine.NextAsync();
        var first = _h.Setter.SetPhotoIds[0];

        await _h.RestartAsync();

        Assert.True(await _h.Engine!.PreviousAsync());
        Assert.Equal(first, _h.Engine.Status.CurrentPhotoId);
    }

    [Fact]
    public async Task WP11_History_IsCapped()
    {
        await _h.SeedCacheAsync(3);
        var engine = await _h.StartAsync();
        for (var i = 0; i < WallpaperEngine.MaxHistory + 20; i++)
        {
            await engine.NextAsync();
        }

        var steps = 0;
        while (await engine.PreviousAsync())
        {
            steps++;
        }

        Assert.Equal(WallpaperEngine.MaxHistory - 1, steps);
    }

    [Fact]
    public async Task WP11_SkipCurrentPhoto_ChangesWallpaper_AndDeletesFile()
    {
        await _h.SeedCacheAsync(4);
        var engine = await _h.StartAsync();
        var skipped = engine.Status.CurrentPhotoId!;
        Assert.True(_h.Cache!.TryGet(skipped, out var entry));
        var file = _h.Cache.GetFilePath(entry);

        await engine.ExcludeAsync(skipped, Exclude(skipped));

        Assert.Equal(2, _h.Changes);
        Assert.NotEqual(skipped, engine.Status.CurrentPhotoId);
        Assert.False(_h.Cache.Contains(skipped));
        Assert.False(File.Exists(file));
        Assert.False(await engine.PreviousAsync());
    }

    [Fact]
    public async Task WP11_SkipPhotoFromHistory_NeverComesBack()
    {
        await _h.SeedCacheAsync(3);
        var engine = await _h.StartAsync();
        await engine.NextAsync();
        var skipped = _h.Setter.SetPhotoIds[0];

        await engine.ExcludeAsync(skipped, Exclude(skipped));
        for (var i = 0; i < 10; i++)
        {
            await engine.NextAsync();
        }

        Assert.False(_h.Cache!.Contains(skipped));
        Assert.Single(_h.Setter.SetPhotoIds, id => id == skipped);
    }

    [Fact]
    public async Task WP11_SkippedPhoto_IsNotDownloadedAgainBySync()
    {
        _h.UseSource = true;
        _h.AddSourcePhotos(3);
        var engine = await _h.StartAsync();
        var skipped = engine.Status.CurrentPhotoId!;

        await engine.ExcludeAsync(skipped, Exclude(skipped));
        engine.RequestSync();
        await _h.IdleAsync();

        Assert.False(_h.Cache!.Contains(skipped));
        Assert.Equal(2, _h.Cache.Count);
    }

    [Fact]
    public async Task WP11_SkippedPhotoRestored_ComesBackAfterSync()
    {
        _h.UseSource = true;
        _h.AddSourcePhotos(3);
        var engine = await _h.StartAsync();
        var skipped = engine.Status.CurrentPhotoId!;
        await engine.ExcludeAsync(skipped, Exclude(skipped));

        await engine.UpdateSettingsAsync(new AppSettings());
        engine.RequestSync();
        await _h.IdleAsync();

        Assert.True(_h.Cache!.Contains(skipped));
    }

    [Fact]
    public async Task WP10_RestoreOriginal_PassesCapturedWallpaperToSetter()
    {
        await _h.SeedCacheAsync(2);
        var engine = await _h.StartAsync();

        Assert.True(await engine.RestoreOriginalAsync());

        var restored = Assert.Single(_h.Setter.Restored);
        Assert.Equal(_h.Setter.Original!.SourcePath, restored.SourcePath);
    }

    [Fact]
    public async Task WP10_RestoreOriginal_WithoutCapturedWallpaper_ReturnsFalse()
    {
        _h.Setter.Original = null;
        await _h.SeedCacheAsync(2);
        var engine = await _h.StartAsync();

        Assert.False(await engine.RestoreOriginalAsync());
        Assert.Empty(_h.Setter.Restored);
    }

    [Fact]
    public async Task WP10_RestoreOriginal_SetterFailure_ReturnsFalse_AndIsLogged()
    {
        await _h.SeedCacheAsync(2);
        var engine = await _h.StartAsync();
        _h.Setter.Fail = true;

        Assert.False(await engine.RestoreOriginalAsync());
        Assert.Contains(_h.Log.Lines, l => l.Contains("Restoring the original wallpaper failed", StringComparison.Ordinal));
    }

    [Fact]
    public void WP11_ExcludedIds_AreNormalized()
    {
        var settings = new AppSettings { ExcludedPhotoIds = ["a", " ", "A", "b"] }.Normalize();

        Assert.Equal(["a", "b"], settings.ExcludedPhotoIds);
    }

    private AppSettings Exclude(string id) => _h.Settings with { ExcludedPhotoIds = [.. _h.Settings.ExcludedPhotoIds, id] };
}
