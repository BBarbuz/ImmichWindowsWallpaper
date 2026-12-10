using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Network;

namespace ImmichWindowsWallpaper.Platform;

/// <summary>
/// NET-2, NET-3, NET-7: odcisk bieżącej sieci bez uprawnienia do lokalizacji. Nazwa profilu pochodzi z Network List
/// Manager, a MAC bramy domyślnej z tablicy ARP (SendARP). SSID przez API WLAN nie jest odczytywany, bo od
/// Windows 11 24H2 wymaga zgody na lokalizację. Zdarzenie <see cref="Changed"/> zgłasza zmianę adresów sieciowych.
/// </summary>
internal sealed class WindowsNetworkInfo : INetworkInfo, IDisposable
{
    /// <summary>Adres tylko do wyboru trasy (GetBestInterface niczego nie wysyła).</summary>
    private static readonly IPAddress InternetProbe = IPAddress.Parse("1.1.1.1");

    private readonly IAppLog _log;

    public WindowsNetworkInfo(IAppLog log)
    {
        _log = log;
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
    }

    /// <summary>Seria zdarzeń przy każdej zmianie sieci; odbiorca sam odczekuje na ich ustanie.</summary>
    public event EventHandler? Changed;

    public void Dispose()
    {
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
    }

    public NetworkSnapshot GetCurrent()
    {
        var profiles = ReadProfileNames();
        var bestIndex = GetBestInterfaceIndex();
        var networks = new List<(bool Primary, NetworkFingerprint Fingerprint)>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up
                || nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
            {
                continue;
            }

            IPInterfaceProperties properties;
            try
            {
                properties = nic.GetIPProperties();
            }
            catch (NetworkInformationException)
            {
                continue;
            }

            var gateways = properties.GatewayAddresses
                .Select(g => g.Address)
                .Where(a => !a.Equals(IPAddress.Any) && !a.Equals(IPAddress.IPv6Any) && !a.Equals(IPAddress.None))
                .ToList();
            if (gateways.Count == 0)
            {
                // Bez bramy domyślnej (np. Tailscale, Hyper-V) to nie jest sieć, w której stoi komputer.
                continue;
            }

            var profile = Guid.TryParse(nic.Id, out var adapterId) && profiles.TryGetValue(adapterId, out var name) ? name : null;
            var mac = gateways.Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(ResolveMac).FirstOrDefault(m => m is not null);
            var fingerprint = new NetworkFingerprint(profile, mac).Normalize();
            if (!fingerprint.IsEmpty)
            {
                networks.Add((bestIndex is { } best && GetIPv4Index(properties) == best, fingerprint));
            }
        }

        return new NetworkSnapshot([.. networks.OrderByDescending(n => n.Primary).Select(n => n.Fingerprint).Distinct()]);
    }

    public bool IsMetered()
    {
        object? manager = null;
        try
        {
            manager = CreateManager();
            ((INetworkCostManager)manager).GetCost(out var cost, IntPtr.Zero);
            return NetworkCost.IsMetered((ConnectionCost)cost);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            _log.Debug($"Reading the connection cost failed: {ex.Message}");
            return false;
        }
        finally
        {
            Release(manager);
        }
    }

    private static object CreateManager() =>
        Activator.CreateInstance(Type.GetTypeFromCLSID(NetworkListGuids.ClsidNetworkListManager, throwOnError: true)!)!;

    private static void Release(object? com)
    {
        if (com is not null && Marshal.IsComObject(com))
        {
            Marshal.ReleaseComObject(com);
        }
    }

    private static int? GetIPv4Index(IPInterfaceProperties properties)
    {
        try
        {
            return properties.GetIPv4Properties()?.Index;
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }

    private static uint ToNative(IPAddress address) => BitConverter.ToUInt32(address.GetAddressBytes(), 0);

    private static int? GetBestInterfaceIndex() =>
        IpHelper.GetBestInterface(ToNative(InternetProbe), out var index) == IpHelper.NoError ? (int)index : null;

    private static unsafe string? ResolveMac(IPAddress gateway)
    {
        var buffer = stackalloc byte[8];
        uint length = 8;
        return IpHelper.SendArp(ToNative(gateway), 0, buffer, ref length) == IpHelper.NoError && length >= 6
            ? NetworkFingerprint.FormatMac(new ReadOnlySpan<byte>(buffer, 6))
            : null;
    }

    /// <summary>Identyfikator karty sieciowej → nazwa profilu sieci Windows (połączone sieci).</summary>
    private Dictionary<Guid, string> ReadProfileNames()
    {
        var result = new Dictionary<Guid, string>();
        object? manager = null;
        IEnumNetworkConnections? connections = null;
        try
        {
            manager = CreateManager();
            connections = ((INetworkListManager)manager).GetNetworkConnections();
            while (connections.Next(1, out var connection, out var fetched) == 0 && fetched == 1 && connection is not null)
            {
                INetwork? network = null;
                try
                {
                    network = connection.GetNetwork();
                    var name = network.GetName();
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        result[connection.GetAdapterId()] = name;
                    }
                }
                finally
                {
                    Release(network);
                    Release(connection);
                }
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            _log.Warn($"Reading network profiles failed: {ex.Message}");
        }
        finally
        {
            Release(connections);
            Release(manager);
        }

        return result;
    }

    private void OnNetworkChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}
