using ImmichWindowsWallpaper.Core.IO;
using ImmichWindowsWallpaper.Core.Logging;

namespace ImmichWindowsWallpaper.Core.Notifications;

/// <summary>
/// <see cref="AlertPolicy"/> ze stanem w <c>alerts.json</c> (OFF-1, OFF-2: restart nie zeruje liczników ani „Nie przypominaj”).
/// Bezpieczne dla wielu wątków.
/// </summary>
public sealed class AlertCenter
{
    private readonly JsonFileStore<AlertState> _store;
    private readonly TimeProvider _time;
    private readonly IAppLog _log;
    private readonly Lock _gate = new();
    private AlertState? _state;

    public AlertCenter(string path, TimeProvider time, IAppLog log)
    {
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _store = new JsonFileStore<AlertState>(
            path,
            CoreJsonContext.Default.AlertState,
            static () => new AlertState(),
            AlertState.CurrentSchemaVersion,
            log);
    }

    /// <summary>Powiadomienia do pokazania teraz. Zapisuje stan, zanim je zwróci, więc awaria UI nie powoduje powtórki.</summary>
    public IReadOnlyList<Alert> Evaluate(AlertInputs inputs)
    {
        lock (_gate)
        {
            var state = State;
            var alerts = AlertPolicy.Evaluate(state, inputs, _time.GetUtcNow(), out var changed);
            if (changed)
            {
                Save(state);
            }

            foreach (var alert in alerts)
            {
                _log.Info($"Notification: {alert.Kind} ({alert.Key}).");
            }

            return alerts;
        }
    }

    /// <summary>OFF-4: token w adresach przycisków powiadomień; tworzony przy pierwszym użyciu i zapisywany.</summary>
    public string ActivationToken
    {
        get
        {
            lock (_gate)
            {
                var state = State;
                if (string.IsNullOrEmpty(state.ActivationToken))
                {
                    state.ActivationToken = NotificationLinks.NewToken();
                    Save(state);
                }

                return state.ActivationToken;
            }
        }
    }

    /// <summary>„Nie przypominaj”.</summary>
    public void Dismiss(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        lock (_gate)
        {
            var state = State;
            if (AlertPolicy.Dismiss(state, key))
            {
                Save(state);
                _log.Info($"Notification dismissed until the problem ends: {key}.");
            }
        }
    }

    private AlertState State => _state ??= _store.Load().Value;

    private void Save(AlertState state)
    {
        try
        {
            _store.Save(state);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Warn("Could not save the notification state.", ex);
        }
    }
}
