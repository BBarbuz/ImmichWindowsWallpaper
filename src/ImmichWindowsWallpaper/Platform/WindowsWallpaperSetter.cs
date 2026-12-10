using System.ComponentModel;
using System.Runtime.InteropServices;
using ImmichWindowsWallpaper.Core.Cache;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.State;
using ImmichWindowsWallpaper.Core.Wallpaper;
using Microsoft.Win32;

namespace ImmichWindowsWallpaper.Platform;

/// <summary>
/// WP-5, WP-6: ustawia tapetę przez IDesktopWallpaper (to samo zdjęcie na wszystkich monitorach albo jedno rozciągnięte),
/// a gdy COM zawiedzie, przez SystemParametersInfo z wpisami w rejestrze.
/// </summary>
internal sealed class WindowsWallpaperSetter(IAppLog log) : IWallpaperSetter
{
    private const string DesktopKey = @"Control Panel\Desktop";
    private const string ColorsKey = @"Control Panel\Colors";

    public void SetWallpaper(WallpaperRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        string? applied = null;
        try
        {
            StaThread.Run(() => WithDesktopWallpaper(wallpaper =>
            {
                wallpaper.SetPosition(ToPosition(request.Fit));
                wallpaper.SetBackgroundColor(request.Background.ToColorRef());

                // null = wszystkie monitory (WP-6).
                wallpaper.SetWallpaper(null, request.ImagePath);
                applied = ReadWallpaperPath(wallpaper);
            }));
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException or ArgumentException)
        {
            log.Warn("IDesktopWallpaper failed; falling back to SystemParametersInfo.", ex);
            SetWithSystemParametersInfo(request.ImagePath, ToPosition(request.Fit), request.Background);
            return;
        }

        if (IsSamePath(applied, request.ImagePath))
        {
            return;
        }

        // WP-9: Windows przyjął polecenie, ale tapeta jest inna (np. Windows bez aktywacji): jeszcze próba przez SPI.
        log.Warn("The wallpaper read back after setting it differs; retrying with SystemParametersInfo.");
        SetWithSystemParametersInfo(request.ImagePath, ToPosition(request.Fit), request.Background);
        using var desktop = Registry.CurrentUser.OpenSubKey(DesktopKey);
        if (!IsSamePath(desktop?.GetValue("WallPaper") as string, request.ImagePath))
        {
            throw new WallpaperNotAppliedException("Windows kept a different wallpaper after it was set.");
        }
    }

    /// <summary>Pusty odczyt (np. różne tapety na monitorach) nie jest dowodem porażki.</summary>
    internal static bool IsSamePath(string? actual, string expected)
    {
        if (string.IsNullOrEmpty(actual))
        {
            return true;
        }

        try
        {
            return string.Equals(Path.GetFullPath(actual), Path.GetFullPath(expected), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>WP-10: oryginalny plik, jego kopia, a gdy obu brak, sam kolor tła (pusta ścieżka).</summary>
    public void RestoreOriginal(OriginalWallpaper original)
    {
        ArgumentNullException.ThrowIfNull(original);
        var path = new[] { original.SourcePath, original.BackupPath }.FirstOrDefault(p => !string.IsNullOrEmpty(p) && File.Exists(p)) ?? string.Empty;
        var position = Enum.TryParse<DesktopWallpaperPosition>(original.Fit, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : DesktopWallpaperPosition.Fill;
        var background = RgbColor.ParseOrDefault(original.BackgroundColor);

        if (path.Length > 0)
        {
            try
            {
                StaThread.Run(() => WithDesktopWallpaper(wallpaper =>
                {
                    wallpaper.SetPosition(position);
                    wallpaper.SetBackgroundColor(background.ToColorRef());
                    wallpaper.SetWallpaper(null, path);
                }));
                return;
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException or ArgumentException)
            {
                log.Warn("IDesktopWallpaper failed to restore; falling back to SystemParametersInfo.", ex);
            }
        }

        SetWithSystemParametersInfo(path, position, background);
    }

    public OriginalWallpaper? CaptureCurrent(string backupDirectory, DateTimeOffset nowUtc)
    {
        string? path = null;
        string? fit = null;
        string? background = null;
        try
        {
            StaThread.Run(() => WithDesktopWallpaper(wallpaper =>
            {
                path = ReadWallpaperPath(wallpaper);
                fit = wallpaper.GetPosition().ToString();
                background = RgbColor.FromColorRef(wallpaper.GetBackgroundColor()).ToString();
            }));
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException)
        {
            log.Warn("IDesktopWallpaper could not read the current wallpaper; using the registry.", ex);
            using var key = Registry.CurrentUser.OpenSubKey(DesktopKey);
            path = key?.GetValue("WallPaper") as string;
        }

        return new OriginalWallpaper
        {
            SourcePath = string.IsNullOrEmpty(path) ? null : path,
            BackupPath = BackupOriginal(path, backupDirectory),
            Fit = fit,
            BackgroundColor = background,
            CapturedUtc = nowUtc,
        };
    }

    internal static DesktopWallpaperPosition ToPosition(WallpaperFit fit) => fit switch
    {
        WallpaperFit.Fit => DesktopWallpaperPosition.Fit,
        WallpaperFit.Stretch => DesktopWallpaperPosition.Stretch,
        WallpaperFit.Center => DesktopWallpaperPosition.Center,
        WallpaperFit.Span => DesktopWallpaperPosition.Span,
        _ => DesktopWallpaperPosition.Fill,
    };

    /// <summary>Wartość WallpaperStyle w rejestrze dla trybu awaryjnego.</summary>
    internal static string ToRegistryStyle(DesktopWallpaperPosition position) => position switch
    {
        DesktopWallpaperPosition.Fit => "6",
        DesktopWallpaperPosition.Stretch => "2",
        DesktopWallpaperPosition.Center or DesktopWallpaperPosition.Tile => "0",
        DesktopWallpaperPosition.Span => "22",
        _ => "10",
    };

    private static void WithDesktopWallpaper(Action<IDesktopWallpaper> action)
    {
        var wallpaper = (IDesktopWallpaper)new DesktopWallpaperCoClass();
        try
        {
            action(wallpaper);
        }
        finally
        {
            Marshal.FinalReleaseComObject(wallpaper);
        }
    }

    private static string? ReadWallpaperPath(IDesktopWallpaper wallpaper)
    {
        // Przy różnych tapetach na monitorach wywołanie dla wszystkich monitorów zwraca pusty tekst; bierzemy pierwszy monitor.
        var path = wallpaper.GetWallpaper(null);
        if (string.IsNullOrEmpty(path) && wallpaper.GetMonitorDevicePathCount() > 0)
        {
            path = wallpaper.GetWallpaper(wallpaper.GetMonitorDevicePathAt(0));
        }

        return path;
    }

    private string? BackupOriginal(string? path, string backupDirectory)
    {
        try
        {
            // Oryginał mógł zostać skasowany; Windows trzyma wtedy przetworzoną kopię, którą nadpisze nasza pierwsza zmiana.
            var source = !string.IsNullOrEmpty(path) && File.Exists(path)
                ? path
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Windows", "Themes", "TranscodedWallpaper");

            if (!File.Exists(source))
            {
                return null;
            }

            var format = ImageFormatSniffer.Detect(source);
            var extension = format == ImageFormat.Unknown ? Path.GetExtension(source) : ImageFormatSniffer.GetExtension(format);
            Directory.CreateDirectory(backupDirectory);
            var destination = Path.Combine(backupDirectory, "original-wallpaper" + (string.IsNullOrEmpty(extension) ? ".img" : extension));
            File.Copy(source, destination, overwrite: true);
            return destination;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warn("Could not back up the original wallpaper file.", ex);
            return null;
        }
    }

    private static void SetWithSystemParametersInfo(string imagePath, DesktopWallpaperPosition position, RgbColor color)
    {
        using (var desktop = Registry.CurrentUser.CreateSubKey(DesktopKey, writable: true))
        {
            desktop.SetValue("WallpaperStyle", ToRegistryStyle(position));
            desktop.SetValue("TileWallpaper", position == DesktopWallpaperPosition.Tile ? "1" : "0");
        }

        using (var colors = Registry.CurrentUser.CreateSubKey(ColorsKey, writable: true))
        {
            colors.SetValue("Background", $"{color.R} {color.G} {color.B}");
        }

        NativeMethods.SetSysColors(1, [NativeMethods.ColorDesktop], [color.ToColorRef()]);

        if (!NativeMethods.SystemParametersInfo(
                NativeMethods.SpiSetDeskWallpaper,
                0,
                imagePath,
                NativeMethods.SpifUpdateIniFile | NativeMethods.SpifSendChange))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }
}
