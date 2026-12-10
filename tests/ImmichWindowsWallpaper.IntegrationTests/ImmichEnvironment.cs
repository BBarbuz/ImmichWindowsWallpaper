using System.Text.Json.Nodes;
using ImmichWindowsWallpaper.Core.Immich;

[assembly: AssemblyFixture(typeof(ImmichWindowsWallpaper.IntegrationTests.ImmichEnvironment))]

namespace ImmichWindowsWallpaper.IntegrationTests;

/// <summary>
/// Dane testowe na prawdziwym serwerze (raz na uruchomienie):
/// użytkownik z albumem (zdjęcia: ulubione, zarchiwizowane, ukryte, w koszu, film) oraz album administratora
/// udostępniony użytkownikowi (zdjęcia innego właściciela, w tym z innego miesiąca).
/// </summary>
public sealed class ImmichEnvironment : IAsyncLifetime
{
    public const string UrlVariable = "IWW_IMMICH_URL";
    public const string AdminEmail = "admin@example.com";
    public const string AdminPassword = "admin-pass-1";
    public const string UserPassword = "user-pass-1";

    /// <summary>Ten sam klient HTTP co w aplikacji (bez ciasteczek i przekierowań, CON-6).</summary>
    private readonly HttpClient _http = ImmichHttp.CreateClient(new CertificateTrust());

    /// <summary>Osobny klient do przygotowania danych; bez ciasteczek, żeby sesje nie mieszały się z kluczami API.</summary>
    private readonly HttpClient _adminHttp = new(new HttpClientHandler { UseCookies = false });

    public Uri? Url { get; } = Environment.GetEnvironmentVariable(UrlVariable) is { Length: > 0 } url
        ? ImmichClient.NormalizeServerUrl(url)
        : null;

    internal ImmichAdmin Admin { get; private set; } = null!;

    public string AdminToken { get; private set; } = null!;

    public string UserEmail { get; } = $"user-{Guid.NewGuid():N}@example.com";

    public string UserId { get; private set; } = null!;

    public string UserToken { get; private set; } = null!;

    /// <summary>Klucz użytkownika z minimalnymi uprawnieniami (CON-3).</summary>
    public string UserApiKey { get; private set; } = null!;

    public string Favorite { get; private set; } = null!;

    public string Archived { get; private set; } = null!;

    public string Hidden { get; private set; } = null!;

    public string Trashed { get; private set; } = null!;

    public string Video { get; private set; } = null!;

    public string AdminRecent { get; private set; } = null!;

    public string AdminOld { get; private set; } = null!;

    public string OwnAlbum { get; private set; } = null!;

    public string SharedAlbum { get; private set; } = null!;

    /// <summary>Album, z którego test ALB-4 usuwa zdjęcie.</summary>
    public string RemovalAlbum { get; private set; } = null!;

    /// <summary>Album, którego udostępnienie test ALB-4 cofa.</summary>
    public string UnshareAlbum { get; private set; } = null!;

    public static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    public void SkipIfUnavailable() =>
        Assert.SkipWhen(Url is null, $"Set {UrlVariable} (e.g. http://localhost:2283) to run tests against a real Immich server; see docs/TESTING.md.");

    public ImmichClient Client(string? apiKey = null) => new(_http, Url!, apiKey);

    /// <summary>Klient aplikacji dla innego adresu (M3: kilka adresów jednego serwera).</summary>
    public ImmichClient ClientFor(Uri url, string? apiKey = null) => new(_http, url, apiKey);

    public async ValueTask InitializeAsync()
    {
        if (Url is null)
        {
            return;
        }

        Admin = new ImmichAdmin(_adminHttp, Url);
        AdminToken = await Admin.SignUpOrLoginAdminAsync(AdminEmail, AdminPassword);
        UserId = await Admin.CreateUserAsync(AdminToken, UserEmail, UserPassword, "Test User");
        UserToken = await Admin.LoginAsync(UserEmail, UserPassword);

        var now = DateTimeOffset.UtcNow;
        Favorite = await Admin.UploadAsync(UserToken, Fixture("photo0.jpg"), now);
        Archived = await Admin.UploadAsync(UserToken, Fixture("photo1.jpg"), now);
        Hidden = await Admin.UploadAsync(UserToken, Fixture("photo2.png"), now);
        Trashed = await Admin.UploadAsync(UserToken, Fixture("photo3.jpg"), now);
        Video = await Admin.UploadAsync(UserToken, Fixture("video.mp4"), now);
        AdminRecent = await Admin.UploadAsync(AdminToken, Fixture("photo4.jpg"), now);
        AdminOld = await Admin.UploadAsync(AdminToken, Fixture("photo5.jpg"), new DateTimeOffset(2019, 5, 1, 10, 0, 0, TimeSpan.Zero));

        OwnAlbum = await Admin.CreateAlbumAsync(UserToken, "Own album", [Favorite, Archived, Hidden, Trashed, Video]);
        RemovalAlbum = await Admin.CreateAlbumAsync(UserToken, "Removal album", [Favorite, Archived]);
        SharedAlbum = await Admin.CreateAlbumAsync(AdminToken, "Shared by admin", [AdminRecent, AdminOld], UserId);
        UnshareAlbum = await Admin.CreateAlbumAsync(AdminToken, "Unshare album", [AdminRecent], UserId);

        await Admin.UpdateAssetAsync(UserToken, Favorite, new JsonObject { ["isFavorite"] = true });
        await Admin.UpdateAssetAsync(UserToken, Archived, new JsonObject { ["visibility"] = "archive" });
        await Admin.UpdateAssetAsync(UserToken, Hidden, new JsonObject { ["visibility"] = "hidden" });
        await Admin.TrashAsync(UserToken, Trashed);

        UserApiKey = await Admin.CreateApiKeyAsync(UserToken, "integration tests", [.. ImmichConnector.RequiredPermissions]);

        await Admin.WaitForPreviewsAsync(UserToken, [Favorite, Archived]);
        await Admin.WaitForPreviewsAsync(AdminToken, [AdminRecent, AdminOld]);
    }

    public ValueTask DisposeAsync()
    {
        _http.Dispose();
        _adminHttp.Dispose();
        return ValueTask.CompletedTask;
    }
}
