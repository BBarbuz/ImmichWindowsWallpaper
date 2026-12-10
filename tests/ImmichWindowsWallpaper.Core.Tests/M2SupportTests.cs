using ImmichWindowsWallpaper.Core.Cache;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.Tests.Support;

namespace ImmichWindowsWallpaper.Core.Tests;

/// <summary>M2: plan synchronizacji przy zmianie albumu, jakość, konwersja formatów, nowe ustawienia.</summary>
public sealed class M2SupportTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly TempDirectory _dir = new();
    private readonly ListLog _log = new();

    public void Dispose() => _dir.Dispose();

    private static List<CacheEntry> Entries(string prefix, int count) =>
        [.. Enumerable.Range(0, count).Select(i => new CacheEntry { Id = $"{prefix}{i}", FileName = $"{prefix}{i}.jpg", SizeBytes = 10, AddedUtc = T0 })];

    private static List<PhotoSourceItem> Items(string prefix, int count) =>
        [.. Enumerable.Range(0, count).Select(i => new PhotoSourceItem($"{prefix}{i}", null, $"{prefix}{i}"))];

    [Fact]
    public void ALB5_NoOverlapWithNewSelection_RemovalIsDeferred_AndCacheIsRefilled()
    {
        var plan = SyncPlanner.Plan(Items("b", 50), Entries("a", 20), new HashSet<string>(), "a0", new CacheLimits(30, long.MaxValue), new Random(1));

        Assert.True(plan.RemovalDeferred);
        Assert.Empty(plan.ToDelete);
        Assert.Empty(plan.ToMarkRemoved);
        Assert.Equal(30, plan.ToAdd.Count);
    }

    [Fact]
    public void ALB5_PartialOverlap_RemovesImmediately()
    {
        var cached = Entries("a", 5);
        var source = Items("b", 5).Append(new PhotoSourceItem("a1", null, "a1")).ToList();

        var plan = SyncPlanner.Plan(source, cached, new HashSet<string>(), "a0", new CacheLimits(30, long.MaxValue), new Random(1));

        Assert.False(plan.RemovalDeferred);
        Assert.Equal(["a2", "a3", "a4"], plan.ToDelete);
        Assert.Equal(["a0"], plan.ToMarkRemoved);
    }

    [Fact]
    public void ALB4_EmptySelection_IsNotDeferred_PhotosAreRemoved()
    {
        var plan = SyncPlanner.Plan([], Entries("a", 3), new HashSet<string>(), "a0", new CacheLimits(30, long.MaxValue), new Random(1));

        Assert.False(plan.RemovalDeferred);
        Assert.Equal(["a1", "a2"], plan.ToDelete);
    }

    [Theory]
    [InlineData(DownloadQuality.Auto, 1920, ImmichImageSize.Preview)]
    [InlineData(DownloadQuality.Auto, 2560, ImmichImageSize.Preview)]
    [InlineData(DownloadQuality.Auto, 3840, ImmichImageSize.FullSize)]
    [InlineData(DownloadQuality.Standard, 3840, ImmichImageSize.Preview)]
    [InlineData(DownloadQuality.High, 1280, ImmichImageSize.FullSize)]
    public void DL1_Quality_DependsOnWidestMonitor(DownloadQuality quality, int width, ImmichImageSize expected)
    {
        Assert.Equal(expected, DownloadQualityResolver.Resolve(quality, width));
    }

    [Fact]
    public async Task DL2_OtherFormat_IsConvertedToJpeg()
    {
        var cache = PhotoCache.Open(_dir.Combine("cache"), HeaderOnlyImageValidator.Instance, TimeProvider.System, _log, new FakeConverter(succeed: true));

        var entry = await cache.AddAsync("webp1", TestImages.Writer(FakeWebp()), null, TestContext.Current.CancellationToken);

        Assert.NotNull(entry);
        Assert.Equal("webp1.jpg", entry.FileName);
        Assert.Equal(ImageFormat.Jpeg, ImageFormatSniffer.Detect(cache.GetFilePath(entry)));
        Assert.Equal(["index.json", "webp1.jpg"], Directory.GetFiles(cache.Directory).Select(Path.GetFileName).Order());
    }

    [Fact]
    public async Task DL2_UndecodableFormat_IsSkippedAndLogged()
    {
        var cache = PhotoCache.Open(_dir.Combine("cache"), HeaderOnlyImageValidator.Instance, TimeProvider.System, _log, new FakeConverter(succeed: false));

        var entry = await cache.AddAsync("avif1", TestImages.Writer(FakeWebp()), null, TestContext.Current.CancellationToken);

        Assert.Null(entry);
        Assert.Contains(_log.Lines, l => l.Contains("conversion to JPEG failed", StringComparison.Ordinal));
        Assert.Equal(["index.json"], Directory.GetFiles(cache.Directory).Select(Path.GetFileName));
    }

    [Fact]
    public async Task DL2_JpegAndPng_AreStoredUnchanged_WithoutConverter()
    {
        var converter = new FakeConverter(succeed: true);
        var cache = PhotoCache.Open(_dir.Combine("cache"), HeaderOnlyImageValidator.Instance, TimeProvider.System, _log, converter);

        await cache.AddAsync("j", TestImages.Writer(TestImages.Jpeg(1)), null, TestContext.Current.CancellationToken);
        await cache.AddAsync("p", TestImages.Writer(TestImages.Png()), null, TestContext.Current.CancellationToken);

        Assert.Equal(0, converter.Calls);
        Assert.Equal(TestImages.Jpeg(1), File.ReadAllBytes(Path.Combine(cache.Directory, "j.jpg")));
    }

    [Fact]
    public void Settings_ImmichFields_RoundTrip_AndOldFileStillLoads()
    {
        var path = _dir.Combine("settings.json");
        var store = new SettingsStore(path, _log);
        var settings = new AppSettings
        {
            ServerAddresses = [new ServerAddress("Domena", "https://photos.example.com/")],
            ProtectedApiKey = "AAAA",
            AlbumIds = [ImmichClientTests.Id(1), ImmichClientTests.Id(2)],
            IncludeFavorites = true,
            DownloadQuality = DownloadQuality.High,
            TrustedCertificates = [new TrustedCertificate("nas.local:443", "AB12")],
        };

        store.Save(settings);
        var loaded = new SettingsStore(path, _log).Load().Value;

        Assert.Equal(settings.Normalize(), loaded);
        Assert.True(loaded.HasImmichSource);

        File.WriteAllText(path, """{ "schemaVersion": 1, "intervalMinutes": 15 }""");
        var old = new SettingsStore(path, _log).Load().Value;
        Assert.Empty(old.AlbumIds);
        Assert.Equal(DownloadQuality.Auto, old.DownloadQuality);
        Assert.False(old.HasImmichSource);
    }

    [Fact]
    public void Settings_InvalidAlbumIdsAndDuplicates_AreDropped()
    {
        var settings = new AppSettings { AlbumIds = [ImmichClientTests.Id(1), "../x", ImmichClientTests.Id(1).ToUpperInvariant(), ""] }.Normalize();

        Assert.Equal([ImmichClientTests.Id(1)], settings.AlbumIds);
    }

    private static byte[] FakeWebp() => [.. "RIFF"u8.ToArray(), 0, 0, 0, 0, .. "WEBPVP8 "u8.ToArray(), 1, 2, 3, 4];

    private sealed class FakeConverter(bool succeed) : IImageConverter
    {
        public int Calls { get; private set; }

        public bool TryConvertToJpeg(string sourcePath, string destinationPath)
        {
            Calls++;
            if (succeed)
            {
                File.WriteAllBytes(destinationPath, TestImages.Jpeg(42));
            }

            return succeed;
        }
    }
}
