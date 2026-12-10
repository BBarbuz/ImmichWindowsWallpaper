using ImmichWindowsWallpaper.Core.Cache;
using ImmichWindowsWallpaper.Core.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace ImmichWindowsWallpaper.Core.Tests;

public sealed class CacheTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero));
    private readonly ListLog _log = new();

    public void Dispose() => _dir.Dispose();

    private PhotoCache Open(IImageValidator? validator = null) =>
        PhotoCache.Open(_dir.Path, validator ?? HeaderOnlyImageValidator.Instance, _time, _log);

    [Fact]
    public async Task CACHE4_Add_WritesFinalFile_AndLeavesNoPartFile()
    {
        var cache = Open();

        var entry = await cache.AddAsync("photo-1", TestImages.Writer(TestImages.Jpeg()), expectedSize: 256, TestContext.Current.CancellationToken);

        Assert.NotNull(entry);
        Assert.Equal("photo-1.jpg", entry.FileName);
        Assert.Equal(256, entry.SizeBytes);
        Assert.True(File.Exists(_dir.Combine("photo-1.jpg")));
        Assert.Empty(Directory.GetFiles(_dir.Path, "*.part"));
        Assert.True(File.Exists(_dir.Combine(PhotoCache.IndexFileName)));
    }

    [Fact]
    public async Task DL2_Png_IsStoredUnchangedWithPngExtension()
    {
        var cache = Open();
        var png = TestImages.Png();

        var entry = await cache.AddAsync("p", TestImages.Writer(png), null, TestContext.Current.CancellationToken);

        Assert.Equal("p.png", entry!.FileName);
        Assert.Equal(png, await File.ReadAllBytesAsync(_dir.Combine("p.png"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DL2_UnknownFormat_IsRejectedAndLogged()
    {
        var cache = Open();

        var entry = await cache.AddAsync("webp", TestImages.Writer("RIFF0000WEBPVP8 "u8.ToArray()), null, TestContext.Current.CancellationToken);

        Assert.Null(entry);
        Assert.Equal(0, cache.Count);
        Assert.Empty(Directory.GetFiles(_dir.Path, "webp*"));
        Assert.Contains(_log.Lines, l => l.Contains("unsupported image format", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CACHE4_EmptyOrTruncatedDownload_IsRejected()
    {
        var cache = Open();

        Assert.Null(await cache.AddAsync("empty", TestImages.Writer([]), null, TestContext.Current.CancellationToken));
        Assert.Null(await cache.AddAsync("short", TestImages.Writer(TestImages.Jpeg()), expectedSize: 1000, TestContext.Current.CancellationToken));
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public async Task CACHE4_UndecodableImage_IsRejected()
    {
        var cache = Open(new RejectingValidator());

        Assert.Null(await cache.AddAsync("bad", TestImages.Writer(TestImages.Jpeg()), null, TestContext.Current.CancellationToken));
        Assert.Empty(Directory.GetFiles(_dir.Path, "bad*"));
    }

    [Fact]
    public async Task CACHE4_InterruptedDownload_LeavesNoEntry_AndNoPartFile()
    {
        var cache = Open();

        await Assert.ThrowsAsync<IOException>(() => cache.AddAsync(
            "broken",
            async (stream, ct) =>
            {
                await stream.WriteAsync(TestImages.Jpeg(), ct);
                throw new IOException("Connection lost.");
            },
            null,
            TestContext.Current.CancellationToken));

        Assert.Equal(0, cache.Count);
        Assert.Empty(Directory.GetFiles(_dir.Path, "*.part"));
    }

    [Fact]
    public void CACHE4_PartFilesLeftByPowerLoss_AreRemovedOnOpen()
    {
        File.WriteAllBytes(_dir.Combine("x.part"), TestImages.Jpeg());
        File.WriteAllBytes(_dir.Combine("index.json.abc.tmp"), [1, 2, 3]);

        var cache = Open();

        Assert.Equal(0, cache.Count);
        Assert.False(File.Exists(_dir.Combine("x.part")));
        Assert.False(File.Exists(_dir.Combine("index.json.abc.tmp")));
    }

    [Fact]
    public async Task CACHE4_CorruptedIndex_IsRebuiltFromFiles()
    {
        var cache = Open();
        await cache.AddAsync("a", TestImages.Writer(TestImages.Jpeg(1)), null, TestContext.Current.CancellationToken);
        await cache.AddAsync("b", TestImages.Writer(TestImages.Png()), null, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(_dir.Combine(PhotoCache.IndexFileName), "{ this is not json", TestContext.Current.CancellationToken);

        var reopened = Open();

        Assert.Equal(["a", "b"], reopened.Snapshot().Select(e => e.Id).Order());
        Assert.True(File.Exists(_dir.Combine("a.jpg")));
        Assert.Contains(_log.Lines, l => l.Contains("rebuilding", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CACHE6_IndexOutOfSyncWithFiles_IsReconciled()
    {
        var cache = Open();
        await cache.AddAsync("kept", TestImages.Writer(TestImages.Jpeg(1)), null, TestContext.Current.CancellationToken);
        await cache.AddAsync("gone", TestImages.Writer(TestImages.Jpeg(2)), null, TestContext.Current.CancellationToken);
        File.Delete(_dir.Combine("gone.jpg"));

        // Plik bez wpisu w indeksie: awaria między zmianą nazwy a zapisem indeksu.
        await File.WriteAllBytesAsync(_dir.Combine("orphan.jpg"), TestImages.Jpeg(3), TestContext.Current.CancellationToken);

        var reopened = Open();

        Assert.Equal(["kept", "orphan"], reopened.Snapshot().Select(e => e.Id).Order());
    }

    [Fact]
    public async Task CACHE6_CacheSurvivesReopen()
    {
        var cache = Open();
        await cache.AddAsync("a", TestImages.Writer(TestImages.Jpeg()), null, TestContext.Current.CancellationToken);
        cache.MarkRemovedFromSource(["a"]);

        var reopened = Open();

        Assert.True(reopened.TryGet("a", out var entry));
        Assert.True(entry.RemovedFromSource);
        Assert.Equal(256, reopened.TotalBytes);
    }

    [Fact]
    public async Task Remove_DeletesFilesAndEntries()
    {
        var cache = Open();
        await cache.AddAsync("a", TestImages.Writer(TestImages.Jpeg()), null, TestContext.Current.CancellationToken);

        Assert.Equal(1, cache.Remove(["a", "unknown"]));
        Assert.False(File.Exists(_dir.Combine("a.jpg")));
        Assert.Equal(0, Open().Count);
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData("a/b")]
    [InlineData("")]
    [InlineData("x.jpg")]
    public async Task InvalidIds_AreRefused(string id)
    {
        var cache = Open();

        await Assert.ThrowsAsync<ArgumentException>(() => cache.AddAsync(id, TestImages.Writer(TestImages.Jpeg()), null, TestContext.Current.CancellationToken));
    }

    private sealed class RejectingValidator : IImageValidator
    {
        public bool CanDecode(string path) => false;
    }
}
