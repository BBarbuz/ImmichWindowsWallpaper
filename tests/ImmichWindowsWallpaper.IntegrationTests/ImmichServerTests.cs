using System.Net;
using ImmichWindowsWallpaper.Core.Cache;
using ImmichWindowsWallpaper.Core.Engine;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.State;
using ImmichWindowsWallpaper.Core.Wallpaper;

namespace ImmichWindowsWallpaper.IntegrationTests;

/// <summary>M2: klient aplikacji na prawdziwym Immich (wersja z IMMICH_VERSION w compose.yml).</summary>
public sealed class ImmichServerTests(ImmichEnvironment env)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<HashSet<string>> ListAsync(params ImmichPhotoScope[] scopes)
    {
        var source = new ImmichPhotoSource(env.Client(env.UserApiKey), scopes, () => ImmichImageSize.Preview, NullLog.Instance, TimeProvider.System);
        return [.. (await source.ListAsync(Token)).Select(i => i.Id)];
    }

    [Fact]
    public async Task CON5_ServerVersion_IsSupported()
    {
        env.SkipIfUnavailable();

        var version = await ImmichConnector.CheckServerAsync(env.Client(), Token);

        Assert.True(version.IsSupported, $"Immich {version}");
        TestContext.Current.SendDiagnosticMessage($"Immich server version: {version}");
    }

    [Fact]
    public async Task CON1_EmailAndPassword_CreateKeyWithMinimalPermissions_AndSessionIsLoggedOut()
    {
        env.SkipIfUnavailable();
        var masker = new SecretMasker();

        var key = await ImmichConnector.CreateApiKeyAsync(env.Client(), env.UserEmail, ImmichEnvironment.UserPassword, "INTEGRATION-PC", masker, NullLog.Instance, Token);
        var connection = await ImmichConnector.ValidateAsync(env.Client(key), Token);

        Assert.Equal(ImmichConnector.RequiredPermissions.Order(), connection.Permissions.Order());
        Assert.Equal("***", masker.Apply(key));
    }

    [Fact]
    public async Task CON1_SessionTokenIsInvalid_AfterLogout()
    {
        env.SkipIfUnavailable();
        var client = env.Client();
        var token = await client.LoginAsync(env.UserEmail, ImmichEnvironment.UserPassword, Token);
        Assert.Equal(HttpStatusCode.OK, await env.Admin.GetStatusAsync("users/me", token));

        await client.LogoutAsync(token, Token);

        Assert.Equal(HttpStatusCode.Unauthorized, await env.Admin.GetStatusAsync("users/me", token));
    }

    [Fact]
    public async Task CON4_WrongPassword_IsInvalidCredentials()
    {
        env.SkipIfUnavailable();

        var ex = await Assert.ThrowsAsync<ImmichException>(() => env.Client().LoginAsync(env.UserEmail, "wrong-password", Token));

        Assert.Equal(ImmichErrorKind.InvalidCredentials, ex.Kind);
    }

    [Fact]
    public async Task CON4_KeyWithoutAssetPermissions_IsRejectedWithNames()
    {
        env.SkipIfUnavailable();
        var weak = await env.Admin.CreateApiKeyAsync(env.UserToken, "weak", "album.read");

        var ex = await Assert.ThrowsAsync<ImmichException>(() => ImmichConnector.ValidateAsync(env.Client(weak), Token));

        Assert.Equal(ImmichErrorKind.MissingPermission, ex.Kind);
        Assert.Equal(["asset.read", "asset.view"], ex.MissingPermissions);
    }

    [Fact]
    public async Task CON4_InvalidKey_IsReported()
    {
        env.SkipIfUnavailable();

        var ex = await Assert.ThrowsAsync<ImmichException>(() => ImmichConnector.ValidateAsync(env.Client("not-a-real-key"), Token));

        Assert.Equal(ImmichErrorKind.InvalidApiKey, ex.Kind);
    }

    [Fact]
    public async Task ALB1_AlbumList_ContainsOwnAndSharedWithMe()
    {
        env.SkipIfUnavailable();

        var albums = await env.Client(env.UserApiKey).GetAlbumsAsync(Token);

        Assert.Contains(albums, a => a.Id == env.OwnAlbum && !a.Shared);
        var shared = Assert.Single(albums, a => a.Id == env.SharedAlbum);
        Assert.True(shared.Shared);
        Assert.Equal("Admin", shared.OwnerName);
        Assert.Equal(2, shared.AssetCount);
    }

    [Fact]
    public async Task ALB1_AlbumCover_SmallThumbnail_DownloadsWithMinimalKey()
    {
        env.SkipIfUnavailable();
        var client = env.Client(env.UserApiKey);
        var albums = await client.GetAlbumsAsync(Token);
        var cover = Assert.Single(albums, a => a.Id == env.SharedAlbum).CoverAssetId;
        Assert.NotNull(cover);

        using var destination = new MemoryStream();
        await client.DownloadSmallThumbnailAsync(cover, destination, Token);

        // v2 i v3 zwracają WebP (RIFF....WEBP); JPEG też jest dopuszczalny.
        var bytes = destination.ToArray();
        var isWebp = bytes.Length > 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8);
        var isJpeg = bytes.Length > 3 && bytes[0] == 0xFF && bytes[1] == 0xD8;
        Assert.True(isWebp || isJpeg, $"Unexpected thumbnail header ({bytes.Length} bytes).");
    }

    [Fact]
    public async Task ALB2_OwnAlbum_OnlyImages_WithoutTrashHiddenAndVideo_ArchiveIncluded()
    {
        env.SkipIfUnavailable();

        var ids = await ListAsync(ImmichPhotoScope.Album(env.OwnAlbum));

        Assert.Equal(new HashSet<string> { env.Favorite, env.Archived }, ids);
    }

    [Fact]
    public async Task ALB1_SharedAlbum_PhotosOfOtherOwner_AreListed_AcrossMonths()
    {
        env.SkipIfUnavailable();

        var ids = await ListAsync(ImmichPhotoScope.Album(env.SharedAlbum));

        Assert.Equal(new HashSet<string> { env.AdminRecent, env.AdminOld }, ids);
    }

    [Fact]
    public async Task Favorites_AreListed_WithoutAnAlbum()
    {
        env.SkipIfUnavailable();

        var ids = await ListAsync(ImmichPhotoScope.Favorites);

        Assert.Equal(new HashSet<string> { env.Favorite }, ids);
    }

    [Fact]
    public async Task DL1_DL3_Download_PreviewJpeg_AndFullSizeFallsBackWithoutDownloadPermission()
    {
        env.SkipIfUnavailable();
        var client = env.Client(env.UserApiKey);

        using var preview = new MemoryStream();
        Assert.Equal(ImmichImageSize.Preview, await client.DownloadImageAsync(env.AdminRecent, ImmichImageSize.Preview, preview, Token));
        Assert.Equal(ImageFormat.Jpeg, ImageFormatSniffer.Detect(preview.ToArray()));

        // Oryginał JPEG: serwer przekierowuje pełny rozmiar do oryginału (asset.download), więc wraca podgląd.
        using var full = new MemoryStream();
        Assert.Equal(ImmichImageSize.Preview, await client.DownloadImageAsync(env.Favorite, ImmichImageSize.FullSize, full, Token));
        Assert.Equal(ImageFormat.Jpeg, ImageFormatSniffer.Detect(full.ToArray()));
    }

    [Fact]
    public async Task ALB3_ALB4_EndToEnd_SyncFillsCache_AndRemovedPhotoDisappears()
    {
        env.SkipIfUnavailable();
        var dir = Directory.CreateTempSubdirectory("iww-it-");
        try
        {
            var cache = PhotoCache.Open(Path.Combine(dir.FullName, "cache"), HeaderOnlyImageValidator.Instance, TimeProvider.System, NullLog.Instance);
            var source = new ImmichPhotoSource(
                env.Client(env.UserApiKey),
                [ImmichPhotoScope.Album(env.RemovalAlbum)],
                () => ImmichImageSize.FullSize,
                NullLog.Instance,
                TimeProvider.System);
            var setter = new RecordingSetter();
            await using var engine = new WallpaperEngine(
                new AppSettings(),
                cache,
                Path.Combine(dir.FullName, "state.json"),
                Path.Combine(dir.FullName, "original"),
                setter,
                source,
                TimeProvider.System,
                new Random(1),
                NullLog.Instance);

            await engine.StartAsync();
            await engine.WhenIdleAsync();

            Assert.Equal(new[] { env.Favorite, env.Archived }.Order(), cache.Snapshot().Select(e => e.Id).Order());
            Assert.NotEmpty(setter.Paths);

            // ALB-4: zdjęcie usunięte z albumu znika z bufora przy najbliższej synchronizacji (poza bieżącą tapetą).
            var current = engine.Status.CurrentPhotoId!;
            var removed = current == env.Favorite ? env.Archived : env.Favorite;
            await env.Admin.RemoveFromAlbumAsync(env.UserToken, env.RemovalAlbum, removed);
            engine.RequestSync();
            await engine.WhenIdleAsync();

            Assert.Equal(new[] { current }, cache.Snapshot().Select(e => e.Id));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ALB4_AlbumNoLongerShared_ContributesNoPhotos()
    {
        env.SkipIfUnavailable();
        Assert.Equal(new HashSet<string> { env.AdminRecent }, await ListAsync(ImmichPhotoScope.Album(env.UnshareAlbum)));

        await env.Admin.RemoveAlbumUserAsync(env.AdminToken, env.UnshareAlbum, env.UserId);

        Assert.Empty(await ListAsync(ImmichPhotoScope.Album(env.UnshareAlbum)));
    }

    private sealed class RecordingSetter : IWallpaperSetter
    {
        public List<string> Paths { get; } = [];

        public void SetWallpaper(WallpaperRequest request) => Paths.Add(request.ImagePath);

        public OriginalWallpaper? CaptureCurrent(string backupDirectory, DateTimeOffset now) => null;

        public void RestoreOriginal(OriginalWallpaper original)
        {
        }
    }
}
