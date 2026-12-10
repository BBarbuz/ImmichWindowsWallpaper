using ImmichWindowsWallpaper.Core.Wallpaper;

namespace ImmichWindowsWallpaper.Core.Tests.Support;

/// <summary>WP-9: udawane ustawienia tła Windows.</summary>
public sealed class FakeWallpaperEnvironment : IWallpaperEnvironment
{
    public DesktopBackgroundMode Mode { get; set; } = DesktopBackgroundMode.Picture;

    public bool Locked { get; set; }

    public bool Throw { get; set; }

    public DesktopBackgroundMode GetBackgroundMode() =>
        Throw ? throw new InvalidOperationException("Simulated registry failure.") : Mode;

    public bool IsWallpaperLockedByPolicy() =>
        Throw ? throw new InvalidOperationException("Simulated registry failure.") : Locked;
}
