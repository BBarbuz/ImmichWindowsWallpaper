using ImmichWindowsWallpaper.Core.Cache;
using ImmichWindowsWallpaper.Core.IO;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Rotation;
using ImmichWindowsWallpaper.Core.Scheduling;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.State;
using ImmichWindowsWallpaper.Core.Wallpaper;

namespace ImmichWindowsWallpaper.Core.Engine;

/// <summary>
/// Serce aplikacji: łączy harmonogram, rotację, bufor i źródło zdjęć.
/// Tapeta zawsze pochodzi z bufora na dysku; źródło tylko go uzupełnia, więc brak sieci nie przerywa pokazu.
/// Jedyny timer jest jednorazowy i ustawiany na najbliższy termin (najwyżej <see cref="MaxTimerDelay"/>),
/// a po wybudzeniu, odblokowaniu i restarcie termin jest liczony od nowa z zapisanego stanu (WP-2).
/// </summary>
public sealed class WallpaperEngine : IAsyncDisposable
{
    /// <summary>ALB-3: synchronizacja co 6 godzin.</summary>
    public static readonly TimeSpan SyncInterval = TimeSpan.FromHours(6);

    /// <summary>Ponowna próba synchronizacji po błędzie (źródło niedostępne).</summary>
    public static readonly TimeSpan SyncRetryInterval = TimeSpan.FromMinutes(30);

    /// <summary>Zabezpieczenie na wypadek zgubionego zdarzenia wybudzenia: timer nigdy nie śpi dłużej.</summary>
    public static readonly TimeSpan MaxTimerDelay = TimeSpan.FromHours(1);

    /// <summary>Ponowna próba zmiany tapety, gdy poprzednia się nie udała.</summary>
    public static readonly TimeSpan ChangeRetryInterval = TimeSpan.FromMinutes(5);

    /// <summary>DL-4: najwyżej 2 pobrania równolegle.</summary>
    public const int MaxParallelDownloads = 2;

    private const int MaxChangeAttempts = 3;

    /// <summary>WP-11: ile zdjęć wstecz pamięta „Poprzednie zdjęcie”.</summary>
    public const int MaxHistory = 100;

    private readonly PhotoCache _cache;
    private readonly JsonFileStore<AppState> _stateStore;
    private readonly IWallpaperSetter _setter;
    private readonly IDownloadConditions? _downloadConditions;
    private readonly IWallpaperEnvironment? _environment;
    private readonly TimeProvider _time;
    private readonly Random _random;
    private readonly IAppLog _log;
    private readonly string _originalBackupDirectory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Lock _backgroundGate = new();
    private readonly List<Task> _background = [];
    private readonly Lock _timerGate = new();
    private readonly Lock _syncGate = new();
    private volatile IPhotoSource? _source;
    private CancellationTokenSource? _syncCancellation;
    private AppSettings _settings;
    private AppState _state = new();
    private ITimer? _timer;
    private int _syncRunning;
    private int _syncRequestedAgain;
    private volatile bool _started;

    public WallpaperEngine(
        AppSettings settings,
        PhotoCache cache,
        string stateFilePath,
        string originalBackupDirectory,
        IWallpaperSetter setter,
        IPhotoSource? source,
        TimeProvider time,
        Random random,
        IAppLog log,
        IDownloadConditions? downloadConditions = null,
        IWallpaperEnvironment? environment = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings.Normalize();
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _setter = setter ?? throw new ArgumentNullException(nameof(setter));
        _source = source;
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _random = random ?? throw new ArgumentNullException(nameof(random));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _downloadConditions = downloadConditions;
        _environment = environment;
        _originalBackupDirectory = originalBackupDirectory;
        _stateStore = new JsonFileStore<AppState>(
            stateFilePath,
            CoreJsonContext.Default.AppState,
            static () => new AppState(),
            AppState.CurrentSchemaVersion,
            log);
    }

    /// <summary>Wywoływane z wątku tła; UI musi przełączyć się na swój wątek.</summary>
    public event EventHandler<EngineStatus>? StatusChanged;

    public EngineStatus Status
    {
        get
        {
            var pause = _state.Pause;
            return new EngineStatus(
                _cache.Count,
                _state.CurrentPhotoId,
                pause,
                pause.IsActive(Now),
                _state.LastSuccessfulSyncUtc,
                _source is not null,
                Volatile.Read(ref _syncRunning) == 1)
            {
                LastServerContactUtc = _state.LastServerContactUtc,
                Health = SourceHealth.From(_state.Health),
                Conflict = _state.Conflict,
                ConflictPaused = _state.ConflictPaused,
            };
        }
    }

    private DateTimeOffset Now => _time.GetUtcNow();

    private CacheLimits Limits => new(_settings.CacheMaxPhotos, _settings.CacheMaxBytes);

    /// <summary>
    /// WP-3: start bez czekania na sieć. Wczytuje stan, zapamiętuje oryginalną tapetę (WP-10), zmienia tapetę z bufora,
    /// jeśli minął termin albo włączono „Zmień przy uruchomieniu”, a synchronizację uruchamia w tle.
    /// </summary>
    public async Task StartAsync()
    {
        await _gate.WaitAsync(_shutdown.Token).ConfigureAwait(false);
        try
        {
            var loaded = _stateStore.Load();
            _state = loaded.Value;
            _state.Pause ??= PauseState.None;
            _state.Rotation ??= new RotationState();
            _state.History ??= [];
            _state.Health ??= new SourceHealthState();
            _state.Health.UnavailableCollections ??= [];
            _log.Info($"Engine starting: {_cache.Count} photos in cache, state {loaded.Status}.");

            CaptureOriginalLocked();
            EvaluateLocked(ScheduleTrigger.Startup);
            _started = true;
        }
        finally
        {
            _gate.Release();
        }

        if (_source is not null)
        {
            RunInBackground(SyncAsync);
        }

        ArmTimer();
        RaiseStatus();
    }

    /// <summary>WP-2, WP-7: zdarzenie systemowe (wybudzenie, odblokowanie, zmiana zegara) albo timer.</summary>
    public async Task NotifyAsync(ScheduleTrigger trigger)
    {
        if (!_started)
        {
            return;
        }

        bool syncDue;
        await _gate.WaitAsync(_shutdown.Token).ConfigureAwait(false);
        try
        {
            EvaluateLocked(trigger);

            // Jeden odczyt zegara: termin synchronizacji liczony od innego „teraz” niż porównanie
            // nigdy by nie nadszedł (0.1.0: pierwsza synchronizacja po kreatorze nie ruszała).
            var now = Now;
            syncDue = _source is not null && now >= NextSyncDueLocked(now);
        }
        finally
        {
            _gate.Release();
        }

        if (syncDue)
        {
            RunInBackground(SyncAsync);
        }

        ArmTimer();
        RaiseStatus();
    }

    /// <summary>WP-11: „Następne zdjęcie” (także podwójne kliknięcie ikony). Działa również w czasie pauzy.</summary>
    public async Task<bool> NextAsync()
    {
        bool changed;
        await _gate.WaitAsync(_shutdown.Token).ConfigureAwait(false);
        try
        {
            changed = ChangeLocked("manual", userRequested: true);
        }
        finally
        {
            _gate.Release();
        }

        ArmTimer();
        RaiseStatus();
        return changed;
    }

    /// <summary>
    /// WP-11: „Poprzednie zdjęcie”: cofa się po historii pokazanych zdjęć (pomija te, których nie ma już w buforze).
    /// Kolejne „Następne” i zmiany z harmonogramu idą najpierw naprzód po historii.
    /// </summary>
    public async Task<bool> PreviousAsync()
    {
        bool changed;
        await _gate.WaitAsync(_shutdown.Token).ConfigureAwait(false);
        try
        {
            changed = PreviousLocked();
        }
        finally
        {
            _gate.Release();
        }

        ArmTimer();
        RaiseStatus();
        return changed;
    }

    /// <summary>
    /// WP-11: „Pomiń to zdjęcie na zawsze”. <paramref name="settings"/> zawierają już zdjęcie na liście wykluczeń.
    /// Gdy jest tapetą, tapeta zmienia się od razu; plik znika z bufora, rotacji i historii.
    /// </summary>
    public async Task ExcludeAsync(string photoId, AppSettings settings)
    {
        ArgumentException.ThrowIfNullOrEmpty(photoId);
        ArgumentNullException.ThrowIfNull(settings);
        await _gate.WaitAsync(_shutdown.Token).ConfigureAwait(false);
        try
        {
            _settings = settings.Normalize();
            RemoveFromHistoryLocked(photoId);

            // Jak zdjęcie usunięte ze źródła: znika z rotacji od razu, a plik, gdy przestanie być tapetą (ALB-4).
            _cache.MarkRemovedFromSource([photoId]);
            if (_state.CurrentPhotoId == photoId)
            {
                ChangeLocked("photo skipped", userRequested: true);
            }

            PurgeRemovedFromSourceLocked();
            RotationPlanner.Reconcile(_state.Rotation, AvailableIds(), _random);
            SaveStateLocked();
            _log.Info($"Photo {photoId} skipped permanently.");
        }
        finally
        {
            _gate.Release();
        }

        ArmTimer();
        RaiseStatus();
    }

    /// <summary>WP-10: przywraca tapetę sprzed pierwszego uruchomienia. false, gdy jej nie zapamiętano albo się nie udało.</summary>
    public async Task<bool> RestoreOriginalAsync()
    {
        await _gate.WaitAsync(_shutdown.Token).ConfigureAwait(false);
        try
        {
            if (_state.OriginalWallpaper is not { } original)
            {
                _log.Info("No original wallpaper to restore.");
                return false;
            }

            try
            {
                _setter.RestoreOriginal(original);
                _log.Info("Original wallpaper restored.");
                return true;
            }
#pragma warning disable CA1031 // Błąd systemu przy przywracaniu tapety jest tylko logowany.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                _log.Error("Restoring the original wallpaper failed.", ex);
                return false;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>WP-8: pauza na 1 h, do północy albo do odwołania. Stan przetrwa restart.</summary>
    public Task PauseAsync(PauseRequest request)
    {
        var now = Now;
        var pause = request switch
        {
            PauseRequest.OneHour => PauseState.For(now, TimeSpan.FromHours(1)),
            PauseRequest.UntilTomorrow => PauseState.UntilTomorrow(now, _time.LocalTimeZone),
            PauseRequest.Indefinitely => PauseState.Indefinite,
            _ => throw new ArgumentOutOfRangeException(nameof(request), request, null),
        };

        return SetPauseAsync(pause);
    }

    /// <summary>WP-8: „Wznów”. Jeśli termin zmiany minął w czasie pauzy, tapeta zmienia się od razu (raz).</summary>
    public Task ResumeAsync() => SetPauseAsync(PauseState.None);

    /// <summary>WP-7: po podłączeniu lub odłączeniu monitora ustawia bieżące zdjęcie ponownie.</summary>
    public async Task ReapplyAsync()
    {
        await _gate.WaitAsync(_shutdown.Token).ConfigureAwait(false);
        try
        {
            if (_state.CurrentPhotoId is { } id && _cache.TryGet(id, out var entry) && File.Exists(_cache.GetFilePath(entry))
                && CanChangeLocked(userRequested: false))
            {
                TrySetWallpaper(_cache.GetFilePath(entry), "reapply");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// WP-9: „Wróć do zdjęć z Immich” po wstrzymaniu przez pokaz slajdów albo Spotlight. Tapeta zmienia się od razu,
    /// co w Windows przełącza tło z powrotem na obraz.
    /// </summary>
    public async Task<bool> ResumeFromConflictAsync()
    {
        bool changed;
        await _gate.WaitAsync(_shutdown.Token).ConfigureAwait(false);
        try
        {
            changed = ChangeLocked("resumed after a Windows background conflict", userRequested: true);
        }
        finally
        {
            _gate.Release();
        }

        ArmTimer();
        RaiseStatus();
        return changed;
    }

    /// <summary>ALB-3: „Odśwież teraz”.</summary>
    public void RequestSync()
    {
        if (_source is not null)
        {
            RunInBackground(SyncAsync);
        }
    }

    /// <summary>Nowe ustawienia (okno ustawień, M4). Harmonogram jest przeliczany od razu.</summary>
    public async Task UpdateSettingsAsync(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings.Normalize();
        await NotifyAsync(ScheduleTrigger.SettingsChanged).ConfigureAwait(false);
    }

    /// <summary>
    /// Nowe źródło zdjęć (np. inny serwer lub inne albumy). Trwająca synchronizacja starego źródła jest przerywana,
    /// a nowa rusza od razu. ALB-5: stare zdjęcia zostają w rotacji, dopóki nie przyjdą pierwsze nowe.
    /// </summary>
    public async Task ReconfigureAsync(AppSettings settings, IPhotoSource? source)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await _gate.WaitAsync(_shutdown.Token).ConfigureAwait(false);
        try
        {
            _settings = settings.Normalize();
            _source = source;
            _state.LastSyncAttemptUtc = null;
            _state.Health = new SourceHealthState();
            SaveStateLocked();
            _log.Info(source is null ? "Photo source removed." : $"Photo source changed: {source.Name}.");
        }
        finally
        {
            _gate.Release();
        }

        CancelRunningSync();
        await NotifyAsync(ScheduleTrigger.SettingsChanged).ConfigureAwait(false);
    }

    /// <summary>
    /// NET-4: źródło jest dostępne pod innym adresem albo znów odpowiada (zmiana sieci, wybudzenie, błąd połączenia).
    /// Trwająca synchronizacja jest przerywana i rusza od nowa; nieudana poprzednia jest ponawiana od razu,
    /// bez czekania <see cref="SyncRetryInterval"/>. Po udanej synchronizacji nic się nie dzieje.
    /// </summary>
    public async Task NotifyConnectivityChangedAsync()
    {
        if (!_started || _source is null)
        {
            return;
        }

        if (Volatile.Read(ref _syncRunning) == 1)
        {
            Volatile.Write(ref _syncRequestedAgain, 1);
            CancelRunningSync();
            return;
        }

        var retry = false;
        await WithLockAsync(() =>
        {
            var attempt = _state.LastSyncAttemptUtc;
            retry = attempt is null || _state.LastSuccessfulSyncUtc is not { } success || success < attempt;
        }).ConfigureAwait(false);

        if (retry)
        {
            _log.Info("Connection changed; retrying the sync now.");
            RunInBackground(SyncAsync);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_shutdown.IsCancellationRequested)
        {
            return;
        }

        await _shutdown.CancelAsync().ConfigureAwait(false);
        CancelRunningSync();
        lock (_timerGate)
        {
            _timer?.Dispose();
            _timer = null;
        }

        await WhenIdleAsync().ConfigureAwait(false);
        _shutdown.Dispose();
        _gate.Dispose();
    }

    /// <summary>Czeka na zakończenie pracy w tle (dla testów i zamykania aplikacji).</summary>
    internal async Task WhenIdleAsync()
    {
        while (true)
        {
            Task[] pending;
            lock (_backgroundGate)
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

    private async Task SetPauseAsync(PauseState pause)
    {
        await _gate.WaitAsync(_shutdown.Token).ConfigureAwait(false);
        try
        {
            _state.Pause = pause;
            SaveStateLocked();
            _log.Info(pause.Kind == PauseKind.None ? "Rotation resumed." : $"Rotation paused ({pause.Kind}, until {pause.UntilUtc:u}).");
            EvaluateLocked(ScheduleTrigger.SettingsChanged);
        }
        finally
        {
            _gate.Release();
        }

        ArmTimer();
        RaiseStatus();
    }

    private void EvaluateLocked(ScheduleTrigger trigger)
    {
        var now = Now;
        if (_state.LastChangeUtc is { } last && last > now)
        {
            _log.Warn($"Last change time {last:u} is in the future (clock moved back); treating it as now.");
            _state.LastChangeUtc = Schedule.NormalizeLastChange(now, last);
            SaveStateLocked();
        }

        if (_state.Pause.Kind != PauseKind.None && !_state.Pause.IsActive(now))
        {
            _log.Info("Pause expired.");
            _state.Pause = PauseState.None;
            SaveStateLocked();
        }

        var decision = Schedule.Evaluate(
            now,
            _state.LastChangeUtc,
            _settings.Interval,
            _state.Pause,
            trigger,
            _settings.ChangeOnStartup,
            _settings.ChangeOnUnlock);

        if (decision.ChangeNow)
        {
            ChangeLocked(trigger.ToString());
        }
    }

    /// <param name="userRequested">
    /// Jawne polecenie użytkownika („Następne”, „Poprzednie”, „Pomiń”, „Wróć do zdjęć”): ma pierwszeństwo przed pokazem
    /// slajdów i Spotlight (WP-9). Zmiany z harmonogramu je respektują.
    /// </param>
    private bool ChangeLocked(string reason, bool userRequested = false)
    {
        if (!CanChangeLocked(userRequested))
        {
            return false;
        }

        if (ForwardInHistoryLocked(reason) is { } replayed)
        {
            return replayed;
        }

        for (var attempt = 0; attempt < MaxChangeAttempts; attempt++)
        {
            var available = _cache.Snapshot()
                .Where(e => !e.RemovedFromSource)
                .Select(e => e.Id)
                .ToHashSet(StringComparer.Ordinal);

            var id = RotationPlanner.Next(_state.Rotation, available, _state.CurrentPhotoId, _random);
            if (id is null)
            {
                _log.Info($"No photos in cache yet ({reason}); keeping the current wallpaper.");
                SaveStateLocked();
                return false;
            }

            if (!_cache.TryGet(id, out var entry))
            {
                continue;
            }

            var path = _cache.GetFilePath(entry);
            if (!File.Exists(path))
            {
                _log.Warn($"Photo {id} is missing on disk; removing it from the cache.");
                _cache.ForgetMissingFile(id);
                continue;
            }

            if (!TrySetWallpaper(path, reason))
            {
                SaveStateLocked();
                return false;
            }

            _state.CurrentPhotoId = id;
            _state.LastChangeUtc = Now;
            AppendHistoryLocked(id);
            PurgeRemovedFromSourceLocked();
            SaveStateLocked();
            _log.Info($"Wallpaper changed ({reason}): {id}.");
            return true;
        }

        SaveStateLocked();
        return false;
    }

    /// <summary>Po „Poprzednie zdjęcie”: następne zdjęcie z historii. null = historia się skończyła, dalej zwykły cykl.</summary>
    private bool? ForwardInHistoryLocked(string reason)
    {
        if (_state.HistoryCursor is not { } cursor)
        {
            return null;
        }

        for (var i = cursor + 1; i < _state.History.Count; i++)
        {
            if (TryShowFromHistoryLocked(i, reason))
            {
                return true;
            }
        }

        _state.HistoryCursor = null;
        return null;
    }

    private bool PreviousLocked()
    {
        if (!CanChangeLocked(userRequested: true))
        {
            return false;
        }

        var history = _state.History;
        var cursor = _state.HistoryCursor ?? history.Count - 1;
        for (var i = Math.Min(cursor, history.Count) - 1; i >= 0; i--)
        {
            if (history[i] != _state.CurrentPhotoId && TryShowFromHistoryLocked(i, "previous"))
            {
                return true;
            }
        }

        _log.Info("No previous photo in the history.");
        return false;
    }

    private bool TryShowFromHistoryLocked(int index, string reason)
    {
        var id = _state.History[index];
        if (!_cache.TryGet(id, out var entry) || entry.RemovedFromSource)
        {
            return false;
        }

        var path = _cache.GetFilePath(entry);
        if (!File.Exists(path) || !TrySetWallpaper(path, reason))
        {
            return false;
        }

        _state.CurrentPhotoId = id;
        _state.LastChangeUtc = Now;
        _state.HistoryCursor = index >= _state.History.Count - 1 ? null : index;
        PurgeRemovedFromSourceLocked();
        SaveStateLocked();
        _log.Info($"Wallpaper changed ({reason}, from history): {id}.");
        return true;
    }

    private void AppendHistoryLocked(string id)
    {
        _state.HistoryCursor = null;
        _state.History.Add(id);
        if (_state.History.Count > MaxHistory)
        {
            _state.History.RemoveRange(0, _state.History.Count - MaxHistory);
        }
    }

    private void RemoveFromHistoryLocked(string id)
    {
        if (_state.HistoryCursor is { } cursor)
        {
            var removedBefore = _state.History.Take(cursor + 1).Count(h => h == id);
            var newCursor = cursor - removedBefore;
            _state.HistoryCursor = newCursor >= 0 ? newCursor : null;
        }

        _state.History.RemoveAll(h => h == id);
        if (_state.HistoryCursor is { } c && c >= _state.History.Count - 1)
        {
            _state.HistoryCursor = null;
        }
    }

    private bool TrySetWallpaper(string path, string reason)
    {
        try
        {
            _setter.SetWallpaper(new WallpaperRequest(path, _settings.Fit, _settings.BackgroundRgb));
            if (_state.Conflict == WallpaperConflict.NotApplied)
            {
                SetConflictLocked(WallpaperConflict.None);
            }

            RememberBackgroundModeLocked();
            return true;
        }
        catch (WallpaperNotAppliedException ex)
        {
            if (_state.Conflict != WallpaperConflict.NotApplied)
            {
                _log.Warn($"Windows did not apply the wallpaper ({reason}): {ex.Message}");
            }

            SetConflictLocked(WallpaperConflict.NotApplied);
            return false;
        }
#pragma warning disable CA1031 // Błąd systemu przy ustawianiu tapety nie może zatrzymać aplikacji.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.Error($"Setting the wallpaper failed ({reason}).", ex);
            return false;
        }
    }

    /// <summary>
    /// WP-9: czy wolno teraz zmienić tapetę. Zasady grupy blokują zawsze. Pokaz slajdów albo Spotlight włączony
    /// po tym, jak aplikacja ustawiła tapetę, to wybór użytkownika: harmonogram się wstrzymuje. Pierwsza zmiana
    /// (po kreatorze) i jawne polecenia użytkownika mają pierwszeństwo.
    /// </summary>
    private bool CanChangeLocked(bool userRequested)
    {
        if (_environment is null)
        {
            return true;
        }

        DesktopBackgroundMode mode;
        bool locked;
        try
        {
            locked = _environment.IsWallpaperLockedByPolicy();
            mode = locked ? DesktopBackgroundMode.Unknown : _environment.GetBackgroundMode();
        }
#pragma warning disable CA1031 // Nieudany odczyt ustawień Windows nie może blokować zmiany tapety.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.Debug($"Could not read the Windows background settings: {ex.Message}");
            return !_state.ConflictPaused || userRequested;
        }

        if (locked)
        {
            if (_state.Conflict != WallpaperConflict.PolicyLocked)
            {
                _log.Warn("The wallpaper is locked by a group policy; not changing it.");
            }

            SetConflictLocked(WallpaperConflict.PolicyLocked);
            return false;
        }

        if (userRequested || _state.LastChangeUtc is null)
        {
            if (_state.ConflictPaused)
            {
                _state.ConflictPaused = false;
                _log.Info("Wallpaper changes resumed after a Windows background conflict.");
            }

            SetConflictLocked(_state.Conflict == WallpaperConflict.NotApplied ? WallpaperConflict.NotApplied : WallpaperConflict.None);
            return true;
        }

        if (_state.ConflictPaused)
        {
            return false;
        }

        if (_state.BackgroundModeAfterChange is not { } baseline)
        {
            // Stan sprzed M5: punkt odniesienia to tło widziane teraz.
            _state.BackgroundModeAfterChange = mode;
            SaveStateLocked();
            baseline = mode;
        }

        if (mode is DesktopBackgroundMode.Slideshow or DesktopBackgroundMode.Spotlight && mode != baseline)
        {
            _state.ConflictPaused = true;
            SetConflictLocked(mode == DesktopBackgroundMode.Slideshow ? WallpaperConflict.Slideshow : WallpaperConflict.Spotlight);
            _log.Info($"Windows background was switched to {mode}; wallpaper changes are paused until the user resumes them.");
            return false;
        }

        if (_state.Conflict == WallpaperConflict.PolicyLocked)
        {
            _log.Info("The wallpaper is no longer locked by a group policy.");
            SetConflictLocked(WallpaperConflict.None);
        }

        return true;
    }

    private void RememberBackgroundModeLocked()
    {
        if (_environment is null)
        {
            return;
        }

        try
        {
            _state.BackgroundModeAfterChange = _environment.GetBackgroundMode();
        }
#pragma warning disable CA1031 // Brak odczytu oznacza tylko brak punktu odniesienia.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.Debug($"Could not read the Windows background settings: {ex.Message}");
            _state.BackgroundModeAfterChange = null;
        }
    }

    private void SetConflictLocked(WallpaperConflict conflict)
    {
        if (_state.Conflict != conflict)
        {
            _state.Conflict = conflict;
            SaveStateLocked();
        }
    }

    /// <summary>OFF-1: udany kontakt z serwerem zeruje problemy i licznik dni bez połączenia.</summary>
    private void RecordContactLocked(IReadOnlyList<string> unavailableCollections)
    {
        _state.LastServerContactUtc = Now;
        _state.Health = new SourceHealthState { UnavailableCollections = [.. unavailableCollections] };
        if (unavailableCollections.Count > 0)
        {
            _log.Warn($"{unavailableCollections.Count} selected album(s) are not available on the server any more.");
        }
    }

    private void RecordProblemLocked(SourceProblem problem, string? detail)
    {
        var health = _state.Health;
        health.ProblemSinceUtc ??= Now;
        health.Problem = problem;
        health.Detail = detail;
        if (problem == SourceProblem.AuthRejected)
        {
            health.ConsecutiveAuthFailures++;
        }

        SaveStateLocked();
    }

    /// <summary>ALB-4: pliki zdjęć usuniętych ze źródła znikają, gdy przestają być tapetą.</summary>
    private void PurgeRemovedFromSourceLocked()
    {
        var stale = _cache.Snapshot()
            .Where(e => e.RemovedFromSource && e.Id != _state.CurrentPhotoId)
            .Select(e => e.Id)
            .ToList();

        if (stale.Count > 0)
        {
            _cache.Remove(stale);
            RotationPlanner.Reconcile(_state.Rotation, AvailableIds(), _random);
        }
    }

    private void CaptureOriginalLocked()
    {
        // Tylko zanim aplikacja pierwszy raz zmieni tapetę; inaczej zapamiętalibyśmy własne zdjęcie.
        if (_state.OriginalWallpaper is not null || _state.LastChangeUtc is not null)
        {
            return;
        }

        try
        {
            var original = _setter.CaptureCurrent(_originalBackupDirectory, Now);
            if (original is not null)
            {
                _state.OriginalWallpaper = original;
                SaveStateLocked();
                _log.Info("Original wallpaper remembered.");
            }
        }
#pragma warning disable CA1031 // Brak kopii oryginalnej tapety nie może zatrzymać startu.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.Warn("Could not remember the original wallpaper.", ex);
        }
    }

    /// <summary>
    /// ALB-3, CACHE-3, CACHE-5: synchronizacja różnicowa. Lista i pobieranie odbywają się bez blokady,
    /// a zmiany bufora i stanu pod blokadą, żeby nie skasować zdjęcia, które właśnie zostaje tapetą.
    /// Gdy źródło jest nieosiągalne, nic nie jest usuwane. Prośba o synchronizację w trakcie innej
    /// (np. po zmianie albumów) uruchamia kolejną zaraz po bieżącej.
    /// </summary>
    private async Task SyncAsync()
    {
        var source = _source;
        if (source is null)
        {
            return;
        }

        if (Interlocked.Exchange(ref _syncRunning, 1) == 1)
        {
            Volatile.Write(ref _syncRequestedAgain, 1);
            return;
        }

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
        lock (_syncGate)
        {
            _syncCancellation = cancellation;
        }

        try
        {
            await SyncCoreAsync(source, cancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!_shutdown.IsCancellationRequested)
        {
            _log.Info("Sync cancelled: the photo source or the server address has changed.");
        }
        finally
        {
            lock (_syncGate)
            {
                _syncCancellation = null;
            }

            Volatile.Write(ref _syncRunning, 0);
            if (Interlocked.Exchange(ref _syncRequestedAgain, 0) == 1 && _source is not null)
            {
                RunInBackground(SyncAsync);
            }

            ArmTimer();
            RaiseStatus();
        }
    }

    private async Task SyncCoreAsync(IPhotoSource source, CancellationToken token)
    {
        RaiseStatus();
        await WithLockAsync(() =>
        {
            _state.LastSyncAttemptUtc = Now;
            SaveStateLocked();
        }).ConfigureAwait(false);

        IReadOnlyList<PhotoSourceItem> items;
        try
        {
            items = await source.ListAsync(token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is PhotoSourceUnavailableException or IOException or UnauthorizedAccessException or HttpRequestException)
        {
            _log.Warn($"Photo source unavailable ({ex.Message}); showing photos from the cache.");
            var unavailable = ex as PhotoSourceUnavailableException;
            await WithLockAsync(() =>
            {
                EnsureCurrent(source, token);
                RecordProblemLocked(unavailable?.Problem ?? SourceProblem.Unreachable, unavailable?.Detail);
            }).ConfigureAwait(false);
            return;
        }

        // WP-11: pominięte na zawsze nie wracają do bufora (a te w buforze znikają jak usunięte ze źródła).
        var excluded = _settings.ExcludedPhotoIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (excluded.Count > 0)
        {
            items = [.. items.Where(i => !excluded.Contains(i.Id))];
        }

        var sourceIds = items.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        SyncPlan plan = null!;
        await WithLockAsync(() =>
        {
            EnsureCurrent(source, token);
            RecordContactLocked(source.UnavailableCollections);
            var unshown = RotationPlanner.Unshown(_state.Rotation);
            plan = SyncPlanner.Plan(items, _cache.Snapshot(), unshown, _state.CurrentPhotoId, Limits, _random);
            _cache.Remove(plan.ToDelete);
            _cache.MarkRemovedFromSource(plan.ToMarkRemoved);
            RotationPlanner.Reconcile(_state.Rotation, AvailableIds(), _random);
            SaveStateLocked();
        }).ConfigureAwait(false);

        if (plan.ToDelete.Count + plan.ToMarkRemoved.Count > 0)
        {
            _log.Info($"Removed from source: {plan.ToDelete.Count} deleted, {plan.ToMarkRemoved.Count} pending (current wallpaper).");
        }

        if (plan.RemovalDeferred)
        {
            _log.Info("New photo selection: previous photos stay in rotation until the first new photo is downloaded.");
        }

        var (added, stopReason) = await DownloadAsync(source, plan, sourceIds, token).ConfigureAwait(false);

        await WithLockAsync(() =>
        {
            EnsureCurrent(source, token);
            if (plan.RemovalDeferred)
            {
                ApplyDeferredRemovalLocked(sourceIds);
            }

            var protectedIds = _state.CurrentPhotoId is { } current
                ? new HashSet<string>(StringComparer.Ordinal) { current }
                : new HashSet<string>(StringComparer.Ordinal);

            var evict = EvictionPolicy.Select(
                _cache.Snapshot(),
                Limits,
                protectedIds,
                RotationPlanner.Shown(_state.Rotation),
                sourceReachable: true);

            _cache.Remove(evict);
            RotationPlanner.Reconcile(_state.Rotation, AvailableIds(), _random);
            if (stopReason is null)
            {
                _state.LastSuccessfulSyncUtc = Now;
            }

            SaveStateLocked();
            _log.Info(stopReason is null
                ? $"Sync finished: {added} added, {evict.Count} evicted, {_cache.Count} photos in cache."
                : $"Sync stopped ({stopReason}): {added} added, {_cache.Count} photos in cache; retrying later.");
        }).ConfigureAwait(false);
    }

    /// <summary>DL-4: najwyżej <see cref="MaxParallelDownloads"/> pobrania naraz; stop, gdy źródło zniknie albo warunki nie pozwalają.</summary>
    private async Task<(int Added, string? StopReason)> DownloadAsync(
        IPhotoSource source,
        SyncPlan plan,
        HashSet<string> sourceIds,
        CancellationToken token)
    {
        var added = 0;
        string? stopReason = null;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        void Stop(string reason)
        {
            Interlocked.CompareExchange(ref stopReason, reason, null);
            stop.Cancel();
        }

        var options = new ParallelOptions { MaxDegreeOfParallelism = MaxParallelDownloads, CancellationToken = stop.Token };
        try
        {
            await Parallel.ForEachAsync(plan.ToAdd, options, async (item, ct) =>
            {
                if (_downloadConditions?.GetBlockingReason() is { } blocked)
                {
                    Stop(blocked);
                    return;
                }

                CacheEntry? entry;
                try
                {
                    entry = await _cache.AddAsync(item.Id, (stream, c) => source.CopyToAsync(item, stream, c), item.SizeBytes, ct)
                        .ConfigureAwait(false);
                }
                catch (PhotoSourceUnavailableException ex)
                {
                    if (ex.Problem != SourceProblem.Unreachable)
                    {
                        // Np. klucz unieważniony w trakcie pobierania: liczy się jak odrzucenie przy liście.
                        await WithLockAsync(() => RecordProblemLocked(ex.Problem, ex.Detail)).ConfigureAwait(false);
                    }

                    Stop("source unavailable: " + ex.Message);
                    return;
                }
                catch (Exception ex) when (ex is PhotoDownloadException or IOException or UnauthorizedAccessException or HttpRequestException)
                {
                    _log.Warn($"Download of {item.Id} failed: {ex.Message}");
                    return;
                }

                if (entry is not null && Interlocked.Increment(ref added) == 1)
                {
                    await OnFirstPhotoAsync(source, plan.RemovalDeferred, sourceIds, token).ConfigureAwait(false);
                }
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested && !token.IsCancellationRequested)
        {
        }

        return (added, stopReason);
    }

    /// <summary>
    /// Pierwsze zdjęcie z tej synchronizacji jest w buforze: przy pierwszym uruchomieniu tapeta pojawia się od razu,
    /// a po zmianie albumu (ALB-5) stare zdjęcia są usuwane i tapeta zmienia się na nowe zdjęcie.
    /// </summary>
    private async Task OnFirstPhotoAsync(IPhotoSource source, bool removalDeferred, HashSet<string> sourceIds, CancellationToken token)
    {
        await WithLockAsync(() =>
        {
            EnsureCurrent(source, token);
            var replaced = removalDeferred && ApplyDeferredRemovalLocked(sourceIds);
            if ((replaced || _state.CurrentPhotoId is null) && !_state.Pause.IsActive(Now))
            {
                ChangeLocked(replaced ? "new photo selection" : "first photo");
            }
        }).ConfigureAwait(false);
        RaiseStatus();
    }

    /// <summary>ALB-5: usuwa zdjęcia spoza nowego wyboru, ale tylko gdy w buforze jest już co najmniej jedno nowe.</summary>
    private bool ApplyDeferredRemovalLocked(HashSet<string> sourceIds)
    {
        var cached = _cache.Snapshot();
        if (!cached.Any(e => sourceIds.Contains(e.Id)))
        {
            return false;
        }

        var (toDelete, toMarkRemoved) = SyncPlanner.Removal(cached, sourceIds, _state.CurrentPhotoId);
        if (toDelete.Count + toMarkRemoved.Count == 0)
        {
            return false;
        }

        _cache.Remove(toDelete);
        _cache.MarkRemovedFromSource(toMarkRemoved);
        RotationPlanner.Reconcile(_state.Rotation, AvailableIds(), _random);
        SaveStateLocked();
        _log.Info($"Previous photo selection removed: {toDelete.Count} deleted, {toMarkRemoved.Count} pending (current wallpaper).");
        return true;
    }

    /// <summary>Wyniki synchronizacji starego źródła nie mogą zmienić bufora po zmianie źródła.</summary>
    private void EnsureCurrent(IPhotoSource source, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!ReferenceEquals(_source, source))
        {
            throw new OperationCanceledException(token);
        }
    }

    private void CancelRunningSync()
    {
        lock (_syncGate)
        {
            try
            {
                _syncCancellation?.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private async Task WithLockAsync(Action action)
    {
        await _gate.WaitAsync(_shutdown.Token).ConfigureAwait(false);
        try
        {
            action();
        }
        finally
        {
            _gate.Release();
        }
    }

    private HashSet<string> AvailableIds() =>
        _cache.Snapshot().Where(e => !e.RemovedFromSource).Select(e => e.Id).ToHashSet(StringComparer.Ordinal);

    /// <summary>Termin następnej synchronizacji; bez żadnej próby: <paramref name="now"/> (od razu).</summary>
    private DateTimeOffset NextSyncDueLocked(DateTimeOffset now)
    {
        if (_state.LastSyncAttemptUtc is not { } attempt)
        {
            return now;
        }

        var succeeded = _state.LastSuccessfulSyncUtc is { } success && success >= attempt;
        return Schedule.NormalizeLastChange(now, attempt) + (succeeded ? SyncInterval : SyncRetryInterval);
    }

    private void ArmTimer()
    {
        if (_shutdown.IsCancellationRequested || !_started)
        {
            return;
        }

        var now = Now;
        DateTimeOffset? next = null;

        var pause = _state.Pause;
        if (pause.IsActive(now))
        {
            next = pause.Kind == PauseKind.Until ? pause.UntilUtc : null;
        }
        else
        {
            // Pierwsza zmiana się nie udała (np. WP-9: tapeta zablokowana), choć zdjęcia są: ponowna próba jak po błędzie.
            var due = _state.LastChangeUtc is { } last
                ? Schedule.NormalizeLastChange(now, last) + _settings.Interval
                : now + (_cache.Count > 0 && ChangeRetryInterval < _settings.Interval ? ChangeRetryInterval : _settings.Interval);
            next = due > now ? due : now + ChangeRetryInterval;
        }

        // Trwająca synchronizacja sama ustawi timer po zakończeniu; jej termin nie może go tu skracać do sekundy.
        if (_source is not null && Volatile.Read(ref _syncRunning) == 0)
        {
            var syncDue = NextSyncDueLocked(now);
            next = next is null || syncDue < next ? syncDue : next;
        }

        var delay = next is { } n ? n - now : MaxTimerDelay;
        delay = delay < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : delay > MaxTimerDelay ? MaxTimerDelay : delay;

        lock (_timerGate)
        {
            if (_shutdown.IsCancellationRequested)
            {
                return;
            }

            if (_timer is null)
            {
                _timer = _time.CreateTimer(static s => ((WallpaperEngine)s!).OnTimer(), this, delay, Timeout.InfiniteTimeSpan);
            }
            else
            {
                _timer.Change(delay, Timeout.InfiniteTimeSpan);
            }
        }
    }

    private void OnTimer() => RunInBackground(() => NotifyAsync(ScheduleTrigger.Timer));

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
#pragma warning disable CA1031 // Błąd w tle jest logowany, a aplikacja działa dalej (NFR „Odporność”).
            catch (Exception ex)
#pragma warning restore CA1031
            {
                _log.Error("Background operation failed.", ex);
            }
        });

        lock (_backgroundGate)
        {
            _background.RemoveAll(t => t.IsCompleted);
            _background.Add(task);
        }
    }

    private void SaveStateLocked()
    {
        try
        {
            _stateStore.Save(_state);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error("Could not save application state.", ex);
        }
    }

    private void RaiseStatus()
    {
        try
        {
            StatusChanged?.Invoke(this, Status);
        }
#pragma warning disable CA1031 // Błąd w obsłudze UI nie może przerwać pracy silnika.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _log.Warn("Status handler failed.", ex);
        }
    }
}
