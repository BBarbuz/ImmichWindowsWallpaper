using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Core.Settings;

namespace ImmichWindowsWallpaper.Core.Setup;

/// <summary>Kroki kreatora pierwszego uruchomienia (wymagania, sekcja „Kreator”).</summary>
public enum SetupStep
{
    Server,
    SignIn,
    Albums,
    Display,
    Done,
}

/// <summary>
/// Logika kreatora bez UI: sprawdzenie serwera (CON-4, CON-5), logowanie albo klucz (CON-1, CON-2), wybór albumów (ALB-1),
/// interwał i dopasowanie (WP-1, WP-5) oraz złożenie ustawień. Okno tylko wyświetla stan i przekazuje dane.
/// </summary>
public sealed class SetupSession
{
    private readonly Func<Uri, string?, ImmichClient> _createClient;
    private readonly SecretMasker _masker;
    private readonly IAppLog _log;
    private readonly string _machineName;
    private readonly AppSettings _current;
    private readonly HashSet<string> _selectedAlbums = new(StringComparer.OrdinalIgnoreCase);
    private string? _apiKey;

    public SetupSession(Func<Uri, string?, ImmichClient> createClient, SecretMasker masker, IAppLog log, string machineName, AppSettings current)
    {
        _createClient = createClient ?? throw new ArgumentNullException(nameof(createClient));
        _masker = masker ?? throw new ArgumentNullException(nameof(masker));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _machineName = machineName ?? string.Empty;
        _current = (current ?? throw new ArgumentNullException(nameof(current))).Normalize();
        IntervalMinutes = _current.IntervalMinutes;
        Fit = _current.Fit;
    }

    public SetupStep Step { get; private set; } = SetupStep.Server;

    /// <summary>Adres po sprawdzeniu w kroku 1.</summary>
    public Uri? ServerUrl { get; private set; }

    public ImmichServerVersion? ServerVersion { get; private set; }

    public bool IsSignedIn => _apiKey is not null;

    public IReadOnlyList<ImmichAlbum> Albums { get; private set; } = [];

    public IReadOnlyCollection<string> SelectedAlbumIds => _selectedAlbums;

    public bool IncludeFavorites { get; set; }

    public int IntervalMinutes { get; set; }

    public WallpaperFit Fit { get; set; }

    /// <summary>Krok 3 wymaga co najmniej jednego albumu albo ulubionych.</summary>
    public bool HasSelection => _selectedAlbums.Count > 0 || IncludeFavorites;

    /// <summary>Krok 1: ping i wersja (CON-4, CON-5). Zmiana serwera unieważnia logowanie i wybór albumów.</summary>
    public async Task<ImmichServerVersion> CheckServerAsync(string address, CancellationToken cancellationToken)
    {
        var url = ImmichClient.NormalizeServerUrl(address);
        var version = await ImmichConnector.CheckServerAsync(_createClient(url, null), cancellationToken).ConfigureAwait(false);
        if (ServerUrl is null || ServerUrl != url)
        {
            _apiKey = null;
            Albums = [];
            _selectedAlbums.Clear();
            IncludeFavorites = false;
        }

        ServerUrl = url;
        ServerVersion = version;
        Step = SetupStep.SignIn;
        _log.Info($"Setup: server {url.Host} answers, Immich {version}.");
        return version;
    }

    /// <summary>Krok 2: e-mail i hasło tworzą klucz z minimalnymi uprawnieniami; hasło nie jest nigdzie zapisywane (CON-1).</summary>
    public async Task SignInAsync(string email, string password, CancellationToken cancellationToken)
    {
        var url = ServerUrl ?? throw new InvalidOperationException("Check the server first.");
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrEmpty(password);
        var key = await ImmichConnector.CreateApiKeyAsync(_createClient(url, null), email.Trim(), password, _machineName, _masker, _log, cancellationToken)
            .ConfigureAwait(false);
        await UseApiKeyAsync(key, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Krok 2: „Mam klucz API” (CON-2). Klucz jest sprawdzany (uprawnienia, CON-4) i od razu ładowane są albumy.</summary>
    public async Task UseApiKeyAsync(string apiKey, CancellationToken cancellationToken)
    {
        var url = ServerUrl ?? throw new InvalidOperationException("Check the server first.");
        var key = apiKey?.Trim();
        ArgumentException.ThrowIfNullOrEmpty(key, nameof(apiKey));
        _masker.Register(key);

        var client = _createClient(url, key);
        var connection = await ImmichConnector.ValidateAsync(client, cancellationToken).ConfigureAwait(false);
        var albums = await client.GetAlbumsAsync(cancellationToken).ConfigureAwait(false);

        _apiKey = key;
        ServerVersion = connection.Version;
        Albums = albums;
        PreselectFromCurrentSettings(url);
        Step = SetupStep.Albums;
        _log.Info($"Setup: signed in, {albums.Count} albums available.");
    }

    /// <summary>Klient z kluczem z kroku 2, np. do miniatur okładek.</summary>
    public ImmichClient CreateSignedInClient() =>
        _createClient(ServerUrl ?? throw new InvalidOperationException("Check the server first."), _apiKey ?? throw new InvalidOperationException("Sign in first."));

    public void SetAlbumSelected(string albumId, bool selected)
    {
        ArgumentException.ThrowIfNullOrEmpty(albumId);
        if (selected)
        {
            if (Albums.Any(a => string.Equals(a.Id, albumId, StringComparison.OrdinalIgnoreCase)))
            {
                _selectedAlbums.Add(albumId);
            }
        }
        else
        {
            _selectedAlbums.Remove(albumId);
        }
    }

    /// <summary>Przejście z kroku 3 do 4.</summary>
    public void ConfirmAlbums()
    {
        if (!IsSignedIn)
        {
            throw new InvalidOperationException("Sign in first.");
        }

        if (!HasSelection)
        {
            throw new InvalidOperationException("Select at least one album or favorites.");
        }

        Step = SetupStep.Display;
    }

    /// <summary>Przejście z kroku 4 do 5; krok 4 można pominąć (zostają wartości domyślne).</summary>
    public void ConfirmDisplay() => Step = Step == SetupStep.Display ? SetupStep.Done : throw new InvalidOperationException("Select albums first.");

    /// <summary>Cofnięcie o krok (także z „Gotowe”, gdy zapis ustawień się nie udał); dane z wcześniejszych kroków zostają.</summary>
    public void Back() => Step = Step switch
    {
        SetupStep.SignIn => SetupStep.Server,
        SetupStep.Albums => SetupStep.SignIn,
        SetupStep.Display => SetupStep.Albums,
        SetupStep.Done => SetupStep.Display,
        _ => Step,
    };

    /// <summary>
    /// Ustawienia po kreatorze. Gdy serwer był już zapisany (np. ponowny kreator), zostaje dotychczasowa lista adresów
    /// z warunkami sieci; inaczej jeden adres (kolejne można dodać w ustawieniach). Klucz jest szyfrowany przez <paramref name="vault"/>.
    /// </summary>
    public AppSettings BuildSettings(ApiKeyVault vault, IReadOnlyList<TrustedCertificate> trustedCertificates)
    {
        ArgumentNullException.ThrowIfNull(vault);
        ArgumentNullException.ThrowIfNull(trustedCertificates);
        if (Step != SetupStep.Done || ServerUrl is not { } url || _apiKey is null)
        {
            throw new InvalidOperationException("The wizard is not finished.");
        }

        IReadOnlyList<ServerAddress> addresses = IsKnownServer(url)
            ? _current.ServerAddresses
            : [new ServerAddress(ServerAddress.DefaultName(url), url.AbsoluteUri)];

        return vault.WithApiKey(_current, _apiKey) with
        {
            ServerAddresses = addresses,
            AlbumIds = [.. Albums.Where(a => _selectedAlbums.Contains(a.Id)).Select(a => a.Id)],
            IncludeFavorites = IncludeFavorites,
            IntervalMinutes = Math.Clamp(IntervalMinutes, AppSettings.MinIntervalMinutes, AppSettings.MaxIntervalMinutes),
            Fit = Fit,
            LocalFolderPath = null,
            TrustedCertificates = trustedCertificates,
        };
    }

    private bool IsKnownServer(Uri url) =>
        _current.ServerAddresses.Any(a => a.Normalize() is { } normalized && normalized.Uri == url);

    private void PreselectFromCurrentSettings(Uri url)
    {
        if (_selectedAlbums.Count > 0 || IncludeFavorites || !IsKnownServer(url))
        {
            return;
        }

        foreach (var id in _current.AlbumIds)
        {
            SetAlbumSelected(id, selected: true);
        }

        IncludeFavorites = _current.IncludeFavorites;
    }
}
