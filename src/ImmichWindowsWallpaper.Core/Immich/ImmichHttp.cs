using System.Net;
using System.Net.Http.Headers;

namespace ImmichWindowsWallpaper.Core.Immich;

/// <summary>Tworzy <see cref="HttpClient"/> dla Immich: weryfikacja certyfikatów TOFU (CON-6), bez przekierowań i ciasteczek.</summary>
public static class ImmichHttp
{
    public static HttpClient CreateClient(CertificateTrust trust)
    {
        ArgumentNullException.ThrowIfNull(trust);
#pragma warning disable CA2000 // Handler jest własnością HttpClient (disposeHandler: true).
        var handler = new HttpClientHandler
        {
            // DL-1: przekierowanie pełnego rozmiaru do oryginału jest obsługiwane jawnie (powrót do podglądu).
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            UseCookies = false,
            ServerCertificateCustomValidationCallback = trust.Validate,
        };
#pragma warning restore CA2000

        // Limity czasu są ustawiane dla każdego zapytania w ImmichClient.
        var http = new HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(AppInfo.ProductName, AppInfo.Version));
        return http;
    }
}
