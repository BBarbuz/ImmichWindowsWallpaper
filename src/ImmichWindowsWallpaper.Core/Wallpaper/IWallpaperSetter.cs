using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.State;

namespace ImmichWindowsWallpaper.Core.Wallpaper;

/// <summary>WP-5, WP-6: tapeta do ustawienia, to samo zdjęcie na wszystkich monitorach albo rozciągnięte na wszystkie.</summary>
public sealed record WallpaperRequest(string ImagePath, WallpaperFit Fit, RgbColor Background);

/// <summary>Ustawianie tapety w systemie. Na Windows: <c>IDesktopWallpaper</c>, awaryjnie <c>SystemParametersInfo</c>.</summary>
public interface IWallpaperSetter
{
    void SetWallpaper(WallpaperRequest request);

    /// <summary>WP-10: odczytuje bieżącą tapetę i zapisuje kopię pliku w <paramref name="backupDirectory"/>.</summary>
    OriginalWallpaper? CaptureCurrent(string backupDirectory, DateTimeOffset nowUtc);

    /// <summary>
    /// WP-10: przywraca zapamiętaną tapetę: oryginalny plik, a gdy zniknął, jego kopię. Bez pliku zostaje sam kolor tła.
    /// </summary>
    void RestoreOriginal(OriginalWallpaper original);
}
