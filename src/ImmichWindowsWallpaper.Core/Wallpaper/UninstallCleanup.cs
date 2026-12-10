using ImmichWindowsWallpaper.Core.IO;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.State;

namespace ImmichWindowsWallpaper.Core.Wallpaper;

/// <summary>DIST-4: deinstalator przywraca tapetę sprzed pierwszego uruchomienia aplikacji (ta sama kopia co WP-10).</summary>
public static class UninstallCleanup
{
    /// <returns>true, gdy przywrócono zapamiętaną tapetę; false, gdy nie było czego przywracać albo się nie udało.</returns>
    public static bool RestoreOriginalWallpaper(AppPaths paths, IWallpaperSetter setter, IAppLog log)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(setter);
        ArgumentNullException.ThrowIfNull(log);
        if (!File.Exists(paths.StateFile))
        {
            log.Info("Uninstall: no state file, nothing to restore.");
            return false;
        }

        var store = new JsonFileStore<AppState>(paths.StateFile, CoreJsonContext.Default.AppState, static () => new AppState(), AppState.CurrentSchemaVersion, log);
        if (store.Load().Value.OriginalWallpaper is not { } original)
        {
            log.Info("Uninstall: no original wallpaper recorded.");
            return false;
        }

        try
        {
            setter.RestoreOriginal(original);
            log.Info("Uninstall: original wallpaper restored.");
            return true;
        }
#pragma warning disable CA1031 // Deinstalacja nie może się przerwać przez błąd przy tapecie.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            log.Error("Uninstall: restoring the original wallpaper failed.", ex);
            return false;
        }
    }
}
