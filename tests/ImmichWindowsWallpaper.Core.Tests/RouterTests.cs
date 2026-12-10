using System.Net;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.Tests.Support;
using Microsoft.Extensions.Time.Testing;
using static ImmichWindowsWallpaper.Core.Tests.Support.FakePing;

namespace ImmichWindowsWallpaper.Core.Tests;

/// <summary>M3: aktywny adres, reakcja na zmianę sieci, pamięć wyboru dla sieci, ochrona klucza, ustawienia, NET-7.</summary>
public sealed class RouterTests : IAsyncDisposable
{
    private const string Lan = "http://192.168.1.10:2283/";
    private const string Domain = "https://photos.example.com/";

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero));
    private readonly FakePing _ping = new();
    private readonly FakeNetworkInfo _network = new();
    private readonly ListLog _log = new();
    private readonly TempDirectory _dir = new();
    private readonly List<ServerAddressRouter> _routers = [];

    public async ValueTask DisposeAsync()
    {
        foreach (var router in _routers)
        {
            await router.DisposeAsync();
        }

        _dir.Dispose();
    }

    private static ServerAddress Address(string name, string url, params NetworkFingerprint[] networks) =>
        new ServerAddress(name, url, networks).Normalize()!;

    private ServerAddressRouter Router(NetworkMemory? memory = null, params ServerAddress[] addresses)
    {
        var router = new ServerAddressRouter(_network, _ping.PingAsync, memory ?? new NetworkMemory(null, _log), _log, _time);
        router.Configure(addresses);
        _routers.Add(router);
        return router;
    }

    [Fact]
    public async Task NET4_Done_SwitchingHomeWifiToHotspot_ChangesAddressWithin10Seconds()
    {
        _ping[Lan] = PingBehavior.Answer;
        _ping[Domain] = PingBehavior.Answer;
        var router = Router(null, Address("Dom (LAN)", Lan, FakeNetworkInfo.Home), Address("Domena", Domain));
        var changes = new List<ActiveAddressChangedEventArgs>();
        router.ActiveAddressChanged += (_, e) => changes.Add(e);

        await router.CheckNowAsync("startup", TestContext.Current.CancellationToken);
        Assert.Equal("Dom (LAN)", router.Status.Address!.Name);
        Assert.Empty(changes);

        // Przełączenie na hotspot: Windows zgłasza serię zmian adresów.
        var switched = _time.GetUtcNow();
        _network.Current = new NetworkSnapshot([FakeNetworkInfo.Hotspot]);
        _ping[Lan] = PingBehavior.Hang;
        router.NotifyNetworkChanged();
        _time.Advance(TimeSpan.FromSeconds(1));
        router.NotifyNetworkChanged();
        _time.Advance(TimeSpan.FromSeconds(1.9));
        Assert.Equal("Dom (LAN)", router.Status.Address!.Name);

        _time.Advance(TimeSpan.FromSeconds(0.1));
        await WaitAsync(() => router.Status.Address?.Name == "Domena");
        await router.WhenIdleAsync();

        Assert.True(_time.GetUtcNow() - switched < TimeSpan.FromSeconds(10));
        Assert.Equal(ConnectionState.Connected, router.Status.State);
        Assert.Equal(["Dom (LAN)", "Domena"], changes.Select(c => c.Previous!.Name).Append(changes[^1].Current.Name));
    }

    [Fact]
    public async Task NET4_Done_LanAddressWithoutNetworkCondition_StillSwitchesWithin10Seconds()
    {
        _ping[Lan] = PingBehavior.Answer;
        _ping[Domain] = PingBehavior.Answer;
        var router = Router(null, Address("Dom (LAN)", Lan), Address("Domena", Domain));
        await router.CheckNowAsync("startup", TestContext.Current.CancellationToken);

        var switched = _time.GetUtcNow();
        _network.Current = new NetworkSnapshot([FakeNetworkInfo.Hotspot]);
        _ping[Lan] = PingBehavior.Hang;
        var callsBefore = _ping.Calls.Count;
        router.NotifyNetworkChanged();
        _time.Advance(ServerAddressRouter.NetworkChangeDebounce);
        await _ping.WaitForCallsAsync(callsBefore + 2);
        _time.Advance(AddressSelector.PingTimeout);
        await WaitAsync(() => router.Status.Address?.Name == "Domena");

        Assert.True(_time.GetUtcNow() - switched <= TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task NET4_ServerBackOnline_RaisesChange_SameAddress_DoesNot()
    {
        _ping[Lan] = PingBehavior.Fail;
        var router = Router(null, Address("Dom", Lan));
        var changes = 0;
        router.ActiveAddressChanged += (_, _) => changes++;

        await router.CheckNowAsync("startup", TestContext.Current.CancellationToken);
        Assert.Equal(ConnectionState.Offline, router.Status.State);

        _ping[Lan] = PingBehavior.Answer;
        await router.CheckNowAsync("resume", TestContext.Current.CancellationToken);
        await router.CheckNowAsync("resume", TestContext.Current.CancellationToken);

        Assert.Equal(ConnectionState.Connected, router.Status.State);
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task NET4_ConnectionError_ChecksAddressesAgain_AndMovesToTheNextOne()
    {
        _ping[Lan] = PingBehavior.Answer;
        _ping[Domain] = PingBehavior.Answer;
        var router = Router(null, Address("Dom", Lan), Address("Domena", Domain));
        Assert.Equal("Dom", (await router.GetActiveAsync(TestContext.Current.CancellationToken))!.Name);

        _ping[Lan] = PingBehavior.Fail;
        router.ReportUnreachable(router.Status.Address!);
        await router.WhenIdleAsync();

        Assert.Equal("Domena", router.Status.Address!.Name);
        Assert.Equal("Domena", (await router.GetActiveAsync(TestContext.Current.CancellationToken))!.Name);
    }

    [Fact]
    public async Task NET4_ActiveAddress_IsReused_UntilSomethingChanges()
    {
        _ping[Lan] = PingBehavior.Answer;
        var router = Router(null, Address("Dom", Lan));

        await router.GetActiveAsync(TestContext.Current.CancellationToken);
        await router.GetActiveAsync(TestContext.Current.CancellationToken);
        await router.GetActiveAsync(TestContext.Current.CancellationToken);

        Assert.Single(_ping.Calls);
    }

    [Fact]
    public async Task NET4_ResultIsRememberedPerNetwork_AndTheNextStartShowsItRightAway()
    {
        var path = _dir.Combine("network.json");
        _ping[Lan] = PingBehavior.Answer;
        _ping[Domain] = PingBehavior.Answer;
        var addresses = new[] { Address("Dom", Lan, FakeNetworkInfo.Home), Address("Domena", Domain) };
        await Router(new NetworkMemory(path, _log), addresses).CheckNowAsync("startup", TestContext.Current.CancellationToken);

        _network.Current = new NetworkSnapshot([FakeNetworkInfo.Hotspot]);
        await Router(new NetworkMemory(path, _log), addresses).CheckNowAsync("startup", TestContext.Current.CancellationToken);

        // Restart w domu: zanim ping się skończy, podpowiedź pokazuje adres zapamiętany dla tej sieci.
        _network.Current = new NetworkSnapshot([FakeNetworkInfo.Home]);
        _ping[Lan] = PingBehavior.Hang;
        _ping[Domain] = PingBehavior.Hang;
        var router = Router(new NetworkMemory(path, _log), addresses);
        var statuses = new List<ConnectionStatus>();
        router.StatusChanged += (_, s) => statuses.Add(s);
        var check = router.CheckNowAsync("startup", TestContext.Current.CancellationToken);
        await WaitAsync(() => statuses.Count > 0);

        Assert.Equal(ConnectionState.Checking, statuses[0].State);
        Assert.Equal("Dom", statuses[0].Address!.Name);

        _time.Advance(AddressSelector.PingTimeout);
        await check;
        Assert.Equal(ConnectionState.Offline, router.Status.State);
        Assert.Equal(Domain, new NetworkMemory(path, _log).Get(FakeNetworkInfo.Hotspot.Key));
    }

    [Fact]
    public void NET4_Memory_KeepsAtMost32Networks()
    {
        var path = _dir.Combine("network.json");
        var memory = new NetworkMemory(path, _log);
        for (var i = 0; i < 40; i++)
        {
            memory.Remember($"mac:{i}", Domain, _time.GetUtcNow());
        }

        var reloaded = new NetworkMemory(path, _log);
        Assert.Equal(Domain, reloaded.Get("mac:39"));
        Assert.Null(reloaded.Get("mac:0"));
    }

    [Fact]
    public async Task NET1_Reconfigure_ForgetsThePreviousChoice()
    {
        _ping[Lan] = PingBehavior.Answer;
        _ping[Domain] = PingBehavior.Answer;
        var router = Router(null, Address("Dom", Lan));
        await router.CheckNowAsync("startup", TestContext.Current.CancellationToken);

        router.Configure([Address("Domena", Domain)]);
        Assert.Equal(ConnectionState.Checking, router.Status.State);
        Assert.Equal("Domena", (await router.GetActiveAsync(TestContext.Current.CancellationToken))!.Name);

        router.Configure([]);
        Assert.Equal(ConnectionState.NotConfigured, router.Status.State);
        Assert.Null(await router.GetActiveAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task NET5_ApiKey_IsSentOnlyToTheAddressThatAnsweredThePing()
    {
        using var handler = new HostRouter();
        handler.Dead.Add("192.168.1.10");
        handler.Server.Timeline(ImmichClientTests.Id(100), (ImmichClientTests.Id(1), true, false, "timeline"));
        using var http = new HttpClient(handler, disposeHandler: false);
        var router = new ServerAddressRouter(
            _network,
            (url, ct) => new ImmichClient(http, url).PingAsync(ct),
            new NetworkMemory(null, _log),
            _log,
            TimeProvider.System);
        _routers.Add(router);
        router.Configure([Address("Dom", Lan), Address("Domena", Domain)]);
        var source = new ImmichPhotoSource(
            new RoutedClientProvider(router, url => new ImmichClient(http, url, "key-123456")),
            [ImmichPhotoScope.Album(ImmichClientTests.Id(100))],
            () => ImmichImageSize.Preview,
            _log,
            TimeProvider.System,
            []);

        var items = await source.ListAsync(TestContext.Current.CancellationToken);

        Assert.Single(items);
        Assert.All(handler.Requests.Where(r => r.Host == "192.168.1.10"), r => Assert.False(r.HasKey));
        Assert.Contains(handler.Requests, r => r.Host == "photos.example.com" && r.HasKey);
    }

    [Fact]
    public async Task NET4_SourceWithNoAnsweringAddress_IsUnavailable_AndCacheIsKept()
    {
        _ping[Lan] = PingBehavior.Fail;
        var router = Router(null, Address("Dom", Lan));
        using var http = new HttpClient();
        var source = new ImmichPhotoSource(
            new RoutedClientProvider(router, url => new ImmichClient(http, url, "key")),
            [ImmichPhotoScope.Favorites],
            () => ImmichImageSize.Preview,
            _log,
            TimeProvider.System,
            []);

        await Assert.ThrowsAsync<PhotoSourceUnavailableException>(() => source.ListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void NET1_SettingsVersion1_SingleServerUrl_BecomesFirstAddress()
    {
        var path = _dir.Combine("settings.json");
        File.WriteAllText(path, """
            { "schemaVersion": 1, "serverUrl": "http://192.168.1.10:2283/", "protectedApiKey": "AAAA",
              "albumIds": ["00000000-0000-0000-0000-000000000064"], "intervalMinutes": 15 }
            """);

        var settings = new SettingsStore(path, _log).Load().Value;

        var address = Assert.Single(settings.ServerAddresses);
        Assert.Equal(Lan, address.Url);
        Assert.Equal("192.168.1.10:2283", address.Name);
        Assert.Empty(address.Networks);
        Assert.True(settings.HasImmichSource);
        Assert.True(settings.SkipDownloadsOnMeteredConnection);
        Assert.Equal(15, settings.IntervalMinutes);
        Assert.Equal(AppSettings.CurrentSchemaVersion, settings.SchemaVersion);
    }

    [Fact]
    public void NET1_NET2_AddressesWithNetworks_RoundTrip()
    {
        var path = _dir.Combine("settings.json");
        var settings = new AppSettings
        {
            ServerAddresses = [Address("Dom (LAN)", Lan, FakeNetworkInfo.Home), Address("Domena", Domain)],
            SkipDownloadsOnMeteredConnection = false,
        };

        new SettingsStore(path, _log).Save(settings);
        var text = File.ReadAllText(path);
        var loaded = new SettingsStore(path, _log).Load().Value;

        Assert.Equal(settings.Normalize(), loaded);
        Assert.DoesNotContain("\"key\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("serverUrl", text, StringComparison.Ordinal);
        Assert.Contains("\"gatewayMac\": \"aa-bb-cc-00-00-01\"", text, StringComparison.Ordinal);
    }

    [Fact]
    public void NET7_MeteredConnection_BlocksDownloads_WhenEnabled()
    {
        var skip = true;
        var policy = new DownloadPolicy(() => new BatteryStatus(false, 1), _network, () => skip);

        Assert.Null(policy.GetBlockingReason());
        _network.Metered = true;
        Assert.Equal("metered connection", policy.GetBlockingReason());
        skip = false;
        Assert.Null(policy.GetBlockingReason());
    }

    [Fact]
    public void DL4_LowBattery_BlocksDownloads_UnknownLevelDoesNot()
    {
        Assert.NotNull(new DownloadPolicy(() => new BatteryStatus(true, 0.15f), null, () => true).GetBlockingReason());
        Assert.Null(new DownloadPolicy(() => new BatteryStatus(true, 0.5f), null, () => true).GetBlockingReason());
        Assert.Null(new DownloadPolicy(() => new BatteryStatus(false, 0.05f), null, () => true).GetBlockingReason());
        Assert.Null(new DownloadPolicy(() => new BatteryStatus(true, -1f), null, () => true).GetBlockingReason());
        Assert.Null(new DownloadPolicy(() => null, null, () => true).GetBlockingReason());
    }

    [Theory]
    [InlineData(ConnectionCost.Unrestricted, false)]
    [InlineData(ConnectionCost.Unknown, false)]
    [InlineData(ConnectionCost.Fixed, true)]
    [InlineData(ConnectionCost.Variable | ConnectionCost.ApproachingDataLimit, true)]
    [InlineData(ConnectionCost.Unrestricted | ConnectionCost.Roaming, true)]
    [InlineData(ConnectionCost.Unrestricted | ConnectionCost.Congested, false)]
    public void NET7_ConnectionCost_IsMeteredLikeWindows(ConnectionCost cost, bool metered) =>
        Assert.Equal(metered, NetworkCost.IsMetered(cost));

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    /// <summary>Kilka hostów: martwe odrzucają połączenie, reszta trafia do jednego udawanego serwera Immich.</summary>
    private sealed class HostRouter : HttpMessageHandler
    {
        public FakeImmichServer Server { get; } = new();

        public HashSet<string> Dead { get; } = [];

        public List<(string Host, bool HasKey)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var host = request.RequestUri!.Host;
            lock (Requests)
            {
                Requests.Add((host, request.Headers.Contains("x-api-key")));
            }

            if (Dead.Contains(host))
            {
                throw new HttpRequestException("Connection refused");
            }

            using var forward = new HttpClient(Server, disposeHandler: false);
            var copy = new HttpRequestMessage(request.Method, request.RequestUri);
            foreach (var header in request.Headers)
            {
                copy.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            return forward.SendAsync(copy, cancellationToken);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Server.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
