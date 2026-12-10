using System.Runtime.InteropServices;
using ImmichWindowsWallpaper.Core.Wallpaper;
using Microsoft.Win32;

namespace ImmichWindowsWallpaper.Platform;

/// <summary>
/// WP-9: odczyt ustawień tła Windows bez uprawnień administratora: rodzaj tła (obraz, kolor, pokaz slajdów, Spotlight)
/// i zasady grupy blokujące zmianę tapety.
/// </summary>
internal sealed class WindowsWallpaperEnvironment : IWallpaperEnvironment
{
    /// <summary>Rodzaj tła z ustawień Personalizacja → Tło (0 obraz, 1 kolor, 2 pokaz slajdów, 3 Spotlight w Windows 11).</summary>
    private const string WallpapersKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers";
    private const string SpotlightKey = @"Software\Microsoft\Windows\CurrentVersion\DesktopSpotlight\Settings";
    private const string SystemPoliciesKey = @"Software\Microsoft\Windows\CurrentVersion\Policies\System";
    private const string ActiveDesktopPoliciesKey = @"Software\Microsoft\Windows\CurrentVersion\Policies\ActiveDesktop";

    /// <summary>DESKTOP_SLIDESHOW_STATE: DSS_ENABLED | DSS_SLIDESHOW.</summary>
    private const uint SlideshowRunning = 0x1 | 0x2;

    public DesktopBackgroundMode GetBackgroundMode()
    {
        using (var key = Registry.CurrentUser.OpenSubKey(WallpapersKey))
        {
            if (key?.GetValue("BackgroundType") is int type)
            {
                return FromBackgroundType(type);
            }
        }

        // Starsze kompilacje bez BackgroundType: Spotlight z jego własnego klucza, pokaz slajdów z IDesktopWallpaper.
        using (var spotlight = Registry.CurrentUser.OpenSubKey(SpotlightKey))
        {
            if (spotlight?.GetValue("EnabledState") is int enabled && enabled == 1)
            {
                return DesktopBackgroundMode.Spotlight;
            }
        }

        try
        {
            uint status = 0;
            StaThread.Run(() =>
            {
                var wallpaper = (IDesktopWallpaper)new DesktopWallpaperCoClass();
                try
                {
                    status = wallpaper.GetStatus();
                }
                finally
                {
                    Marshal.FinalReleaseComObject(wallpaper);
                }
            });
            return (status & SlideshowRunning) == SlideshowRunning ? DesktopBackgroundMode.Slideshow : DesktopBackgroundMode.Picture;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            return DesktopBackgroundMode.Unknown;
        }
    }

    public bool IsWallpaperLockedByPolicy() =>
        IsLocked(Registry.CurrentUser) || IsLocked(Registry.LocalMachine);

    internal static DesktopBackgroundMode FromBackgroundType(int type) => type switch
    {
        0 => DesktopBackgroundMode.Picture,
        1 => DesktopBackgroundMode.SolidColor,
        2 => DesktopBackgroundMode.Slideshow,
        3 => DesktopBackgroundMode.Spotlight,
        _ => DesktopBackgroundMode.Unknown,
    };

    /// <summary>Zasada „Tapeta pulpitu” (wymuszony plik) albo „Nie zezwalaj na zmianę tapety”.</summary>
    private static bool IsLocked(RegistryKey root)
    {
        using (var system = root.OpenSubKey(SystemPoliciesKey))
        {
            if (system?.GetValue("Wallpaper") is string enforced && !string.IsNullOrWhiteSpace(enforced))
            {
                return true;
            }
        }

        using var activeDesktop = root.OpenSubKey(ActiveDesktopPoliciesKey);
        return activeDesktop?.GetValue("NoChangingWallPaper") is int flag && flag != 0;
    }
}

/// <summary>WP-9: czy Windows jest aktywowany (bez aktywacji zmiana tła bywa zablokowana). null, gdy nie wiadomo.</summary>
internal static partial class WindowsActivation
{
    /// <summary>Identyfikator aplikacji „Windows” w usłudze licencjonowania (SLID).</summary>
    private static readonly Guid WindowsAppId = new("55c92734-d682-4d71-983e-d6ec3f16059f");

    public static bool? IsActivated()
    {
        try
        {
            var appId = WindowsAppId;
            var hr = SLIsGenuineLocal(ref appId, out var state, IntPtr.Zero);
            return hr == 0 ? state == 0 : null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    /// <summary>SL_GENUINE_STATE: 0 = SL_GEN_STATE_IS_GENUINE.</summary>
    [LibraryImport("slwga.dll")]
    private static partial int SLIsGenuineLocal(ref Guid appId, out int genuineState, IntPtr uiOptions);
}
