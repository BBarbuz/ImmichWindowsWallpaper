using ImmichWindowsWallpaper.Core;
using ImmichWindowsWallpaper.Core.Engine;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Core.State;
using ImmichWindowsWallpaper.Resources;

namespace ImmichWindowsWallpaper;

/// <summary>
/// Ikona w zasobniku i jej menu (M1): następne zdjęcie, pauza, odświeżanie, zamknięcie.
/// Podwójne kliknięcie = następne zdjęcie. Pełne menu i ikona docelowa dochodzą w M4.
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private const int MaxTooltipLength = 127;

    private readonly AppHost? _host;
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _resumeItem;
    private readonly ToolStripMenuItem _refreshItem;
    private readonly SynchronizationContext _uiContext;
    private ConnectForm? _connectForm;
    private EngineStatus? _engineStatus;
    private ConnectionStatus _connection = ConnectionStatus.NotConfigured;

    /// <param name="host">null w teście dymnym: tylko budowa menu, bez silnika.</param>
    public TrayApplicationContext(AppHost? host)
    {
        _host = host;
        _menu = new ContextMenuStrip();

        // Kontekst WinForms jest instalowany przy tworzeniu pierwszej kontrolki (menu powyżej).
        _uiContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        var nextItem = new ToolStripMenuItem(Strings.TrayNextPhoto, image: null, OnNext) { Font = new Font(_menu.Font, FontStyle.Bold) };
        _pauseItem = new ToolStripMenuItem(Strings.TrayPause);
        _pauseItem.DropDownItems.Add(Strings.TrayPauseOneHour, null, (_, _) => Pause(PauseRequest.OneHour));
        _pauseItem.DropDownItems.Add(Strings.TrayPauseUntilTomorrow, null, (_, _) => Pause(PauseRequest.UntilTomorrow));
        _pauseItem.DropDownItems.Add(Strings.TrayPauseIndefinitely, null, (_, _) => Pause(PauseRequest.Indefinitely));
        _resumeItem = new ToolStripMenuItem(Strings.TrayResume, null, OnResume) { Visible = false };
        _refreshItem = new ToolStripMenuItem(Strings.TrayRefreshNow, null, (_, _) => _host?.Engine.RequestSync()) { Visible = false };

        // M2: tymczasowe okno połączenia; w M4 zastąpią je kreator i okno ustawień.
        var connectItem = new ToolStripMenuItem(Strings.TrayConnect, null, OnConnect);

        _menu.Items.AddRange([nextItem, _pauseItem, _resumeItem, _refreshItem, new ToolStripSeparator(), connectItem, new ToolStripSeparator(), new ToolStripMenuItem(Strings.TrayExit, null, OnExit)]);

        _notifyIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = AppInfo.ProductName,
            ContextMenuStrip = _menu,
            Visible = host is not null,
        };
        _notifyIcon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                OnNext(null, EventArgs.Empty);
            }
        };

        if (host is not null)
        {
            host.Engine.StatusChanged += OnStatusChanged;
            host.Router.StatusChanged += OnConnectionChanged;
            _connection = host.Router.Status;
            _ = StartAsync(host);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_host is not null)
            {
                _host.Engine.StatusChanged -= OnStatusChanged;
                _host.Router.StatusChanged -= OnConnectionChanged;
            }

            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _menu.Dispose();
        }

        base.Dispose(disposing);
    }

    private async Task StartAsync(AppHost host)
    {
        try
        {
            // WP-3: ikona jest widoczna od razu, a start silnika (odczyt bufora, ustawienie tapety) idzie w tle.
            await Task.Run(host.StartAsync).ConfigureAwait(true);

            if (host.SettingsBackupPath is { } backup)
            {
                _notifyIcon.ShowBalloonTip(10_000, Strings.SettingsResetTitle, Strings.Format(Strings.SettingsResetMessage, backup), ToolTipIcon.Warning);
            }
        }
#pragma warning disable CA1031 // Błąd startu silnika jest logowany; ikona zostaje, użytkownik nie dostaje lawiny okien.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            host.Log.Error("Engine start failed.", ex);
        }
    }

    private void OnStatusChanged(object? sender, EngineStatus status)
    {
        try
        {
            _uiContext.Post(_ => ApplyStatus(status), null);
        }
        catch (InvalidOperationException)
        {
            // Pętla komunikatów już zakończona.
        }
    }

    private void OnConnectionChanged(object? sender, ConnectionStatus status)
    {
        try
        {
            _uiContext.Post(_ => ApplyConnection(status), null);
        }
        catch (InvalidOperationException)
        {
            // Pętla komunikatów już zakończona.
        }
    }

    private void ApplyConnection(ConnectionStatus status)
    {
        _connection = status;
        if (_engineStatus is { } engine)
        {
            ApplyStatus(engine);
        }
    }

    /// <summary>NET-8: aktywny adres serwera w podpowiedzi ikony.</summary>
    private static string? ConnectionLine(ConnectionStatus connection) => connection.State switch
    {
        ConnectionState.Connected when connection.Address is { } address => Strings.Format(Strings.TooltipConnected, address.Name),
        ConnectionState.Offline => Strings.TooltipOffline,
        ConnectionState.Checking when connection.Address is { } remembered => Strings.Format(Strings.TooltipConnecting, remembered.Name),
        ConnectionState.Checking => Strings.TooltipCheckingConnection,
        _ => null,
    };

    private void ApplyStatus(EngineStatus status)
    {
        if (_notifyIcon.Icon is null)
        {
            return;
        }

        _engineStatus = status;

        _pauseItem.Visible = !status.IsPaused;
        _resumeItem.Visible = status.IsPaused;
        _refreshItem.Visible = status.HasSource;

        string line;
        if (status.IsPaused)
        {
            line = status.Pause.Kind == PauseKind.Until && status.Pause.UntilUtc is { } until
                ? Strings.Format(Strings.TooltipPausedUntil, until.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture))
                : Strings.TooltipPausedIndefinitely;
        }
        else if (status.SyncInProgress && status.CachedPhotos == 0)
        {
            line = Strings.TooltipSyncing;
        }
        else
        {
            line = status.CachedPhotos == 0 ? Strings.TooltipNoPhotos : Strings.Format(Strings.TooltipPhotosInCache, status.CachedPhotos);
        }

        var connection = ConnectionLine(_connection);
        var text = connection is null ? $"{AppInfo.ProductName}\n{line}" : $"{AppInfo.ProductName}\n{connection}\n{line}";
        _notifyIcon.Text = text.Length > MaxTooltipLength ? text[..MaxTooltipLength] : text;
    }

    private async void OnNext(object? sender, EventArgs e)
    {
        if (_host is null)
        {
            return;
        }

        try
        {
            await _host.Engine.NextAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Błąd akcji z menu jest logowany.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _host.Log.Error("'Next photo' failed.", ex);
        }
    }

    private async void Pause(PauseRequest request)
    {
        if (_host is null)
        {
            return;
        }

        try
        {
            await _host.Engine.PauseAsync(request).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Błąd akcji z menu jest logowany.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _host.Log.Error("Pause failed.", ex);
        }
    }

    private async void OnResume(object? sender, EventArgs e)
    {
        if (_host is null)
        {
            return;
        }

        try
        {
            await _host.Engine.ResumeAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Błąd akcji z menu jest logowany.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _host.Log.Error("Resume failed.", ex);
        }
    }

    private void OnConnect(object? sender, EventArgs e)
    {
        if (_host is null)
        {
            return;
        }

        if (_connectForm is { IsDisposed: false })
        {
            _connectForm.Activate();
            return;
        }

        _connectForm = new ConnectForm(_host);
        _connectForm.FormClosed += (_, _) =>
        {
            _connectForm?.Dispose();
            _connectForm = null;
        };
        _connectForm.Show();
    }

    private void OnExit(object? sender, EventArgs e)
    {
        _connectForm?.Close();
        _notifyIcon.Visible = false;
        ExitThread();
    }
}
