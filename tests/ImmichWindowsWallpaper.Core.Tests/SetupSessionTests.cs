using System.Net;
using ImmichWindowsWallpaper.Core.Cache;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Setup;
using ImmichWindowsWallpaper.Core.Tests.Support;

namespace ImmichWindowsWallpaper.Core.Tests;

/// <summary>Kreator pierwszego uruchomienia: logika kroków bez UI.</summary>
public sealed class SetupSessionTests : IDisposable
{
    private const string Key = "user-api-key-123";
    private const string Password = "pass-word-1";
    private static readonly string Album1 = Id(1);
    private static readonly string Album2 = Id(2);
    private static readonly string Cover = Id(9);

    private readonly FakeImmichServer _server = new();
    private readonly HttpClient _http;
    private readonly ListLog _log = new();
    private readonly SecretMasker _masker = new();
    private readonly ApiKeyVault _vault;
    private readonly TempDirectory _dir = new();

    public SetupSessionTests()
    {
        _http = _server.CreateClient();
        _vault = new ApiKeyVault(new XorProtector(), _masker);
        _server.Json("GET api-keys/me", """{"name":"x","permissions":["album.read","asset.read","asset.view"]}""");
        var albums = $$$"""
            [{"id":"{{{Album1}}}","albumName":"Wakacje","assetCount":10,"shared":false,"albumThumbnailAssetId":"{{{Cover}}}"},
             {"id":"{{{Album2}}}","albumName":"Dom","assetCount":3,"shared":false}]
            """;
        _server.Json("GET albums", albums);
        _server.Json("GET albums?shared=true", "[]");
        _server.Json("POST auth/login", """{"accessToken":"session-token-1","userId":"u1","name":"Ja"}""", HttpStatusCode.Created);
        _server.Json("POST api-keys", $$$"""{"secret":"{{{Key}}}","apiKey":{"id":"k1","name":"x","permissions":[]}}""", HttpStatusCode.Created);
        _server.Json("POST auth/logout", """{"successful":true}""");
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _http.Dispose();
        _server.Dispose();
        _dir.Dispose();
    }

    [Fact]
    public async Task Wizard_FullPath_WithPassword_BuildsSettings_WithoutPassword()
    {
        var session = Session();

        var version = await session.CheckServerAsync("immich.test", Token);
        Assert.Equal(new ImmichServerVersion(3, 4, 2), version);
        Assert.Equal(SetupStep.SignIn, session.Step);

        await session.SignInAsync(" ja@example.com ", Password, Token);
        Assert.Equal(SetupStep.Albums, session.Step);
        Assert.Equal(["Dom", "Wakacje"], session.Albums.Select(a => a.Name));
        Assert.Equal(Cover, session.Albums.Single(a => a.Id == Album1).CoverAssetId);

        session.SetAlbumSelected(Album1, selected: true);
        session.ConfirmAlbums();
        session.IntervalMinutes = 60;
        session.Fit = WallpaperFit.Fit;
        session.ConfirmDisplay();

        var settings = session.BuildSettings(_vault, []);

        Assert.Equal("https://immich.test/", Assert.Single(settings.ServerAddresses).Url);
        Assert.Equal([Album1], settings.AlbumIds);
        Assert.False(settings.IncludeFavorites);
        Assert.Equal(60, settings.IntervalMinutes);
        Assert.Equal(WallpaperFit.Fit, settings.Fit);
        Assert.Equal(Key, _vault.ReadApiKey(settings));
        Assert.DoesNotContain(Password, System.Text.Json.JsonSerializer.Serialize(settings, CoreJsonContext.Default.AppSettings), StringComparison.Ordinal);
        Assert.DoesNotContain(_log.Lines, l => l.Contains(Password, StringComparison.Ordinal) || l.Contains(Key, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Wizard_WithApiKey_ValidatesPermissions()
    {
        _server.Json("GET api-keys/me", """{"name":"x","permissions":["album.read"]}""");
        var session = Session();
        await session.CheckServerAsync("https://immich.test", Token);

        var ex = await Assert.ThrowsAsync<ImmichException>(() => session.UseApiKeyAsync(Key, Token));

        Assert.Equal(ImmichErrorKind.MissingPermission, ex.Kind);
        Assert.False(session.IsSignedIn);
        Assert.Equal(SetupStep.SignIn, session.Step);
    }

    [Fact]
    public async Task Wizard_OldServer_IsRejectedInStepOne()
    {
        _server.Json("GET server/version", """{"major":1,"minor":132,"patch":3}""");
        var session = Session();

        var ex = await Assert.ThrowsAsync<ImmichException>(() => session.CheckServerAsync("immich.test", Token));

        Assert.Equal(ImmichErrorKind.UnsupportedVersion, ex.Kind);
        Assert.Equal(SetupStep.Server, session.Step);
    }

    [Fact]
    public async Task Wizard_InvalidAddress_Throws()
    {
        var ex = await Assert.ThrowsAsync<ImmichException>(() => Session().CheckServerAsync("   ", Token));

        Assert.Equal(ImmichErrorKind.InvalidAddress, ex.Kind);
    }

    [Fact]
    public async Task Wizard_AlbumsStep_RequiresSelection_FavoritesAreEnough()
    {
        var session = await SignedInAsync();

        Assert.Throws<InvalidOperationException>(session.ConfirmAlbums);
        session.IncludeFavorites = true;
        session.ConfirmAlbums();

        Assert.Equal(SetupStep.Display, session.Step);
    }

    [Fact]
    public async Task Wizard_UnknownAlbumId_IsIgnored()
    {
        var session = await SignedInAsync();

        session.SetAlbumSelected(Id(77), selected: true);

        Assert.Empty(session.SelectedAlbumIds);
    }

    [Fact]
    public async Task Wizard_DisplayStepSkipped_KeepsDefaults()
    {
        var session = await SignedInAsync();
        session.SetAlbumSelected(Album2, selected: true);
        session.ConfirmAlbums();
        session.ConfirmDisplay();

        var settings = session.BuildSettings(_vault, []);

        Assert.Equal(AppSettings.DefaultIntervalMinutes, settings.IntervalMinutes);
        Assert.Equal(WallpaperFit.Fill, settings.Fit);
    }

    [Fact]
    public async Task Wizard_BackFromDone_AllowsFinishingAgain()
    {
        var session = await SignedInAsync();
        session.IncludeFavorites = true;
        session.ConfirmAlbums();
        session.ConfirmDisplay();

        session.Back();
        session.ConfirmDisplay();

        Assert.Equal(SetupStep.Done, session.Step);
    }

    [Fact]
    public async Task Wizard_NotFinished_CannotBuildSettings()
    {
        var session = await SignedInAsync();

        Assert.Throws<InvalidOperationException>(() => session.BuildSettings(_vault, []));
    }

    [Fact]
    public async Task Wizard_ChangingServer_ClearsSignInAndSelection()
    {
        var session = await SignedInAsync();
        session.SetAlbumSelected(Album1, selected: true);
        session.Back();
        session.Back();

        await session.CheckServerAsync("https://immich.test:8443", Token);

        Assert.False(session.IsSignedIn);
        Assert.Empty(session.SelectedAlbumIds);
        Assert.Empty(session.Albums);
    }

    [Fact]
    public async Task Wizard_GoingBackToSameServer_KeepsSignIn()
    {
        var session = await SignedInAsync();
        session.SetAlbumSelected(Album1, selected: true);
        session.Back();
        session.Back();

        await session.CheckServerAsync("immich.test", Token);

        Assert.True(session.IsSignedIn);
        Assert.Equal([Album1], session.SelectedAlbumIds);
    }

    [Fact]
    public async Task Wizard_RerunForSavedServer_KeepsAddressListAndSelection()
    {
        var home = new ServerAddress("Dom", "http://192.168.1.10:2283", [new NetworkFingerprint("Dom", "aa-bb-cc-dd-ee-ff")]);
        var current = new AppSettings
        {
            ServerAddresses = [home, new ServerAddress("Internet", "https://immich.test")],
            AlbumIds = [Album2],
            IncludeFavorites = true,
            IntervalMinutes = 15,
        };
        var session = Session(current);
        await session.CheckServerAsync("immich.test", Token);
        await session.UseApiKeyAsync(Key, Token);

        Assert.Equal([Album2], session.SelectedAlbumIds);
        Assert.True(session.IncludeFavorites);
        Assert.Equal(15, session.IntervalMinutes);

        session.ConfirmAlbums();
        session.ConfirmDisplay();
        var settings = session.BuildSettings(_vault, []);

        Assert.Equal(2, settings.ServerAddresses.Count);
        Assert.Equal("Dom", settings.ServerAddresses[0].Name);
    }

    [Fact]
    public async Task Wizard_ReplacesLocalFolderSource()
    {
        var session = Session(new AppSettings { LocalFolderPath = @"C:\Zdjęcia" });
        await session.CheckServerAsync("immich.test", Token);
        await session.UseApiKeyAsync(Key, Token);
        session.IncludeFavorites = true;
        session.ConfirmAlbums();
        session.ConfirmDisplay();

        Assert.Null(session.BuildSettings(_vault, []).LocalFolderPath);
    }

    [Fact]
    public async Task ALB1_Cover_JpegThumbnail_IsSavedAsIs()
    {
        var jpeg = TestImages.Jpeg(5);
        _server.Route($"GET assets/{Cover}/thumbnail?size=thumbnail", _ => FakeImmichServer.Image(jpeg));
        var store = new AlbumCoverStore(_dir.Combine("covers"), new FakeConverter(false), _log);
        var session = await SignedInAsync();

        var path = await store.GetAsync(session.CreateSignedInClient(), session.Albums.Single(a => a.Id == Album1), Token);

        Assert.Equal(_dir.Combine("covers", Cover + ".jpg"), path);
        Assert.Equal(jpeg, await File.ReadAllBytesAsync(path!, Token));
        Assert.Single(Directory.GetFiles(_dir.Combine("covers")));
    }

    [Fact]
    public async Task ALB1_Cover_Webp_IsConverted()
    {
        _server.Route($"GET assets/{Cover}/thumbnail?size=thumbnail", _ => FakeImmichServer.Image(Webp(), "image/webp"));
        var converter = new FakeConverter(true);
        var store = new AlbumCoverStore(_dir.Combine("covers"), converter, _log);
        var session = await SignedInAsync();

        var path = await store.GetAsync(session.CreateSignedInClient(), session.Albums.Single(a => a.Id == Album1), Token);

        Assert.Equal(_dir.Combine("covers", Cover + ".jpg"), path);
        Assert.Equal(1, converter.Calls);
        Assert.Single(Directory.GetFiles(_dir.Combine("covers")));
    }

    [Fact]
    public async Task ALB1_Cover_WebpWithoutCodec_FallsBackToPreview()
    {
        var preview = TestImages.Jpeg(7);
        _server.Route($"GET assets/{Cover}/thumbnail?size=thumbnail", _ => FakeImmichServer.Image(Webp(), "image/webp"));
        _server.Route($"GET assets/{Cover}/thumbnail?size=preview", _ => FakeImmichServer.Image(preview));
        var store = new AlbumCoverStore(_dir.Combine("covers"), new FakeConverter(false), _log);
        var session = await SignedInAsync();

        var path = await store.GetAsync(session.CreateSignedInClient(), session.Albums.Single(a => a.Id == Album1), Token);

        Assert.Equal(preview, await File.ReadAllBytesAsync(path!, Token));
    }

    [Fact]
    public async Task ALB1_Cover_SecondRequest_UsesFileOnDisk()
    {
        _server.Route($"GET assets/{Cover}/thumbnail?size=thumbnail", _ => FakeImmichServer.Image(TestImages.Jpeg(1)));
        var store = new AlbumCoverStore(_dir.Combine("covers"), new FakeConverter(false), _log);
        var session = await SignedInAsync();
        var album = session.Albums.Single(a => a.Id == Album1);

        await store.GetAsync(session.CreateSignedInClient(), album, Token);
        await store.GetAsync(session.CreateSignedInClient(), album, Token);

        Assert.Single(_server.Requests, r => r.Key.Contains("thumbnail", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ALB1_Cover_EmptyAlbumOrServerError_ReturnsNull()
    {
        _server.Error($"GET assets/{Cover}/thumbnail?size=thumbnail", HttpStatusCode.InternalServerError, "boom");
        var store = new AlbumCoverStore(_dir.Combine("covers"), new FakeConverter(false), _log);
        var session = await SignedInAsync();

        Assert.Null(await store.GetAsync(session.CreateSignedInClient(), session.Albums.Single(a => a.Id == Album2), Token));
        Assert.Null(await store.GetAsync(session.CreateSignedInClient(), session.Albums.Single(a => a.Id == Album1), Token));
        Assert.Empty(Directory.GetFiles(_dir.Combine("covers")));
    }

    private static string Id(int n) => $"00000000-0000-4000-8000-{n:D12}";

    private static byte[] Webp() => [.. "RIFF"u8, 30, 0, 0, 0, .. "WEBPVP8 "u8, .. new byte[22]];

    private SetupSession Session(AppSettings? current = null) =>
        new((url, key) => new ImmichClient(_http, url, key), _masker, _log, "DOM-PC", current ?? new AppSettings());

    private async Task<SetupSession> SignedInAsync()
    {
        var session = Session();
        await session.CheckServerAsync("immich.test", Token);
        await session.UseApiKeyAsync(Key, Token);
        return session;
    }

    private sealed class FakeConverter(bool succeed) : IImageConverter
    {
        public int Calls { get; private set; }

        public bool TryConvertToJpeg(string sourcePath, string destinationPath)
        {
            Calls++;
            if (succeed)
            {
                File.WriteAllBytes(destinationPath, TestImages.Jpeg(3));
            }

            return succeed;
        }
    }
}
