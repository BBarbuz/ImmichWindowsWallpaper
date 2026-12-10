using System.Text;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Platform;

namespace ImmichWindowsWallpaper.Tests;

public sealed class DpapiSecretProtectorTests
{
    [Fact]
    public void CON7_ProtectAndUnprotect_RoundTrips_AndCiphertextDiffersFromPlaintext()
    {
        var protector = new DpapiSecretProtector();
        var plaintext = Encoding.UTF8.GetBytes("immich-api-key-1234567890");

        var protectedData = protector.Protect(plaintext);

        Assert.NotEqual(plaintext, protectedData);
        Assert.DoesNotContain("immich-api-key", Encoding.UTF8.GetString(protectedData), StringComparison.Ordinal);
        Assert.Equal(plaintext, protector.Unprotect(protectedData));
    }

    [Fact]
    public void CON7_ApiKeyVault_WithRealDpapi_StoresOnlyCiphertext()
    {
        const string ApiKey = "QmFzZTY0LWxvb2tpbmcta2V5LXZhbHVl";
        var vault = new ApiKeyVault(new DpapiSecretProtector(), new SecretMasker());

        var settings = vault.WithApiKey(new AppSettings(), ApiKey);

        Assert.NotNull(settings.ProtectedApiKey);
        Assert.DoesNotContain(ApiKey, settings.ProtectedApiKey, StringComparison.Ordinal);
        Assert.Equal(ApiKey, vault.ReadApiKey(settings));
    }
}
