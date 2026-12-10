using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using ImmichWindowsWallpaper.Core.Updates;

namespace ImmichWindowsWallpaper.Platform;

/// <summary>
/// UPD-1: podpis Authenticode instalatora (WinVerifyTrust) i wydawca z certyfikatu. Wydania od 1.0 podpisuje
/// SignPath Foundation (plan podpisu kodu w wymaganiach).
/// </summary>
internal sealed partial class AuthenticodeVerifier(string expectedPublisher) : IInstallerSignatureVerifier
{
    public const string SignPathPublisher = "SignPath Foundation";

    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    public string? Verify(string installerPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(installerPath);
        var result = VerifyTrust(installerPath);
        if (result != 0)
        {
            return $"WinVerifyTrust 0x{result:X8}";
        }

        string subject;
        try
        {
#pragma warning disable SYSLIB0057 // Odczyt certyfikatu podpisu z pliku PE; X509CertificateLoader tego nie obsługuje.
            using var certificate = X509Certificate.CreateFromSignedFile(installerPath);
#pragma warning restore SYSLIB0057
            using var certificate2 = new X509Certificate2(certificate);
            subject = certificate2.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
        }
        catch (System.Security.Cryptography.CryptographicException ex)
        {
            return "no signer certificate: " + ex.Message;
        }

        return string.Equals(subject, expectedPublisher, StringComparison.Ordinal)
            ? null
            : $"signed by '{subject}' instead of '{expectedPublisher}'";
    }

    private static int VerifyTrust(string path)
    {
        var file = new WinTrustFileInfo { StructSize = (uint)Marshal.SizeOf<WinTrustFileInfo>(), FilePath = Marshal.StringToCoTaskMemUni(path) };
        var filePtr = Marshal.AllocCoTaskMem(Marshal.SizeOf<WinTrustFileInfo>());
        var data = new WinTrustData
        {
            StructSize = (uint)Marshal.SizeOf<WinTrustData>(),
            UiChoice = 2, // WTD_UI_NONE
            RevocationChecks = 0, // WTD_REVOKE_NONE: bez sieci; podpis i łańcuch zaufania są sprawdzane
            UnionChoice = 1, // WTD_CHOICE_FILE
            StateAction = 1, // WTD_STATEACTION_VERIFY
            ProvFlags = 0x1000, // WTD_DISABLE_MD2_MD4
        };
        try
        {
            Marshal.StructureToPtr(file, filePtr, fDeleteOld: false);
            data.FileInfo = filePtr;
            var action = GenericVerifyV2;
            var result = WinVerifyTrust(new IntPtr(-1), in action, ref data);
            data.StateAction = 2; // WTD_STATEACTION_CLOSE
            _ = WinVerifyTrust(new IntPtr(-1), in action, ref data);
            return result;
        }
        finally
        {
            Marshal.FreeCoTaskMem(filePtr);
            Marshal.FreeCoTaskMem(file.FilePath);
        }
    }

    [LibraryImport("wintrust.dll")]
    private static partial int WinVerifyTrust(IntPtr hwnd, in Guid action, ref WinTrustData data);

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustFileInfo
    {
        public uint StructSize;
        public IntPtr FilePath;
        public IntPtr FileHandle;
        public IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustData
    {
        public uint StructSize;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public IntPtr FileInfo;
        public uint StateAction;
        public IntPtr StateData;
        public IntPtr UrlReference;
        public uint ProvFlags;
        public uint UiContext;
        public IntPtr SignatureSettings;
    }
}
