using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Platform;

namespace ImmichWindowsWallpaper.Tests;

/// <summary>
/// NET-2, NET-3, NET-7: prawdziwy odczyt sieci w Windows (Network List Manager przez COM, ARP, koszt połączenia).
/// Bez uprawnienia do lokalizacji. Zakłada, że komputer (także maszyna CI) ma sieć z bramą domyślną.
/// </summary>
public sealed class WindowsNetworkInfoTests
{
    [Fact]
    public void NET2_NET3_CurrentNetwork_HasProfileNameAndGatewayMac()
    {
        using var info = new WindowsNetworkInfo(NullLog.Instance);

        var snapshot = info.GetCurrent();
        TestContext.Current.SendDiagnosticMessage($"Current network: {snapshot}");

        var primary = Assert.IsType<NetworkFingerprint>(snapshot.Primary);
        Assert.False(string.IsNullOrWhiteSpace(primary.ProfileName), "Network List Manager returned no profile name.");
        Assert.Equal(primary.GatewayMac, NetworkFingerprint.NormalizeMac(primary.GatewayMac));
        Assert.NotNull(primary.GatewayMac);
    }

    [Fact]
    public void NET2_ReadingTwice_GivesTheSameFingerprint()
    {
        using var info = new WindowsNetworkInfo(NullLog.Instance);

        var first = info.GetCurrent();
        var second = info.GetCurrent();

        Assert.Equal(first.Key, second.Key);
        Assert.True(first.Primary!.Matches(second.Primary!));
    }

    [Fact]
    public void NET2_ReadingFromUiThread_Works()
    {
        using var info = new WindowsNetworkInfo(NullLog.Instance);
        NetworkSnapshot? snapshot = null;
        var thread = new Thread(() => snapshot = info.GetCurrent());
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.NotNull(snapshot?.Primary);
    }

    [Fact]
    public void NET7_ConnectionCost_IsRead_WithoutError()
    {
        using var info = new WindowsNetworkInfo(NullLog.Instance);

        var metered = info.IsMetered();
        TestContext.Current.SendDiagnosticMessage($"Metered: {metered}");

        // Maszyny CI i typowe komputery stacjonarne mają połączenie bez limitu.
        Assert.False(metered);
    }
}
