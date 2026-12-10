using System.Security.Cryptography;
using ImmichWindowsWallpaper.Core.Settings;

namespace ImmichWindowsWallpaper.Platform;

/// <summary>CON-7: DPAPI w zakresie bieżącego użytkownika Windows. Inny użytkownik ani inny komputer nie odczyta klucza.</summary>
internal sealed class DpapiSecretProtector : ISecretProtector
{
    private static readonly byte[] Entropy = "ImmichWindowsWallpaper.ApiKey.v1"u8.ToArray();

    public byte[] Protect(byte[] plaintext) => ProtectedData.Protect(plaintext, Entropy, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(byte[] protectedData) => ProtectedData.Unprotect(protectedData, Entropy, DataProtectionScope.CurrentUser);
}
