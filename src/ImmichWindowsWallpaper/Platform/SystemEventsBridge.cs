using ImmichWindowsWallpaper.Core.Engine;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Scheduling;
using Microsoft.Win32;

namespace ImmichWindowsWallpaper.Platform;

/// <summary>
/// WP-2, WP-7: przekazuje zdarzenia Windows do silnika: wybudzenie, odblokowanie sesji,
/// zmiana monitorów (ponowne ustawienie tapety) i zmiana zegara lub strefy czasowej.
/// </summary>
internal sealed class SystemEventsBridge : IDisposable
{
    /// <summary>Podłączenie monitora wywołuje serię zdarzeń; tapeta jest ustawiana raz, po ich ustaniu.</summary>
    private static readonly TimeSpan DisplayDebounce = TimeSpan.FromSeconds(2);

    private readonly WallpaperEngine _engine;
    private readonly IAppLog _log;
    private readonly Func<string, Task> _checkConnection;
    private readonly System.Threading.Timer _displayTimer;

    /// <param name="checkConnection">NET-4: ponowny wybór adresu serwera (wybudzenie, odblokowanie).</param>
    public SystemEventsBridge(WallpaperEngine engine, IAppLog log, Func<string, Task> checkConnection)
    {
        _engine = engine;
        _log = log;
        _checkConnection = checkConnection;
        _displayTimer = new System.Threading.Timer(_ => Run("display change", _engine.ReapplyAsync));

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.TimeChanged += OnTimeChanged;
    }

    public void Dispose()
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        SystemEvents.TimeChanged -= OnTimeChanged;
        _displayTimer.Dispose();
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            Run("resume", () => _engine.NotifyAsync(ScheduleTrigger.Resume));
            Run("resume: server address", () => _checkConnection("resume"));
        }
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.SessionLogon)
        {
            Run("unlock", () => _engine.NotifyAsync(ScheduleTrigger.Unlock));
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        _displayTimer.Change(DisplayDebounce, Timeout.InfiniteTimeSpan);

    private void OnTimeChanged(object? sender, EventArgs e)
    {
        TimeZoneInfo.ClearCachedData();
        Run("time change", () => _engine.NotifyAsync(ScheduleTrigger.TimeChanged));
    }

    private void Run(string reason, Func<Task> action)
    {
        _log.Debug($"System event: {reason}.");
        _ = Task.Run(async () =>
        {
            try
            {
                await action().ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
                // Aplikacja się zamyka.
            }
#pragma warning disable CA1031 // Błąd obsługi zdarzenia nie może zatrzymać aplikacji.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                _log.Error($"Handling system event '{reason}' failed.", ex);
            }
        });
    }
}
