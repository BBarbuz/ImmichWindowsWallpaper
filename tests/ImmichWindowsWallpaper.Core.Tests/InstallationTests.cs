using ImmichWindowsWallpaper.Core.IO;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.State;
using ImmichWindowsWallpaper.Core.Tests.Support;
using ImmichWindowsWallpaper.Core.Wallpaper;

namespace ImmichWindowsWallpaper.Core.Tests;

/// <summary>M6: wersja przenośna, deinstalacja (DIST-4) i ustawienia po aktualizacji (UPD-3).</summary>
public sealed class InstallationTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly ListLog _log = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void Portable_MarkerNextToExe_KeepsDataNextToProgram()
    {
        var exeDir = _dir.Combine("ImmichWindowsWallpaper-0.1.0-portable-x64");
        Directory.CreateDirectory(exeDir);
        File.WriteAllText(Path.Combine(exeDir, AppPaths.PortableMarkerFileName), string.Empty);

        var paths = AppPaths.Resolve(exeDir, _dir.Combine("LocalAppData"));

        Assert.Equal(Path.Combine(exeDir, "data"), paths.DataDirectory);
        Assert.Equal(Path.Combine(exeDir, "data", "cache"), paths.CacheDirectory);
    }

    [Fact]
    public void DIST1_Installed_WithoutMarker_UsesLocalAppData_SeparateFromProgramFiles()
    {
        var localAppData = _dir.Combine("LocalAppData");
        var exeDir = Path.Combine(localAppData, "Programs", AppInfo.ProductName);
        Directory.CreateDirectory(exeDir);

        var paths = AppPaths.Resolve(exeDir, localAppData);

        Assert.Equal(Path.Combine(localAppData, AppInfo.ProductName), paths.DataDirectory);
        Assert.False(paths.DataDirectory.StartsWith(exeDir, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Portable_UnknownExeDirectory_FallsBackToLocalAppData()
    {
        var localAppData = _dir.Combine("LocalAppData");

        Assert.Equal(Path.Combine(localAppData, AppInfo.ProductName), AppPaths.Resolve(null, localAppData).DataDirectory);
    }

    [Fact]
    public void DIST4_Uninstall_RestoresRecordedOriginalWallpaper()
    {
        var paths = new AppPaths(_dir.Combine("data"));
        paths.EnsureCreated();
        var original = new OriginalWallpaper { SourcePath = @"C:\Users\me\Pictures\beach.jpg", BackupPath = Path.Combine(paths.OriginalWallpaperDirectory, "original.jpg") };
        var store = new JsonFileStore<AppState>(paths.StateFile, CoreJsonContext.Default.AppState, static () => new AppState(), AppState.CurrentSchemaVersion, _log);
        store.Save(new AppState { OriginalWallpaper = original });
        var setter = new FakeWallpaperSetter();

        Assert.True(UninstallCleanup.RestoreOriginalWallpaper(paths, setter, _log));

        Assert.Equal(original.SourcePath, Assert.Single(setter.Restored).SourcePath);
    }

    [Fact]
    public void DIST4_Uninstall_WithoutStateOrOriginal_DoesNothing()
    {
        var paths = new AppPaths(_dir.Combine("data"));
        var setter = new FakeWallpaperSetter();

        Assert.False(UninstallCleanup.RestoreOriginalWallpaper(paths, setter, _log));
        paths.EnsureCreated();
        new JsonFileStore<AppState>(paths.StateFile, CoreJsonContext.Default.AppState, static () => new AppState(), AppState.CurrentSchemaVersion, _log).Save(new AppState());
        Assert.False(UninstallCleanup.RestoreOriginalWallpaper(paths, setter, _log));

        Assert.Empty(setter.Restored);
    }

    [Fact]
    public void DIST4_Uninstall_RestoreFailure_IsLogged_NotThrown()
    {
        var paths = new AppPaths(_dir.Combine("data"));
        paths.EnsureCreated();
        new JsonFileStore<AppState>(paths.StateFile, CoreJsonContext.Default.AppState, static () => new AppState(), AppState.CurrentSchemaVersion, _log)
            .Save(new AppState { OriginalWallpaper = new OriginalWallpaper { SourcePath = @"C:\x.jpg" } });

        Assert.False(UninstallCleanup.RestoreOriginalWallpaper(paths, new FakeWallpaperSetter { Fail = true }, _log));
    }

    [Fact]
    public void UPD3_SettingsFromBeforeM5_KeepValues_AndGetNewDefaults()
    {
        // Plik zapisany przez wersję sprzed powiadomień i aktualizacji (bez offlineNotifyDays i checkForUpdates).
        var path = _dir.Combine("settings.json");
        File.WriteAllText(path, """
            {
              "schemaVersion": 2,
              "serverAddresses": [ { "name": "Dom", "url": "http://192.168.1.10:2283/", "networks": [] } ],
              "protectedApiKey": "ENCRYPTED",
              "albumIds": [ "5a019023-5c3b-46f1-8806-518fcc13cc86" ],
              "intervalMinutes": 15,
              "excludedPhotoIds": [ "p1" ]
            }
            """);
        var store = new SettingsStore(path, _log);

        var settings = store.Load().Value;

        Assert.Equal(15, settings.IntervalMinutes);
        Assert.Equal("ENCRYPTED", settings.ProtectedApiKey);
        Assert.Equal(["5a019023-5c3b-46f1-8806-518fcc13cc86"], settings.AlbumIds);
        Assert.Equal(["p1"], settings.ExcludedPhotoIds);
        Assert.Equal(AppSettings.DefaultOfflineNotifyDays, settings.OfflineNotifyDays);
        Assert.True(settings.CheckForUpdates);

        Assert.True(store.Save(settings));
        Assert.Equal(settings, new SettingsStore(path, _log).Load().Value);
    }

    [Fact]
    public void UPD3_StateFromBeforeM5_Loads_WithEmptyHealth()
    {
        var path = _dir.Combine("state.json");
        File.WriteAllText(path, """{ "schemaVersion": 1, "currentPhotoId": "p1", "lastChangeUtc": "2026-11-01T10:00:00+00:00" }""");

        var state = new JsonFileStore<AppState>(path, CoreJsonContext.Default.AppState, static () => new AppState(), AppState.CurrentSchemaVersion, _log).Load();

        Assert.Equal(JsonLoadStatus.Loaded, state.Status);
        Assert.Equal("p1", state.Value.CurrentPhotoId);
        Assert.False(state.Value.ConflictPaused);
    }
}
