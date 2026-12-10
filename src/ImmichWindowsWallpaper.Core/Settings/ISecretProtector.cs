namespace ImmichWindowsWallpaper.Core.Settings;

/// <summary>Szyfrowanie sekretów na dysku. Na Windows: DPAPI w zakresie bieżącego użytkownika (CON-7).</summary>
public interface ISecretProtector
{
    byte[] Protect(byte[] plaintext);

    byte[] Unprotect(byte[] protectedData);
}
