namespace ImmichWindowsWallpaper.Core.Cache;

public enum ImageFormat
{
    Unknown,
    Jpeg,
    Png,
}

/// <summary>DL-2: rozpoznanie formatu po nagłówku pliku, nie po rozszerzeniu.</summary>
public static class ImageFormatSniffer
{
    public const int HeaderLength = 8;

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static ImageFormat Detect(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return ImageFormat.Jpeg;
        }

        if (header.Length >= PngSignature.Length && header[..PngSignature.Length].SequenceEqual(PngSignature))
        {
            return ImageFormat.Png;
        }

        return ImageFormat.Unknown;
    }

    public static ImageFormat Detect(string path)
    {
        Span<byte> header = stackalloc byte[HeaderLength];
        using var stream = File.OpenRead(path);
        var read = stream.ReadAtLeast(header, HeaderLength, throwOnEndOfStream: false);
        return Detect(header[..read]);
    }

    public static string GetExtension(ImageFormat format) => format switch
    {
        ImageFormat.Jpeg => ".jpg",
        ImageFormat.Png => ".png",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unsupported image format."),
    };
}
