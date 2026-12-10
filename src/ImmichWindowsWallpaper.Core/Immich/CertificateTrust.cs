using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ImmichWindowsWallpaper.Core.Immich;

/// <summary>CON-6: certyfikat zaakceptowany przez użytkownika dla adresu <c>host:port</c> (odcisk SHA-256, hex).</summary>
public sealed record TrustedCertificate(string Endpoint, string Sha256);

/// <summary>Certyfikat odrzucony przy połączeniu, do pokazania użytkownikowi.</summary>
public sealed record ServerCertificateInfo(
    string Endpoint,
    string Sha256,
    string Subject,
    string Issuer,
    DateTimeOffset NotBefore,
    DateTimeOffset NotAfter,
    SslPolicyErrors Errors)
{
    /// <summary>Odcisk w postaci „AB:CD:…”, jak w przeglądarkach.</summary>
    public string FormattedSha256 => string.Join(':', Enumerable.Range(0, Sha256.Length / 2).Select(i => Sha256.Substring(i * 2, 2)));
}

/// <summary>
/// CON-6: HTTPS z publicznym certyfikatem działa od razu. Certyfikat, którego system nie uznaje (np. self-signed),
/// jest przyjmowany tylko wtedy, gdy jego odcisk SHA-256 został zaakceptowany przez użytkownika dla tego samego
/// <c>host:port</c> (TOFU). Odrzucony certyfikat jest zapamiętywany, żeby UI mogło pokazać odcisk i zapytać.
/// </summary>
public sealed class CertificateTrust
{
    private readonly ConcurrentDictionary<string, string> _pinned = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ServerCertificateInfo> _rejected = new(StringComparer.OrdinalIgnoreCase);

    public CertificateTrust(IEnumerable<TrustedCertificate>? trusted = null)
    {
        foreach (var certificate in trusted ?? [])
        {
            Trust(certificate);
        }
    }

    public IReadOnlyList<TrustedCertificate> Trusted =>
        [.. _pinned.Select(p => new TrustedCertificate(p.Key, p.Value)).OrderBy(c => c.Endpoint, StringComparer.Ordinal)];

    public static string GetEndpoint(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        return string.Create(CultureInfo.InvariantCulture, $"{uri.IdnHost.ToLowerInvariant()}:{uri.Port}");
    }

    public static string GetSha256(X509Certificate2 certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        return certificate.GetCertHashString(HashAlgorithmName.SHA256).ToUpperInvariant();
    }

    public void Trust(TrustedCertificate certificate)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        _pinned[certificate.Endpoint] = certificate.Sha256.Replace(":", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
    }

    public bool IsPinned(string endpoint) => _pinned.ContainsKey(endpoint);

    /// <summary>Zwraca i zapomina certyfikat odrzucony ostatnio dla adresu.</summary>
    public ServerCertificateInfo? TakeRejected(string endpoint) => _rejected.TryRemove(endpoint, out var info) ? info : null;

    /// <summary>Wywoływane przez <see cref="HttpClientHandler.ServerCertificateCustomValidationCallback"/>.</summary>
    public bool Validate(HttpRequestMessage request, X509Certificate2? certificate, X509Chain? chain, SslPolicyErrors errors)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (errors == SslPolicyErrors.None)
        {
            return true;
        }

        if (certificate is null || request.RequestUri is null)
        {
            return false;
        }

        var endpoint = GetEndpoint(request.RequestUri);
        var sha256 = GetSha256(certificate);
        if (_pinned.TryGetValue(endpoint, out var pinned) && string.Equals(pinned, sha256, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        _rejected[endpoint] = new ServerCertificateInfo(
            endpoint,
            sha256,
            certificate.Subject,
            certificate.Issuer,
            new DateTimeOffset(certificate.NotBefore.ToUniversalTime(), TimeSpan.Zero),
            new DateTimeOffset(certificate.NotAfter.ToUniversalTime(), TimeSpan.Zero),
            errors);
        return false;
    }
}
