using System.Net;
using System.Net.Sockets;
using System.Text.Json.Serialization;
using ImmichWindowsWallpaper.Core.Immich;

namespace ImmichWindowsWallpaper.Core.Network;

/// <summary>
/// NET-1: jeden adres serwera Immich z nazwą i opcjonalnym warunkiem sieci (NET-2). Kolejność na liście
/// to priorytet. CON-8: klucz API i identyfikatory zdjęć są wspólne dla wszystkich adresów.
/// </summary>
public sealed record ServerAddress
{
    public ServerAddress()
    {
    }

    public ServerAddress(string name, string url, IReadOnlyList<NetworkFingerprint>? networks = null)
    {
        Name = name;
        Url = url;
        Networks = networks ?? [];
    }

    /// <summary>Nazwa widoczna w podpowiedzi ikony (NET-8), np. „Dom (LAN)”.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Adres bazowy po <see cref="ImmichClient.NormalizeServerUrl"/>.</summary>
    public string Url { get; init; } = string.Empty;

    /// <summary>NET-2: sieci, w których adres jest używany. Pusta lista = w każdej sieci.</summary>
    public IReadOnlyList<NetworkFingerprint> Networks { get; init; } = [];

    [JsonIgnore]
    public Uri Uri => ImmichClient.NormalizeServerUrl(Url);

    [JsonIgnore]
    public bool HasNetworkCondition => Networks.Count > 0;

    /// <summary>Czy adres może być użyty w bieżącej sieci.</summary>
    public bool AppliesTo(NetworkSnapshot network)
    {
        ArgumentNullException.ThrowIfNull(network);
        return Networks.Count == 0 || Networks.Any(condition => network.Networks.Any(condition.Matches));
    }

    /// <summary>
    /// NET-5: adres HTTP w sieci prywatnej bez warunku sieci. W obcej sieci pod tym samym adresem może być
    /// inne urządzenie, które dostałoby klucz otwartym tekstem, więc UI ostrzega i proponuje powiązanie z siecią.
    /// </summary>
    [JsonIgnore]
    public bool NeedsNetworkCondition
    {
        get
        {
            if (HasNetworkCondition)
            {
                return false;
            }

            try
            {
                var uri = Uri;
                return uri.Scheme == Uri.UriSchemeHttp && IsLocalHost(uri.IdnHost);
            }
            catch (ImmichException)
            {
                return false;
            }
        }
    }

    /// <summary>Adres prywatny IPv4/IPv6 albo nazwa rozwiązywana tylko w sieci lokalnej.</summary>
    public static bool IsLocalHost(string host)
    {
        ArgumentNullException.ThrowIfNull(host);
        var trimmed = host.Trim('[', ']');
        if (IPAddress.TryParse(trimmed, out var ip))
        {
            if (ip.IsIPv4MappedToIPv6)
            {
                ip = ip.MapToIPv4();
            }

            if (ip.AddressFamily == AddressFamily.InterNetwork)
            {
                var b = ip.GetAddressBytes();
                return b[0] == 10
                    || (b[0] == 172 && b[1] is >= 16 and <= 31)
                    || (b[0] == 192 && b[1] == 168)
                    || (b[0] == 169 && b[1] == 254);
            }

            return ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal || ip.IsIPv6SiteLocal;
        }

        var name = trimmed.TrimEnd('.').ToLowerInvariant();
        return !name.Contains('.', StringComparison.Ordinal)
            || name.EndsWith(".local", StringComparison.Ordinal)
            || name.EndsWith(".lan", StringComparison.Ordinal)
            || name.EndsWith(".home", StringComparison.Ordinal)
            || name.EndsWith(".home.arpa", StringComparison.Ordinal)
            || name.EndsWith(".internal", StringComparison.Ordinal)
            || name.EndsWith(".localdomain", StringComparison.Ordinal);
    }

    /// <summary>Nazwa domyślna: host z adresu.</summary>
    public static string DefaultName(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        return url.IsDefaultPort ? url.Host : $"{url.Host}:{url.Port}";
    }

    /// <summary>Adres poprawny po normalizacji albo null (wpis do pominięcia).</summary>
    public ServerAddress? Normalize()
    {
        Uri uri;
        try
        {
            uri = ImmichClient.NormalizeServerUrl(Url);
        }
        catch (ImmichException)
        {
            return null;
        }

        return this with
        {
            Url = uri.AbsoluteUri,
            Name = string.IsNullOrWhiteSpace(Name) ? DefaultName(uri) : Name.Trim(),
            Networks = [.. (Networks ?? []).Where(n => n is not null).Select(n => n.Normalize()).Where(n => !n.IsEmpty).Distinct()],
        };
    }

    public bool Equals(ServerAddress? other) =>
        other is not null
        && Name == other.Name
        && Url == other.Url
        && (Networks ?? []).SequenceEqual(other.Networks ?? []);

    public override int GetHashCode() => HashCode.Combine(Name, Url);

    public override string ToString() => $"{Name} <{Url}>";
}
