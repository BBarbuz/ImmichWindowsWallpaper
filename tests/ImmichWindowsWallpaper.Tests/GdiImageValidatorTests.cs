using System.Drawing;
using DrawingFormat = System.Drawing.Imaging.ImageFormat;
using ImmichWindowsWallpaper.Core.Cache;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Platform;

namespace ImmichWindowsWallpaper.Tests;

public sealed class GdiImageValidatorTests : IDisposable
{
    private readonly TestFiles _files = new();

    public void Dispose() => _files.Dispose();

    [Fact]
    public void CACHE4_RealJpegAndPng_AreDecodable()
    {
        var validator = new GdiImageValidator();

        Assert.True(validator.CanDecode(_files.CreateImage("a.jpg", DrawingFormat.Jpeg, Color.SteelBlue)));
        Assert.True(validator.CanDecode(_files.CreateImage("b.png", DrawingFormat.Png, Color.Orange)));
    }

    [Fact]
    public void CACHE4_GarbageWithJpegHeader_IsNotDecodable()
    {
        var path = _files.Path("fake.jpg");
        var bytes = new byte[4096];
        new Random(7).NextBytes(bytes);
        bytes[0] = 0xFF;
        bytes[1] = 0xD8;
        bytes[2] = 0xFF;
        File.WriteAllBytes(path, bytes);

        Assert.False(new GdiImageValidator().CanDecode(path));
    }

    [Fact]
    public void CACHE4_EmptyFile_IsNotDecodable()
    {
        var path = _files.Path("empty.jpg");
        File.WriteAllBytes(path, []);

        Assert.False(new GdiImageValidator().CanDecode(path));
    }

    [Fact]
    public async Task CACHE4_PhotoCacheWithGdiValidator_AcceptsRealImage_AndRejectsGarbage()
    {
        var cache = PhotoCache.Open(_files.Path("cache"), new GdiImageValidator(), TimeProvider.System, NullLog.Instance);
        var real = await File.ReadAllBytesAsync(_files.CreateImage("src.jpg", DrawingFormat.Jpeg, Color.Green), TestContext.Current.CancellationToken);
        var garbage = new byte[2048];
        new Random(1).NextBytes(garbage);
        garbage[0] = 0xFF;
        garbage[1] = 0xD8;
        garbage[2] = 0xFF;

        var ok = await cache.AddAsync("real", (s, ct) => s.WriteAsync(real, ct).AsTask(), real.Length, TestContext.Current.CancellationToken);
        var bad = await cache.AddAsync("garbage", (s, ct) => s.WriteAsync(garbage, ct).AsTask(), null, TestContext.Current.CancellationToken);

        Assert.NotNull(ok);
        Assert.Null(bad);
        Assert.Equal(1, cache.Count);
    }
}
