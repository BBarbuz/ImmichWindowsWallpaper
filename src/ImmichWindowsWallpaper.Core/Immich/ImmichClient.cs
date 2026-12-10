using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;

namespace ImmichWindowsWallpaper.Core.Immich;

/// <summary>
/// Typowany klient tylko dla endpointów, których aplikacja potrzebuje (M2). Endpointy i pola sprawdzone
/// w specyfikacji OpenAPI Immich v2.4.1 i v3.4.2. Klucz API idzie w nagłówku <c>x-api-key</c>,
/// nigdy w adresie, więc nie trafia do logów serwerów pośredniczących.
/// </summary>
public sealed partial class ImmichClient
{
    /// <summary>NET-4: limit dla <c>GET /api/server/ping</c>.</summary>
    public static readonly TimeSpan PingTimeout = TimeSpan.FromSeconds(3);

    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(2);

    /// <summary>Zabezpieczenie przed zapełnieniem dysku przez błędną odpowiedź.</summary>
    public const long MaxImageBytes = 200L * 1024 * 1024;

    private const string ApiKeyHeader = "x-api-key";
    private const int MaxErrorBodyBytes = 4096;

    private readonly HttpClient _http;
    private readonly string? _apiKey;
    private readonly CertificateTrust? _trust;
    private readonly TimeProvider _time;

    /// <param name="serverUrl">Adres po <see cref="NormalizeServerUrl"/>.</param>
    /// <param name="apiKey">Klucz API; bez niego działają tylko ping, wersja i logowanie.</param>
    /// <param name="trust">Ten sam obiekt, który weryfikuje certyfikaty w <paramref name="http"/> (CON-6).</param>
    public ImmichClient(HttpClient http, Uri serverUrl, string? apiKey = null, CertificateTrust? trust = null, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(serverUrl);
        _http = http ?? throw new ArgumentNullException(nameof(http));
        ServerUrl = serverUrl.AbsoluteUri.EndsWith('/') ? serverUrl : new Uri(serverUrl.AbsoluteUri + "/");
        _apiKey = string.IsNullOrEmpty(apiKey) ? null : apiKey;
        _trust = trust;
        _time = time ?? TimeProvider.System;
    }

    private enum Operation
    {
        Ping,
        Version,
        Login,
        Logout,
        CreateApiKey,
        ApiKeyInfo,
        Albums,
        Timeline,
        Download,
    }

    public Uri ServerUrl { get; }

    /// <summary><c>host:port</c>, klucz zaufanych certyfikatów (CON-6).</summary>
    public string Endpoint => CertificateTrust.GetEndpoint(ServerUrl);

    /// <summary>CON-6: przy HTTP klucz i hasło idą otwartym tekstem; UI ostrzega.</summary>
    public bool IsEncrypted => ServerUrl.Scheme == Uri.UriSchemeHttps;

    public bool HasApiKey => _apiKey is not null;

    /// <summary>
    /// Adres wpisany przez użytkownika do postaci bazowej: bez spacji, z protokołem (domyślnie https),
    /// bez końcowego <c>/api</c>, zakończony ukośnikiem. Zły adres: <see cref="ImmichErrorKind.InvalidAddress"/>.
    /// </summary>
    public static Uri NormalizeServerUrl(string? input)
    {
        var text = input?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            throw InvalidAddress("The server address is empty.");
        }

        if (!text.Contains("://", StringComparison.Ordinal))
        {
            text = "https://" + text;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrEmpty(uri.Host)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw InvalidAddress("The server address is not a valid http(s) address.");
        }

        var path = uri.AbsolutePath.TrimEnd('/');
        if (path.EndsWith("/api", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^4];
        }

        return new UriBuilder(uri.Scheme, uri.Host, uri.Port, path + "/").Uri;
    }

    public ImmichClient WithApiKey(string apiKey) => new(_http, ServerUrl, apiKey, _trust, _time);

    /// <summary>NET-4: <c>GET /api/server/ping</c> bez klucza, limit 3 s.</summary>
    public Task PingAsync(CancellationToken cancellationToken) =>
        ExecuteAsync(
            Operation.Ping,
            () => CreateRequest(HttpMethod.Get, "server/ping", auth: false),
            async (response, ct) =>
            {
                await EnsureSuccessAsync(response, Operation.Ping, ct).ConfigureAwait(false);
                var pong = await ReadJsonAsync(response, ImmichJsonContext.Default.ServerPingResponseDto, ct).ConfigureAwait(false);
                if (!string.Equals(pong?.Res, "pong", StringComparison.Ordinal))
                {
                    throw NotImmich();
                }

                return true;
            },
            PingTimeout,
            cancellationToken);

    /// <summary>CON-5: <c>GET /api/server/version</c> (bez klucza).</summary>
    public Task<ImmichServerVersion> GetVersionAsync(CancellationToken cancellationToken) =>
        ExecuteAsync(
            Operation.Version,
            () => CreateRequest(HttpMethod.Get, "server/version", auth: false),
            async (response, ct) =>
            {
                await EnsureSuccessAsync(response, Operation.Version, ct).ConfigureAwait(false);
                var version = await ReadJsonAsync(response, ImmichJsonContext.Default.ServerVersionResponseDto, ct).ConfigureAwait(false)
                    ?? throw NotImmich();
                return new ImmichServerVersion(version.Major, version.Minor, version.Patch);
            },
            RequestTimeout,
            cancellationToken);

    /// <summary>CON-1: <c>POST /api/auth/login</c>. Zwraca token sesji; hasło nie jest nigdzie zapisywane.</summary>
    public Task<string> LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrEmpty(password);
        return ExecuteAsync(
            Operation.Login,
            () =>
            {
                var request = CreateRequest(HttpMethod.Post, "auth/login", auth: false);
                request.Content = JsonContent.Create(new LoginRequestDto(email.Trim(), password), ImmichJsonContext.Default.LoginRequestDto);
                return request;
            },
            async (response, ct) =>
            {
                await EnsureSuccessAsync(response, Operation.Login, ct).ConfigureAwait(false);
                var login = await ReadJsonAsync(response, ImmichJsonContext.Default.LoginResponseDto, ct).ConfigureAwait(false);
                return string.IsNullOrEmpty(login?.AccessToken)
                    ? throw new ImmichException(ImmichErrorKind.UnexpectedResponse, "Login response has no access token.")
                    : login.AccessToken;
            },
            RequestTimeout,
            cancellationToken);
    }

    /// <summary>CON-1: <c>POST /api/auth/logout</c>, kończy sesję użytą do utworzenia klucza.</summary>
    public Task LogoutAsync(string accessToken, CancellationToken cancellationToken) =>
        ExecuteAsync(
            Operation.Logout,
            () => CreateRequest(HttpMethod.Post, "auth/logout", auth: false, bearer: accessToken),
            async (response, ct) =>
            {
                await EnsureSuccessAsync(response, Operation.Logout, ct).ConfigureAwait(false);
                return true;
            },
            RequestTimeout,
            cancellationToken);

    /// <summary>CON-1, CON-3: <c>POST /api/api-keys</c> z podanymi uprawnieniami. Zwraca sekret klucza (pokazywany tylko raz).</summary>
    public Task<string> CreateApiKeyAsync(string accessToken, string name, IReadOnlyList<string> permissions, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(accessToken);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(permissions);
        return ExecuteAsync(
            Operation.CreateApiKey,
            () =>
            {
                var request = CreateRequest(HttpMethod.Post, "api-keys", auth: false, bearer: accessToken);
                request.Content = JsonContent.Create(new ApiKeyCreateDto(name, permissions), ImmichJsonContext.Default.ApiKeyCreateDto);
                return request;
            },
            async (response, ct) =>
            {
                await EnsureSuccessAsync(response, Operation.CreateApiKey, ct).ConfigureAwait(false);
                var created = await ReadJsonAsync(response, ImmichJsonContext.Default.ApiKeyCreateResponseDto, ct).ConfigureAwait(false);
                return string.IsNullOrEmpty(created?.Secret)
                    ? throw new ImmichException(ImmichErrorKind.UnexpectedResponse, "API key response has no secret.")
                    : created.Secret;
            },
            RequestTimeout,
            cancellationToken);
    }

    /// <summary>CON-4: uprawnienia bieżącego klucza (<c>GET /api/api-keys/me</c>); null, gdy serwer nie zna tego endpointu.</summary>
    public Task<IReadOnlyList<string>?> GetApiKeyPermissionsAsync(CancellationToken cancellationToken) =>
        ExecuteAsync(
            Operation.ApiKeyInfo,
            () => CreateRequest(HttpMethod.Get, "api-keys/me", auth: true),
            async (response, ct) =>
            {
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return null;
                }

                await EnsureSuccessAsync(response, Operation.ApiKeyInfo, ct).ConfigureAwait(false);
                var key = await ReadJsonAsync(response, ImmichJsonContext.Default.ApiKeyResponseDto, ct).ConfigureAwait(false);
                return key?.Permissions ?? (IReadOnlyList<string>)[];
            },
            RequestTimeout,
            cancellationToken);

    /// <summary>
    /// ALB-1: albumy własne i udostępnione. W v2 <c>GET /api/albums</c> bez parametrów zwraca tylko własne,
    /// a udostępnione wymagają <c>?shared=true</c>; v3 zwraca wszystkie i ignoruje <c>shared</c>. Wyniki są łączone.
    /// </summary>
    public async Task<IReadOnlyList<ImmichAlbum>> GetAlbumsAsync(CancellationToken cancellationToken)
    {
        var owned = await GetAlbumListAsync("albums", cancellationToken).ConfigureAwait(false);
        var shared = await GetAlbumListAsync("albums?shared=true", cancellationToken).ConfigureAwait(false);

        return [.. owned.Concat(shared)
            .Where(a => IsValidId(a.Id))
            .DistinctBy(a => a.Id, StringComparer.OrdinalIgnoreCase)
            .Select(a => new ImmichAlbum(
                a.Id!,
                a.AlbumName ?? string.Empty,
                a.AssetCount,
                a.Shared,
                a.Owner?.Name ?? (a.AlbumUsers is { Count: > 0 } users ? users[0].User?.Name : null),
                IsValidId(a.AlbumThumbnailAssetId) ? a.AlbumThumbnailAssetId : null))
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>
    /// ALB-2: miesiące osi czasu zbioru (<c>GET /api/timeline/buckets</c>). Oś czasu z <c>albumId</c> zwraca też zdjęcia
    /// innych właścicieli w albumie udostępnionym (w v2 wyszukiwanie metadanych ich nie zwraca), a domyślnie pomija kosz i ukryte.
    /// </summary>
    public Task<IReadOnlyList<string>> GetTimeBucketsAsync(ImmichPhotoScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return ExecuteAsync<IReadOnlyList<string>>(
            Operation.Timeline,
            () => CreateRequest(HttpMethod.Get, "timeline/buckets?" + ScopeQuery(scope), auth: true),
            async (response, ct) =>
            {
                await EnsureSuccessAsync(response, Operation.Timeline, ct).ConfigureAwait(false);
                var buckets = await ReadJsonAsync(response, ImmichJsonContext.Default.IReadOnlyListTimeBucketDto, ct).ConfigureAwait(false) ?? [];
                return [.. buckets.Where(b => b.Count > 0 && !string.IsNullOrEmpty(b.TimeBucket)).Select(b => b.TimeBucket!)];
            },
            RequestTimeout,
            cancellationToken);
    }

    /// <summary>
    /// ALB-2: identyfikatory zdjęć z jednego miesiąca (<c>GET /api/timeline/bucket</c>): tylko obrazy, bez kosza,
    /// bez ukrytych i zablokowanych. Serwer filtruje sam; filtr tutaj jest zabezpieczeniem na wypadek zmian API.
    /// </summary>
    public Task<IReadOnlyList<string>> GetImageIdsAsync(ImmichPhotoScope scope, string timeBucket, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentException.ThrowIfNullOrEmpty(timeBucket);
        return ExecuteAsync<IReadOnlyList<string>>(
            Operation.Timeline,
            () => CreateRequest(HttpMethod.Get, $"timeline/bucket?{ScopeQuery(scope)}&timeBucket={Uri.EscapeDataString(timeBucket)}", auth: true),
            async (response, ct) =>
            {
                await EnsureSuccessAsync(response, Operation.Timeline, ct).ConfigureAwait(false);
                var assets = await ReadJsonAsync(response, ImmichJsonContext.Default.TimeBucketAssetsDto, ct).ConfigureAwait(false);
                return FilterImages(assets);
            },
            RequestTimeout,
            cancellationToken);
    }

    /// <summary>
    /// DL-1, DL-3: pobiera obraz wygenerowany przez serwer (z obrotem z EXIF). Dla pełnego rozmiaru serwer przekierowuje
    /// do oryginału (wymaga uprawnienia <c>asset.download</c>, którego klucz celowo nie ma) albo do podglądu, gdy pełnego
    /// rozmiaru nie generuje; wtedy pobierany jest podgląd. Zwraca rozmiar, który faktycznie pobrano.
    /// </summary>
    public async Task<ImmichImageSize> DownloadImageAsync(string assetId, ImmichImageSize size, Stream destination, CancellationToken cancellationToken)
    {
        if (!IsValidId(assetId))
        {
            throw new ArgumentException("Invalid asset id.", nameof(assetId));
        }

        ArgumentNullException.ThrowIfNull(destination);
        if (size == ImmichImageSize.FullSize
            && await DownloadThumbnailAsync(assetId, "fullsize", destination, cancellationToken).ConfigureAwait(false))
        {
            return ImmichImageSize.FullSize;
        }

        if (!await DownloadThumbnailAsync(assetId, "preview", destination, cancellationToken).ConfigureAwait(false))
        {
            throw new ImmichException(ImmichErrorKind.UnexpectedResponse, "Preview request was redirected.");
        }

        return ImmichImageSize.Preview;
    }

    /// <summary>
    /// ALB-1: mała miniatura (<c>size=thumbnail</c>, ok. 250 px) do listy albumów w kreatorze. Serwer zwraca zwykle WebP,
    /// więc wywołujący sprawdza format i w razie potrzeby konwertuje.
    /// </summary>
    public async Task DownloadSmallThumbnailAsync(string assetId, Stream destination, CancellationToken cancellationToken)
    {
        if (!IsValidId(assetId))
        {
            throw new ArgumentException("Invalid asset id.", nameof(assetId));
        }

        ArgumentNullException.ThrowIfNull(destination);
        if (!await DownloadThumbnailAsync(assetId, "thumbnail", destination, cancellationToken).ConfigureAwait(false))
        {
            throw new ImmichException(ImmichErrorKind.UnexpectedResponse, "Thumbnail request was redirected.");
        }
    }

    /// <summary>Identyfikatory z serwera trafiają do adresów i nazw plików, więc muszą mieć postać UUID.</summary>
    public static bool IsValidId(string? id) => Guid.TryParseExact(id, "D", out _);

    internal static IReadOnlyList<string> FilterImages(TimeBucketAssetsDto? assets)
    {
        var ids = assets?.Id ?? [];
        var isImage = assets?.IsImage;
        var isTrashed = assets?.IsTrashed;
        var visibility = assets?.Visibility;
        if ((isImage is not null && isImage.Count != ids.Count)
            || (isTrashed is not null && isTrashed.Count != ids.Count)
            || (visibility is not null && visibility.Count != ids.Count))
        {
            throw new ImmichException(ImmichErrorKind.UnexpectedResponse, "Timeline bucket columns have different lengths.");
        }

        var result = new List<string>(ids.Count);
        for (var i = 0; i < ids.Count; i++)
        {
            var id = ids[i];
            if (!IsValidId(id) || isImage?[i] != true || isTrashed?[i] == true)
            {
                continue;
            }

            var shown = visibility?[i] is null or "timeline" or "archive";
            if (shown)
            {
                result.Add(id!);
            }
        }

        return result;
    }

    private static string ScopeQuery(ImmichPhotoScope scope) =>
        scope.AlbumId is { } albumId ? "albumId=" + Uri.EscapeDataString(albumId) : "isFavorite=true";

    private static ImmichException InvalidAddress(string message) => new(ImmichErrorKind.InvalidAddress, message);

    private static ImmichException NotImmich() => new(ImmichErrorKind.NotImmich, "The server did not respond like an Immich server.");

    private static async Task<T?> ReadJsonAsync<T>(HttpResponseMessage response, JsonTypeInfo<T> type, CancellationToken cancellationToken)
    {
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType is not null && !mediaType.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            throw NotImmich();
        }

        try
        {
            return await response.Content.ReadFromJsonAsync(type, cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException ex)
        {
            throw new ImmichException(ImmichErrorKind.NotImmich, "The server response is not valid JSON.", ex);
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, Operation operation, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var status = response.StatusCode;
        var message = await ReadErrorMessageAsync(response, cancellationToken).ConfigureAwait(false);
        var code = (int)status;
        var kind = code switch
        {
            401 when operation == Operation.Login => ImmichErrorKind.InvalidCredentials,
            400 when operation == Operation.Login => ImmichErrorKind.InvalidCredentials,
            401 => ImmichErrorKind.InvalidApiKey,
            403 => ImmichErrorKind.MissingPermission,
            404 => ImmichErrorKind.NotFound,
            400 when message?.Contains("Not found or no", StringComparison.OrdinalIgnoreCase) == true => ImmichErrorKind.NotFound,
            429 or >= 500 => ImmichErrorKind.ServerError,
            >= 300 and < 400 => ImmichErrorKind.NotImmich,
            _ => ImmichErrorKind.UnexpectedResponse,
        };

        IReadOnlyList<string> missing = [];
        if (kind == ImmichErrorKind.MissingPermission && message is not null)
        {
            missing = [.. MissingPermissionPattern().Matches(message).Select(m => m.Groups["permission"].Value)];
        }

        var text = string.Create(CultureInfo.InvariantCulture, $"{operation} failed: HTTP {code}{(message is null ? string.Empty : " - " + message)}");
        throw new ImmichException(kind, text) { StatusCode = status, MissingPermissions = missing };
    }

    private static async Task<string?> ReadErrorMessageAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                var buffer = new byte[MaxErrorBodyBytes];
                var read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return null;
                }

                try
                {
                    var error = JsonSerializer.Deserialize(buffer.AsSpan(0, read), ImmichJsonContext.Default.ErrorResponseDto);
                    var message = error?.Message;
                    return message?.ValueKind switch
                    {
                        JsonValueKind.String => Truncate(message.Value.GetString()),
                        JsonValueKind.Array => Truncate(string.Join("; ", message.Value.EnumerateArray().Select(e => e.ToString()))),
                        _ => null,
                    };
                }
                catch (JsonException)
                {
                    return null;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException)
        {
            return null;
        }
    }

    private static string? Truncate(string? text) => text is { Length: > 200 } ? text[..200] : text;

    private static async Task CopyLimitedAsync(Stream source, Stream destination, CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > MaxImageBytes)
            {
                throw new ImmichException(ImmichErrorKind.UnexpectedResponse, "The image is larger than the allowed limit.");
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
    }

    private Task<IReadOnlyList<AlbumDto>> GetAlbumListAsync(string relative, CancellationToken cancellationToken) =>
        ExecuteAsync<IReadOnlyList<AlbumDto>>(
            Operation.Albums,
            () => CreateRequest(HttpMethod.Get, relative, auth: true),
            async (response, ct) =>
            {
                await EnsureSuccessAsync(response, Operation.Albums, ct).ConfigureAwait(false);
                return await ReadJsonAsync(response, ImmichJsonContext.Default.IReadOnlyListAlbumDto, ct).ConfigureAwait(false) ?? [];
            },
            RequestTimeout,
            cancellationToken);

    /// <returns>false, gdy serwer przekierował (DL-1: brak pełnego rozmiaru albo przekierowanie do oryginału).</returns>
    private Task<bool> DownloadThumbnailAsync(string assetId, string size, Stream destination, CancellationToken cancellationToken) =>
        ExecuteAsync(
            Operation.Download,
            () => CreateRequest(HttpMethod.Get, $"assets/{assetId}/thumbnail?size={size}", auth: true, accept: "image/*"),
            async (response, ct) =>
            {
                if ((int)response.StatusCode is >= 300 and < 400)
                {
                    return false;
                }

                await EnsureSuccessAsync(response, Operation.Download, ct).ConfigureAwait(false);
                if (response.Content.Headers.ContentLength is > MaxImageBytes)
                {
                    throw new ImmichException(ImmichErrorKind.UnexpectedResponse, "The image is larger than the allowed limit.");
                }

                var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using (body.ConfigureAwait(false))
                {
                    await CopyLimitedAsync(body, destination, ct).ConfigureAwait(false);
                }

                return true;
            },
            DownloadTimeout,
            cancellationToken);

    private HttpRequestMessage CreateRequest(HttpMethod method, string relative, bool auth, string? bearer = null, string accept = "application/json")
    {
        var request = new HttpRequestMessage(method, new Uri(ServerUrl, "api/" + relative));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        if (auth)
        {
            if (_apiKey is null)
            {
                request.Dispose();
                throw new InvalidOperationException("This request needs an API key.");
            }

            request.Headers.TryAddWithoutValidation(ApiKeyHeader, _apiKey);
        }

        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return request;
    }

    private async Task<T> ExecuteAsync<T>(
        Operation operation,
        Func<HttpRequestMessage> createRequest,
        Func<HttpResponseMessage, CancellationToken, Task<T>> handle,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        using var timeoutSource = new CancellationTokenSource(timeout, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        try
        {
            using var request = createRequest();
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false);
            return await handle(response, linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested && timeoutSource.IsCancellationRequested)
        {
            throw new ImmichException(
                ImmichErrorKind.Unreachable,
                string.Create(CultureInfo.InvariantCulture, $"{operation}: {Endpoint} did not respond within {timeout.TotalSeconds:0} s."),
                ex);
        }
        catch (HttpRequestException ex)
        {
            throw MapNetworkError(operation, ex);
        }
        catch (IOException ex)
        {
            throw new ImmichException(ImmichErrorKind.Unreachable, $"{operation}: connection to {Endpoint} was interrupted.", ex);
        }
    }

    private ImmichException MapNetworkError(Operation operation, HttpRequestException ex)
    {
        if (_trust?.TakeRejected(Endpoint) is { } certificate)
        {
            var changed = _trust.IsPinned(Endpoint);
            return new ImmichException(
                changed ? ImmichErrorKind.CertificateChanged : ImmichErrorKind.CertificateUntrusted,
                $"{operation}: the certificate of {Endpoint} is not trusted (SHA-256 {certificate.FormattedSha256}, {certificate.Errors}).",
                ex)
            {
                Certificate = certificate,
            };
        }

        var reason = ex.HttpRequestError switch
        {
            HttpRequestError.NameResolutionError => "host name not found",
            HttpRequestError.ConnectionError => "connection failed",
            HttpRequestError.SecureConnectionError => "secure connection (TLS) failed",
            HttpRequestError.ProxyTunnelError => "proxy refused the connection",
            _ => ex.HttpRequestError.ToString(),
        };

        return new ImmichException(ImmichErrorKind.Unreachable, $"{operation}: cannot reach {Endpoint} ({reason}).", ex);
    }

    [GeneratedRegex(@"permission:\s*(?<permission>[a-zA-Z][\w.]*)", RegexOptions.CultureInvariant)]
    private static partial Regex MissingPermissionPattern();
}
