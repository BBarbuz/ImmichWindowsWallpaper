using System.Drawing;
using DrawingFormat = System.Drawing.Imaging.ImageFormat;
using ImmichWindowsWallpaper.Core.Cache;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Platform;

namespace ImmichWindowsWallpaper.Tests;

/// <summary>DL-2: konwersja do JPEG przez WIC (prawdziwy interop COM, tylko Windows).</summary>
public sealed class WicImageConverterTests : IDisposable
{
    /// <summary>WebP 40×30 z kanałem alfa (wygenerowany biblioteką Pillow).</summary>
    private const string WebpBase64 =
        "UklGRrgAAABXRUJQVlA4WAoAAAAQAAAAJwAAHQAAQUxQSCcAAAABD/DA/4iIoCaSpGjuji9EAlKQhveJySP6PwEBkGpa2jq6eiKU+iIAVlA4IGoAAADQAwCdASooAB4APm02l0ikIqIhJWgAgA2JZQDFBoB+ACJgAGAjwvAA/uv1vuHRPaQHGothsvxeHay5//nE55A+Af+Js8TZ8NYfU/tQtf/yDTKpQIekkv7txfwDXVsfylwz+8kvAW+MAAAA";

    private readonly TestFiles _files = new();
    private readonly WicImageConverter _converter = new(NullLog.Instance);

    public void Dispose() => _files.Dispose();

    private static Size LoadSize(string path)
    {
        using var stream = File.OpenRead(path);
        using var image = Image.FromStream(stream);
        return image.Size;
    }

    [Theory]
    [InlineData("bmp")]
    [InlineData("gif")]
    [InlineData("tiff")]
    public void DL2_BuiltInFormats_AreConvertedToDecodableJpeg(string extension)
    {
        var format = extension switch
        {
            "bmp" => DrawingFormat.Bmp,
            "gif" => DrawingFormat.Gif,
            _ => DrawingFormat.Tiff,
        };
        var source = _files.CreateImage("source." + extension, format, Color.SeaGreen, 120, 80);
        var target = _files.Path("out.jpg");

        Assert.True(_converter.TryConvertToJpeg(source, target));

        Assert.Equal(ImageFormat.Jpeg, ImageFormatSniffer.Detect(target));
        Assert.Equal(new Size(120, 80), LoadSize(target));
        Assert.True(new GdiImageValidator().CanDecode(target));
    }

    [Fact]
    public void DL2_PngWithTransparency_IsConverted()
    {
        var source = _files.Path("alpha.png");
        using (var bitmap = new Bitmap(50, 40))
        {
            bitmap.SetPixel(1, 1, Color.FromArgb(128, Color.Red));
            bitmap.Save(source, DrawingFormat.Png);
        }

        var target = _files.Path("alpha.jpg");
        Assert.True(_converter.TryConvertToJpeg(source, target));
        Assert.Equal(new Size(50, 40), LoadSize(target));
    }

    [Fact]
    public void DL2_Webp_IsConverted_WhenWindowsHasTheCodec()
    {
        var source = _files.Path("photo.webp");
        File.WriteAllBytes(source, Convert.FromBase64String(WebpBase64));
        var target = _files.Path("photo.jpg");

        var converted = _converter.TryConvertToJpeg(source, target);

        // Windows Server (runner CI) nie zawsze ma kodek WebP; Windows 10 1809+ i 11 mają go domyślnie.
        Assert.SkipUnless(converted, "This Windows installation has no WebP codec.");
        Assert.Equal(new Size(40, 30), LoadSize(target));
    }

    [Fact]
    public void DL2_UndecodableFile_ReturnsFalse_WithoutThrowing()
    {
        var source = _files.Path("garbage.bin");
        File.WriteAllBytes(source, [.. "RIFF"u8.ToArray(), 1, 2, 3, 4, .. "WEBPVP8 "u8.ToArray(), 9, 9, 9]);

        Assert.False(_converter.TryConvertToJpeg(source, _files.Path("x.jpg")));
    }

    [Fact]
    public async Task DL2_PhotoCache_StoresConvertedJpeg()
    {
        var cache = PhotoCache.Open(_files.Path("cache"), new GdiImageValidator(), TimeProvider.System, NullLog.Instance, _converter);
        var bmp = await File.ReadAllBytesAsync(_files.CreateImage("in.bmp", DrawingFormat.Bmp, Color.Gold), TestContext.Current.CancellationToken);

        var entry = await cache.AddAsync("bmp-photo", (s, ct) => s.WriteAsync(bmp, ct).AsTask(), null, TestContext.Current.CancellationToken);

        Assert.NotNull(entry);
        Assert.Equal("bmp-photo.jpg", entry.FileName);
    }
}
