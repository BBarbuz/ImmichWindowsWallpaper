using System.Net;
using System.Text.Json;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Tests.Support;

namespace ImmichWindowsWallpaper.Core.Tests;

public sealed class ImmichConnectorTests : IDisposable
{
    private const string Password = "super-secret-password";
    private const string Token = "session-token-abcdef";
    private const string Secret = "new-api-key-secret-xyz";

    private readonly FakeImmichServer _server = new();
    private readonly HttpClient _http;
    private readonly ListLog _log = new();

    public ImmichConnectorTests()
    {
        _http = _server.CreateClient();
        _server.Json("POST auth/login", $$"""{"accessToken":"{{Token}}","userId":"u1","name":"Ja"}""", HttpStatusCode.Created);
        _server.Json("POST api-keys", $$$"""{"secret":"{{{Secret}}}","apiKey":{"id":"k1","name":"x","permissions":[]}}""", HttpStatusCode.Created);
        _server.Json("POST auth/logout", """{"successful":true}""");
    }

    public void Dispose()
    {
        _http.Dispose();
        _server.Dispose();
    }

    private ImmichClient Client(string? apiKey = null) => new(_http, new Uri(FakeImmichServer.BaseUrl), apiKey);

    [Fact]
    public async Task CON1_CreatesKeyWithMinimalPermissions_AndLogsOut()
    {
        var masker = new SecretMasker();

        var secret = await ImmichConnector.CreateApiKeyAsync(Client(), "ja@example.com", Password, "DOM-PC", masker, _log, TestContext.Current.CancellationToken);

        Assert.Equal(Secret, secret);
        var create = _server.Requests.Single(r => r.Key == "POST api-keys");
        Assert.Equal($"Bearer {Token}", create.Headers["Authorization"]);
        using var body = JsonDocument.Parse(create.Body!);
        Assert.Equal("ImmichWindowsWallpaper – DOM-PC", body.RootElement.GetProperty("name").GetString());
        Assert.Equal(["album.read", "asset.read", "asset.view"], body.RootElement.GetProperty("permissions").EnumerateArray().Select(e => e.GetString()));
        Assert.Contains(_server.Requests, r => r.Key == "POST auth/logout" && r.Headers["Authorization"] == $"Bearer {Token}");

        // Sekrety są zarejestrowane w maskowaniu logów.
        Assert.Equal("*** *** ***", masker.Apply($"{Password} {Token} {Secret}"));
    }

    [Fact]
    public async Task CON1_KeyCreationFails_SessionIsStillLoggedOut()
    {
        _server.Error("POST api-keys", HttpStatusCode.Forbidden, "Missing required permission: apiKey.create");

        await Assert.ThrowsAsync<ImmichException>(
            () => ImmichConnector.CreateApiKeyAsync(Client(), "ja@example.com", Password, "PC", null, _log, TestContext.Current.CancellationToken));

        Assert.Contains(_server.Requests, r => r.Key == "POST auth/logout");
    }

    [Fact]
    public async Task CON1_PasswordNeverAppearsInLogs()
    {
        _server.Error("POST auth/login", HttpStatusCode.Unauthorized, "Incorrect email or password");

        var ex = await Assert.ThrowsAsync<ImmichException>(
            () => ImmichConnector.CreateApiKeyAsync(Client(), "ja@example.com", Password, "PC", null, _log, TestContext.Current.CancellationToken));

        Assert.Equal(ImmichErrorKind.InvalidCredentials, ex.Kind);
        Assert.DoesNotContain(Password, ex.ToString(), StringComparison.Ordinal);
        Assert.All(_log.Lines, l => Assert.DoesNotContain(Password, l, StringComparison.Ordinal));
        Assert.DoesNotContain(_server.Requests, r => r.Key == "POST api-keys");
    }

    [Fact]
    public async Task CON5_OldServer_IsRejectedWithVersion()
    {
        _server.Json("GET server/version", """{"major":1,"minor":132,"patch":3}""");

        var ex = await Assert.ThrowsAsync<ImmichException>(() => ImmichConnector.CheckServerAsync(Client(), TestContext.Current.CancellationToken));

        Assert.Equal(ImmichErrorKind.UnsupportedVersion, ex.Kind);
        Assert.Equal(new ImmichServerVersion(1, 132, 3), ex.ServerVersion);
    }

    [Fact]
    public async Task CON4_KeyWithAllPermissions_IsAccepted()
    {
        _server.Json("GET api-keys/me", """{"name":"x","permissions":["all"]}""");

        var connection = await ImmichConnector.ValidateAsync(Client("key-123456"), TestContext.Current.CancellationToken);

        Assert.Equal(new ImmichServerVersion(3, 4, 2), connection.Version);
    }

    [Fact]
    public async Task CON4_KeyMissingPermission_NamesWhatToAdd()
    {
        _server.Json("GET api-keys/me", """{"name":"x","permissions":["album.read"]}""");

        var ex = await Assert.ThrowsAsync<ImmichException>(() => ImmichConnector.ValidateAsync(Client("key-123456"), TestContext.Current.CancellationToken));

        Assert.Equal(ImmichErrorKind.MissingPermission, ex.Kind);
        Assert.Equal(["asset.read", "asset.view"], ex.MissingPermissions);
    }

    [Fact]
    public async Task CON4_InvalidKey_IsReported()
    {
        _server.Error("GET api-keys/me", HttpStatusCode.Unauthorized, "Invalid API key");

        var ex = await Assert.ThrowsAsync<ImmichException>(() => ImmichConnector.ValidateAsync(Client("key-123456"), TestContext.Current.CancellationToken));

        Assert.Equal(ImmichErrorKind.InvalidApiKey, ex.Kind);
    }
}
