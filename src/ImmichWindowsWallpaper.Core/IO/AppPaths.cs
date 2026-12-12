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

    /// <summary>OFF-2: kiedy które powiadomienie pokazano i które wyciszono („Nie przypominaj”).</summary>
    public string AlertsFile => Path.Combine(DataDirectory, "alerts.json");

    /// <summary>UPD-1: stan sprawdzania aktualizacji.</summary>
    public string UpdatesFile => Path.Combine(DataDirectory, "updates.json");

    /// <summary>UPD-1: pobrane instalatory nowych wersji (nigdy w %TEMP%).</summary>
    public string UpdatesDirectory => Path.Combine(DataDirectory, "updates");

    public string CacheDirectory => Path.Combine(DataDirectory, "cache");

    public string LogsDirectory => Path.Combine(DataDirectory, "logs");

    /// <summary>Kopia oryginalnej tapety użytkownika (WP-10).</summary>
    public string OriginalWallpaperDirectory => Path.Combine(DataDirectory, "original");

    /// <summary>ALB-1: miniatury okładek albumów (kreator, ustawienia).</summary>
    public string AlbumCoversDirectory => Path.Combine(DataDirectory, "covers");

    /// <summary>Plik-znacznik wersji przenośnej (ZIP): leży obok pliku .exe.</summary>
    public const string PortableMarkerFileName = "portable";

    /// <summary>Folder danych wersji przenośnej, obok pliku .exe.</summary>
    public const string PortableDataFolderName = "data";

    /// <summary>Ścieżki dla standardowej instalacji: <c>%LOCALAPPDATA%\ImmichWindowsWallpaper</c>.</summary>
    public static AppPaths ForLocalAppData(string localAppDataPath) => new(AppInfo.GetDataDirectory(localAppDataPath));

    /// <summary>
    /// Wersja przenośna (plik <see cref="PortableMarkerFileName"/> obok .exe): dane w folderze <c>data</c> obok programu.
    /// W przeciwnym razie (instalator, winget) <c>%LOCALAPPDATA%\ImmichWindowsWallpaper</c>, osobno od plików programu,
    /// więc aktualizacja ich nie rusza (UPD-3).
    /// </summary>
    public static AppPaths Resolve(string? executableDirectory, string localAppDataPath)
    {
        if (!string.IsNullOrEmpty(executableDirectory) && IsPortable(executableDirectory))
        {
            return new AppPaths(Path.Combine(executableDirectory, PortableDataFolderName));
        }

        return ForLocalAppData(localAppDataPath);
    }

    public static bool IsPortable(string executableDirectory) =>
        File.Exists(Path.Combine(executableDirectory, PortableMarkerFileName));

    public void EnsureCreated()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(CacheDirectory);
        Directory.CreateDirectory(LogsDirectory);
    }
}
