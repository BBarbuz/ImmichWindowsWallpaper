using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ImmichWindowsWallpaper.Core.Immich;

namespace ImmichWindowsWallpaper.Core.Tests;

public sealed class CertificateTrustTests
{
    private static X509Certificate2 SelfSigned(string name)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
    }

    private static HttpRequestMessage Request(string url) => new(HttpMethod.Get, url);

    [Fact]
    public void CON6_PublicCertificate_IsAccepted()
    {
        using var certificate = SelfSigned("public");
        using var request = Request("https://photos.example.com/api/server/ping");

        Assert.True(new CertificateTrust().Validate(request, certificate, null, SslPolicyErrors.None));
    }

    [Fact]
    public void CON6_SelfSigned_IsRejected_AndOfferedToUser_ThenTrustedForThatAddressOnly()
    {
        using var certificate = SelfSigned("nas");
        using var request = Request("https://192.168.1.10:2283/api/server/ping");
        var trust = new CertificateTrust();

        Assert.False(trust.Validate(request, certificate, null, SslPolicyErrors.RemoteCertificateChainErrors));
        var offered = trust.TakeRejected("192.168.1.10:2283");
        Assert.NotNull(offered);
        Assert.Equal(CertificateTrust.GetSha256(certificate), offered.Sha256);
        Assert.Contains("CN=nas", offered.Subject, StringComparison.Ordinal);
        Assert.Matches("^([0-9A-F]{2}:){31}[0-9A-F]{2}$", offered.FormattedSha256);

        trust.Trust(new TrustedCertificate(offered.Endpoint, offered.Sha256));
        Assert.True(trust.Validate(request, certificate, null, SslPolicyErrors.RemoteCertificateChainErrors));

        using var otherPort = Request("https://192.168.1.10:8443/");
        Assert.False(trust.Validate(otherPort, certificate, null, SslPolicyErrors.RemoteCertificateChainErrors));
    }

    [Fact]
    public void CON6_ChangedCertificate_IsRejected_EvenForTrustedAddress()
    {
        using var original = SelfSigned("nas");
        using var replaced = SelfSigned("nas");
        using var request = Request("https://nas.local/");
        var trust = new CertificateTrust([new TrustedCertificate("nas.local:443", CertificateTrust.GetSha256(original))]);

        Assert.False(trust.Validate(request, replaced, null, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.True(trust.IsPinned("nas.local:443"));
        Assert.Equal(CertificateTrust.GetSha256(replaced), trust.TakeRejected("nas.local:443")?.Sha256);
    }

    [Fact]
    public void CON6_FingerprintWithColons_IsAccepted()
    {
        using var certificate = SelfSigned("nas");
        using var request = Request("https://nas.local/");
        var formatted = string.Join(':', Enumerable.Range(0, 32).Select(i => CertificateTrust.GetSha256(certificate).Substring(i * 2, 2))).ToLowerInvariant();
        var trust = new CertificateTrust([new TrustedCertificate("nas.local:443", formatted)]);

        Assert.True(trust.Validate(request, certificate, null, SslPolicyErrors.RemoteCertificateChainErrors));
    }
}
