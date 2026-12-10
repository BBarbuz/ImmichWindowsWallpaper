namespace ImmichWindowsWallpaper.Core.Wallpaper;

/// <summary>WP-9: rodzaj tła pulpitu wybrany w ustawieniach Windows.</summary>
public enum DesktopBackgroundMode
{
    Unknown,
    Picture,
    SolidColor,
    Slideshow,
    Spotlight,
}

/// <summary>WP-9: konflikt z ustawieniami Windows, który blokuje albo zastępuje zmianę tapety.</summary>
public enum WallpaperConflict
{
    None,

    /// <summary>Użytkownik włączył pokaz slajdów Windows; aplikacja wstrzymała zmiany.</summary>
    Slideshow,

    /// <summary>Użytkownik włączył Windows Spotlight jako tło; aplikacja wstrzymała zmiany.</summary>
    Spotlight,

    /// <summary>Tapeta zablokowana zasadami (np. komputer firmowy).</summary>
    PolicyLocked,

    /// <summary>Windows przyjął polecenie, ale tapeta się nie zmieniła (np. Windows bez aktywacji).</summary>
    NotApplied,
}

/// <summary>WP-9: odczyt ustawień Windows, które mogą kolidować ze zmianą tapety. Odczyt nie wymaga uprawnień administratora.</summary>
public interface IWallpaperEnvironment
{
    DesktopBackgroundMode GetBackgroundMode();

    /// <summary>Zasady grupy wymuszają tapetę albo zabraniają jej zmiany.</summary>
    bool IsWallpaperLockedByPolicy();
}

/// <summary>WP-9: system przyjął polecenie zmiany tapety, ale po odczycie tapeta jest inna.</summary>
public sealed class WallpaperNotAppliedException : Exception
{
    public WallpaperNotAppliedException()
    {
    }

    public WallpaperNotAppliedException(string message)
        : base(message)
    {
    }

    public WallpaperNotAppliedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
