using System.Runtime.InteropServices;
using ImmichWindowsWallpaper.Core;
using ImmichWindowsWallpaper.Core.Cache;
using ImmichWindowsWallpaper.Core.Engine;
using ImmichWindowsWallpaper.Core.IO;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Core.Notifications;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Setup;
using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.Updates;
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
        AppPaths paths,
        string? settingsBackupPath)
    {
        Paths = paths;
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

    public AppPaths Paths { get; }

    /// <summary>ALB-1: miniatury okładek albumów (kreator, ustawienia).</summary>
    public AlbumCoverStore Covers { get; private set; } = null!;

    public SecretMasker Masker { get; }

    public WallpaperEngine Engine { get; private set; }

    /// <summary>Tabela trybu offline, OFF-2: które powiadomienia pokazać.</summary>
    public AlertCenter Alerts { get; private set; } = null!;

    /// <summary>UPD-1: sprawdzanie i pobieranie nowych wersji.</summary>
    public UpdateService Updates { get; private set; } = null!;

    /// <summary>CON-6: zaufane certyfikaty, wspólne dla całej aplikacji.</summary>
    public CertificateTrust Trust { get; }

    /// <summary>Jeden klient HTTP na cały czas działania aplikacji (pula połączeń, weryfikacja certyfikatów).</summary>
    public HttpClient Http { get; }

    public ApiKeyVault Vault { get; }

    /// <summary>
    /// UPD-1: osobny klient dla GitHub Releases (zwykłe zaufanie certyfikatom systemu, bez TOFU serwera Immich).
    /// GitHub wymaga nagłówka User-Agent: tylko nazwa i wersja aplikacji, bez danych użytkownika.
    /// </summary>
    private HttpClient UpdateHttp { get; } = CreateUpdateClient();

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

    public static AppHost Create() => Create(ResolvePaths());

    /// <summary>Wersja przenośna (plik <c>portable</c> obok .exe): dane obok programu; inaczej <c>%LOCALAPPDATA%</c>.</summary>
    public static AppPaths ResolvePaths() => AppPaths.Resolve(
        Path.GetDirectoryName(Environment.ProcessPath),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <summary>Z podanym folderem danych (testy okien w innym folderze niż prawdziwa instalacja).</summary>
    public static AppHost Create(AppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var time = TimeProvider.System;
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
        var host = new AppHost(log, masker, settingsStore, settings, trust, http, vault, network, new NetworkMemory(paths.NetworkStateFile, log), paths, backup);

        var converter = new WicImageConverter(log);
        host.Covers = new AlbumCoverStore(paths.AlbumCoversDirectory, converter, log);
        var cache = PhotoCache.Open(paths.CacheDirectory, new GdiImageValidator(), time, log, converter);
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
            new DownloadPolicy(WindowsBattery.Read, network, () => host.Settings.SkipDownloadsOnMeteredConnection),
            new WindowsWallpaperEnvironment());

        host.Alerts = new AlertCenter(paths.AlertsFile, time, log);
        host.Updates = new UpdateService(
            new GitHubReleases(host.UpdateHttp),
            paths.UpdatesFile,
            paths.UpdatesDirectory,
            time,
            log,
            AppInfo.Version,
            RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64",
            new AuthenticodeVerifier(AuthenticodeVerifier.SignPathPublisher));

        // NET-4: zmiana sieci → wybór adresu po ustaniu serii zdarzeń; nowy adres → synchronizacja od razu.
        network.Changed += (_, _) => host.Router.NotifyNetworkChanged();
        host.Router.ActiveAddressChanged += host.OnActiveAddressChanged;
        return host;
    }

    /// <summary>Klient dla adresu z ustawień albo podanego (okno połączenia).</summary>
    public ImmichClient CreateClient(Uri serverUrl, string? apiKey = null) => new(Http, serverUrl, apiKey, Trust);

    /// <summary>
    /// Zapisuje ustawienia od razu (bez „Zastosuj”). Zmiana źródła zdjęć przełącza je bez restartu
    /// (ALB-5: stare zdjęcia zostają w rotacji, dopóki nie przyjdą pierwsze nowe); pozostałe zmiany trafiają do silnika.
    /// </summary>
    public async Task ApplySettingsAsync(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var normalized = settings.Normalize();
        var previous = Save(normalized);
        if (SourceChanged(previous, normalized))
        {
            Log.Info($"Connection settings saved: {normalized.ServerAddresses.Count} server addresses, {normalized.AlbumIds.Count} albums, favorites {(normalized.IncludeFavorites ? "on" : "off")}, quality {normalized.DownloadQuality}.");
            await Engine.ReconfigureAsync(normalized, CreateSource(normalized)).ConfigureAwait(false);
        }
        else
        {
            Log.Info("Settings saved.");
            await Engine.UpdateSettingsAsync(normalized).ConfigureAwait(false);
        }
    }

    /// <summary>WP-11: „Pomiń to zdjęcie”: lista wykluczeń w ustawieniach, tapeta zmienia się od razu.</summary>
    public async Task ExcludeCurrentPhotoAsync()
    {
        if (Engine.Status.CurrentPhotoId is not { } id)
        {
            return;
        }

        var settings = (Settings with { ExcludedPhotoIds = [.. Settings.ExcludedPhotoIds, id] }).Normalize();
        Save(settings);
        await Engine.ExcludeAsync(id, settings).ConfigureAwait(false);
    }

    /// <summary>Zmiana na bazie bieżących ustawień (okno ustawień zapisuje każdą zmianę osobno).</summary>
    public Task UpdateSettingsAsync(Func<AppSettings, AppSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return ApplySettingsAsync(change(Settings));
    }

    /// <summary>Adres używany teraz (NET-4) albo pierwszy z listy, np. do „Otwórz w Immich”.</summary>
    public ServerAddress? PreferredAddress =>
        Router.Status.Address ?? (Settings.ServerAddresses is [var first, ..] ? first : null);

    /// <summary>Zapisuje na dysk i w pamięci; zwraca poprzednie ustawienia.</summary>
    private AppSettings Save(AppSettings normalized)
    {
        lock (_settingsGate)
        {
            if (!_settingsStore.Save(normalized))
            {
                throw new IOException("The settings file was written by a newer version of the application.");
            }

            var previous = _settings;
            _settings = normalized;
            return previous;
        }
    }

    private static HttpClient CreateUpdateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        client.DefaultRequestHeaders.UserAgent.Add(new System.Net.Http.Headers.ProductInfoHeaderValue(AppInfo.ProductName, AppInfo.Version));
        return client;
    }

    private static bool SourceChanged(AppSettings previous, AppSettings next) =>
        !previous.ServerAddresses.SequenceEqual(next.ServerAddresses)
        || previous.ProtectedApiKey != next.ProtectedApiKey
        || previous.LocalFolderPath != next.LocalFolderPath
        || previous.IncludeFavorites != next.IncludeFavorites
        || previous.DownloadQuality != next.DownloadQuality
        || !previous.AlbumIds.SequenceEqual(next.AlbumIds, StringComparer.OrdinalIgnoreCase)
        || !previous.ExcludedPhotoIds.SequenceEqual(next.ExcludedPhotoIds, StringComparer.OrdinalIgnoreCase);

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
        Updates.Dispose();
        UpdateHttp.Dispose();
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
