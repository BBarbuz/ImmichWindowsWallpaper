using ImmichWindowsWallpaper.Core.Engine;
using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.Tests.Support;

namespace ImmichWindowsWallpaper.Core.Tests;

/// <summary>M2: zmiana źródła (ALB-5), równoległość i wstrzymanie pobierania (DL-4).</summary>
public sealed class EngineSourceTests : IAsyncDisposable
{
    private readonly EngineHarness _h = new();

    public ValueTask DisposeAsync() => _h.DisposeAsync();

    private IReadOnlyList<string> CachedIds() => [.. _h.Cache!.Snapshot().Select(e => e.Id)];

    private async Task ReconfigureAsync(IPhotoSource? source)
    {
        await _h.Engine!.ReconfigureAsync(_h.Settings, source);
        await _h.IdleAsync();
    }

    /// <summary>
    /// 0.1.0: kreator ustawia pierwsze źródło na działającym silniku. Zegar tyka między odczytami jak prawdziwy;
    /// na stojącym zegarze testów błąd (termin synchronizacji liczony od późniejszego „teraz”) był niewidoczny.
    /// </summary>
    [Fact]
    public async Task ALB3_FirstSourceAfterStart_SyncsImmediately_WithATickingClock()
    {
        _h.Time.AutoAdvanceAmount = TimeSpan.FromTicks(1);
        await _h.StartAsync();
        Assert.False(_h.Engine!.Status.HasSource);

        var source = new FakePhotoSource("A");
        source.Add(3, "a");
        await ReconfigureAsync(source);

        Assert.Equal(3, _h.Cache!.Count);
        Assert.NotNull(_h.Engine.Status.LastSuccessfulSyncUtc);
        Assert.NotNull(_h.Engine.Status.CurrentPhotoId);
        Assert.Equal(1, _h.Changes);
    }

    /// <summary>0.1.0: po zmianie źródła (np. innym albumie) synchronizacja też rusza od razu na tykającym zegarze.</summary>
    [Fact]
    public async Task ALB5_SourceChange_SyncsImmediately_WithATickingClock()
    {
        _h.Time.AutoAdvanceAmount = TimeSpan.FromTicks(1);
        var albumA = new FakePhotoSource("A");
        albumA.Add(2, "a");
        _h.Source = albumA;
        await _h.StartAsync();

        var albumB = new FakePhotoSource("B");
        albumB.Add(3, "b");
        await ReconfigureAsync(albumB);

        Assert.Equal(3, CachedIds().Count(id => id.StartsWith("b-", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ALB5_AlbumChange_OldPhotosStayInRotation_UntilFirstNewPhotoArrives()
    {
        var albumA = new FakePhotoSource("A");
        albumA.Add(5, "a");
        _h.Source = albumA;
        await _h.StartAsync();
        Assert.Equal(5, _h.Cache!.Count);
        var changesBefore = _h.Changes;

        // Nowy album, ale jego zdjęcia jeszcze nie dają się pobrać (np. serwer generuje podglądy).
        var albumB = new FakePhotoSource("B");
        albumB.Add(3, "b");
        albumB.FailingIds.UnionWith(albumB.Ids);
        await ReconfigureAsync(albumB);

        Assert.Equal(5, _h.Cache.Count);
        Assert.True(await _h.Engine!.NextAsync());
        Assert.StartsWith("a-", _h.Engine.Status.CurrentPhotoId, StringComparison.Ordinal);

        albumB.FailingIds.Clear();
        _h.Engine.RequestSync();
        await _h.IdleAsync();

        Assert.All(CachedIds().Where(id => id != _h.Engine.Status.CurrentPhotoId), id => Assert.StartsWith("b-", id, StringComparison.Ordinal));
        Assert.StartsWith("b-", _h.Engine.Status.CurrentPhotoId, StringComparison.Ordinal);
        Assert.Equal(3, CachedIds().Count);
        Assert.True(_h.Changes > changesBefore + 1);
    }

    [Fact]
    public async Task ALB5_NewServerUnreachable_OldPhotosAreKept()
    {
        var albumA = new FakePhotoSource("A");
        albumA.Add(4, "a");
        _h.Source = albumA;
        await _h.StartAsync();

        await ReconfigureAsync(new FakePhotoSource("B") { Unavailable = true });

        Assert.Equal(4, _h.Cache!.Count);
        Assert.True(await _h.Engine!.NextAsync());
    }

    [Fact]
    public async Task ALB4_SourceRemoved_DoesNotDeleteCache()
    {
        var albumA = new FakePhotoSource("A");
        albumA.Add(4, "a");
        _h.Source = albumA;
        await _h.StartAsync();

        await ReconfigureAsync(null);

        Assert.Equal(4, _h.Cache!.Count);
        Assert.False(_h.Engine!.Status.HasSource);
    }

    [Fact]
    public async Task DL4_AtMostTwoDownloadsAtOnce()
    {
        var source = new FakePhotoSource { DownloadDelay = TimeSpan.FromMilliseconds(30) };
        source.Add(12, "p");
        _h.Source = source;

        await _h.StartAsync();

        Assert.Equal(12, source.Downloads);
        Assert.Equal(WallpaperEngine.MaxParallelDownloads, source.MaxConcurrentDownloads);
    }

    [Fact]
    public async Task DL4_LowBattery_PausesDownloads_RotationFromCacheContinues_ThenResumes()
    {
        await _h.SeedCacheAsync(3);
        var conditions = new SwitchableConditions { Reason = "battery 15%" };
        var source = new FakePhotoSource();
        source.Add(5, "p");
        _h.Source = source;
        _h.DownloadConditions = conditions;

        await _h.StartAsync();

        Assert.Equal(0, source.Downloads);
        Assert.Equal(3, _h.Cache!.Count);
        Assert.Null(_h.Engine!.Status.LastSuccessfulSyncUtc);
        Assert.Contains(_h.Log.Lines, l => l.Contains("battery 15%", StringComparison.Ordinal));
        Assert.True(await _h.Engine.NextAsync());

        conditions.Reason = null;
        await _h.AdvanceAsync(WallpaperEngine.SyncRetryInterval);

        Assert.Equal(5, source.Downloads);
        Assert.NotNull(_h.Engine.Status.LastSuccessfulSyncUtc);
    }

    [Fact]
    public async Task DL4_ServerGoneMidSync_StopsDownloading_AndRetriesLater()
    {
        var source = new FakePhotoSource { DisappearAfter = 3 };
        source.Add(10, "p");
        _h.Source = source;

        await _h.StartAsync();

        Assert.Equal(3, source.Downloads);
        Assert.Equal(3, _h.Cache!.Count);
        Assert.Null(_h.Engine!.Status.LastSuccessfulSyncUtc);

        source.DisappearAfter = null;
        await _h.AdvanceAsync(WallpaperEngine.SyncRetryInterval);

        Assert.Equal(10, _h.Cache.Count);
    }

    [Fact]
    public async Task SinglePhotoFailure_DoesNotStopOthers()
    {
        var source = new FakePhotoSource();
        source.Add(4, "p");
        source.FailingIds.Add("p-001");
        _h.Source = source;

        await _h.StartAsync();

        Assert.Equal(3, _h.Cache!.Count);
        Assert.DoesNotContain("p-001", CachedIds());
        Assert.NotNull(_h.Engine!.Status.LastSuccessfulSyncUtc);
    }

    [Fact]
    public async Task SourceChangedDuringSync_OldSyncIsCancelled_AndNewSourceSyncs()
    {
        var slow = new BlockingSource();
        _h.Source = slow;
        var start = _h.StartAsync();
        await slow.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        var albumB = new FakePhotoSource("B");
        albumB.Add(2, "b");
        await _h.Engine!.ReconfigureAsync(_h.Settings, albumB);
        await start;
        await _h.IdleAsync();

        Assert.Equal(["b-000", "b-001"], CachedIds().Order());
        Assert.Contains(_h.Log.Lines, l => l.Contains("Sync cancelled", StringComparison.Ordinal));
    }

    [Fact]
    public async Task NET4_ServerReachableAgain_RetriesFailedSyncAtOnce()
    {
        var source = new FakePhotoSource { Unavailable = true };
        source.Add(3, "p");
        _h.Source = source;
        await _h.StartAsync();
        Assert.Equal(0, _h.Cache!.Count);

        source.Unavailable = false;
        await _h.Engine!.NotifyConnectivityChangedAsync();
        await _h.IdleAsync();

        Assert.Equal(3, _h.Cache.Count);
        Assert.Equal(2, source.ListCalls);
    }

    [Fact]
    public async Task NET4_AddressChange_AfterSuccessfulSync_DoesNotSyncAgain()
    {
        var source = new FakePhotoSource();
        source.Add(3, "p");
        _h.Source = source;
        await _h.StartAsync();

        await _h.Engine!.NotifyConnectivityChangedAsync();
        await _h.IdleAsync();

        Assert.Equal(1, source.ListCalls);
    }

    [Fact]
    public async Task NET4_AddressChange_DuringSync_RestartsItWithTheNewAddress()
    {
        var source = new HangOnceSource();
        _h.Source = source;
        var start = _h.StartAsync();
        await source.Hanging.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await _h.Engine!.NotifyConnectivityChangedAsync();
        await start;
        await _h.IdleAsync();

        Assert.Equal(2, source.ListCalls);
        Assert.Equal(["h-1", "h-2"], CachedIds().Order());
        Assert.NotNull(_h.Engine.Status.LastSuccessfulSyncUtc);
    }

    [Fact]
    public async Task NET7_MeteredConnection_StopsDownloads_RotationContinues()
    {
        await _h.SeedCacheAsync(2);
        var source = new FakePhotoSource();
        source.Add(4, "n");
        var network = new FakeNetworkInfo { Metered = true };
        _h.Source = source;
        _h.DownloadConditions = new DownloadPolicy(() => null, network, () => true);
        await _h.StartAsync();

        Assert.Equal(0, source.Downloads);
        Assert.Contains(_h.Log.Lines, l => l.Contains("Sync stopped (metered connection)", StringComparison.Ordinal));
        Assert.True(await _h.Engine!.NextAsync());

        network.Metered = false;
        await _h.Engine.NotifyConnectivityChangedAsync();
        await _h.IdleAsync();
        Assert.Equal(4, source.Downloads);
    }

    /// <summary>Pierwsze pobranie wisi (stary adres, który przestał odpowiadać), kolejne działają.</summary>
    private sealed class HangOnceSource : IPhotoSource
    {
        private int _hung;

        public TaskCompletionSource Hanging { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int ListCalls { get; private set; }

        public string Name => "HangOnce";

        public Task<IReadOnlyList<PhotoSourceItem>> ListAsync(CancellationToken cancellationToken)
        {
            ListCalls++;
            return Task.FromResult<IReadOnlyList<PhotoSourceItem>>([new PhotoSourceItem("h-1", null, "1"), new PhotoSourceItem("h-2", null, "2")]);
        }

        public async Task CopyToAsync(PhotoSourceItem item, Stream destination, CancellationToken cancellationToken)
        {
            if (Interlocked.Exchange(ref _hung, 1) == 0)
            {
                Hanging.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            await destination.WriteAsync(TestImages.Jpeg(item.Id.GetHashCode(StringComparison.Ordinal)), cancellationToken);
        }
    }

    private sealed class SwitchableConditions : IDownloadConditions
    {
        public string? Reason { get; set; }

        public string? GetBlockingReason() => Reason;
    }

    /// <summary>Lista działa, a pobieranie wisi do anulowania.</summary>
    private sealed class BlockingSource : IPhotoSource
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Name => "Slow";

        public Task<IReadOnlyList<PhotoSourceItem>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PhotoSourceItem>>([new PhotoSourceItem("slow-1", null, "1"), new PhotoSourceItem("slow-2", null, "2")]);

        public async Task CopyToAsync(PhotoSourceItem item, Stream destination, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
    }
}
