using System.Runtime.InteropServices;
using ImmichWindowsWallpaper.Core;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Notifications;
using Microsoft.Win32;

namespace ImmichWindowsWallpaper.Platform;

/// <summary>
/// OFF-4, DIST-2: tożsamość aplikacji w Windows. Instalator (M6) tworzy skrót w menu Start
/// <see cref="StartMenuShortcutName"/> z identyfikatorem <see cref="AppUserModelId"/>; bez niego (wersja przenośna)
/// powiadomienia są dymkami ikony w zasobniku, a aktualizacja otwiera stronę wydania.
/// </summary>
internal static partial class AppIdentity
{
    /// <summary>Ten sam identyfikator musi mieć skrót w menu Start tworzony przez instalator.</summary>
    public const string AppUserModelId = "BBarbuz.ImmichWindowsWallpaper";

    public const string StartMenuShortcutName = AppInfo.ProductName + ".lnk";

    public static string StartMenuShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), StartMenuShortcutName);

    /// <summary>DIST-1: folder instalacji dla jednego użytkownika.</summary>
    public static string InstallDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppInfo.ProductName);

    /// <summary>OFF-4: natywne powiadomienia wymagają skrótu z identyfikatorem aplikacji.</summary>
    public static bool HasStartMenuShortcut => File.Exists(StartMenuShortcutPath);

    /// <summary>UPD-1: aktualizacja instalatorem tylko dla wersji zainstalowanej instalatorem (nie kopii deweloperskiej).</summary>
    public static bool IsInstalled =>
        HasStartMenuShortcut
        && Environment.ProcessPath is { } exe
        && Path.GetFullPath(exe).StartsWith(Path.GetFullPath(InstallDirectory) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    public static void ApplyToProcess()
    {
        // Grupowanie na pasku zadań i powiązanie powiadomień ze skrótem w menu Start.
        _ = SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
    }

    /// <summary>
    /// OFF-4: adres <c>immich-wallpaper:</c> (przyciski powiadomień) uruchamia tę aplikację. Wpis w HKCU, bez administratora;
    /// zapisywany tylko, gdy jest inny niż oczekiwany. Deinstalator (M6) go usuwa.
    /// </summary>
    public static void RegisterProtocol(IAppLog log)
    {
        if (Environment.ProcessPath is not { } exe)
        {
            return;
        }

        var command = $"\"{exe}\" \"%1\"";
        var keyPath = $@"Software\Classes\{NotificationLinks.Scheme}";
        try
        {
            using (var existing = Registry.CurrentUser.OpenSubKey(keyPath + @"\shell\open\command"))
            {
                if (existing?.GetValue(null) as string == command)
                {
                    return;
                }
            }

            using var key = Registry.CurrentUser.CreateSubKey(keyPath, writable: true);
            key.SetValue(null, $"URL:{AppInfo.ProductName}");
            key.SetValue("URL Protocol", string.Empty);
            using var open = key.CreateSubKey(@"shell\open\command", writable: true);
            open.SetValue(null, command);
            log.Info($"Registered the {NotificationLinks.Scheme}: link for notification buttons.");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            log.Warn("Could not register the link for notification buttons.", ex);
        }
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SetCurrentProcessExplicitAppUserModelID(string appId);
}
