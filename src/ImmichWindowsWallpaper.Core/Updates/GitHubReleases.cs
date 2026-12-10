using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace ImmichWindowsWallpaper.Core.Updates;

/// <summary>Plik wydania z GitHub Releases.</summary>
public sealed record ReleaseAsset(string Name, Uri Url, long Size);

/// <summary>UPD-1: najnowsze wydanie i pliki potrzebne do aktualizacji.</summary>
public sealed record UpdateInfo(AppVersion Version, Uri ReleasePage, ReleaseAsset? Installer, ReleaseAsset? Checksums);

/// <summary>
/// UPD-1: najnowsze wydanie z GitHub Releases (bez wersji testowych i szkiców). Jedyne połączenie poza serwerem Immich;
/// nie wysyła żadnych danych o użytkowniku. Nazwy plików: <c>ImmichWindowsWallpaper-Setup-&lt;wersja&gt;[-&lt;arch&gt;].exe</c>
/// i <c>SHA256SUMS.txt</c> (wymagania, „Pliki każdego wydania”).
/// </summary>
public sealed class GitHubReleases
{
    public const string Repository = "BBarbuz/ImmichWindowsWallpaper";

    public const string ChecksumsFileName = "SHA256SUMS.txt";

    /// <summary>https://docs.github.com/rest/releases/releases#get-the-latest-release</summary>
    public static readonly Uri LatestReleaseUri = new($"https://api.github.com/repos/{Repository}/releases/latest");

    private readonly HttpClient _http;

    public GitHubReleases(HttpClient http)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
    }

    /// <summary>Najnowsze wydanie albo null, gdy nie ma jeszcze żadnego.</summary>
    /// <param name="architecture"><c>x64</c> albo <c>arm64</c>: wybór instalatora, gdy są osobne.</param>
    public async Task<UpdateInfo?> GetLatestAsync(string architecture, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var release = await response.Content.ReadFromJsonAsync(GitHubJsonContext.Default.ReleaseDto, cancellationToken).ConfigureAwait(false);
        return release is null ? null : ToUpdateInfo(release, architecture);
    }

    /// <summary>Pobiera plik wydania; przerywa, gdy jest większy niż <paramref name="maxBytes"/>.</summary>
    public async Task DownloadAsync(Uri url, Stream destination, long maxBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        ArgumentNullException.ThrowIfNull(destination);
        using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > maxBytes)
        {
            throw new UpdateException($"The file {url.AbsolutePath} is larger than expected.");
        }

        var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (source.ConfigureAwait(false))
        {
            var buffer = new byte[81920];
            long total = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > maxBytes)
                {
                    throw new UpdateException($"The file {url.AbsolutePath} is larger than expected.");
                }

                await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    internal static UpdateInfo? ToUpdateInfo(ReleaseDto release, string architecture)
    {
        if (release.Draft || release.Prerelease || !AppVersion.TryParse(release.TagName, out var version) || version.IsPrerelease
            || !Uri.TryCreate(release.HtmlUrl, UriKind.Absolute, out var page) || page.Scheme != Uri.UriSchemeHttps)
        {
            return null;
        }

        var assets = (release.Assets ?? [])
            .Where(a => !string.IsNullOrEmpty(a.Name) && Uri.TryCreate(a.BrowserDownloadUrl, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps)
            .Select(a => new ReleaseAsset(a.Name!, new Uri(a.BrowserDownloadUrl!), a.Size))
            .ToList();

        ReleaseAsset? Find(string name) => assets.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));

        var installer = Find($"{AppInfo.ProductName}-Setup-{version}-{architecture}.exe") ?? Find($"{AppInfo.ProductName}-Setup-{version}.exe");
        return new UpdateInfo(version, page, installer, Find(ChecksumsFileName));
    }
}

/// <summary>Aktualizacji nie da się bezpiecznie pobrać albo zweryfikować.</summary>
public sealed class UpdateException : Exception
{
    public UpdateException()
    {
    }

    public UpdateException(string message)
        : base(message)
    {
    }

    public UpdateException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

internal sealed record ReleaseDto
{
    [JsonPropertyName("tag_name")]
    public string? TagName { get; init; }

    [JsonPropertyName("html_url")]
    public string? HtmlUrl { get; init; }

    [JsonPropertyName("draft")]
    public bool Draft { get; init; }

    [JsonPropertyName("prerelease")]
    public bool Prerelease { get; init; }

    [JsonPropertyName("assets")]
    public IReadOnlyList<ReleaseAssetDto>? Assets { get; init; }
}

internal sealed record ReleaseAssetDto
{
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    [JsonPropertyName("size")]
    public long Size { get; init; }

    [JsonPropertyName("browser_download_url")]
    public string? BrowserDownloadUrl { get; init; }
}

[JsonSerializable(typeof(ReleaseDto))]
internal sealed partial class GitHubJsonContext : JsonSerializerContext;
