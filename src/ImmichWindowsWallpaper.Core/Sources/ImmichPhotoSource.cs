using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Logging;

namespace ImmichWindowsWallpaper.Core.Sources;

/// <summary>
/// Źródło zdjęć z serwera Immich: wybrane albumy (własne i udostępnione) i opcjonalnie ulubione (ALB-1–ALB-4, DL-1–DL-4).
/// Lista jest pobierana w całości przy każdej synchronizacji (tylko identyfikatory, miesiąc po miesiącu),
/// a pliki tylko dla zdjęć, których brakuje w buforze (ALB-3). Błąd sieci lub klucza nigdy nie czyści bufora.
/// </summary>
public sealed class ImmichPhotoSource : IPhotoSource
{
    /// <summary>DL-4: ponowienia z rosnącym odstępem przy chwilowych błędach.</summary>
    public static readonly IReadOnlyList<TimeSpan> DefaultRetryDelays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];

    private readonly IImmichClientProvider _clients;
    private readonly IReadOnlyList<ImmichPhotoScope> _scopes;
    private readonly Func<ImmichImageSize> _imageSize;
    private readonly IAppLog _log;
    private readonly TimeProvider _time;
    private readonly IReadOnlyList<TimeSpan> _retryDelays;
    private volatile ImmichClient? _client;

    /// <summary>Jeden stały adres serwera.</summary>
    public ImmichPhotoSource(
        ImmichClient client,
        IReadOnlyList<ImmichPhotoScope> scopes,
        Func<ImmichImageSize> imageSize,
        IAppLog log,
        TimeProvider time,
        IReadOnlyList<TimeSpan>? retryDelays = null)
        : this(new FixedClientProvider(client), scopes, imageSize, log, time, retryDelays)
    {
    }

    /// <summary>Adres wybierany według bieżącej sieci (NET-4).</summary>
    public ImmichPhotoSource(
        IImmichClientProvider clients,
        IReadOnlyList<ImmichPhotoScope> scopes,
        Func<ImmichImageSize> imageSize,
        IAppLog log,
        TimeProvider time,
        IReadOnlyList<TimeSpan>? retryDelays = null)
    {
        _clients = clients ?? throw new ArgumentNullException(nameof(clients));
        ArgumentNullException.ThrowIfNull(scopes);
        _scopes = [.. scopes.Distinct()];
        _imageSize = imageSize ?? throw new ArgumentNullException(nameof(imageSize));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _retryDelays = retryDelays ?? DefaultRetryDelays;
    }

    public string Name => "Immich";

    public IReadOnlyList<ImmichPhotoScope> Scopes => _scopes;

    public IReadOnlyList<string> UnavailableCollections { get; private set; } = [];

    /// <summary>Tabela trybu offline: błąd, który sam się nie naprawi (klucz, wersja, certyfikat), ma osobne powiadomienie.</summary>
    private static PhotoSourceUnavailableException Unavailable(ImmichException ex)
    {
        var problem = ex.Kind switch
        {
            ImmichErrorKind.InvalidApiKey or ImmichErrorKind.MissingPermission => SourceProblem.AuthRejected,
            ImmichErrorKind.UnsupportedVersion => SourceProblem.UnsupportedVersion,
            ImmichErrorKind.CertificateUntrusted or ImmichErrorKind.CertificateChanged => SourceProblem.Certificate,
            _ => SourceProblem.Unreachable,
        };

        return new PhotoSourceUnavailableException(problem, ex.Message, ex) { Detail = ex.ServerVersion?.ToString() };
    }

    public async Task<IReadOnlyList<PhotoSourceItem>> ListAsync(CancellationToken cancellationToken)
    {
        _client = null;
        var unavailable = new List<string>();
        var client = await _clients.GetClientAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new PhotoSourceUnavailableException("No server address answers on this network.");
        try
        {
            // NET-5: klucz idzie dopiero pod adres, który odpowiedział na ping; CON-5: wersja przy każdym połączeniu.
            await ImmichConnector.CheckServerAsync(client, cancellationToken).ConfigureAwait(false);

            var ids = new HashSet<string>(StringComparer.Ordinal);
            var items = new List<PhotoSourceItem>();
            foreach (var scope in _scopes)
            {
                var before = items.Count;
                try
                {
                    var buckets = await WithRetryAsync(ct => client.GetTimeBucketsAsync(scope, ct), cancellationToken).ConfigureAwait(false);
                    foreach (var bucket in buckets)
                    {
                        var bucketIds = await WithRetryAsync(ct => client.GetImageIdsAsync(scope, bucket, ct), cancellationToken).ConfigureAwait(false);
                        foreach (var id in bucketIds)
                        {
                            if (ids.Add(id))
                            {
                                items.Add(new PhotoSourceItem(id, null, id));
                            }
                        }
                    }
                }
                catch (ImmichException ex) when (ex.Kind == ImmichErrorKind.NotFound && !scope.IsFavorites)
                {
                    // ALB-4: album usunięty albo już nieudostępniony. Jego zdjęcia znikają z bufora (prywatność).
                    _log.Warn($"Album {scope.AlbumId} is not available any more; its photos will be removed from the cache. {ex.Message}");
                    unavailable.Add(scope.AlbumId!);
                    continue;
                }

                _log.Debug($"Immich {scope}: {items.Count - before} new photos listed.");
            }

            _log.Info($"Immich: {items.Count} photos in {_scopes.Count} selected collections.");
            _client = client;
            UnavailableCollections = unavailable;
            return items;
        }
        catch (ImmichException ex)
        {
            if (ex.Kind == ImmichErrorKind.Unreachable)
            {
                // NET-4: błąd połączenia uruchamia wybór adresu; kolejna synchronizacja użyje nowego.
                _clients.ReportUnreachable(client);
            }

            throw Unavailable(ex);
        }
    }

    public async Task CopyToAsync(PhotoSourceItem item, Stream destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(destination);

        // Pobieranie idzie pod adres, z którego pobrano listę: ten przeszedł ping (NET-5).
        var client = _client
            ?? await _clients.GetClientAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new PhotoSourceUnavailableException("No server address answers on this network.");
        var start = destination.CanSeek ? destination.Position : 0;
        var attempt = 0;
        try
        {
            await WithRetryAsync(
                async ct =>
                {
                    if (attempt++ > 0 && destination.CanSeek)
                    {
                        destination.SetLength(start);
                        destination.Position = start;
                    }

                    return await client.DownloadImageAsync(item.SourceRef, _imageSize(), destination, ct).ConfigureAwait(false);
                },
                cancellationToken,
                canRetry: destination.CanSeek).ConfigureAwait(false);
        }
        catch (ImmichException ex) when (ex.Kind is ImmichErrorKind.Unreachable or ImmichErrorKind.InvalidApiKey or ImmichErrorKind.MissingPermission
            or ImmichErrorKind.CertificateUntrusted or ImmichErrorKind.CertificateChanged)
        {
            // Serwer zniknął albo klucz przestał działać: reszta pobrań w tej synchronizacji nie ma sensu.
            if (ex.Kind == ImmichErrorKind.Unreachable)
            {
                _clients.ReportUnreachable(client);
            }

            throw Unavailable(ex);
        }
        catch (ImmichException ex)
        {
            throw new PhotoDownloadException($"Download of {item.Id} failed: {ex.Message}", ex);
        }
    }

    private async Task<T> WithRetryAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken, bool canRetry = true)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await action(cancellationToken).ConfigureAwait(false);
            }
            catch (ImmichException ex) when (ex.IsTransient && canRetry && attempt < _retryDelays.Count)
            {
                var delay = _retryDelays[attempt];
                _log.Debug($"Immich request failed ({ex.Message}); retrying in {delay.TotalSeconds:0} s.");
                await Task.Delay(delay, _time, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
