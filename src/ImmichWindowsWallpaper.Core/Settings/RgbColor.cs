using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace ImmichWindowsWallpaper.Core.Settings;

/// <summary>Kolor tła wokół zdjęcia (WP-5), zapisywany jako <c>#RRGGBB</c>.</summary>
public readonly record struct RgbColor(byte R, byte G, byte B)
{
    public static RgbColor Black { get; } = new(0, 0, 0);

    public static bool TryParse([NotNullWhen(true)] string? text, out RgbColor color)
    {
        color = Black;
        if (text is null || text.Length != 7 || text[0] != '#'
            || !int.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        color = new RgbColor((byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }

    public static RgbColor ParseOrDefault(string? text) => TryParse(text, out var color) ? color : Black;

    /// <summary>Format Windows COLORREF (0x00BBGGRR).</summary>
    public uint ToColorRef() => (uint)(R | (G << 8) | (B << 16));

    public static RgbColor FromColorRef(uint colorRef) => new((byte)colorRef, (byte)(colorRef >> 8), (byte)(colorRef >> 16));

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";
}
