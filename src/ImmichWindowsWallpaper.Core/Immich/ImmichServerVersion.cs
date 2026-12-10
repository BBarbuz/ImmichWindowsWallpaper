using System.Globalization;

namespace ImmichWindowsWallpaper.Core.Immich;

/// <summary>Wersja serwera Immich (CON-5).</summary>
public readonly record struct ImmichServerVersion(int Major, int Minor, int Patch) : IComparable<ImmichServerVersion>
{
    /// <summary>
    /// CON-5: najstarsza wspierana wersja. Uprawnienia kluczy API weszły w v1.113, a widoczność zdjęć
    /// (ukryte, zablokowane, ALB-2) w v1.133; v2.0.0 to pierwsze stabilne wydanie, które ma oba (decyzja z planu M2).
    /// </summary>
    public static ImmichServerVersion MinimumSupported { get; } = new(2, 0, 0);

    public bool IsSupported => CompareTo(MinimumSupported) >= 0;

    public static bool operator <(ImmichServerVersion left, ImmichServerVersion right) => left.CompareTo(right) < 0;

    public static bool operator >(ImmichServerVersion left, ImmichServerVersion right) => left.CompareTo(right) > 0;

    public static bool operator <=(ImmichServerVersion left, ImmichServerVersion right) => left.CompareTo(right) <= 0;

    public static bool operator >=(ImmichServerVersion left, ImmichServerVersion right) => left.CompareTo(right) >= 0;

    public int CompareTo(ImmichServerVersion other)
    {
        var major = Major.CompareTo(other.Major);
        if (major != 0)
        {
            return major;
        }

        var minor = Minor.CompareTo(other.Minor);
        return minor != 0 ? minor : Patch.CompareTo(other.Patch);
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Patch}");
}
