using System.Runtime.InteropServices;
using ImmichWindowsWallpaper.Core;
using ImmichWindowsWallpaper.Core.Cache;
using ImmichWindowsWallpaper.Core.Engine;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.IO;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Platform;

namespace ImmichWindowsWallpaper;

/// <summary>Składa aplikację: ścieżki, log, ustawienia, bufor, klient Immich, silnik i adaptery Windows.</summary>
internal sealed class AppHost : IAsyncDisposable
{
    private readonly SettingsStore _settingsStore;
    private readonly Lock _settingsGate = new();
    private SystemEventsBridge? _systemEvents;
    private AppSettings _settings;

    private AppHost(
        IAppLog log,
        SecretMasker masker,
        SettingsStore settingsStore,
        AppSettings settings,
        CertificateTrust trust,
        HttpClient http,
        ApiKeyVault vault,
        WindowsNetworkInfo network,
        NetworkMemory networkMemory,
        string? settingsBackupPath)
    {
        Log = log;
        Masker = masker;
        _settingsStore = settingsStore;
        _settings = settings;
        Trust = trust;
        Http = http;
        Vault = vault;
        Network = network;
        SettingsBackupPath = settingsBackupPath;
        Router = new ServerAddressRouter(network, (url, ct) => CreateClient(url).PingAsync(ct), networkMemory, log, TimeProvider.System);
        Engine = null!;
    }

    public IAppLog Log { get; }

    public SecretMasker Masker { get; }

    public WallpaperEngine Engine { get; private set; }

    /// <summary>CON-6: zaufane certyfikaty, wspólne dla całej aplikacji.</summary>
    public CertificateTrust Trust { get; }

    /// <summary>Jeden klient HTTP na cały czas działania aplikacji (pula połączeń, weryfikacja certyfikatów).</summary>
    public HttpClient Http { get; }

    public ApiKeyVault Vault { get; }

    /// <summary>NET-2, NET-3, NET-7: bieżąca sieć (profil, brama, koszt połączenia).</summary>
    public WindowsNetworkInfo Network { get; }

    /// <summary>NET-4: adres serwera wybrany dla bieżącej sieci.</summary>
    public ServerAddressRouter Router { get; }

    public AppSettings Settings
    {
        get
        {
            lock (_settingsGate)
            {
                return _settings;
            }
        }
    }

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

        var settingsStore = new SettingsStore(paths.SettingsFile, log);
        var loaded = settingsStore.Load();
        var settings = loaded.Value;

        var trust = new CertificateTrust(settings.TrustedCertificates);
        var http = ImmichHttp.CreateClient(trust);
        var vault = new ApiKeyVault(new DpapiSecretProtector(), masker);
        var backup = loaded.Status == JsonLoadStatus.RecoveredFromCorruption ? loaded.BackupPath : null;
        var network = new WindowsNetworkInfo(log);
        var host = new AppHost(log, masker, settingsStore, settings, trust, http, vault, network, new NetworkMemory(paths.NetworkStateFile, log), backup);

        var cache = PhotoCache.Open(paths.CacheDirectory, new GdiImageValidator(), time, log, new WicImageConverter(log));
        var source = host.CreateSource(settings);
        if (source is null)
        {
            log.Info("No photo source configured; rotating photos from the cache only.");
        }

        host.Engine = new WallpaperEngine(
            settings,
            cache,
            paths.StateFile,
            paths.OriginalWallpaperDirectory,
            new WindowsWallpaperSetter(log),
            source,
            time,
            new Random(),
            log,
            new DownloadPolicy(WindowsBattery.Read, network, () => host.Settings.SkipDownloadsOnMeteredConnection));

        // NET-4: zmiana sieci → wybór adresu po ustaniu serii zdarzeń; nowy adres → synchronizacja od razu.
        network.Changed += (_, _) => host.Router.NotifyNetworkChanged();
        host.Router.ActiveAddressChanged += host.OnActiveAddressChanged;
        return host;
    }

    /// <summary>Klient dla adresu z ustawień albo podanego (okno połączenia).</summary>
    public ImmichClient CreateClient(Uri serverUrl, string? apiKey = null) => new(Http, serverUrl, apiKey, Trust);

    /// <summary>
    /// Zapisuje nową konfigurację połączenia i przełącza źródło zdjęć bez restartu.
    /// ALB-5: stare zdjęcia zostają w rotacji, dopóki nie przyjdą pierwsze nowe.
    /// </summary>
    public async Task ApplySettingsAsync(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var normalized = settings.Normalize();
        if (!_settingsStore.Save(normalized))
        {
            throw new IOException("The settings file was written by a newer version of the application.");
        }

        lock (_settingsGate)
        {
            _settings = normalized;
        }

        Log.Info($"Connection settings saved: {normalized.ServerAddresses.Count} server addresses, {normalized.AlbumIds.Count} albums, favorites {(normalized.IncludeFavorites ? "on" : "off")}, quality {normalized.DownloadQuality}.");
        await Engine.ReconfigureAsync(normalized, CreateSource(normalized)).ConfigureAwait(false);
    }

    public async Task StartAsync()
    {
        await Engine.StartAsync().ConfigureAwait(false);
        _systemEvents = new SystemEventsBridge(Engine, Log, CheckConnectionAsync);
    }

    public async ValueTask DisposeAsync()
    {
        _systemEvents?.Dispose();
        Network.Dispose();

        // Najpierw silnik (przerywa synchronizację, która korzysta z wyboru adresu), potem wybór adresu.
        await Engine.DisposeAsync().ConfigureAwait(false);
        await Router.DisposeAsync().ConfigureAwait(false);
        Http.Dispose();
        Log.Info("Stopped.");
    }

    /// <summary>NET-4: wybudzenie: sieć mogła się zmienić w czasie snu.</summary>
    private async Task CheckConnectionAsync(string reason)
    {
        if (Router.Addresses.Count > 0)
        {
            await Router.CheckNowAsync(reason).ConfigureAwait(false);
        }
    }

    private void OnActiveAddressChanged(object? sender, ActiveAddressChangedEventArgs e)
    {
        Log.Info(e.Previous is null
            ? $"Server reachable again at {e.Current.Name}."
            : $"Server address changed: {e.Previous.Name} → {e.Current.Name}.");
        _ = Task.Run(async () =>
        {
            try
            {
                await Engine.NotifyConnectivityChangedAsync().ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
            }
#pragma warning disable CA1031 // Błąd w tle jest logowany.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Log.Error("Handling the server address change failed.", ex);
            }
        });
    }

    private IPhotoSource? CreateSource(AppSettings settings)
    {
        if (settings.HasImmichSource)
        {
            var apiKey = Vault.ReadApiKey(settings);
            if (apiKey is not null)
            {
                Router.Configure(settings.ServerAddresses);
                IReadOnlyList<ImmichPhotoScope> scopes =
                [
                    .. settings.AlbumIds.Select(ImmichPhotoScope.Album),
                    .. settings.IncludeFavorites ? [ImmichPhotoScope.Favorites] : Array.Empty<ImmichPhotoScope>(),
                ];
                var quality = settings.DownloadQuality;
                return new ImmichPhotoSource(
                    new RoutedClientProvider(Router, url => CreateClient(url, apiKey)),
                    scopes,
                    () => DownloadQualityResolver.Resolve(quality, DisplayInfo.WidestMonitorPixels()),
                    Log,
                    TimeProvider.System);
            }

            Log.Warn("The saved API key cannot be decrypted (different Windows user?); connect to Immich again.");
        }

        Router.Configure([]);
        return settings.LocalFolderPath is { } folder ? new LocalFolderPhotoSource(folder) : null;
    }
}
