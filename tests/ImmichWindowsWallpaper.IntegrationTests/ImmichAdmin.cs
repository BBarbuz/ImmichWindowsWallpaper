using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace ImmichWindowsWallpaper.IntegrationTests;

/// <summary>
/// Przygotowanie danych testowych przez API Immich (konto, zdjęcia, albumy). Celowo osobno od klienta aplikacji:
/// testy sprawdzają klienta aplikacji, a nie same siebie.
/// </summary>
internal sealed class ImmichAdmin(HttpClient http, Uri baseUrl)
{
    public Uri BaseUrl => baseUrl;

    public async Task<string> SignUpOrLoginAdminAsync(string email, string password)
    {
        using var signUp = await PostAsync("auth/admin-sign-up", new JsonObject { ["email"] = email, ["password"] = password, ["name"] = "Admin" }, null);
        if (signUp.StatusCode is not (HttpStatusCode.Created or HttpStatusCode.OK or HttpStatusCode.BadRequest))
        {
            throw new InvalidOperationException($"Admin sign-up failed: {signUp.StatusCode} {await signUp.Content.ReadAsStringAsync()}");
        }

        return await LoginAsync(email, password);
    }

    public async Task<string> LoginAsync(string email, string password)
    {
        var json = await SendJsonAsync(HttpMethod.Post, "auth/login", new JsonObject { ["email"] = email, ["password"] = password }, null);
        return json!["accessToken"]!.GetValue<string>();
    }

    public async Task<string> CreateUserAsync(string adminToken, string email, string password, string name)
    {
        var json = await SendJsonAsync(
            HttpMethod.Post,
            "admin/users",
            new JsonObject { ["email"] = email, ["password"] = password, ["name"] = name, ["shouldChangePassword"] = false },
            adminToken);
        return json!["id"]!.GetValue<string>();
    }

    public async Task<string> UploadAsync(string token, string path, DateTimeOffset created)
    {
        using var content = new MultipartFormDataContent();
        var stamp = created.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
        content.Add(new StringContent($"{Path.GetFileName(path)}-{Guid.NewGuid():N}"), "deviceAssetId");
        content.Add(new StringContent("iww-integration-tests"), "deviceId");
        content.Add(new StringContent(stamp), "fileCreatedAt");
        content.Add(new StringContent(stamp), "fileModifiedAt");
        var file = new ByteArrayContent(await File.ReadAllBytesAsync(path));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        content.Add(file, "assetData", Path.GetFileName(path));

        using var request = new HttpRequestMessage(HttpMethod.Post, Api("assets")) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Upload of {path} failed: {response.StatusCode} {body}");
        }

        return JsonNode.Parse(body)!["id"]!.GetValue<string>();
    }

    public async Task<string> CreateAlbumAsync(string token, string name, IEnumerable<string> assetIds, string? shareWithUserId = null)
    {
        var body = new JsonObject { ["albumName"] = name, ["assetIds"] = new JsonArray([.. assetIds.Select(id => (JsonNode)id)]) };
        if (shareWithUserId is not null)
        {
            body["albumUsers"] = new JsonArray(new JsonObject { ["userId"] = shareWithUserId, ["role"] = "viewer" });
        }

        var json = await SendJsonAsync(HttpMethod.Post, "albums", body, token);
        return json!["id"]!.GetValue<string>();
    }

    public Task UpdateAssetAsync(string token, string assetId, JsonObject changes) => SendJsonAsync(HttpMethod.Put, $"assets/{assetId}", changes, token);

    public Task TrashAsync(string token, string assetId) =>
        SendJsonAsync(HttpMethod.Delete, "assets", new JsonObject { ["ids"] = new JsonArray(assetId), ["force"] = false }, token);

    public Task RemoveFromAlbumAsync(string token, string albumId, string assetId) =>
        SendJsonAsync(HttpMethod.Delete, $"albums/{albumId}/assets", new JsonObject { ["ids"] = new JsonArray(assetId) }, token);

    public Task RemoveAlbumUserAsync(string token, string albumId, string userId) =>
        SendJsonAsync(HttpMethod.Delete, $"albums/{albumId}/user/{userId}", null, token);

    public async Task<string> CreateApiKeyAsync(string token, string name, params string[] permissions)
    {
        var json = await SendJsonAsync(
            HttpMethod.Post,
            "api-keys",
            new JsonObject { ["name"] = name, ["permissions"] = new JsonArray([.. permissions.Select(p => (JsonNode)p)]) },
            token);
        return json!["secret"]!.GetValue<string>();
    }

    public async Task<HttpStatusCode> GetStatusAsync(string relative, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Api(relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request);
        return response.StatusCode;
    }

    /// <summary>Podglądy generują zadania w tle; czeka, aż będą gotowe (najwyżej 3 minuty).</summary>
    public async Task WaitForPreviewsAsync(string token, IEnumerable<string> assetIds)
    {
        var pending = assetIds.ToHashSet();
        var deadline = DateTime.UtcNow.AddMinutes(3);
        while (pending.Count > 0)
        {
            foreach (var id in pending.ToList())
            {
                if (await GetStatusAsync($"assets/{id}/thumbnail?size=preview", token) == HttpStatusCode.OK)
                {
                    pending.Remove(id);
                }
            }

            if (pending.Count == 0)
            {
                return;
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Previews not generated for: {string.Join(", ", pending)}");
            }

            await Task.Delay(1000);
        }
    }

    private Uri Api(string relative) => new(baseUrl, "api/" + relative);

    private async Task<HttpResponseMessage> PostAsync(string relative, JsonObject body, string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Api(relative)) { Content = JsonContent.Create(body) };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await http.SendAsync(request);
    }

    private async Task<JsonNode?> SendJsonAsync(HttpMethod method, string relative, JsonObject? body, string? token)
    {
        using var request = new HttpRequestMessage(method, Api(relative));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var response = await http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"{method} {relative} failed: {(int)response.StatusCode} {text}");
        }

        return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
    }
}
