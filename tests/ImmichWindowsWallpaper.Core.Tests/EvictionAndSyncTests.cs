using ImmichWindowsWallpaper.Core.Cache;
using ImmichWindowsWallpaper.Core.Sources;

namespace ImmichWindowsWallpaper.Core.Tests;

public sealed class EvictionAndSyncTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private static List<CacheEntry> Entries(int count, long size = 100) =>
        [.. Enumerable.Range(1, count).Select(i => new CacheEntry { Id = $"p{i:D3}", FileName = $"p{i:D3}.jpg", SizeBytes = size, AddedUtc = T0.AddMinutes(i) })];

    private static HashSet<string> Set(params string[] ids) => [.. ids];

    [Fact]
    public void CACHE2_WithinLimits_NothingIsEvicted()
    {
        var result = EvictionPolicy.Select(Entries(10), new CacheLimits(10, 10_000), Set(), Set(), sourceReachable: true);

        Assert.Empty(result);
    }

    [Fact]
    public void CACHE5_Offline_NothingIsEvicted_EvenOverLimit()
    {
        var result = EvictionPolicy.Select(Entries(50), new CacheLimits(10, 100), Set(), Set(), sourceReachable: false);

        Assert.Empty(result);
    }

    [Fact]
    public void CACHE5_CurrentWallpaper_IsNeverEvicted()
    {
        var result = EvictionPolicy.Select(Entries(3), new CacheLimits(1, 10_000), Set("p001"), Set(), sourceReachable: true);

        Assert.Equal(["p002", "p003"], result);
    }

    [Fact]
    public void CACHE3_AlreadyShownPhotos_AreEvictedFirst()
    {
        var result = EvictionPolicy.Select(Entries(5), new CacheLimits(3, 10_000), Set(), Set("p004", "p005"), sourceReachable: true);

        Assert.Equal(["p004", "p005"], result);
    }

    [Fact]
    public void CACHE2_SizeLimit_IsEnforced()
    {
        var result = EvictionPolicy.Select(Entries(5, size: 400), new CacheLimits(100, 1_000), Set(), Set(), sourceReachable: true);

        Assert.Equal(["p001", "p002", "p003"], result);
    }

    [Fact]
    public void ALB4_PhotosRemovedFromSource_AreDeleted_ExceptCurrentWallpaper()
    {
        var cached = Entries(3);
        var source = new[] { new PhotoSourceItem("p001", 100, "1") };

        var plan = SyncPlanner.Plan(source, cached, Set(), currentPhotoId: "p002", new CacheLimits(10, 10_000), new Random(0));

        Assert.Equal(["p003"], plan.ToDelete);
        Assert.Equal(["p002"], plan.ToMarkRemoved);
        Assert.Empty(plan.ToAdd);
    }

    [Fact]
    public void ALB3_NewPhotos_FillFreeSlots()
    {
        var cached = Entries(2);
        var source = Enumerable.Range(1, 10).Select(i => new PhotoSourceItem($"p{i:D3}", 100, $"{i}")).ToList();

        var plan = SyncPlanner.Plan(source, cached, Set("p001", "p002"), null, new CacheLimits(5, 10_000, MinUnshown: 1), new Random(0));

        Assert.Equal(3, plan.ToAdd.Count);
        Assert.DoesNotContain(plan.ToAdd, i => i.Id is "p001" or "p002");
    }

    [Fact]
    public void CACHE3_FullCache_WithFewUnshown_FetchesNewPhotosToRefillReserve()
    {
        var cached = Entries(10);
        var source = Enumerable.Range(1, 100).Select(i => new PhotoSourceItem($"p{i:D3}", 100, $"{i}")).ToList();
        var unshown = Set("p009", "p010");

        var plan = SyncPlanner.Plan(source, cached, unshown, null, new CacheLimits(10, 10_000, MinUnshown: 5), new Random(0));

        Assert.Equal(3, plan.ToAdd.Count);
    }

    [Fact]
    public void CACHE3_FullCache_WithEnoughUnshown_FetchesNothing()
    {
        var cached = Entries(10);
        var source = Enumerable.Range(1, 100).Select(i => new PhotoSourceItem($"p{i:D3}", 100, $"{i}")).ToList();

        var plan = SyncPlanner.Plan(source, cached, Set([.. cached.Select(e => e.Id)]), null, new CacheLimits(10, 10_000, MinUnshown: 5), new Random(0));

        Assert.Empty(plan.ToAdd);
        Assert.Empty(plan.ToDelete);
    }
}
