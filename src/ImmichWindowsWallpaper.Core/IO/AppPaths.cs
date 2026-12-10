namespace ImmichWindowsWallpaper.Core.IO;

/// <summary>Ścieżki plików aplikacji. Wszystko leży w jednym folderze danych (CACHE-1: nigdy w %TEMP%).</summary>
public sealed class AppPaths
{
    public AppPaths(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        DataDirectory = dataDirectory;
    }

    /// <summary>Np. <c>%LOCALAPPDATA%\ImmichWindowsWallpaper</c>.</summary>
    public string DataDirectory { get; }

    public string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    public string StateFile => Path.Combine(DataDirectory, "state.json");

    /// <summary>NET-4: ostatnio wybrany adres serwera dla każdej sieci.</summary>
    public string NetworkStateFile => Path.Combine(DataDirectory, "network.json");

    public string CacheDirectory => Path.Combine(DataDirectory, "cache");

    public string LogsDirectory => Path.Combine(DataDirectory, "logs");

    /// <summary>Kopia oryginalnej tapety użytkownika (WP-10).</summary>
    public string OriginalWallpaperDirectory => Path.Combine(DataDirectory, "original");

    /// <summary>ALB-1: miniatury okładek albumów (kreator, ustawienia).</summary>
    public string AlbumCoversDirectory => Path.Combine(DataDirectory, "covers");

    /// <summary>Ścieżki dla standardowej instalacji: <c>%LOCALAPPDATA%\ImmichWindowsWallpaper</c>.</summary>
    public static AppPaths ForLocalAppData(string localAppDataPath) => new(AppInfo.GetDataDirectory(localAppDataPath));

    public void EnsureCreated()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(CacheDirectory);
        Directory.CreateDirectory(LogsDirectory);
    }
}
