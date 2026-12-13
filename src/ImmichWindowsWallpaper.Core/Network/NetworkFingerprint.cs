using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace ImmichWindowsWallpaper.Core.Network;

/// <summary>
/// NET-2, NET-3: odcisk sieci bez uprawnienia do lokalizacji: nazwa profilu sieci Windows i adres MAC bramy domyślnej.
/// Działa dla Wi-Fi i kabla. Nazwa profilu Wi-Fi to zwykle nazwa sieci (SSID), ale odczyt SSID przez API WLAN
/// nie jest potrzebny.
/// </summary>
/// <param name="ProfileName">Nazwa profilu sieci Windows, np. „Dom” albo „Sieć 2”.</param>
/// <param name="GatewayMac">MAC bramy domyślnej, <c>aa-bb-cc-dd-ee-ff</c>; null, gdy nie udało się go ustalić.</param>
public sealed partial record NetworkFingerprint(string? ProfileName, string? GatewayMac)
{
    /// <summary>
    /// Nazwa profilu bez zbędnych spacji. Niektóre kompilacje Windows 11 (np. 26300) zwracają aplikacjom nazwę
    /// z sekwencjami <c>\uXXXX</c> zamiast znaków spoza ASCII („Sie\u0107 2” zamiast „Sieć 2”), choć Ustawienia
    /// pokazują ją poprawnie; takie sekwencje są dekodowane. null dla pustej nazwy.
    /// </summary>
    public static string? NormalizeProfileName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var decoded = name.Contains("\\u", StringComparison.Ordinal)
            ? UnicodeEscape().Replace(name, m => ((char)int.Parse(m.Groups["hex"].ValueSpan, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString())
            : name;
        return string.IsNullOrWhiteSpace(decoded) ? null : decoded.Trim();
    }

    /// <summary>Normalizuje MAC do postaci <c>aa-bb-cc-dd-ee-ff</c>; null dla pustego lub zerowego adresu.</summary>
    public static string? NormalizeMac(string? mac)
    {
        if (string.IsNullOrWhiteSpace(mac))
        {
            return null;
        }

        var hex = new string([.. mac.Where(Uri.IsHexDigit)]).ToLowerInvariant();
        if (hex.Length != 12 || hex.All(c => c == '0') || hex.All(c => c == 'f'))
        {
            return null;
        }

        return string.Join('-', Enumerable.Range(0, 6).Select(i => hex.Substring(i * 2, 2)));
    }

    public static string FormatMac(ReadOnlySpan<byte> bytes) =>
        string.Join('-', bytes.ToArray().Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));

    public NetworkFingerprint Normalize() => new(NormalizeProfileName(ProfileName), NormalizeMac(GatewayMac));

    [JsonIgnore]
    public bool IsEmpty => string.IsNullOrWhiteSpace(ProfileName) && GatewayMac is null;

    /// <summary>Klucz do zapamiętania wybranego adresu dla tej sieci (NET-4).</summary>
    [JsonIgnore]
    public string Key => GatewayMac is { } mac ? "mac:" + mac : "profile:" + (ProfileName ?? string.Empty).ToUpperInvariant();

    /// <summary>
    /// Ta sama sieć? Gdy oba odciski mają MAC bramy, decyduje MAC (nazwę profilu można zmienić w Windows).
    /// Gdy MAC brakuje po którejś stronie, decyduje nazwa profilu.
    /// </summary>
    public bool Matches(NetworkFingerprint other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (GatewayMac is not null && other.GatewayMac is not null)
        {
            return string.Equals(GatewayMac, other.GatewayMac, StringComparison.OrdinalIgnoreCase);
        }

        return NormalizeProfileName(ProfileName) is { } name
            && string.Equals(name, NormalizeProfileName(other.ProfileName), StringComparison.OrdinalIgnoreCase);
    }

    public override string ToString() => $"{ProfileName ?? "?"} ({GatewayMac ?? "no gateway MAC"})";

    [GeneratedRegex(@"\\u(?<hex>[0-9a-fA-F]{4})", RegexOptions.CultureInvariant)]
    private static partial Regex UnicodeEscape();
}

/// <summary>Sieci, z którymi komputer jest teraz połączony (tylko z bramą domyślną), główna pierwsza.</summary>
public sealed record NetworkSnapshot(IReadOnlyList<NetworkFingerprint> Networks)
{
    public static NetworkSnapshot None { get; } = new([]);

    /// <summary>Sieć, przez którą idzie ruch do Internetu.</summary>
    public NetworkFingerprint? Primary => Networks.Count > 0 ? Networks[0] : null;

    public string Key => Primary?.Key ?? "none";

    public override string ToString() => Networks.Count == 0 ? "no network" : string.Join(", ", Networks);
}

/// <summary>Informacje o bieżącej sieci (w Windows: profil NLM, brama, koszt połączenia).</summary>
public interface INetworkInfo
{
    NetworkSnapshot GetCurrent();

    /// <summary>NET-7: czy bieżące połączenie jest taryfowe.</summary>
    bool IsMetered();
}

/// <summary>NET-7: flagi NLM_CONNECTION_COST z netlistmgr.h.</summary>
[Flags]
public enum ConnectionCost : uint
{
    Unknown = 0,
    Unrestricted = 0x1,
    Fixed = 0x2,
    Variable = 0x4,
    OverDataLimit = 0x10000,
    Congested = 0x20000,
    Roaming = 0x40000,
    ApproachingDataLimit = 0x80000,
}

public static class NetworkCost
{
    /// <summary>Taryfowe tak jak w Windows: limit danych (stały lub zmienny), przekroczony limit albo roaming.</summary>
    public static bool IsMetered(ConnectionCost cost) =>
        (cost & (ConnectionCost.Fixed | ConnectionCost.Variable | ConnectionCost.OverDataLimit | ConnectionCost.Roaming)) != 0;
}
