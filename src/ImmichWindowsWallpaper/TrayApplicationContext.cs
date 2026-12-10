using System.Diagnostics;
using System.Globalization;
using ImmichWindowsWallpaper.Core;
using ImmichWindowsWallpaper.Core.Engine;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Core.State;
using ImmichWindowsWallpaper.Platform;
using ImmichWindowsWallpaper.Resources;
using ImmichWindowsWallpaper.Ui;

namespace ImmichWindowsWallpaper;

/// <summary>
/// Ikona w zasobniku i jej menu: następne/poprzednie zdjęcie, otwórz w Immich, pomiń, pauza/wznów, odśwież, status,
/// ustawienia, zamknięcie (także z przywróceniem tapety). Podwójne kliknięcie = następne zdjęcie.
/// Pilnuje, żeby każde okno (kreator, ustawienia, diagnostyka) było otwarte najwyżej raz.
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext, IAppWindows
{
    private const int MaxTooltipLength = 127;

    private readonly AppHost? _host;
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _previousItem;
    private readonly ToolStripMenuItem _openInImmichItem;
    private readonly ToolStripMenuItem _skipItem;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _resumeItem;
    private readonly ToolStripMenuItem _refreshItem;
    private readonly ToolStripMenuItem _statusConnection;
    private readonly ToolStripMenuItem _statusSync;
    private readonly ToolStripMenuItem _statusPhotos;
    private readonly SynchronizationContext _uiContext;
    private readonly InstanceChannel? _channel;
    private WizardForm? _wizard;
    private SettingsForm? _settings;
    private DiagnosticsForm? _diagnostics;
    private EngineStatus? _engineStatus;
    private ConnectionStatus _connection = ConnectionStatus.NotConfigured;
    private bool _exiting;

    /// <param name="host">null w teście dymnym: tylko budowa menu, bez silnika.</param>
    public TrayApplicationContext(AppHost? host)
    {
        _host = host;
        _menu = new ContextMenuStrip();

        // Kontekst WinForms jest instalowany przy tworzeniu pierwszej kontrolki (menu powyżej).
        _uiContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        var nextItem = new ToolStripMenuItem(Strings.TrayNextPhoto, image: null, OnNext) { Font = new Font(_menu.Font, FontStyle.Bold) };
        _previousItem = new ToolStripMenuItem(Strings.TrayPreviousPhoto, null, OnPrevious);
        _openInImmichItem = new ToolStripMenuItem(Strings.TrayOpenInImmich, null, (_, _) => OpenCurrentInImmich());
        _skipItem = new ToolStripMenuItem(Strings.TraySkipPhoto, null, OnSkip);
        _pauseItem = new ToolStripMenuItem(Strings.TrayPause);
        _pauseItem.DropDownItems.Add(Strings.TrayPauseOneHour, null, (_, _) => Pause(PauseRequest.OneHour));
        _pauseItem.DropDownItems.Add(Strings.TrayPauseUntilTomorrow, null, (_, _) => Pause(PauseRequest.UntilTomorrow));
        _pauseItem.DropDownItems.Add(Strings.TrayPauseIndefinitely, null, (_, _) => Pause(PauseRequest.Indefinitely));
        _resumeItem = new ToolStripMenuItem(Strings.TrayResume, null, OnResume) { Visible = false };
        _refreshItem = new ToolStripMenuItem(Strings.TrayRefreshNow, null, (_, _) => _host?.Engine.RequestSync()) { Visible = false };

        // Status: kliknięcie otwiera diagnostykę (OFF-3).
        _statusConnection = new ToolStripMenuItem(string.Empty, null, (_, _) => ShowDiagnostics());
        _statusSync = new ToolStripMenuItem(string.Empty, null, (_, _) => ShowDiagnostics());
        _statusPhotos = new ToolStripMenuItem(string.Empty, null, (_, _) => ShowDiagnostics());
        var settingsItem = new ToolStripMenuItem(Strings.TraySettings, null, (_, _) => ShowSettings());
        var exitItem = new ToolStripMenuItem(Strings.TrayExit, null, (_, _) => Exit(restoreWallpaper: false));
        var exitRestoreItem = new ToolStripMenuItem(Strings.TrayExitRestore, null, (_, _) => Exit(restoreWallpaper: true));

        _menu.Items.AddRange(
        [
            nextItem, _previousItem, new ToolStripSeparator(),
            _openInImmichItem, _skipItem, new ToolStripSeparator(),
            _pauseItem, _resumeItem, _refreshItem, new ToolStripSeparator(),
            _statusConnection, _statusSync, _statusPhotos, new ToolStripSeparator(),
            settingsItem, new ToolStripSeparator(),
            exitItem, exitRestoreItem,
        ]);
        _menu.Opening += (_, _) => UpdateMenu();

        _notifyIcon = new NotifyIcon
        {
            Icon = AppIcon.GetSmall(),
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
        _notifyIcon.BalloonTipClicked += (_, _) => ShowDiagnostics();

        if (host is not null)
        {
            host.Engine.StatusChanged += OnStatusChanged;
            host.Router.StatusChanged += OnConnectionChanged;
            _connection = host.Router.Status;
            _channel = InstanceChannel.Listen(host.Log, _ => Post(ShowSettings));
            _ = StartAsync(host);
        }

        UpdateMenu();
    }

    public void ShowWizard()
    {
        if (_host is null)
        {
            return;
        }

        if (_wizard is { IsDisposed: false })
        {
            Activate(_wizard);
            return;
        }

        _wizard = new WizardForm(_host);
        _wizard.FormClosed += (_, _) =>
        {
            var completed = _wizard?.Completed == true;
            _wizard?.Dispose();
            _wizard = null;
            if (completed && _settings is { IsDisposed: false })
            {
                _settings.ReloadFromSettings();
            }
        };
        _wizard.Show();
        Activate(_wizard);
    }

    /// <summary>Bez skonfigurowanego źródła zdjęć „Ustawienia…” otwiera kreator.</summary>
    public void ShowSettings()
    {
        if (_host is null)
        {
            return;
        }

        if (!IsConfigured(_host))
        {
            ShowWizard();
            return;
        }

        if (_settings is { IsDisposed: false })
        {
            Activate(_settings);
            return;
        }

        _settings = new SettingsForm(_host, this);
        _settings.FormClosed += (_, _) =>
        {
            _settings?.Dispose();
            _settings = null;
        };
        _settings.Show();
        Activate(_settings);
    }

    public void ShowDiagnostics()
    {
        if (_host is null)
        {
            return;
        }

        if (_diagnostics is { IsDisposed: false })
        {
            Activate(_diagnostics);
            return;
        }

        _diagnostics = new DiagnosticsForm(_host);
        _diagnostics.FormClosed += (_, _) =>
        {
            _diagnostics?.Dispose();
            _diagnostics = null;
        };
        _diagnostics.Show();
        Activate(_diagnostics);
    }

    /// <summary>Nowa kopia czeka, aż ta zwolni blokadę jednej instancji (argument <c>--restart</c>).</summary>
    public void Restart()
    {
        if (_host is null || Environment.ProcessPath is not { } path)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(path, Program.RestartArgument) { UseShellExecute = false })?.Dispose();
            _host.Log.Info("Restarting.");
            Exit(restoreWallpaper: false);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            _host.Log.Error("Restart failed.", ex);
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

            _channel?.Dispose();
            _notifyIcon.Visible = false;
            _notifyIcon.Icon?.Dispose();
            _notifyIcon.Dispose();
            _menu.Dispose();
        }

        base.Dispose(disposing);
    }

    private static bool IsConfigured(AppHost host) =>
        host.Settings.HasImmichSource || host.Settings.LocalFolderPath is not null || host.Settings.ServerAddresses.Count > 0;

    private static void Activate(Form form)
    {
        if (form.WindowState == FormWindowState.Minimized)
        {
            form.WindowState = FormWindowState.Normal;
        }

        form.Activate();
        form.BringToFront();
    }

    private void Post(Action action)
    {
        try
        {
            _uiContext.Post(_ => action(), null);
        }
        catch (InvalidOperationException)
        {
            // Pętla komunikatów już zakończona.
        }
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

            // Pierwsze uruchomienie: kreator.
            if (!IsConfigured(host))
            {
                ShowWizard();
            }
        }
#pragma warning disable CA1031 // Błąd startu silnika jest logowany; ikona zostaje, użytkownik nie dostaje lawiny okien.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            host.Log.Error("Engine start failed.", ex);
        }
    }

    private void OnStatusChanged(object? sender, EngineStatus status) => Post(() => ApplyStatus(status));

    private void OnConnectionChanged(object? sender, ConnectionStatus status) => Post(() =>
    {
        _connection = status;
        if (_engineStatus is { } engine)
        {
            ApplyStatus(engine);
        }
    });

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
        if (_notifyIcon.Icon is null || _exiting)
        {
            return;
        }

        _engineStatus = status;
        UpdateMenu();

        string line;
        if (status.IsPaused)
        {
            line = status.Pause.Kind == PauseKind.Until && status.Pause.UntilUtc is { } until
                ? Strings.Format(Strings.TooltipPausedUntil, until.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))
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

    private void UpdateMenu()
    {
        var status = _engineStatus ?? _host?.Engine.Status;
        var paused = status?.IsPaused == true;
        var current = status?.CurrentPhotoId;
        _pauseItem.Visible = !paused;
        _resumeItem.Visible = paused;
        _refreshItem.Visible = status?.HasSource == true;
        _previousItem.Enabled = current is not null;
        _skipItem.Enabled = current is not null;
        _openInImmichItem.Enabled = ImmichClient.IsValidId(current) && _host?.PreferredAddress is not null;

        // Status: aktywny adres, ostatnia synchronizacja, liczba zdjęć w buforze.
        var connection = ConnectionLine(_connection);
        _statusConnection.Text = connection ?? Strings.TrayStatusNotConnected;
        _statusSync.Text = status?.LastSuccessfulSyncUtc is { } sync
            ? Strings.Format(Strings.TrayStatusLastSync, FormatWhen(sync))
            : Strings.TrayStatusNeverSynced;
        _statusPhotos.Text = Strings.Format(Strings.TrayStatusPhotos, status?.CachedPhotos ?? 0);
    }

    private static string FormatWhen(DateTimeOffset utc)
    {
        var local = utc.ToLocalTime();
        return local.Date == DateTimeOffset.Now.Date
            ? local.ToString("t", CultureInfo.CurrentCulture)
            : local.ToString("g", CultureInfo.CurrentCulture);
    }

    private async void RunAction(string name, Func<AppHost, Task> action)
    {
        if (_host is null)
        {
            return;
        }

        try
        {
            await action(_host).ConfigureAwait(true);
        }
        catch (ObjectDisposedException)
        {
        }
#pragma warning disable CA1031 // Błąd akcji z menu jest logowany.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            _host.Log.Error($"'{name}' failed.", ex);
        }
    }

    private void OnNext(object? sender, EventArgs e) => RunAction("Next photo", h => h.Engine.NextAsync());

    private void OnPrevious(object? sender, EventArgs e) => RunAction("Previous photo", h => h.Engine.PreviousAsync());

    private void OnSkip(object? sender, EventArgs e) => RunAction("Skip photo", h => h.ExcludeCurrentPhotoAsync());

    private void Pause(PauseRequest request) => RunAction("Pause", h => h.Engine.PauseAsync(request));

    private void OnResume(object? sender, EventArgs e) => RunAction("Resume", h => h.Engine.ResumeAsync());

    /// <summary>WP-11: strona zdjęcia w Immich przez adres używany teraz (albo pierwszy z listy).</summary>
    private void OpenCurrentInImmich()
    {
        if (_host?.Engine.Status.CurrentPhotoId is { } id && ImmichClient.IsValidId(id) && _host.PreferredAddress is { } address)
        {
            UiKit.OpenInBrowser(ImmichConnector.GetPhotoPage(address.Uri, id), _host.Log);
        }
    }

    /// <summary>„Zamknij” albo „Zamknij i przywróć poprzednią tapetę” (WP-10).</summary>
    private async void Exit(bool restoreWallpaper)
    {
        if (_exiting)
        {
            return;
        }

        if (restoreWallpaper && _host is not null)
        {
            var restored = false;
            try
            {
                restored = await _host.Engine.RestoreOriginalAsync().ConfigureAwait(true);
            }
            catch (ObjectDisposedException)
            {
            }

            if (!restored)
            {
                MessageBox.Show(Strings.TrayRestoreFailed, AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        _exiting = true;
        _wizard?.Close();
        _settings?.Close();
        _diagnostics?.Close();
        _notifyIcon.Visible = false;
        ExitThread();
    }
}
