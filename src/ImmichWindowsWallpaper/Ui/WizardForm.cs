using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Setup;
using ImmichWindowsWallpaper.Platform;
using ImmichWindowsWallpaper.Resources;

namespace ImmichWindowsWallpaper.Ui;

/// <summary>
/// Kreator pierwszego uruchomienia: 1) adres serwera z od razu sprawdzanym pingiem i wersją, 2) e-mail i hasło albo
/// „Mam klucz API”, 3) albumy z liczbą zdjęć i okładką, 4) interwał i dopasowanie (można pominąć), 5) gotowe.
/// Cała logika kroków jest w <see cref="SetupSession"/>; okno tylko ją wyświetla.
/// </summary>
internal sealed class WizardForm : Form
{
    private const int PageWidth = 560;
    private static readonly TimeSpan FirstPhotoTimeout = TimeSpan.FromSeconds(90);

    private readonly AppHost _host;
    private readonly SetupSession _session;
    private readonly CancellationTokenSource _closing = new();
    private readonly Panel _pageHost = new() { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 8) };
    private readonly Label _stepLabel = new() { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 0, 3, 4) };
    private readonly Button _back = new() { Text = Strings.WizardBack, AutoSize = true, MinimumSize = new Size(90, 0) };
    private readonly Button _next = new() { Text = Strings.WizardNext, AutoSize = true, MinimumSize = new Size(90, 0) };
    private readonly Button _skip = new() { Text = Strings.WizardSkip, AutoSize = true, MinimumSize = new Size(90, 0) };
    private readonly Button _cancel = new() { Text = Strings.WizardCancel, AutoSize = true, MinimumSize = new Size(90, 0), DialogResult = DialogResult.Cancel };

    // Krok 1
    private readonly TextBox _address = new() { Width = PageWidth - 20, AccessibleName = Strings.WizardServerAddressLabel };
    private readonly Label _serverStatus = UiKit.Status(PageWidth);

    // Krok 2
    private readonly RadioButton _modePassword = new() { Text = Strings.ConnectModePassword, AutoSize = true, Checked = true };
    private readonly RadioButton _modeKey = new() { Text = Strings.ConnectModeApiKey, AutoSize = true };
    private readonly TextBox _email = new() { Width = 320, AccessibleName = Strings.ConnectEmail };
    private readonly TextBox _password = new() { Width = 320, UseSystemPasswordChar = true, AccessibleName = Strings.ConnectPassword };
    private readonly TextBox _apiKey = new() { Width = PageWidth - 40, UseSystemPasswordChar = true, AccessibleName = Strings.ConnectModeApiKey };
    private readonly LinkLabel _openKeysPage = new() { Text = Strings.ConnectOpenApiKeysPage, AutoSize = true };
    private readonly Label _signInStatus = UiKit.Status(PageWidth);
    private readonly TableLayoutPanel _credentials = new() { ColumnCount = 2, AutoSize = true, Margin = new Padding(24, 0, 0, 6) };
    private readonly TableLayoutPanel _keyPanel = new() { ColumnCount = 1, AutoSize = true, Margin = new Padding(24, 0, 0, 6) };

    // Krok 3
    private readonly AlbumPicker _albums = new() { Dock = DockStyle.Fill };
    private readonly Label _albumsStatus = UiKit.Status(PageWidth);

    // Krok 4
    private readonly ComboBox _interval = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220, AccessibleName = Strings.DisplayInterval };
    private readonly ComboBox _fit = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220, AccessibleName = Strings.DisplayFit };

    // Krok 5
    private readonly Label _doneStatus = UiKit.Status(PageWidth);
    private readonly ProgressBar _doneProgress = new() { Style = ProgressBarStyle.Marquee, Width = 300, MarqueeAnimationSpeed = 30 };
    private readonly Label _trayHint = UiKit.Hint(Strings.WizardTrayHint, PageWidth);
    private readonly System.Windows.Forms.Timer _doneTimer = new() { Interval = 500 };

    private readonly Dictionary<SetupStep, Control> _pages = [];
    private SetupStep _currentStep;
    private CancellationTokenSource? _coversLoading;
    private bool _busy;
    private DateTimeOffset _appliedAt;
    private string? _photoBefore;
    private Uri? _httpConfirmed;

    public WizardForm(AppHost host)
    {
        _host = host;
        _session = new SetupSession(host.CreateClient, host.Masker, host.Log, Environment.MachineName, host.Settings);
        SuspendLayout();
        AutoScaleDimensions = UiKit.DesignFontDimensions;
        AutoScaleMode = AutoScaleMode.Font;
        Text = Strings.WizardTitle;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = true;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(PageWidth + 40, 470);
        Icon = AppIcon.Get();
        CancelButton = _cancel;

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12, 8, 12, 12), WrapContents = false };
        buttons.Controls.Add(_cancel);
        buttons.Controls.Add(_next);
        buttons.Controls.Add(_skip);
        buttons.Controls.Add(_back);
        var separator = new Label { Dock = DockStyle.Bottom, Height = 1, BorderStyle = BorderStyle.Fixed3D };

        _pages[SetupStep.Server] = BuildServerPage();
        _pages[SetupStep.SignIn] = BuildSignInPage();
        _pages[SetupStep.Albums] = BuildAlbumsPage();
        _pages[SetupStep.Display] = BuildDisplayPage();
        _pages[SetupStep.Done] = BuildDonePage();
        foreach (var page in _pages.Values)
        {
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            _pageHost.Controls.Add(page);
        }

        _stepLabel.Dock = DockStyle.Top;
        _pageHost.Controls.Add(_stepLabel);
        Controls.Add(_pageHost);
        Controls.Add(separator);
        Controls.Add(buttons);

        _back.Click += (_, _) => GoBack();
        _cancel.Click += (_, _) => Close();
        _next.Click += OnNext;
        _skip.Click += (_, _) => SkipDisplay();
        _modePassword.CheckedChanged += (_, _) => UpdateSignInMode();
        _modeKey.CheckedChanged += (_, _) => UpdateSignInMode();
        _openKeysPage.LinkClicked += (_, _) => OpenKeysPage();
        _albums.SelectionChanged += (_, _) => UpdateButtons();
        _doneTimer.Tick += (_, _) => CheckFirstPhoto();

        _address.Text = host.Settings.ServerAddresses is [var first, ..] ? first.Url : string.Empty;
        UpdateSignInMode();
        ShowPage(SetupStep.Server);
        ResumeLayout(false);
        PerformLayout();
    }

    /// <summary>Kreator dokończony (ustawienia zapisane).</summary>
    public bool Completed { get; private set; }

    /// <summary>Tylko dla zrzutów ekranu w testach: pokazuje krok z przykładowymi danymi bez serwera.</summary>
    internal void ShowPreview(SetupStep step, IReadOnlyList<ImmichAlbum>? albums = null)
    {
        if (albums is not null)
        {
            _albums.SetAlbums(albums, albums.Count > 0 ? [albums[0].Id] : [], favorites: true);
        }

        if (step == SetupStep.Done)
        {
            UiKit.ShowStatus(_doneStatus, Strings.WizardDoneSuccess, StatusKind.Success);
            _doneProgress.Visible = false;
        }

        ShowPage(step);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _address.Focus();
        _address.SelectAll();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _closing.Cancel();
        _coversLoading?.Cancel();
        _doneTimer.Stop();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _closing.Dispose();
            _coversLoading?.Dispose();
            _doneTimer.Dispose();
        }

        base.Dispose(disposing);
    }

    private static TableLayoutPanel Page() => new() { ColumnCount = 1, AutoSize = false, Margin = Padding.Empty, Padding = Padding.Empty };

    private TableLayoutPanel BuildServerPage()
    {
        var page = Page();
        page.Controls.Add(UiKit.Title(Strings.WizardServerTitle, Font));
        page.Controls.Add(UiKit.Hint(Strings.WizardServerIntro, PageWidth));
        page.Controls.Add(UiKit.Caption(Strings.WizardServerAddressLabel));
        page.Controls.Add(_address);
        page.Controls.Add(UiKit.Hint(Strings.WizardServerAddressHint, PageWidth));
        page.Controls.Add(_serverStatus);
        return page;
    }

    private TableLayoutPanel BuildSignInPage()
    {
        var page = Page();
        page.Controls.Add(UiKit.Title(Strings.WizardSignInTitle, Font));
        page.Controls.Add(UiKit.Hint(Strings.WizardSignInIntro, PageWidth));
        _credentials.Controls.Add(new Label { Text = Strings.ConnectEmail, AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        _credentials.Controls.Add(_email, 1, 0);
        _credentials.Controls.Add(new Label { Text = Strings.ConnectPassword, AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        _credentials.Controls.Add(_password, 1, 1);
        _keyPanel.Controls.Add(_apiKey);
        _keyPanel.Controls.Add(UiKit.Hint(Strings.ConnectApiKeyHint, PageWidth - 40));
        _keyPanel.Controls.Add(_openKeysPage);
        page.Controls.Add(_modePassword);
        page.Controls.Add(_credentials);
        page.Controls.Add(_modeKey);
        page.Controls.Add(_keyPanel);
        page.Controls.Add(_signInStatus);
        return page;
    }

    private TableLayoutPanel BuildAlbumsPage()
    {
        var page = Page();
        page.RowCount = 4;
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.Controls.Add(UiKit.Title(Strings.WizardAlbumsTitle, Font), 0, 0);
        page.Controls.Add(UiKit.Hint(Strings.WizardAlbumsIntro, PageWidth), 0, 1);
        page.Controls.Add(_albums, 0, 2);
        page.Controls.Add(_albumsStatus, 0, 3);
        return page;
    }

    private TableLayoutPanel BuildDisplayPage()
    {
        var page = Page();
        page.Controls.Add(UiKit.Title(Strings.WizardDisplayTitle, Font));
        page.Controls.Add(UiKit.Hint(Strings.WizardDisplayIntro, PageWidth));
        page.Controls.Add(UiKit.Caption(Strings.DisplayInterval));
        page.Controls.Add(_interval);
        page.Controls.Add(UiKit.Caption(Strings.DisplayFit));
        page.Controls.Add(_fit);
        Choices.Fill(_interval, Choices.Intervals(_session.IntervalMinutes), _session.IntervalMinutes);
        Choices.Fill(_fit, Choices.Fits(), _session.Fit);
        return page;
    }

    private TableLayoutPanel BuildDonePage()
    {
        var page = Page();
        page.Controls.Add(UiKit.Title(Strings.WizardDoneTitle, Font));
        page.Controls.Add(_doneStatus);
        page.Controls.Add(_doneProgress);
        page.Controls.Add(_trayHint);
        return page;
    }

    private void ShowPage(SetupStep step)
    {
        _currentStep = step;
        foreach (var (key, page) in _pages)
        {
            page.Visible = key == step;
        }

        _stepLabel.Text = Strings.Format(Strings.WizardStepOf, (int)step + 1, _pages.Count);
        UpdateButtons(step);
        var focus = step switch
        {
            SetupStep.Server => _address,
            SetupStep.SignIn => _modePassword.Checked ? _email : _apiKey,
            SetupStep.Display => _interval,
            SetupStep.Done => _next,
            _ => (Control)_albums,
        };
        if (IsHandleCreated)
        {
            BeginInvoke(() => focus.Focus());
        }
    }

    private void UpdateButtons() => UpdateButtons(_currentStep);

    private void UpdateButtons(SetupStep step)
    {
        _back.Visible = step is SetupStep.SignIn or SetupStep.Albums or SetupStep.Display;
        _skip.Visible = step == SetupStep.Display;
        _cancel.Visible = step != SetupStep.Done;
        _next.Text = step switch
        {
            SetupStep.Display => Strings.WizardFinish,
            SetupStep.Done => Strings.WizardClose,
            _ => Strings.WizardNext,
        };
        _next.Enabled = !_busy && (step != SetupStep.Albums || _albums.IncludeFavorites || _albums.SelectedAlbumIds.Count > 0);
        _back.Enabled = _skip.Enabled = !_busy;
        AcceptButton = _next;
    }

    private void UpdateSignInMode()
    {
        _credentials.Enabled = _modePassword.Checked;
        _keyPanel.Enabled = _modeKey.Checked;
    }

    private void GoBack()
    {
        _coversLoading?.Cancel();
        _session.Back();
        ShowPage(_session.Step);
    }

    private async void OnNext(object? sender, EventArgs e)
    {
        switch (_currentStep)
        {
            case SetupStep.Server:
                await RunAsync(_serverStatus, CheckServerAsync).ConfigureAwait(true);
                break;
            case SetupStep.SignIn:
                await RunAsync(_signInStatus, SignInAsync).ConfigureAwait(true);
                break;
            case SetupStep.Albums:
                _session.IncludeFavorites = _albums.IncludeFavorites;
                foreach (var album in _session.Albums)
                {
                    _session.SetAlbumSelected(album.Id, _albums.SelectedAlbumIds.Contains(album.Id));
                }

                if (!_session.HasSelection)
                {
                    UiKit.ShowStatus(_albumsStatus, Strings.ConnectSelectSomething, StatusKind.Error);
                    return;
                }

                _session.ConfirmAlbums();
                ShowPage(SetupStep.Display);
                break;
            case SetupStep.Display:
                _session.IntervalMinutes = Choices.Selected(_interval, AppSettings.DefaultIntervalMinutes);
                _session.Fit = Choices.Selected(_fit, WallpaperFit.Fill);
                await FinishAsync().ConfigureAwait(true);
                break;
            case SetupStep.Done:
                Close();
                break;
        }
    }

    private async void SkipDisplay()
    {
        // Krok 4 pominięty: zostają wartości domyślne (albo dotychczasowe przy ponownym kreatorze).
        await FinishAsync().ConfigureAwait(true);
    }

    private async Task RunAsync(Label status, Func<Task> action)
    {
        _busy = true;
        UseWaitCursor = true;
        UpdateButtons();
        UiKit.ShowStatus(status, Strings.ConnectConnecting);
        try
        {
            await UiKit.WithCertificateTrustAsync(this, _host, action).ConfigureAwait(true);
        }
        catch (ImmichException ex)
        {
            _host.Log.Warn($"Setup step failed: {ex.Message}");
            UiKit.ShowStatus(status, ConnectionErrors.Describe(ex), StatusKind.Error);
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
        }
        finally
        {
            if (!IsDisposed)
            {
                _busy = false;
                UseWaitCursor = false;
                UpdateButtons();
            }
        }
    }

    private async Task CheckServerAsync()
    {
        // CON-6: HTTP dozwolony, ale z ostrzeżeniem (raz dla danego adresu).
        var url = ImmichClient.NormalizeServerUrl(_address.Text);
        if (url.Scheme == Uri.UriSchemeHttp && url != _httpConfirmed)
        {
            if (MessageBox.Show(this, Strings.HttpWarningMessage, Strings.HttpWarningTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                UiKit.ShowStatus(_serverStatus, string.Empty);
                return;
            }

            _httpConfirmed = url;
        }

        var version = await _session.CheckServerAsync(_address.Text, _closing.Token).ConfigureAwait(true);
        UiKit.ShowStatus(_serverStatus, Strings.Format(Strings.WizardServerFound, version), StatusKind.Success);
        UiKit.ShowStatus(_signInStatus, string.Empty);
        ShowPage(SetupStep.SignIn);
    }

    private async Task SignInAsync()
    {
        if (_modePassword.Checked)
        {
            if (_email.Text.Trim().Length == 0 || _password.Text.Length == 0)
            {
                UiKit.ShowStatus(_signInStatus, Strings.ErrorNeedCredentials, StatusKind.Error);
                return;
            }

            await _session.SignInAsync(_email.Text, _password.Text, _closing.Token).ConfigureAwait(true);
        }
        else
        {
            if (_apiKey.Text.Trim().Length == 0)
            {
                UiKit.ShowStatus(_signInStatus, Strings.ErrorNeedCredentials, StatusKind.Error);
                return;
            }

            await _session.UseApiKeyAsync(_apiKey.Text, _closing.Token).ConfigureAwait(true);
        }

        // CON-1: hasło nie zostaje w oknie dłużej, niż trzeba.
        _password.Clear();
        _apiKey.Clear();
        UiKit.ShowStatus(_signInStatus, string.Empty);
        UiKit.ShowStatus(_albumsStatus, _session.Albums.Count == 0 ? Strings.WizardNoAlbums : string.Empty);
        _albums.SetAlbums(_session.Albums, _session.SelectedAlbumIds, _session.IncludeFavorites);
        ShowPage(SetupStep.Albums);
        _ = LoadCoversAsync();
    }

    private async Task LoadCoversAsync()
    {
        _coversLoading?.Cancel();
        _coversLoading?.Dispose();
        _coversLoading = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        var token = _coversLoading.Token;
        var client = _session.CreateSignedInClient();
        try
        {
            await _albums.LoadCoversAsync((album, ct) => _host.Covers.GetAsync(client, album, ct), token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void OpenKeysPage()
    {
        try
        {
            var url = _session.ServerUrl ?? ImmichClient.NormalizeServerUrl(_address.Text);
            UiKit.OpenInBrowser(ImmichConnector.GetApiKeysPage(url), _host.Log);
        }
        catch (ImmichException ex)
        {
            UiKit.ShowStatus(_signInStatus, ConnectionErrors.Describe(ex), StatusKind.Error);
        }
    }

    private async Task FinishAsync()
    {
        _coversLoading?.Cancel();
        _busy = true;
        UpdateButtons();
        try
        {
            _session.ConfirmDisplay();
            _photoBefore = _host.Engine.Status.CurrentPhotoId;
            _appliedAt = DateTimeOffset.UtcNow;
            var settings = _session.BuildSettings(_host.Vault, _host.Trust.Trusted);
            await _host.ApplySettingsAsync(settings).ConfigureAwait(true);
            Completed = true;
            EnableAutostart();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _host.Log.Error("Saving the wizard settings failed.", ex);
            _session.Back();
            _busy = false;
            ShowPage(SetupStep.Display);
            MessageBox.Show(this, Strings.Format(Strings.ConnectSaveFailed, ex.Message), Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        _busy = false;
        UiKit.ShowStatus(_doneStatus, Strings.WizardDoneDownloading);
        _doneProgress.Visible = true;
        ShowPage(SetupStep.Done);
        _doneTimer.Start();
    }

    /// <summary>Decyzja z planu M4: autostart włączony po kreatorze, wyłączany w ustawieniach.</summary>
    private void EnableAutostart()
    {
        try
        {
            Autostart.Set(true);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            _host.Log.Warn($"Enabling autostart failed: {ex.Message}");
        }
    }

    /// <summary>Krok 5: pierwsza tapeta w kilka sekund, a bez sieci komunikat i tapeta Windows bez zmian.</summary>
    private void CheckFirstPhoto()
    {
        var status = _host.Engine.Status;
        var connection = _host.Router.Status;
        var synced = status.LastSuccessfulSyncUtc is { } sync && sync >= _appliedAt.AddSeconds(-1);
        if (status.CurrentPhotoId is not null && (status.CurrentPhotoId != _photoBefore || synced))
        {
            Finish(Strings.WizardDoneSuccess, StatusKind.Success);
        }
        else if (synced && status.CachedPhotos == 0)
        {
            Finish(Strings.WizardDoneEmpty, StatusKind.Warning);
        }
        else if (connection.State == ConnectionState.Offline && !status.SyncInProgress)
        {
            Finish(Strings.WizardDoneOffline, StatusKind.Warning);
        }
        else if (DateTimeOffset.UtcNow - _appliedAt > FirstPhotoTimeout)
        {
            Finish(Strings.WizardDoneSlow, StatusKind.Warning);
        }
    }

    private void Finish(string text, StatusKind kind)
    {
        _doneTimer.Stop();
        _doneProgress.Visible = false;
        UiKit.ShowStatus(_doneStatus, text, kind);
    }
}
