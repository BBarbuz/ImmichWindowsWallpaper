using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using ImmichWindowsWallpaper.Core.Tests.Support;
using ImmichWindowsWallpaper.Core.Updates;
using Microsoft.Extensions.Time.Testing;

namespace ImmichWindowsWallpaper.Core.Tests;

/// <summary>M5, UPD-1: sprawdzanie GitHub Releases raz na dobę, pobranie instalatora i weryfikacja SHA256 (oraz podpisu od 1.0).</summary>
public sealed class UpdateTests : IDisposable
{
    private const string SetupUrl = "https://github.com/BBarbuz/ImmichWindowsWallpaper/releases/download/v0.2.0/ImmichWindowsWallpaper-Setup-0.2.0.exe";
    private const string SumsUrl = "https://github.com/BBarbuz/ImmichWindowsWallpaper/releases/download/v0.2.0/SHA256SUMS.txt";
    private static readonly byte[] Installer = Encoding.ASCII.GetBytes("MZ fake installer bytes");

    private readonly TempDirectory _dir = new();
    private readonly FakeGitHub _github = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero));
    private readonly ListLog _log = new();
    private readonly HttpClient _http;

    public UpdateTests()
    {
        _http = new HttpClient(_github);
    }

    public void Dispose()
    {
        _http.Dispose();
        _dir.Dispose();
    }

    private string DownloadDir => _dir.Combine("updates");

    private UpdateService Create(string current = "0.1.0", IInstallerSignatureVerifier? signatures = null) =>
        new(new GitHubReleases(_http), _dir.Combine("updates.json"), DownloadDir, _time, _log, current, "x64", signatures);

    private void Release(string tag, string assetVersion, bool prerelease = false, string? sums = null, long? size = null, params string[] extraAssets)
    {
        var setupUrl = SetupUrl.Replace("0.2.0", assetVersion, StringComparison.Ordinal);
        var sumsUrl = SumsUrl.Replace("0.2.0", assetVersion, StringComparison.Ordinal);
        var assets = new List<string>
        {
            $$"""{"name":"ImmichWindowsWallpaper-Setup-{{assetVersion}}.exe","size":{{size ?? Installer.Length}},"browser_download_url":"{{setupUrl}}"}""",
            $$"""{"name":"SHA256SUMS.txt","size":200,"browser_download_url":"{{sumsUrl}}"}""",
        };
        assets.AddRange(extraAssets);
        _github.Json(
            GitHubReleases.LatestReleaseUri.ToString(),
            $$"""
            {"tag_name":"{{tag}}","name":"{{tag}}","draft":false,"prerelease":{{(prerelease ? "true" : "false")}},
             "html_url":"https://github.com/BBarbuz/ImmichWindowsWallpaper/releases/tag/{{tag}}",
             "assets":[{{string.Join(',', assets)}}]}
            """);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Installer));
        _github.Bytes(sumsUrl, Encoding.ASCII.GetBytes(sums ?? $"{hash}  ImmichWindowsWallpaper-Setup-{assetVersion}.exe\n0000000000000000000000000000000000000000000000000000000000000000  other.zip\n"));
        _github.Bytes(setupUrl, Installer);
    }

    [Fact]
    public async Task UPD1_NewerRelease_IsFound()
    {
        Release("v0.2.0", "0.2.0");
        using var updates = Create();

        var info = await updates.CheckIfDueAsync(enabled: true, TestContext.Current.CancellationToken);

        Assert.NotNull(info);
        Assert.Equal("0.2.0", info.Version.ToString());
        Assert.Equal("0.2.0", updates.AvailableVersion);
        Assert.Equal("ImmichWindowsWallpaper-Setup-0.2.0.exe", info.Installer!.Name);
        Assert.Equal("https://github.com/BBarbuz/ImmichWindowsWallpaper/releases/tag/v0.2.0", updates.AvailableReleasePage!.ToString());
        var request = Assert.Single(_github.Requests);
        Assert.Equal("application/vnd.github+json", request.Accept);
    }

    [Theory]
    [InlineData("0.2.0")]
    [InlineData("0.3.0")]
    public async Task UPD1_SameOrOlderRelease_IsNotAnUpdate(string current)
    {
        Release("v0.2.0", "0.2.0");
        using var updates = Create(current);

        Assert.Null(await updates.CheckIfDueAsync(enabled: true, TestContext.Current.CancellationToken));
        Assert.Null(updates.AvailableVersion);
    }

    [Fact]
    public async Task UPD1_Disabled_DoesNotContactGitHub()
    {
        Release("v0.2.0", "0.2.0");
        using var updates = Create();

        Assert.Null(await updates.CheckIfDueAsync(enabled: false, TestContext.Current.CancellationToken));

        Assert.Empty(_github.Requests);
    }

    [Fact]
    public async Task UPD1_ChecksOncePerDay_AlsoAcrossRestarts()
    {
        Release("v0.2.0", "0.2.0");
        using (var updates = Create())
        {
            await updates.CheckIfDueAsync(true, TestContext.Current.CancellationToken);
            _time.Advance(TimeSpan.FromHours(23));
            await updates.CheckIfDueAsync(true, TestContext.Current.CancellationToken);
        }

        using (var restarted = Create())
        {
            await restarted.CheckIfDueAsync(true, TestContext.Current.CancellationToken);
            Assert.Single(_github.Requests);

            // Po restarcie wynik poprzedniego sprawdzenia jest znany bez łączenia się z GitHubem.
            Assert.Equal("0.2.0", restarted.AvailableVersion);

            _time.Advance(TimeSpan.FromHours(1));
            await restarted.CheckIfDueAsync(true, TestContext.Current.CancellationToken);
            Assert.Equal(2, _github.Requests.Count);
        }
    }

    [Fact]
    public async Task UPD1_NoNetwork_RetriesAfterAFewHours_WithoutErrors()
    {
        _github.Fail = true;
        using var updates = Create();

        Assert.Null(await updates.CheckIfDueAsync(true, TestContext.Current.CancellationToken));
        _time.Advance(TimeSpan.FromHours(1));
        await updates.CheckIfDueAsync(true, TestContext.Current.CancellationToken);
        Assert.Single(_github.Requests);

        _github.Fail = false;
        Release("v0.2.0", "0.2.0");
        _time.Advance(UpdateService.RetryInterval);
        Assert.NotNull(await updates.CheckIfDueAsync(true, TestContext.Current.CancellationToken));
        Assert.DoesNotContain(_log.Lines, l => l.StartsWith("Warning", StringComparison.Ordinal) || l.StartsWith("Error", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UPD1_NoReleasesYet_IsNotAnError()
    {
        using var updates = Create();

        Assert.Null(await updates.CheckIfDueAsync(true, TestContext.Current.CancellationToken));
        Assert.Single(_github.Requests);
    }

    [Fact]
    public async Task UPD1_PrereleaseTag_IsIgnored()
    {
        Release("v0.3.0-beta.1", "0.3.0-beta.1");
        using var updates = Create();

        Assert.Null(await updates.CheckIfDueAsync(true, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task UPD1_ArchitectureSpecificInstaller_IsPreferred()
    {
        Release(
            "v0.2.0",
            "0.2.0",
            extraAssets: """{"name":"ImmichWindowsWallpaper-Setup-0.2.0-x64.exe","size":10,"browser_download_url":"https://github.com/x/setup-x64.exe"}""");
        using var updates = Create();

        var info = await updates.CheckIfDueAsync(true, TestContext.Current.CancellationToken);

        Assert.Equal("ImmichWindowsWallpaper-Setup-0.2.0-x64.exe", info!.Installer!.Name);
    }

    [Fact]
    public async Task UPD1_Download_VerifiesSha256_AndStoresInDataFolder()
    {
        Release("v0.2.0", "0.2.0");
        using var updates = Create();
        await updates.CheckIfDueAsync(true, TestContext.Current.CancellationToken);

        var path = await updates.DownloadInstallerAsync(TestContext.Current.CancellationToken);

        Assert.Equal(Path.Combine(DownloadDir, "ImmichWindowsWallpaper-Setup-0.2.0.exe"), path);
        Assert.Equal(Installer, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.Single(Directory.GetFiles(DownloadDir));
    }

    [Fact]
    public async Task UPD1_InstallAfterRestart_FetchesTheReleaseAgain()
    {
        Release("v0.2.0", "0.2.0");
        using (var first = Create())
        {
            await first.CheckIfDueAsync(true, TestContext.Current.CancellationToken);
        }

        using var restarted = Create();
        Assert.Equal("0.2.0", restarted.AvailableVersion);

        var path = await restarted.DownloadInstallerAsync(TestContext.Current.CancellationToken);

        Assert.True(File.Exists(path));
        Assert.Equal(2, _github.Requests.Count);
    }

    [Fact]
    public async Task UPD1_Download_WrongChecksum_IsRejectedAndDeleted()
    {
        Release("v0.2.0", "0.2.0", sums: new string('a', 64) + "  ImmichWindowsWallpaper-Setup-0.2.0.exe\n");
        using var updates = Create();
        await updates.CheckIfDueAsync(true, TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<UpdateException>(() => updates.DownloadInstallerAsync(TestContext.Current.CancellationToken));

        Assert.Empty(Directory.GetFiles(DownloadDir));
    }

    [Fact]
    public async Task UPD1_Download_MissingChecksumEntry_IsRejected()
    {
        Release("v0.2.0", "0.2.0", sums: new string('a', 64) + "  something-else.exe\n");
        using var updates = Create();
        await updates.CheckIfDueAsync(true, TestContext.Current.CancellationToken);

        var error = await Assert.ThrowsAsync<UpdateException>(() => updates.DownloadInstallerAsync(TestContext.Current.CancellationToken));

        Assert.Contains("no entry", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UPD1_Download_SizeDifferentThanAnnounced_IsRejected()
    {
        Release("v0.2.0", "0.2.0", size: Installer.Length - 5);
        using var updates = Create();
        await updates.CheckIfDueAsync(true, TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<UpdateException>(() => updates.DownloadInstallerAsync(TestContext.Current.CancellationToken));
        Assert.Empty(Directory.GetFiles(DownloadDir));
    }

    [Fact]
    public async Task UPD1_From1_0_SignatureIsRequired()
    {
        Release("v1.0.0", "1.0.0");
        using (var unsigned = Create("0.9.0", new FakeSignatures("not signed by SignPath Foundation")))
        {
            await unsigned.CheckIfDueAsync(true, TestContext.Current.CancellationToken);
            await Assert.ThrowsAsync<UpdateException>(() => unsigned.DownloadInstallerAsync(TestContext.Current.CancellationToken));
            Assert.Empty(Directory.GetFiles(DownloadDir));
        }

        _time.Advance(TimeSpan.FromDays(1));
        using var signedOk = Create("0.9.0", new FakeSignatures(null));
        await signedOk.CheckIfDueAsync(true, TestContext.Current.CancellationToken);
        Assert.True(File.Exists(await signedOk.DownloadInstallerAsync(TestContext.Current.CancellationToken)));
    }

    [Fact]
    public async Task UPD1_From1_0_WithoutVerifier_IsRejected()
    {
        Release("v1.0.0", "1.0.0");
        using var updates = Create("0.9.0");
        await updates.CheckIfDueAsync(true, TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<UpdateException>(() => updates.DownloadInstallerAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("v1.2.3", 1, 2, 3, null)]
    [InlineData("0.10.0", 0, 10, 0, null)]
    [InlineData("1.0.0-beta.2+sha", 1, 0, 0, "beta.2")]
    public void AppVersion_Parses(string text, int major, int minor, int patch, string? prerelease)
    {
        Assert.True(AppVersion.TryParse(text, out var v));
        Assert.Equal(new AppVersion(major, minor, patch, prerelease), v);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1.2")]
    [InlineData("1.2.x")]
    [InlineData("1.2.3-")]
    public void AppVersion_RejectsInvalid(string text) => Assert.False(AppVersion.TryParse(text, out _));

    [Fact]
    public void AppVersion_Orders()
    {
        Assert.True(AppVersion.TryParse("0.9.9", out var a));
        Assert.True(AppVersion.TryParse("0.10.0", out var b));
        Assert.True(AppVersion.TryParse("1.0.0-rc.1", out var c));
        Assert.True(AppVersion.TryParse("1.0.0", out var d));
        Assert.True(a < b && b < c && c < d);
    }

    [Fact]
    public void Checksums_ParsesSha256sumFormats()
    {
        var hash = new string('B', 64);
        Assert.Equal(hash.ToLowerInvariant(), UpdateService.FindChecksum($"{hash} *Setup.exe\r\n", "setup.exe"));
        Assert.Null(UpdateService.FindChecksum("abc  Setup.exe", "Setup.exe"));
    }

    private sealed class FakeSignatures(string? problem) : IInstallerSignatureVerifier
    {
        public string? Verify(string installerPath) => problem;
    }

    /// <summary>Udawany GitHub: odpowiedzi według pełnego adresu; brak trasy = 404.</summary>
    private sealed class FakeGitHub : HttpMessageHandler
    {
        private readonly ConcurrentDictionary<string, Func<HttpResponseMessage>> _routes = new(StringComparer.Ordinal);
        private readonly ConcurrentQueue<(string Url, string Accept)> _requests = new();

        public bool Fail { get; set; }

        public IReadOnlyList<(string Url, string Accept)> Requests => [.. _requests.Where(r => r.Url == GitHubReleases.LatestReleaseUri.ToString())];

        public void Json(string url, string json) =>
            _routes[url] = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        public void Bytes(string url, byte[] bytes) =>
            _routes[url] = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            _requests.Enqueue((url, string.Join(',', request.Headers.Accept.Select(a => a.MediaType))));
            if (Fail)
            {
                throw new HttpRequestException("No network.");
            }

            return Task.FromResult(_routes.TryGetValue(url, out var responder)
                ? responder()
                : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"message":"Not Found"}""") });
        }
    }
}
