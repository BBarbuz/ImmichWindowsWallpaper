using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace ImmichWindowsWallpaper.Core.Tests.Support;

/// <summary>Udawany serwer Immich: odpowiedzi według metody i ścieżki z zapytaniem (bez <c>/api/</c>).</summary>
public sealed class FakeImmichServer : HttpMessageHandler
{
    public const string BaseUrl = "https://immich.test/";

    private readonly ConcurrentDictionary<string, Func<HttpRequestMessage, HttpResponseMessage>> _routes = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<RecordedRequest> _requests = new();

    public FakeImmichServer()
    {
        Json("GET server/ping", """{"res":"pong"}""");
        Json("GET server/version", """{"major":3,"minor":4,"patch":2,"prerelease":null,"featureLevel":2}""");
    }

    public IReadOnlyList<RecordedRequest> Requests => [.. _requests];

    public HttpClient CreateClient() => new(this, disposeHandler: false);

    public static HttpResponseMessage JsonResponse(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Image(byte[] bytes, string contentType = "image/jpeg") =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) { Headers = { ContentType = new(contentType) } } };

    public static HttpResponseMessage Redirect(string location) =>
        new(HttpStatusCode.Found) { Headers = { Location = new Uri(location, UriKind.RelativeOrAbsolute) }, Content = new StringContent("Found.") };

    public void Route(string key, Func<HttpRequestMessage, HttpResponseMessage> responder) => _routes[key] = responder;

    public void Json(string key, string json, HttpStatusCode status = HttpStatusCode.OK) => Route(key, _ => JsonResponse(json, status));

    public void Error(string key, HttpStatusCode status, string message) =>
        Json(key, $$"""{"message":"{{message}}","error":"x","statusCode":{{(int)status}}}""", status);

    /// <summary>Album (albo ulubione, gdy <paramref name="albumId"/> jest null) z jednym miesiącem i podanymi kolumnami.</summary>
    public void Timeline(string? albumId, params (string Id, bool IsImage, bool IsTrashed, string Visibility)[] assets)
    {
        var scope = albumId is null ? "isFavorite=true" : "albumId=" + albumId;
        Json($"GET timeline/buckets?{scope}", assets.Length == 0 ? "[]" : $$"""[{"timeBucket":"2026-12-01","count":{{assets.Length}}}]""");
        Json(
            $"GET timeline/bucket?{scope}&timeBucket=2026-12-01",
            $$"""
            {"id":[{{string.Join(',', assets.Select(a => $"\"{a.Id}\""))}}],
             "isImage":[{{string.Join(',', assets.Select(a => a.IsImage ? "true" : "false"))}}],
             "isTrashed":[{{string.Join(',', assets.Select(a => a.IsTrashed ? "true" : "false"))}}],
             "visibility":[{{string.Join(',', assets.Select(a => $"\"{a.Visibility}\""))}}],
             "isFavorite":[], "ownerId":[], "ratio":[]}
            """);
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        var path = uri.AbsolutePath.StartsWith("/api/", StringComparison.Ordinal) ? uri.AbsolutePath[5..] : uri.AbsolutePath;
        var key = $"{request.Method.Method} {path}{uri.Query}";
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        _requests.Enqueue(new RecordedRequest(key, request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase), body));

        if (_routes.TryGetValue(key, out var responder))
        {
            return responder(request);
        }

        return JsonResponse("""{"message":"Not found"}""", HttpStatusCode.NotFound);
    }

    public sealed record RecordedRequest(string Key, IReadOnlyDictionary<string, string> Headers, string? Body);
}
