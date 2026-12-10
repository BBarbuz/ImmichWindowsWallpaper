using System.Reflection;

namespace ImmichWindowsWallpaper.Core;

/// <summary>Podstawowe informacje o aplikacji, wspólne dla UI, logów i diagnostyki.</summary>
public static class AppInfo
{
    /// <summary>Nazwa produktu, używana m.in. w nazwie folderu danych i nazwie klucza API.</summary>
    public const string ProductName = "ImmichWindowsWallpaper";

    /// <summary>Wersja aplikacji w formacie SemVer (bez metadanych buildu).</summary>
    public static string Version { get; } = ReadVersion();

    /// <summary>
    /// Ścieżka katalogu danych aplikacji wewnątrz podanego katalogu lokalnych danych użytkownika
    /// (na Windows: <c>%LOCALAPPDATA%</c>). CACHE-1: nigdy w <c>%TEMP%</c>.
    /// </summary>
    public static string GetDataDirectory(string localAppDataPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localAppDataPath);
        return Path.Combine(localAppDataPath, ProductName);
    }

    private static string ReadVersion()
    {
        var informational = typeof(AppInfo).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        if (string.IsNullOrEmpty(informational))
        {
            return "0.0.0";
        }

        // Odcina metadane buildu (np. "+<sha commita>").
        var plus = informational.IndexOf('+', StringComparison.Ordinal);
        return plus >= 0 ? informational[..plus] : informational;
    }
}
