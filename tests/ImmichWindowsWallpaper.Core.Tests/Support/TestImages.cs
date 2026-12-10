namespace ImmichWindowsWallpaper.Core.Tests.Support;

/// <summary>Minimalne pliki z poprawnym nagłówkiem. Dekodowanie sprawdzają testy Windows.</summary>
public static class TestImages
{
    public static byte[] Jpeg(int seed = 0, int length = 256)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        bytes[0] = 0xFF;
        bytes[1] = 0xD8;
        bytes[2] = 0xFF;
        bytes[3] = 0xE0;
        bytes[^2] = 0xFF;
        bytes[^1] = 0xD9;
        return bytes;
    }

    public static byte[] Png(int length = 128)
    {
        var bytes = new byte[length];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(bytes, 0);
        return bytes;
    }

    public static Func<Stream, CancellationToken, Task> Writer(byte[] data) =>
        (stream, ct) => stream.WriteAsync(data, ct).AsTask();
}
