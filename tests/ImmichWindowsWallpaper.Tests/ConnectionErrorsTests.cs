using System.Globalization;
using System.Net.Security;
using ImmichWindowsWallpaper.Core.Immich;

namespace ImmichWindowsWallpaper.Tests;

public sealed class ConnectionErrorsTests
{
    public static TheoryData<ImmichErrorKind> Kinds() => [.. Enum.GetValues<ImmichErrorKind>()];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void CON4_EveryErrorKind_HasMessageInBothLanguages(ImmichErrorKind kind)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var culture in new[] { "pl-PL", "en-US" })
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
                var text = ConnectionErrors.Describe(new ImmichException(kind, "detail") { ServerVersion = new ImmichServerVersion(1, 100, 0) });
                Assert.False(string.IsNullOrWhiteSpace(text));
                Assert.DoesNotContain("{0}", text, StringComparison.Ordinal);
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public void CON4_MissingPermission_NamesThePermission()
    {
        var text = ConnectionErrors.Describe(new ImmichException(ImmichErrorKind.MissingPermission, "x") { MissingPermissions = ["asset.view"] });

        Assert.Contains("asset.view", text, StringComparison.Ordinal);
    }

    [Fact]
    public void CON6_CertificatePrompt_ShowsFingerprint()
    {
        var info = new ServerCertificateInfo("nas.local:443", new string('A', 64), "CN=nas", "CN=nas", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddYears(1), SslPolicyErrors.RemoteCertificateChainErrors);

        Assert.Contains(info.FormattedSha256, ConnectionErrors.DescribeCertificate(info, changed: false), StringComparison.Ordinal);
        Assert.Contains(info.FormattedSha256, ConnectionErrors.DescribeCertificate(info, changed: true), StringComparison.Ordinal);
    }
}
