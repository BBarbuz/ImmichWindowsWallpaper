using ImmichWindowsWallpaper.Core.Diagnostics;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Resources;

namespace ImmichWindowsWallpaper.Ui;

/// <summary>
/// OFF-3: okno diagnostyki: wersje aplikacji i serwera, bieżąca sieć, sprawdzone adresy z wynikami, ostatnia synchronizacja,
/// liczba zdjęć w buforze. „Sprawdź teraz” ponawia wybór adresu, „Kopiuj” i „Eksportuj logi” do zgłoszenia błędu.
/// </summary>
internal sealed class DiagnosticsForm : Form
{
    private readonly AppHost _host;
    private readonly CancellationTokenSource _closing = new();
    private readonly TextBox _report = new()
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Both,
        WordWrap = false,
        Font = new Font(FontFamily.GenericMonospace, 9f),
    };

    private readonly Button _checkNow = new() { Text = Strings.DiagnosticsCheckNow, AutoSize = true };
    private readonly Button _copy = new() { Text = Strings.DiagnosticsCopy, AutoSize = true };
    private readonly Button _export = new() { Text = Strings.AdvancedExportLogs, AutoSize = true };
    private ImmichServerVersion? _serverVersion;

    public DiagnosticsForm(AppHost host)
    {
        _host = host;
        SuspendLayout();
        AutoScaleDimensions = UiKit.DesignFontDimensions;
        AutoScaleMode = AutoScaleMode.Font;
        Text = Strings.DiagnosticsTitle;
        Icon = AppIcon.Get();
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(720, 480);
        MinimumSize = new Size(480, 320);
        ShowInTaskbar = true;
        _report.AccessibleName = Strings.DiagnosticsTitle;

        var close = new Button { Text = Strings.SettingsClose, AutoSize = true, DialogResult = DialogResult.Cancel };
        close.Click += (_, _) => Close();
        CancelButton = close;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        buttons.Controls.Add(close);
        buttons.Controls.Add(_export);
        buttons.Controls.Add(_copy);
        buttons.Controls.Add(_checkNow);

        var reportHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 8, 8, 0) };
        reportHost.Controls.Add(_report);
        Controls.Add(reportHost);
        Controls.Add(buttons);

        _checkNow.Click += OnCheckNow;
        _copy.Click += (_, _) =>
        {
            if (_report.Text.Length > 0)
            {
                Clipboard.SetText(_report.Text);
            }
        };
        _export.Click += (_, _) => LogExportDialog.Run(this, host);
        host.Router.StatusChanged += OnRouterStatusChanged;
        RefreshReport();
        ResumeLayout(false);
        PerformLayout();
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        await LoadServerVersionAsync().ConfigureAwait(true);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _host.Router.StatusChanged -= OnRouterStatusChanged;
        _closing.Cancel();
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _closing.Dispose();
        }

        base.Dispose(disposing);
    }

    private void OnRouterStatusChanged(object? sender, Core.Network.ConnectionStatus status)
    {
        if (IsHandleCreated && !IsDisposed)
        {
            BeginInvoke(RefreshReport);
        }
    }

    private async void RefreshReport()
    {
        var info = await DiagnosticsSnapshot.TakeAsync(_host, _serverVersion).ConfigureAwait(true);
        if (!IsDisposed)
        {
            _report.Text = DiagnosticsReport.Build(info).ReplaceLineEndings("\r\n");
        }
    }

    /// <summary>Wersja serwera z aktywnego adresu (ping i wersja nie wymagają klucza).</summary>
    private async Task LoadServerVersionAsync()
    {
        if (_host.Router.Status.Address is not { } address)
        {
            return;
        }

        try
        {
            _serverVersion = await _host.CreateClient(address.Uri).GetVersionAsync(_closing.Token).ConfigureAwait(true);
            RefreshReport();
        }
        catch (ImmichException ex)
        {
            _host.Log.Warn($"Diagnostics: reading the server version failed: {ex.Message}");
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
        }
    }

    private async void OnCheckNow(object? sender, EventArgs e)
    {
        _checkNow.Enabled = false;
        try
        {
            await _host.Router.CheckNowAsync("diagnostics", _closing.Token).ConfigureAwait(true);
            await LoadServerVersionAsync().ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
        }
        finally
        {
            if (!IsDisposed)
            {
                _checkNow.Enabled = true;
                RefreshReport();
            }
        }
    }
}
