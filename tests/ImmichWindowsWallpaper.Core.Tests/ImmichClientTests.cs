using System.Net;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Tests.Support;

namespace ImmichWindowsWallpaper.Core.Tests;

public sealed class ImmichClientTests : IDisposable
{
    private const string ApiKey = "test-api-key-123456";
    private readonly FakeImmichServer _server = new();
    private readonly HttpClient _http;

    public ImmichClientTests()
    {
        _http = _server.CreateClient();
    }

    public static string Id(int n) => $"00000000-0000-4000-8000-{n:D12}";

    public void Dispose()
    {
        _http.Dispose();
        _server.Dispose();
    }

    private ImmichClient Client(string? apiKey = ApiKey) => new(_http, new Uri(FakeImmichServer.BaseUrl), apiKey);

    [Theory]
    [InlineData("photos.example.com", "https://photos.example.com/")]
    [InlineData("  https://photos.example.com/  ", "https://photos.example.com/")]
    [InlineData("http://192.168.1.10:2283", "http://192.168.1.10:2283/")]
    [InlineData("http://192.168.1.10:2283/api", "http://192.168.1.10:2283/")]
    [InlineData("https://example.com/immich/api/", "https://example.com/immich/")]
    [InlineData("HTTPS://Photos.Example.com:443", "https://photos.example.com/")]
    public void CON4_ServerUrl_IsNormalized(string input, string expected)
    {
        Assert.Equal(expected, ImmichClient.NormalizeServerUrl(input).AbsoluteUri);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ftp://example.com")]
    [InlineData("https://user:pass@example.com")]
    [InlineData("https://example.com/?x=1")]
    [InlineData("http://")]
    public void CON4_InvalidServerUrl_IsReportedAsInvalidAddress(string input)
    {
        var ex = Assert.Throws<ImmichException>(() => ImmichClient.NormalizeServerUrl(input));
        Assert.Equal(ImmichErrorKind.InvalidAddress, ex.Kind);
    }

    [Fact]
    public async Task CON5_Version_IsRead_ForV3AndV2Shapes()
    {
        Assert.Equal(new ImmichServerVersion(3, 4, 2), await Client().GetVersionAsync(TestContext.Current.CancellationToken));

        _server.Json("GET server/version", """{"major":2,"minor":4,"patch":1}""");
        var v2 = await Client().GetVersionAsync(TestContext.Current.CancellationToken);
        Assert.Equal(new ImmichServerVersion(2, 4, 1), v2);
        Assert.True(v2.IsSupported);
        Assert.False(new ImmichServerVersion(1, 133, 0).IsSupported);
    }

    [Fact]
    public async Task CON4_SomethingElseAtAddress_IsReportedAsNotImmich()
    {
        _server.Route("GET server/ping", _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>router</html>", null, "text/html") });

        var ex = await Assert.ThrowsAsync<ImmichException>(() => Client().PingAsync(TestContext.Current.CancellationToken));
        Assert.Equal(ImmichErrorKind.NotImmich, ex.Kind);
    }

    [Fact]
    public async Task CON4_WrongPassword_IsReportedAsInvalidCredentials()
    {
        _server.Error("POST auth/login", HttpStatusCode.Unauthorized, "Incorrect email or password");

        var ex = await Assert.ThrowsAsync<ImmichException>(() => Client(null).LoginAsync("a@b.c", "wrong-password", TestContext.Current.CancellationToken));
        Assert.Equal(ImmichErrorKind.InvalidCredentials, ex.Kind);
        Assert.DoesNotContain("wrong-password", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CON4_MissingPermission_IsNamed()
    {
        _server.Error("GET timeline/buckets?albumId=" + Id(1), HttpStatusCode.Forbidden, "Missing required permission: asset.read");

        var ex = await Assert.ThrowsAsync<ImmichException>(
            () => Client().GetTimeBucketsAsync(ImmichPhotoScope.Album(Id(1)), TestContext.Current.CancellationToken));
        Assert.Equal(ImmichErrorKind.MissingPermission, ex.Kind);
        Assert.Equal(["asset.read"], ex.MissingPermissions);
    }

    [Fact]
    public async Task InvalidApiKey_IsReported()
    {
        _server.Error("GET albums", HttpStatusCode.Unauthorized, "Invalid API key");

        var ex = await Assert.ThrowsAsync<ImmichException>(() => Client().GetAlbumsAsync(TestContext.Current.CancellationToken));
        Assert.Equal(ImmichErrorKind.InvalidApiKey, ex.Kind);
    }

    [Fact]
    public async Task CON7_ApiKey_IsSentOnlyInHeader_NeverInUrl()
    {
        _server.Json("GET albums", "[]");
        _server.Json("GET albums?shared=true", "[]");

        await Client().GetAlbumsAsync(TestContext.Current.CancellationToken);

        Assert.All(_server.Requests.Where(r => r.Key.Contains("albums", StringComparison.Ordinal)), r =>
        {
            Assert.Equal(ApiKey, r.Headers["x-api-key"]);
            Assert.DoesNotContain(ApiKey, r.Key, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task NET5_PingAndVersion_AreSentWithoutApiKey()
    {
        await Client().PingAsync(TestContext.Current.CancellationToken);
        await Client().GetVersionAsync(TestContext.Current.CancellationToken);

        Assert.All(_server.Requests, r => Assert.False(r.Headers.ContainsKey("x-api-key")));
    }

    [Fact]
    public async Task ALB1_Albums_OwnedAndShared_AreMerged_ForV2AndV3()
    {
        // v2: bez parametrów tylko własne, z shared=true udostępnione (także własne udostępnione); v3: zawsze wszystkie.
        _server.Json("GET albums", $$$"""[{"id":"{{{Id(1)}}}","albumName":"Wakacje","assetCount":10,"shared":true,"owner":{"name":"Ja"},"albumThumbnailAssetId":"{{{Id(9)}}}"}]""");
        _server.Json(
            "GET albums?shared=true",
            $$$"""
            [{"id":"{{{Id(1)}}}","albumName":"Wakacje","assetCount":10,"shared":true,"owner":{"name":"Ja"},"albumThumbnailAssetId":"{{{Id(9)}}}"},
             {"id":"{{{Id(2)}}}","albumName":"Ania","assetCount":3,"shared":true,"albumUsers":[{"user":{"name":"Ania"}},{"user":{"name":"Ja"}}]},
             {"id":"not-a-uuid","albumName":"Zły","assetCount":1,"shared":true}]
            """);

        var albums = await Client().GetAlbumsAsync(TestContext.Current.CancellationToken);

        Assert.Equal([Id(2), Id(1)], albums.Select(a => a.Id));
        Assert.Equal("Ania", albums[0].OwnerName);
        Assert.Equal(10, albums[1].AssetCount);
        Assert.Null(albums[0].CoverAssetId);
        Assert.Equal(Id(9), albums[1].CoverAssetId);
    }

    [Fact]
    public async Task ALB1_SmallThumbnail_IsRequestedWithThumbnailSize()
    {
        _server.Route($"GET assets/{Id(9)}/thumbnail?size=thumbnail", _ => FakeImmichServer.Image([1, 2, 3], "image/webp"));
        using var destination = new MemoryStream();

        await Client().DownloadSmallThumbnailAsync(Id(9), destination, TestContext.Current.CancellationToken);

        Assert.Equal([1, 2, 3], destination.ToArray());
    }

    [Fact]
    public async Task ALB2_OnlyImages_WithoutTrashHiddenAndLocked()
    {
        _server.Timeline(
            Id(100),
            (Id(1), true, false, "timeline"),
            (Id(2), false, false, "timeline"),
            (Id(3), true, true, "timeline"),
            (Id(4), true, false, "hidden"),
            (Id(5), true, false, "locked"),
            (Id(6), true, false, "archive"),
            ("../../etc", true, false, "timeline"));
        var client = Client();
        var scope = ImmichPhotoScope.Album(Id(100));

        var buckets = await client.GetTimeBucketsAsync(scope, TestContext.Current.CancellationToken);
        var ids = await client.GetImageIdsAsync(scope, buckets.Single(), TestContext.Current.CancellationToken);

        Assert.Equal([Id(1), Id(6)], ids);
    }

    [Fact]
    public async Task Favorites_UseFavoriteFilter_InsteadOfAlbum()
    {
        _server.Timeline(null, (Id(7), true, false, "timeline"));
        var client = Client();

        var buckets = await client.GetTimeBucketsAsync(ImmichPhotoScope.Favorites, TestContext.Current.CancellationToken);
        var ids = await client.GetImageIdsAsync(ImmichPhotoScope.Favorites, buckets.Single(), TestContext.Current.CancellationToken);

        Assert.Equal([Id(7)], ids);
        Assert.Contains(_server.Requests, r => r.Key == "GET timeline/buckets?isFavorite=true");
    }

    [Fact]
    public async Task ALB4_AlbumNoLongerShared_IsReportedAsNotFound()
    {
        _server.Error("GET timeline/buckets?albumId=" + Id(9), HttpStatusCode.BadRequest, "Not found or no album.read access");

        var ex = await Assert.ThrowsAsync<ImmichException>(
            () => Client().GetTimeBucketsAsync(ImmichPhotoScope.Album(Id(9)), TestContext.Current.CancellationToken));
        Assert.Equal(ImmichErrorKind.NotFound, ex.Kind);
    }

    [Fact]
    public async Task DL1_High_DownloadsFullSize_WhenServerGeneratesIt()
    {
        var full = TestImages.Jpeg(1, 4000);
        _server.Route($"GET assets/{Id(1)}/thumbnail?size=fullsize", _ => FakeImmichServer.Image(full));
        using var output = new MemoryStream();

        var size = await Client().DownloadImageAsync(Id(1), ImmichImageSize.FullSize, output, TestContext.Current.CancellationToken);

        Assert.Equal(ImmichImageSize.FullSize, size);
        Assert.Equal(full, output.ToArray());
    }

    [Fact]
    public async Task DL1_High_FallsBackToPreview_WhenServerRedirectsToOriginal()
    {
        var preview = TestImages.Jpeg(2, 1000);
        _server.Route($"GET assets/{Id(1)}/thumbnail?size=fullsize", _ => FakeImmichServer.Redirect("original?"));
        _server.Route($"GET assets/{Id(1)}/thumbnail?size=preview", _ => FakeImmichServer.Image(preview));
        using var output = new MemoryStream();

        var size = await Client().DownloadImageAsync(Id(1), ImmichImageSize.FullSize, output, TestContext.Current.CancellationToken);

        Assert.Equal(ImmichImageSize.Preview, size);
        Assert.Equal(preview, output.ToArray());
        Assert.DoesNotContain(_server.Requests, r => r.Key.Contains("original", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DL1_Standard_DownloadsPreviewOnly()
    {
        _server.Route($"GET assets/{Id(1)}/thumbnail?size=preview", _ => FakeImmichServer.Image(TestImages.Jpeg(3)));
        using var output = new MemoryStream();

        await Client().DownloadImageAsync(Id(1), ImmichImageSize.Preview, output, TestContext.Current.CancellationToken);

        Assert.DoesNotContain(_server.Requests, r => r.Key.Contains("fullsize", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PreviewNotGeneratedYet_IsNotFound()
    {
        using var output = new MemoryStream();

        var ex = await Assert.ThrowsAsync<ImmichException>(
            () => Client().DownloadImageAsync(Id(1), ImmichImageSize.Preview, output, TestContext.Current.CancellationToken));
        Assert.Equal(ImmichErrorKind.NotFound, ex.Kind);
    }

    [Fact]
    public async Task ServerError_IsTransient()
    {
        _server.Error("GET albums", HttpStatusCode.ServiceUnavailable, "busy");

        var ex = await Assert.ThrowsAsync<ImmichException>(() => Client().GetAlbumsAsync(TestContext.Current.CancellationToken));
        Assert.Equal(ImmichErrorKind.ServerError, ex.Kind);
        Assert.True(ex.IsTransient);
    }

    [Fact]
    public async Task NetworkFailure_IsReportedAsUnreachable()
    {
        _server.Route("GET server/ping", _ => throw new HttpRequestException(HttpRequestError.NameResolutionError, "No such host"));

        var ex = await Assert.ThrowsAsync<ImmichException>(() => Client().PingAsync(TestContext.Current.CancellationToken));
        Assert.Equal(ImmichErrorKind.Unreachable, ex.Kind);
        Assert.Contains("host name not found", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task V2ValidationErrorArray_IsReadable()
    {
        _server.Json("POST auth/login", """{"message":["email must be an email"],"error":"Bad Request","statusCode":400}""", HttpStatusCode.BadRequest);

        var ex = await Assert.ThrowsAsync<ImmichException>(() => Client(null).LoginAsync("x", "y", TestContext.Current.CancellationToken));
        Assert.Equal(ImmichErrorKind.InvalidCredentials, ex.Kind);
        Assert.Contains("email must be an email", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidAssetId_IsRejected_BeforeAnyRequest()
    {
        using var output = new MemoryStream();
        await Assert.ThrowsAsync<ArgumentException>(
            () => Client().DownloadImageAsync("../secret", ImmichImageSize.Preview, output, TestContext.Current.CancellationToken));
        Assert.Empty(_server.Requests);
    }

    [Fact]
    public void CON2_ApiKeysPage_OpensApiKeySection()
    {
        Assert.Equal(
            "https://photos.example.com/user-settings?isOpen=api-keys",
            ImmichConnector.GetApiKeysPage(new Uri("https://photos.example.com/")).AbsoluteUri);
    }
}
