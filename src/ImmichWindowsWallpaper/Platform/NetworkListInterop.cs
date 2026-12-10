using System.Runtime.InteropServices;

namespace ImmichWindowsWallpaper.Platform;

// Network List Manager (netlistmgr.h, Windows Vista+). Nie wymaga uprawnienia do lokalizacji (NET-3).
// Interfejsy są dualne (IDispatch); kolejność metod musi odpowiadać tablicy vtable z netlistmgr.h.
// Metody Reserved* zajmują tylko miejsce w tablicy i nie są wywoływane.

/// <summary>CLSID_NetworkListManager.</summary>
internal static class NetworkListGuids
{
    public static readonly Guid ClsidNetworkListManager = new("DCB00C01-570F-4A9B-8D69-199FDBA5723B");
}

[ComImport]
[Guid("DCB00000-570F-4A9B-8D69-199FDBA5723B")]
[InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface INetworkListManager
{
    void ReservedGetNetworks();

    void ReservedGetNetwork();

    IEnumNetworkConnections GetNetworkConnections();
}

[ComImport]
[Guid("DCB00006-570F-4A9B-8D69-199FDBA5723B")]
[InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface IEnumNetworkConnections
{
    void ReservedNewEnum();

    /// <summary>S_OK (0) = pobrano, S_FALSE (1) = koniec listy.</summary>
    [PreserveSig]
    int Next(uint count, [MarshalAs(UnmanagedType.Interface)] out INetworkConnection? connection, out uint fetched);
}

[ComImport]
[Guid("DCB00005-570F-4A9B-8D69-199FDBA5723B")]
[InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface INetworkConnection
{
    INetwork GetNetwork();

    void ReservedIsConnectedToInternet();

    void ReservedIsConnected();

    void ReservedGetConnectivity();

    void ReservedGetConnectionId();

    Guid GetAdapterId();
}

[ComImport]
[Guid("DCB00002-570F-4A9B-8D69-199FDBA5723B")]
[InterfaceType(ComInterfaceType.InterfaceIsDual)]
internal interface INetwork
{
    [return: MarshalAs(UnmanagedType.BStr)]
    string GetName();
}

/// <summary>NET-7: koszt połączenia (taryfowe). Interfejs IUnknown tego samego obiektu NetworkListManager.</summary>
[ComImport]
[Guid("DCB00008-570F-4A9B-8D69-199FDBA5723B")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface INetworkCostManager
{
    /// <param name="destination">NLM_SOCKADDR*; IntPtr.Zero = koszt połączenia całego komputera.</param>
    void GetCost(out uint cost, IntPtr destination);
}

internal static partial class IpHelper
{
    public const uint NoError = 0;

    /// <summary>Adres MAC hosta IPv4 w sieci lokalnej (ARP; z pamięci podręcznej albo zapytanie).</summary>
    [LibraryImport("iphlpapi.dll", EntryPoint = "SendARP")]
    public static unsafe partial uint SendArp(uint destination, uint source, byte* mac, ref uint length);

    /// <summary>Interfejs, przez który system wysłałby pakiet pod adres (tylko odczyt tablicy tras, nic nie jest wysyłane).</summary>
    [LibraryImport("iphlpapi.dll", EntryPoint = "GetBestInterface")]
    public static partial uint GetBestInterface(uint destination, out uint interfaceIndex);
}
