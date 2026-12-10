using ImmichWindowsWallpaper.Core;
using Microsoft.Win32;

namespace ImmichWindowsWallpaper.Platform;

/// <summary>
/// DIST-2: autostart przez <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c>, bez uprawnień administratora.
/// Kreator włącza go na końcu; w ustawieniach (Zaawansowane) można go wyłączyć.
/// </summary>
internal static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Polecenie w rejestrze: ścieżka bieżącego .exe w cudzysłowie.</summary>
    public static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(AppInfo.ProductName) is string value && value.Length > 0;
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (enabled)
        {
            key.SetValue(AppInfo.ProductName, Command, RegistryValueKind.String);
        }
        else
        {
            key.DeleteValue(AppInfo.ProductName, throwOnMissingValue: false);
        }
    }
}
