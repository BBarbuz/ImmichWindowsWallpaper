using System.Security.Cryptography;
using ImmichWindowsWallpaper.Core.Settings;

namespace ImmichWindowsWallpaper.Core.Tests.Support;

/// <summary>Udawane szyfrowanie zamiast DPAPI (prawdziwe DPAPI testują testy Windows).</summary>
public sealed class XorProtector : ISecretProtector
{
    public byte[] Protect(byte[] plaintext) => [0x01, .. plaintext.Select(b => (byte)(b ^ 0x5A))];

    public byte[] Unprotect(byte[] protectedData) =>
        protectedData.Length > 0 && protectedData[0] == 0x01
            ? [.. protectedData.Skip(1).Select(b => (byte)(b ^ 0x5A))]
            : throw new CryptographicException("Not protected by this user.");
}
