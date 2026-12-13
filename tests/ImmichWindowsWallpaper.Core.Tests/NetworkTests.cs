using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Core.Tests.Support;
using Microsoft.Extensions.Time.Testing;
using static ImmichWindowsWallpaper.Core.Tests.Support.FakePing;

namespace ImmichWindowsWallpaper.Core.Tests;

/// <summary>M3: odcisk sieci, warunki sieci, ostrzeżenie dla HTTP w sieci lokalnej, wybór adresu.</summary>
public sealed class NetworkTests
{
    private const string Lan = "http://192.168.1.10:2283/";
    private const string Tailscale = "http://100.101.102.103:2283/";
    private const string Domain = "https://photos.example.com/";

    private static readonly DateTimeOffset T0 = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _time = new(T0);
    private readonly FakePing _ping = new();

    private static ServerAddress Address(string name, string url, params NetworkFingerprint[] networks) =>
        new ServerAddress(name, url, networks).Normalize()!;

    private Task<AddressSelection> SelectAsync(IReadOnlyList<ServerAddress> addresses, NetworkSnapshot? network = null) =>
        AddressSelector.SelectAsync(addresses, network ?? new NetworkSnapshot([FakeNetworkInfo.Home]), _ping.PingAsync, _time, "test", TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("AA:BB:CC:DD:EE:FF", "aa-bb-cc-dd-ee-ff")]
    [InlineData("aa-bb-cc-dd-ee-ff", "aa-bb-cc-dd-ee-ff")]
    [InlineData("aabbccddeeff", "aa-bb-cc-dd-ee-ff")]
    [InlineData("00-00-00-00-00-00", null)]
    [InlineData("ff-ff-ff-ff-ff-ff", null)]
    [InlineData("aa-bb", null)]
    [InlineData("", null)]
    public void NET2_GatewayMac_IsNormalized(string input, string? expected) =>
        Assert.Equal(expected, NetworkFingerprint.NormalizeMac(input));

    [Fact]
    public void NET2_SameGatewayMac_IsTheSameNetwork_EvenAfterProfileRename()
    {
        var saved = new NetworkFingerprint("Dom", "aa-bb-cc-00-00-01");

        Assert.True(saved.Matches(new NetworkFingerprint("Dom 2", "AA-BB-CC-00-00-01".ToLowerInvariant())));
        Assert.False(saved.Matches(new NetworkFingerprint("Dom", "aa-bb-cc-00-00-99")));
    }

    [Theory]
    [InlineData(@"Sie\u0107 2", "Sieć 2")]
    [InlineData(@"Kawiarnia \u017c\u00f3\u0142ta", "Kawiarnia żółta")]
    [InlineData(@"\ud83c\udfe0 Dom", "🏠 Dom")]
    [InlineData("  Sieć 2 ", "Sieć 2")]
    [InlineData(@"C:\users", @"C:\users")]
    [InlineData(@"Sie\u01 2", @"Sie\u01 2")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void NET2_ProfileName_EscapedByWindows_IsDecoded(string? input, string? expected) =>
        Assert.Equal(expected, new NetworkFingerprint(input, null).Normalize().ProfileName);

    [Fact]
    public void NET2_EscapedAndDecodedProfileNames_AreTheSameNetwork()
    {
        Assert.True(new NetworkFingerprint(@"Sie\u0107 2", null).Matches(new NetworkFingerprint("Sieć 2", "aa-bb-cc-00-00-01")));
        Assert.True(new NetworkFingerprint("sieć 2", null).Matches(new NetworkFingerprint(@"Sie\u0107 2", null)));
        Assert.Equal("Sieć 2 (40-ed-00-09-3f-0c)", new NetworkFingerprint(@"Sie\u0107 2", "40:ED:00:09:3F:0C").Normalize().ToString());
    }

    [Fact]
    public void NET2_WithoutMac_ProfileNameDecides()
    {
        var saved = new NetworkFingerprint("Dom", null);

        Assert.True(saved.Matches(new NetworkFingerprint("dom", "aa-bb-cc-00-00-01")));
        Assert.True(new NetworkFingerprint("Dom", "aa-bb-cc-00-00-01").Matches(new NetworkFingerprint("Dom", null)));
        Assert.False(saved.Matches(new NetworkFingerprint("Kawiarnia", null)));
        Assert.False(new NetworkFingerprint(null, null).Matches(new NetworkFingerprint(null, null)));
    }

    [Fact]
    public void NET2_AddressWithoutCondition_AppliesEverywhere_WithCondition_OnlyInThatNetwork()
    {
        var any = Address("Domena", Domain);
        var home = Address("Dom", Lan, FakeNetworkInfo.Home);

        Assert.True(any.AppliesTo(NetworkSnapshot.None));
        Assert.True(home.AppliesTo(new NetworkSnapshot([FakeNetworkInfo.Hotspot, FakeNetworkInfo.Home])));
        Assert.False(home.AppliesTo(new NetworkSnapshot([FakeNetworkInfo.Hotspot])));
        Assert.False(home.AppliesTo(NetworkSnapshot.None));
    }

    [Theory]
    [InlineData("http://192.168.1.10:2283", true)]
    [InlineData("http://10.0.0.5", true)]
    [InlineData("http://172.20.1.1:2283", true)]
    [InlineData("http://nas.local:2283", true)]
    [InlineData("http://nas:2283", true)]
    [InlineData("http://nas.home.arpa", true)]
    [InlineData("http://[fd00::10]:2283", true)]
    [InlineData("https://192.168.1.10:2283", false)]
    [InlineData("http://photos.example.com", false)]
    [InlineData("http://100.101.102.103:2283", false)]
    [InlineData("http://203.0.113.5", false)]
    public void NET5_HttpOnLocalAddress_WithoutNetwork_GetsWarning(string url, bool expected)
    {
        Assert.Equal(expected, Address("x", url).NeedsNetworkCondition);
        Assert.False(Address("x", url, FakeNetworkInfo.Home).NeedsNetworkCondition);
    }

    [Fact]
    public void NET1_Addresses_AreNormalized_NamedFromHost_InvalidDropped()
    {
        Assert.Equal("photos.example.com", new ServerAddress(" ", "photos.example.com/api").Normalize()!.Name);
        Assert.Equal("https://photos.example.com/", new ServerAddress("D", "photos.example.com/api").Normalize()!.Url);
        Assert.Equal("192.168.1.10:2283", new ServerAddress(null!, "http://192.168.1.10:2283").Normalize()!.Name);
        Assert.Null(new ServerAddress("x", "ftp://nas").Normalize());
        Assert.Single(new ServerAddress("x", Lan, [FakeNetworkInfo.Home, FakeNetworkInfo.Home, new NetworkFingerprint(" ", null)]).Normalize()!.Networks);
    }

    [Fact]
    public async Task NET4_HighestAnsweringAddressWins()
    {
        _ping[Lan] = PingBehavior.Fail;
        _ping[Tailscale] = PingBehavior.Answer;
        _ping[Domain] = PingBehavior.Answer;

        var selection = await SelectAsync([Address("LAN", Lan), Address("Tailscale", Tailscale), Address("Domena", Domain)]);

        Assert.Equal("Tailscale", selection.Selected!.Name);
        Assert.Equal([ProbeResult.Failed, ProbeResult.Answered], selection.Probes.Take(2).Select(p => p.Result));
        Assert.Contains(selection.Probes[2].Result, new[] { ProbeResult.Answered, ProbeResult.Skipped });
    }

    [Fact]
    public async Task NET4_PingsRunInParallel_AndLowerAddressesDoNotDelayTheWinner()
    {
        _ping[Lan] = PingBehavior.Answer;
        _ping[Domain] = PingBehavior.Hang;

        var selection = await SelectAsync([Address("LAN", Lan), Address("Domena", Domain)]);

        Assert.Equal("LAN", selection.Selected!.Name);
        Assert.Equal(ProbeResult.Skipped, selection.Probes[1].Result);
        Assert.Equal(T0, _time.GetUtcNow());
    }

    [Fact]
    public async Task NET4_HigherAddressThatDoesNotAnswer_IsGivenUpAfter3Seconds()
    {
        _ping[Lan] = PingBehavior.Hang;
        _ping[Domain] = PingBehavior.Answer;

        var task = SelectAsync([Address("LAN", Lan), Address("Domena", Domain)]);
        await _ping.WaitForCallsAsync(2);
        Assert.False(task.IsCompleted);

        _time.Advance(TimeSpan.FromSeconds(2.9));
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(task.IsCompleted);

        _time.Advance(TimeSpan.FromSeconds(0.1));
        var selection = await task;

        Assert.Equal("Domena", selection.Selected!.Name);
        Assert.Equal(ProbeResult.TimedOut, selection.Probes[0].Result);
    }

    [Fact]
    public async Task NET2_NET4_AddressForOtherNetwork_IsNotPinged()
    {
        _ping[Lan] = PingBehavior.Answer;
        _ping[Domain] = PingBehavior.Answer;

        var selection = await SelectAsync([Address("LAN", Lan, FakeNetworkInfo.Home), Address("Domena", Domain)], new NetworkSnapshot([FakeNetworkInfo.Hotspot]));

        Assert.Equal("Domena", selection.Selected!.Name);
        Assert.Equal(ProbeResult.OtherNetwork, selection.Probes[0].Result);
        Assert.Equal([Domain], _ping.Calls);
    }

    [Fact]
    public async Task NET6_NoAddressAnswers_IsOffline_WithoutError()
    {
        _ping[Lan] = PingBehavior.Fail;
        _ping[Tailscale] = PingBehavior.Fail;

        var selection = await SelectAsync([Address("LAN", Lan), Address("Tailscale", Tailscale)]);

        Assert.Null(selection.Selected);
        Assert.All(selection.Probes, p => Assert.Equal(ProbeResult.Failed, p.Result));
        Assert.Contains("no address answers", AddressSelector.Describe(selection), StringComparison.Ordinal);
    }
}
