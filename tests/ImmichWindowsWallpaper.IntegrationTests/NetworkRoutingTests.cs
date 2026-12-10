using System.Diagnostics;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Core.Sources;

namespace ImmichWindowsWallpaper.IntegrationTests;

/// <summary>M3: wybór adresu serwera pingiem na prawdziwym Immich (NET-4, NET-5, NET-6, CON-8).</summary>
public sealed class NetworkRoutingTests(ImmichEnvironment env)
{
    /// <summary>Port, na którym nic nie słucha: połączenie odrzucone od razu (jak wyłączony Tailscale).</summary>
    private const string Refused = "http://127.0.0.1:1/";

    /// <summary>Adres bez routingu: brak odpowiedzi, czeka na limit 3 s.</summary>
    private const string Blackhole = "http://10.255.255.1:2283/";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private Uri NotImmich => new(env.Url!, "not-immich/");

    /// <summary>Ten sam serwer pod drugą nazwą (localhost ↔ 127.0.0.1), jak LAN i domena jednego serwera.</summary>
    private Uri SameServerOtherName => new UriBuilder(env.Url!) { Host = env.Url!.Host == "localhost" ? "127.0.0.1" : "localhost" }.Uri;

    private static ServerAddress Address(string name, string url) => new ServerAddress(name, url).Normalize()!;

    private Task<AddressSelection> SelectAsync(params ServerAddress[] addresses) =>
        AddressSelector.SelectAsync(addresses, NetworkSnapshot.None, (url, ct) => env.ClientFor(url).PingAsync(ct), TimeProvider.System, "test", Token);

    [Fact]
    public async Task NET4_NET6_DeadAndNonImmichAddresses_AreSkipped_HighestRealOneWins()
    {
        env.SkipIfUnavailable();

        var selection = await SelectAsync(
            Address("Tailscale (off)", Refused),
            Address("Not Immich", NotImmich.AbsoluteUri),
            Address("Server", env.Url!.AbsoluteUri),
            Address("Server, other name", SameServerOtherName.AbsoluteUri));
        TestContext.Current.SendDiagnosticMessage(AddressSelector.Describe(selection));

        Assert.Equal("Server", selection.Selected!.Name);
        Assert.Equal(ProbeResult.Failed, selection.Probes[0].Result);
        Assert.Equal(ProbeResult.Failed, selection.Probes[1].Result);
        Assert.Equal(ProbeResult.Answered, selection.Probes[2].Result);
    }

    [Fact]
    public async Task NET4_AddressThatDoesNotAnswer_IsGivenUpAfterTheTimeout()
    {
        env.SkipIfUnavailable();
        var watch = Stopwatch.StartNew();

        var selection = await SelectAsync(Address("Unreachable LAN", Blackhole), Address("Server", env.Url!.AbsoluteUri));
        TestContext.Current.SendDiagnosticMessage($"{AddressSelector.Describe(selection)} in {watch.Elapsed.TotalSeconds:0.0} s");

        Assert.Equal("Server", selection.Selected!.Name);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"Took {watch.Elapsed}.");
    }

    [Fact]
    public async Task NET5_CON8_SourceUsesTheAnsweringAddress_WithTheSameKey()
    {
        env.SkipIfUnavailable();
        var log = NullLog.Instance;
        await using var router = new ServerAddressRouter(
            new NoNetwork(),
            (url, ct) => env.ClientFor(url).PingAsync(ct),
            new NetworkMemory(null, log),
            log,
            TimeProvider.System);
        router.Configure([Address("Dead", Refused), Address("Server, other name", SameServerOtherName.AbsoluteUri), Address("Server", env.Url!.AbsoluteUri)]);
        var source = new ImmichPhotoSource(
            new RoutedClientProvider(router, url => env.ClientFor(url, env.UserApiKey)),
            [ImmichPhotoScope.Album(env.OwnAlbum)],
            () => ImmichImageSize.Preview,
            log,
            TimeProvider.System);

        var items = await source.ListAsync(Token);
        using var file = new MemoryStream();
        await source.CopyToAsync(items[0], file, Token);

        Assert.NotEmpty(items);
        Assert.True(file.Length > 0);
        Assert.Equal("Server, other name", router.Status.Address!.Name);
    }

    private sealed class NoNetwork : INetworkInfo
    {
        public NetworkSnapshot GetCurrent() => NetworkSnapshot.None;

        public bool IsMetered() => false;
    }
}
