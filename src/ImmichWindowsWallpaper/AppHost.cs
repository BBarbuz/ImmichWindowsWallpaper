using System.Runtime.InteropServices;
using ImmichWindowsWallpaper.Core;
using ImmichWindowsWallpaper.Core.Cache;
using ImmichWindowsWallpaper.Core.Engine;
using ImmichWindowsWallpaper.Core.IO;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Platform;

namespace ImmichWindowsWallpaper;

/// <summary>Składa aplikację: ścieżki, log, ustawienia, bufor, silnik i adaptery Windows.</summary>
internal sealed class AppHost : IAsyncDisposable
{
    private SystemEventsBridge? _systemEvents;

    private AppHost(IAppLog log, WallpaperEngine engine, string? settingsBackupPath)
    {
        Log = log;
        Engine = engine;
        SettingsBackupPath = settingsBackupPath;
    }

    public IAppLog Log { get; }

    public WallpaperEngine Engine { get; }

    /// <summary>Ustawiona, gdy plik ustawień był uszkodzony i zastąpiono go domyślnym (do komunikatu dla użytkownika).</summary>
    public string? SettingsBackupPath { get; }

    public static AppHost Create()
    {
        var time = TimeProvider.System;
        var paths = AppPaths.ForLocalAppData(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        paths.EnsureCreated();

        var masker = new SecretMasker();
        var log = new FileLog(paths.LogsDirectory, time, masker);
        log.Info($"Starting {AppInfo.ProductName} {AppInfo.Version} on {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture}).");

        var loaded = new SettingsStore(paths.SettingsFile, log).Load();
        var settings = loaded.Value;

        // Rejestracja klucza w maskowaniu logów, zanim ktokolwiek go użyje (klient Immich w M2).
        _ = new ApiKeyVault(new DpapiSecretProtector(), masker).ReadApiKey(settings);

        var cache = PhotoCache.Open(paths.CacheDirectory, new GdiImageValidator(), time, log);
        IPhotoSource? source = settings.LocalFolderPath is { } folder ? new LocalFolderPhotoSource(folder) : null;
        if (source is null)
        {
            log.Info("No photo source configured; rotating photos from the cache only.");
        }

        var engine = new WallpaperEngine(
            settings,
            cache,
            paths.StateFile,
            paths.OriginalWallpaperDirectory,
            new WindowsWallpaperSetter(log),
            source,
            time,
            new Random(),
            log);

        var backup = loaded.Status == JsonLoadStatus.RecoveredFromCorruption ? loaded.BackupPath : null;
        return new AppHost(log, engine, backup);
    }

    public async Task StartAsync()
    {
        await Engine.StartAsync().ConfigureAwait(false);
        _systemEvents = new SystemEventsBridge(Engine, Log);
    }

    public async ValueTask DisposeAsync()
    {
        _systemEvents?.Dispose();
        await Engine.DisposeAsync().ConfigureAwait(false);
        Log.Info("Stopped.");
    }
}
