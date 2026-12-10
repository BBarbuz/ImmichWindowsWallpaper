using System.Net;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace ImmichWindowsWallpaper.Core.Tests;

public sealed class ImmichPhotoSourceTests : IDisposable
{
    private readonly FakeImmichServer _server = new();
    private readonly HttpClient _http;
    private readonly ListLog _log = new();

    public ImmichPhotoSourceTests()
    {
        _http = _server.CreateClient();
    }

    private static string Id(int n) => ImmichClientTests.Id(n);

    public void Dispose()
    {
        _http.Dispose();
        _server.Dispose();
    }

    private ImmichPhotoSource Source(
        IReadOnlyList<ImmichPhotoScope> scopes,
        ImmichImageSize size = ImmichImageSize.Preview,
        TimeProvider? time = null,
        IReadOnlyList<TimeSpan>? retry = null) =>
        new(
            new ImmichClient(_http, new Uri(FakeImmichServer.BaseUrl), "key-123456"),
            scopes,
            () => size,
            _log,
            time ?? TimeProvider.System,
            retry ?? []);

    [Fact]
    public async Task ALB1_ALB2_AlbumsAndFavorites_AreMergedWithoutDuplicates()
    {
        _server.Timeline(Id(100), (Id(1), true, false, "timeline"), (Id(2), true, false, "archive"), (Id(3), false, false, "timeline"));
        _server.Timeline(Id(200), (Id(2), true, false, "timeline"), (Id(4), true, false, "timeline"));
        _server.Timeline(null, (Id(1), true, false, "timeline"), (Id(5), true, false, "timeline"));

        var items = await Source([ImmichPhotoScope.Album(Id(100)), ImmichPhotoScope.Album(Id(200)), ImmichPhotoScope.Favorites])
            .ListAsync(TestContext.Current.CancellationToken);

        Assert.Equal([Id(1), Id(2), Id(4), Id(5)], items.Select(i => i.Id));
        Assert.All(items, i => Assert.Equal(i.Id, i.SourceRef));
    }

    [Fact]
    public async Task ALB2_LargeAlbum_IsListedMonthByMonth()
    {
        var months = Enumerable.Range(1, 24).Select(m => $"20{24 + ((m - 1) / 12)}-{((m - 1) % 12) + 1:D2}-01").ToArray();
        _server.Json($"GET timeline/buckets?albumId={Id(100)}", "[" + string.Join(',', months.Select(m => $$"""{"timeBucket":"{{m}}","count":1000}""")) + "]");
        for (var m = 0; m < months.Length; m++)
        {
            var ids = Enumerable.Range(0, 1000).Select(i => $"\"{Id((m * 1000) + i)}\"");
            var trues = string.Join(',', Enumerable.Repeat("true", 1000));
            var falses = string.Join(',', Enumerable.Repeat("false", 1000));
            var vis = string.Join(',', Enumerable.Repeat("\"timeline\"", 1000));
            _server.Json(
                $"GET timeline/bucket?albumId={Id(100)}&timeBucket={months[m]}",
                $$"""{"id":[{{string.Join(',', ids)}}],"isImage":[{{trues}}],"isTrashed":[{{falses}}],"visibility":[{{vis}}]}""");
        }

        var items = await Source([ImmichPhotoScope.Album(Id(100))]).ListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(24_000, items.Count);
        Assert.Equal(25, _server.Requests.Count(r => r.Key.StartsWith("GET timeline/", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ALB4_AlbumNoLongerAvailable_ContributesNoPhotos_OthersStay()
    {
        _server.Error($"GET timeline/buckets?albumId={Id(100)}", HttpStatusCode.BadRequest, "Not found or no album.read access");
        _server.Timeline(Id(200), (Id(4), true, false, "timeline"));

        var items = await Source([ImmichPhotoScope.Album(Id(100)), ImmichPhotoScope.Album(Id(200))]).ListAsync(TestContext.Current.CancellationToken);

        Assert.Equal([Id(4)], items.Select(i => i.Id));
        Assert.Contains(_log.Lines, l => l.Contains(Id(100), StringComparison.Ordinal) && l.StartsWith("Warning", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "Invalid API key")]
    [InlineData(HttpStatusCode.Forbidden, "Missing required permission: asset.read")]
    public async Task KeyProblem_MakesSourceUnavailable_SoCacheIsKept(HttpStatusCode status, string message)
    {
        _server.Error($"GET timeline/buckets?albumId={Id(100)}", status, message);

        await Assert.ThrowsAsync<PhotoSourceUnavailableException>(
            () => Source([ImmichPhotoScope.Album(Id(100))]).ListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CON5_UnsupportedServer_MakesSourceUnavailable()
    {
        _server.Json("GET server/version", """{"major":1,"minor":120,"patch":0}""");

        var ex = await Assert.ThrowsAsync<PhotoSourceUnavailableException>(
            () => Source([ImmichPhotoScope.Favorites]).ListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(ImmichErrorKind.UnsupportedVersion, Assert.IsType<ImmichException>(ex.InnerException).Kind);
    }

    [Fact]
    public async Task NET5_ServerNotResponding_NoKeyIsSent()
    {
        _server.Route("GET server/ping", _ => throw new HttpRequestException(HttpRequestError.ConnectionError, "refused"));

        await Assert.ThrowsAsync<PhotoSourceUnavailableException>(
            () => Source([ImmichPhotoScope.Favorites]).ListAsync(TestContext.Current.CancellationToken));
        Assert.DoesNotContain(_server.Requests, r => r.Headers.ContainsKey("x-api-key"));
    }

    [Fact]
    public async Task DL4_TransientError_IsRetriedWithGrowingDelay()
    {
        var time = new FakeTimeProvider(EngineHarness.T0);
        var calls = 0;
        _server.Route($"GET assets/{Id(1)}/thumbnail?size=preview", _ => ++calls < 3
            ? FakeImmichServer.JsonResponse("""{"message":"busy"}""", HttpStatusCode.ServiceUnavailable)
            : FakeImmichServer.Image(TestImages.Jpeg(1)));
        var source = Source([ImmichPhotoScope.Favorites], time: time, retry: [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10)]);
        using var output = new MemoryStream();

        var download = source.CopyToAsync(new PhotoSourceItem(Id(1), null, Id(1)), output, TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => calls == 1);
        time.Advance(TimeSpan.FromSeconds(1.9));
        Assert.Equal(1, calls);
        time.Advance(TimeSpan.FromSeconds(0.1));
        await WaitUntilAsync(() => calls == 2);
        time.Advance(TimeSpan.FromSeconds(9));
        Assert.Equal(2, calls);
        time.Advance(TimeSpan.FromSeconds(1));
        await download;

        Assert.Equal(3, calls);
        Assert.Equal(TestImages.Jpeg(1), output.ToArray());
    }

    [Fact]
    public async Task DL4_RetryAfterPartialDownload_StartsFileFromScratch()
    {
        var calls = 0;
        _server.Route($"GET assets/{Id(1)}/thumbnail?size=preview", _ => ++calls == 1
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new FailingStream(TestImages.Jpeg(9, 100))) }
            : FakeImmichServer.Image(TestImages.Jpeg(1)));
        var source = Source([ImmichPhotoScope.Favorites], retry: [TimeSpan.Zero]);
        using var output = new MemoryStream();

        await source.CopyToAsync(new PhotoSourceItem(Id(1), null, Id(1)), output, TestContext.Current.CancellationToken);

        Assert.Equal(TestImages.Jpeg(1), output.ToArray());
    }

    [Fact]
    public async Task ServerGoneDuringDownload_MakesSourceUnavailable()
    {
        _server.Route($"GET assets/{Id(1)}/thumbnail?size=preview", _ => throw new HttpRequestException(HttpRequestError.ConnectionError, "reset"));
        using var output = new MemoryStream();

        await Assert.ThrowsAsync<PhotoSourceUnavailableException>(
            () => Source([ImmichPhotoScope.Favorites]).CopyToAsync(new PhotoSourceItem(Id(1), null, Id(1)), output, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PreviewNotReady_FailsOnlyThatPhoto()
    {
        using var output = new MemoryStream();

        await Assert.ThrowsAsync<PhotoDownloadException>(
            () => Source([ImmichPhotoScope.Favorites]).CopyToAsync(new PhotoSourceItem(Id(1), null, Id(1)), output, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DL1_QualityIsReadForEachDownload()
    {
        var size = ImmichImageSize.Preview;
        _server.Route($"GET assets/{Id(1)}/thumbnail?size=preview", _ => FakeImmichServer.Image(TestImages.Jpeg(1)));
        _server.Route($"GET assets/{Id(1)}/thumbnail?size=fullsize", _ => FakeImmichServer.Image(TestImages.Jpeg(2)));
        var source = new ImmichPhotoSource(new ImmichClient(_http, new Uri(FakeImmichServer.BaseUrl), "key-123456"), [ImmichPhotoScope.Favorites], () => size, _log, TimeProvider.System, []);
        var item = new PhotoSourceItem(Id(1), null, Id(1));

        using (var first = new MemoryStream())
        {
            await source.CopyToAsync(item, first, TestContext.Current.CancellationToken);
            Assert.Equal(TestImages.Jpeg(1), first.ToArray());
        }

        size = ImmichImageSize.FullSize;
        using var second = new MemoryStream();
        await source.CopyToAsync(item, second, TestContext.Current.CancellationToken);
        Assert.Equal(TestImages.Jpeg(2), second.ToArray());
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(condition());
    }

    /// <summary>Zwraca część danych, a potem zrywa połączenie.</summary>
    private sealed class FailingStream(byte[] data) : MemoryStream(data)
    {
        public override int Read(byte[] buffer, int offset, int count) =>
            Position >= 50 ? throw new IOException("connection reset") : base.Read(buffer, offset, Math.Min(count, 50));

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Position >= 50 ? throw new IOException("connection reset") : base.ReadAsync(buffer[..Math.Min(buffer.Length, 50)], cancellationToken);
    }
}
