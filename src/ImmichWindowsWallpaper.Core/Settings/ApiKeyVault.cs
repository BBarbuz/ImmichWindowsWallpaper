using System.Security.Cryptography;
using System.Text;
using ImmichWindowsWallpaper.Core.Logging;

namespace ImmichWindowsWallpaper.Core.Settings;

/// <summary>Zapis i odczyt klucza API w ustawieniach, zawsze w postaci zaszyfrowanej (CON-7).</summary>
public sealed class ApiKeyVault(ISecretProtector protector, SecretMasker masker)
{
    public AppSettings WithApiKey(AppSettings settings, string? apiKey)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (string.IsNullOrEmpty(apiKey))
        {
            return settings with { ProtectedApiKey = null };
        }

        masker.Register(apiKey);
        var protectedBytes = protector.Protect(Encoding.UTF8.GetBytes(apiKey));
        return settings with { ProtectedApiKey = Convert.ToBase64String(protectedBytes) };
    }

    /// <summary>Zwraca klucz API albo null, gdy go nie ma lub nie da się go odszyfrować (np. inny użytkownik Windows).</summary>
    public string? ReadApiKey(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (string.IsNullOrEmpty(settings.ProtectedApiKey))
        {
            return null;
        }

        try
        {
            var apiKey = Encoding.UTF8.GetString(protector.Unprotect(Convert.FromBase64String(settings.ProtectedApiKey)));
            masker.Register(apiKey);
            return apiKey;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return null;
        }
    }
}
