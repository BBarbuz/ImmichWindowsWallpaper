using ImmichWindowsWallpaper.Core.Logging;

namespace ImmichWindowsWallpaper.Core.Network;

public enum ConnectionState
{
    /// <summary>Brak adresów serwera (źródłem nie jest Immich).</summary>
    NotConfigured,

    /// <summary>Pierwszy wybór adresu jeszcze trwa.</summary>
    Checking,

    Connected,

    /// <summary>Żaden adres nie odpowiada: zdjęcia tylko z bufora.</summary>
    Offline,
}

/// <summary>NET-8: stan połączenia do podpowiedzi ikony i diagnostyki.</summary>
/// <param name="Address">Aktywny adres; przy <see cref="ConnectionState.Checking"/> ostatni adres zapamiętany dla tej sieci.</param>
public sealed record ConnectionStatus(ConnectionState State, ServerAddress? Address, AddressSelection? LastSelection)
{
    public static ConnectionStatus NotConfigured { get; } = new(ConnectionState.NotConfigured, null, null);
}

public sealed class ActiveAddressChangedEventArgs(ServerAddress? previous, ServerAddress current) : EventArgs
{
    public ServerAddress? Previous { get; } = previous;

    public ServerAddress Current { get; } = current;
}

/// <summary>
/// NET-4: trzyma aktywny adres serwera i wybiera go ponownie po starcie, zmianie sieci (z odczekaniem
/// <see cref="NetworkChangeDebounce"/> na ustanie serii zdarzeń), wybudzeniu i błędzie połączenia.
/// Wybory nie biegną równolegle; prośba, która czekała na trwający wybór, dostaje jego wynik.
/// NET-5: zwraca wyłącznie adres, który właśnie odpowiedział na ping.
/// </summary>
public sealed class ServerAddressRouter : IAsyncDisposable
{
    /// <summary>Zmiana Wi-Fi to seria zdarzeń (rozłączenie, nowy adres IP, identyfikacja sieci).</summary>
    public static readonly TimeSpan NetworkChangeDebounce = TimeSpan.FromSeconds(2);

    private readonly INetworkInfo _network;
    private readonly Func<Uri, CancellationToken, Task> _ping;
    private readonly NetworkMemory _memory;
    private readonly IAppLog _log;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _selectGate = new(1, 1);
    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly List<Task> _background = [];
    private readonly ITimer _debounce;
    private IReadOnlyList<ServerAddress> _addresses = [];
    private int _generation;
    private long _completedSelections;
    private AddressSelection? _lastSelection;
    private ServerAddress? _active;
    private bool _stale;
    private ConnectionStatus _status = ConnectionStatus.NotConfigured;

    public ServerAddressRouter(INetworkInfo network, Func<Uri, CancellationToken, Task> ping, NetworkMemory memory, IAppLog log, TimeProvider time)
    {
        _network = network ?? throw new ArgumentNullException(nameof(network));
        _ping = ping ?? throw new ArgumentNullException(nameof(ping));
        _memory = memory ?? throw new ArgumentNullException(nameof(memory));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _debounce = _time.CreateTimer(static s => ((ServerAddressRouter)s!).OnDebounceElapsed(), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Wywoływane z wątku tła.</summary>
    public event EventHandler<ConnectionStatus>? StatusChanged;

    /// <summary>
    /// Aktywny adres zmienił się na inny albo serwer znów odpowiada po okresie offline. Nie dotyczy pierwszego wyboru
    /// po starcie lub zmianie konfiguracji. Wywoływane z wątku tła.
    /// </summary>
    public event EventHandler<ActiveAddressChangedEventArgs>? ActiveAddressChanged;

    public ConnectionStatus Status
    {
        get
        {
            lock (_gate)
            {
                return _status;
            }
        }
    }

    public IReadOnlyList<ServerAddress> Addresses
    {
        get
        {
            lock (_gate)
            {
                return _addresses;
            }
        }
    }

    /// <summary>Nowa lista adresów (NET-1). Poprzedni wybór jest zapominany.</summary>
    public void Configure(IReadOnlyList<ServerAddress> addresses)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        lock (_gate)
        {
            _addresses = [.. addresses];
            _generation++;
            _lastSelection = null;
            _active = null;
            _stale = false;
            _status = _addresses.Count == 0 ? ConnectionStatus.NotConfigured : new ConnectionStatus(ConnectionState.Checking, null, null);
        }

        RaiseStatus();
    }

    /// <summary>NET-4: zmiana sieci. Wybór rusza po <see cref="NetworkChangeDebounce"/> od ostatniego zdarzenia.</summary>
    public void NotifyNetworkChanged()
    {
        if (!_shutdown.IsCancellationRequested)
        {
            _debounce.Change(NetworkChangeDebounce, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Wybiera adres teraz (start, wybudzenie). Zwraca null, gdy nie skonfigurowano adresów.</summary>
    public Task<AddressSelection?> CheckNowAsync(string reason, CancellationToken cancellationToken = default) =>
        SelectAsync(reason, reuseConcurrent: false, cancellationToken);

    /// <summary>
    /// NET-5: adres dla zapytań z kluczem: ostatnio wybrany, jeśli działa, w przeciwnym razie wybór od nowa.
    /// null = żaden adres nie odpowiada.
    /// </summary>
    public async Task<ServerAddress?> GetActiveAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_lastSelection is not null && !_stale && _active is not null)
            {
                return _active;
            }
        }

        var selection = await SelectAsync("sync", reuseConcurrent: true, cancellationToken).ConfigureAwait(false);
        return selection?.Selected;
    }

    /// <summary>NET-4: błąd połączenia z aktywnym adresem. Wybór rusza od razu w tle.</summary>
    public void ReportUnreachable(ServerAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        lock (_gate)
        {
            if (_active is null || _active.Url != address.Url)
            {
                return;
            }

            _stale = true;
        }

        _log.Info($"Server address {address.Name} stopped answering; checking the other addresses.");
        RunInBackground(() => SelectAsync("connection error", reuseConcurrent: true, _shutdown.Token));
    }

    public async ValueTask DisposeAsync()
    {
        if (_shutdown.IsCancellationRequested)
        {
            return;
        }

        await _shutdown.CancelAsync().ConfigureAwait(false);
        await _debounce.DisposeAsync().ConfigureAwait(false);
        Task[] pending;
        lock (_gate)
        {
            pending = [.. _background];
        }

        try
        {
            await Task.WhenAll(pending).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }

        _shutdown.Dispose();
        _selectGate.Dispose();
    }

    /// <summary>Czeka na wybory w tle (testy).</summary>
    internal async Task WhenIdleAsync()
    {
        while (true)
        {
            Task[] pending;
            lock (_gate)
            {
                _background.RemoveAll(t => t.IsCompleted);
                pending = [.. _background];
            }

            if (pending.Length == 0)
            {
                return;
            }

            await Task.WhenAll(pending).ConfigureAwait(false);
        }
    }

    private void OnDebounceElapsed() => RunInBackground(() => SelectAsync("network change", reuseConcurrent: false, _shutdown.Token));

    private async Task<AddressSelection?> SelectAsync(string reason, bool reuseConcurrent, CancellationToken cancellationToken)
    {
        long seenSelections;
        lock (_gate)
        {
            seenSelections = _completedSelections;
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _shutdown.Token);
        await _selectGate.WaitAsync(linked.Token).ConfigureAwait(false);
        ActiveAddressChangedEventArgs? changed = null;
        AddressSelection? result;
        try
        {
            IReadOnlyList<ServerAddress> addresses;
            int generation;
            bool first;
            lock (_gate)
            {
                if (reuseConcurrent && _completedSelections != seenSelections && _lastSelection is not null && !_stale)
                {
                    return _lastSelection;
                }

                addresses = _addresses;
                generation = _generation;
                first = _lastSelection is null;
            }

            if (addresses.Count == 0)
            {
                return null;
            }

            var network = ReadNetwork();
            if (first && _memory.Get(network.Key) is { } rememberedUrl && addresses.FirstOrDefault(a => a.Url == rememberedUrl) is { } remembered)
            {
                // NET-4: kolejny start zaczyna od adresu zapamiętanego dla tej sieci (podpowiedź ikony od razu).
                SetStatus(generation, new ConnectionStatus(ConnectionState.Checking, remembered, null));
            }

            result = await AddressSelector.SelectAsync(addresses, network, _ping, _time, reason, linked.Token).ConfigureAwait(false);

            lock (_gate)
            {
                if (generation != _generation)
                {
                    return result;
                }

                var previous = _active;
                _active = result.Selected;
                _lastSelection = result;
                _stale = false;
                _completedSelections++;
                _status = new ConnectionStatus(result.Selected is null ? ConnectionState.Offline : ConnectionState.Connected, result.Selected, result);
                if (!first && result.Selected is { } current && previous?.Url != current.Url)
                {
                    changed = new ActiveAddressChangedEventArgs(previous, current);
                }
            }

            _log.Info($"Server address ({reason}, network {network}): {AddressSelector.Describe(result)}.");
            if (result.Selected is { } selected)
            {
                _memory.Remember(network.Key, selected.Url, _time.GetUtcNow());
            }
        }
        finally
        {
            _selectGate.Release();
        }

        RaiseStatus();
        if (changed is not null)
        {
            try
            {
                ActiveAddressChanged?.Invoke(this, changed);
            }
#pragma warning disable CA1031 // Błąd odbiorcy zdarzenia nie może zatrzymać wyboru adresu.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                _log.Warn("Address change handler failed.", ex);
            }
        }

        return result;
    }

    private NetworkSnapshot ReadNetwork()
    {
        try
        {
            return _network.GetCurrent();
        }
#pragma warning disable CA1031 // Bez odcisku sieci sprawdzane są adresy bez warunku sieci.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.Warn("Reading the current network failed.", ex);
            return NetworkSnapshot.None;
        }
    }

    private void SetStatus(int generation, ConnectionStatus status)
    {
        lock (_gate)
        {
            if (generation != _generation)
            {
                return;
            }

            _status = status;
        }

        RaiseStatus();
    }

    private void RaiseStatus()
    {
        try
        {
            StatusChanged?.Invoke(this, Status);
        }
#pragma warning disable CA1031 // Błąd w obsłudze UI nie może przerwać wyboru adresu.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.Warn("Connection status handler failed.", ex);
        }
    }

    private void RunInBackground(Func<Task> work)
    {
        if (_shutdown.IsCancellationRequested)
        {
            return;
        }

        var task = Task.Run(async () =>
        {
            try
            {
                await work().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
            {
            }
            catch (ObjectDisposedException) when (_shutdown.IsCancellationRequested)
            {
            }
#pragma warning disable CA1031 // Błąd w tle jest logowany.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                _log.Error("Server address check failed.", ex);
            }
        });

        lock (_gate)
        {
            _background.RemoveAll(t => t.IsCompleted);
            _background.Add(task);
        }
    }
}
