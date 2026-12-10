using System.Globalization;
using ImmichWindowsWallpaper.Core;
using ImmichWindowsWallpaper.Core.Diagnostics;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Platform;
using ImmichWindowsWallpaper.Resources;

namespace ImmichWindowsWallpaper.Ui;

/// <summary>
/// Okno ustawień z zakładkami Połączenie, Albumy, Wyświetlanie, Zaawansowane. Każda zmiana jest zapisywana od razu,
/// bez przycisku „Zastosuj”.
/// </summary>
internal sealed class SettingsForm : Form
{
    private const int ContentWidth = 600;
    private const int MegaByte = 1024 * 1024;

    private readonly AppHost _host;
    private readonly IAppWindows _windows;
    private readonly CancellationTokenSource _closing = new();
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly Label _saveStatus = new() { AutoSize = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly System.Windows.Forms.Timer _numbersSave = new() { Interval = 700 };

    // Połączenie
    private readonly AddressListEditor _addresses;
    private readonly Label _account = new() { AutoSize = true };
    private readonly Button _signInAgain = new() { Text = Strings.SettingsSignInAgain, AutoSize = true };
    private readonly Button _signOut = new() { Text = Strings.SettingsSignOut, AutoSize = true };

    // Albumy
    private readonly AlbumPicker _albums = new() { Dock = DockStyle.Fill };
    private readonly Label _albumsStatus = new() { AutoSize = true };
    private readonly Button _reloadAlbums = new() { Text = Strings.SettingsReloadAlbums, AutoSize = true };
    private readonly ComboBox _quality = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, AccessibleName = Strings.ConnectQuality };
    private readonly ListBox _excluded = new() { Width = 360, Height = 90, IntegralHeight = false, AccessibleName = Strings.SettingsExcludedLabel };
    private readonly Button _restoreExcluded = new() { Text = Strings.SettingsRestorePhoto, AutoSize = true };
    private readonly Button _openExcluded = new() { Text = Strings.SettingsOpenInImmich, AutoSize = true };

    // Wyświetlanie
    private readonly ComboBox _interval = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220, AccessibleName = Strings.DisplayInterval };
    private readonly ComboBox _fit = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, AccessibleName = Strings.DisplayFit };
    private readonly Button _background = new() { Text = Strings.DisplayBackgroundChoose, AutoSize = true };
    private readonly Panel _backgroundSwatch = new() { Width = 40, Height = 22, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(3, 5, 3, 3) };
    private readonly CheckBox _changeOnStartup = new() { Text = Strings.DisplayChangeOnStartup, AutoSize = true };
    private readonly CheckBox _changeOnUnlock = new() { Text = Strings.DisplayChangeOnUnlock, AutoSize = true };

    // Zaawansowane
    private readonly NumericUpDown _cachePhotos = new() { Minimum = AppSettings.MinCacheMaxPhotos, Maximum = 10_000, Increment = 50, Width = 100, AccessibleName = Strings.AdvancedCachePhotos };
    private readonly NumericUpDown _cacheMegabytes = new() { Minimum = AppSettings.MinCacheMaxBytes / MegaByte, Maximum = 50_000, Increment = 100, Width = 100, AccessibleName = Strings.AdvancedCacheSize };
    private readonly CheckBox _skipMetered = new() { Text = Strings.ConnectSkipMetered, AutoSize = true };
    private readonly CheckBox _notifyOffline = new() { Text = Strings.AdvancedNotifyOffline, AutoSize = true, Margin = new Padding(3, 6, 3, 3) };
    private readonly NumericUpDown _notifyOfflineDays = new() { Minimum = 1, Maximum = AppSettings.MaxOfflineNotifyDays, Width = 60, AccessibleName = Strings.AdvancedNotifyOfflineDays };
    private readonly CheckBox _checkUpdates = new() { Text = Strings.AdvancedCheckUpdates, AutoSize = true };
    private readonly CheckBox _autostart = new() { Text = Strings.AdvancedAutostart, AutoSize = true };
    private readonly ComboBox _language = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220, AccessibleName = Strings.AdvancedLanguage };
    private readonly Button _restart = new() { Text = Strings.AdvancedRestartNow, AutoSize = true, Visible = false };
    private readonly Button _exportLogs = new() { Text = Strings.AdvancedExportLogs, AutoSize = true };
    private readonly Button _diagnostics = new() { Text = Strings.AdvancedDiagnostics, AutoSize = true };
    private readonly LinkLabel _dataFolder = new() { Text = Strings.AdvancedOpenDataFolder, AutoSize = true };

    private readonly UiLanguage _startupLanguage;
    private bool _loading;
    private bool _albumsLoaded;

    public SettingsForm(AppHost host, IAppWindows windows)
    {
        _host = host;
        _windows = windows;
        _addresses = new AddressListEditor(host) { Dock = DockStyle.Fill };
        _startupLanguage = host.Settings.Language;
        SuspendLayout();
        AutoScaleDimensions = UiKit.DesignFontDimensions;
        AutoScaleMode = AutoScaleMode.Font;
        Text = Strings.SettingsTitle;
        Icon = AppIcon.Get();
        StartPosition = FormStartPosition.CenterScreen;
        MinimizeBox = true;
        MaximizeBox = false;
        ShowInTaskbar = true;
        ClientSize = new Size(ContentWidth + 220, 500);
        MinimumSize = new Size(700, 460);
        KeyPreview = true;

        _tabs.TabPages.Add(Tab(Strings.SettingsTabConnection, BuildConnectionTab()));
        _tabs.TabPages.Add(Tab(Strings.SettingsTabAlbums, BuildAlbumsTab()));
        _tabs.TabPages.Add(Tab(Strings.SettingsTabDisplay, BuildDisplayTab()));
        _tabs.TabPages.Add(Tab(Strings.SettingsTabAdvanced, BuildAdvancedTab()));

        var close = new Button { Text = Strings.SettingsClose, AutoSize = true, DialogResult = DialogResult.Cancel, Anchor = AnchorStyles.Right };
        CancelButton = close;
        close.Click += (_, _) => Close();
        var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, ColumnCount = 2, Padding = new Padding(8, 6, 8, 8) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(_saveStatus, 0, 0);
        bottom.Controls.Add(close, 1, 0);

        var tabsHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 8, 8, 0) };
        tabsHost.Controls.Add(_tabs);
        Controls.Add(tabsHost);
        Controls.Add(bottom);

        WireEvents();
        LoadValues();
        ResumeLayout(false);
        PerformLayout();
    }

    /// <summary>Zakładki: 0 Połączenie, 1 Albumy, 2 Wyświetlanie, 3 Zaawansowane.</summary>
    public void SelectTab(int index) => _tabs.SelectedIndex = Math.Clamp(index, 0, _tabs.TabCount - 1);

    /// <summary>Po kreatorze albo wylogowaniu: wartości od nowa.</summary>
    public void ReloadFromSettings()
    {
        _albumsLoaded = false;
        LoadValues();
        if (_tabs.SelectedIndex == 1)
        {
            _ = LoadAlbumsAsync();
        }
    }

    /// <summary>Tylko dla zrzutów ekranu w testach: albumy bez serwera.</summary>
    internal void ShowPreviewAlbums(IReadOnlyList<ImmichAlbum> albums)
    {
        _albumsLoaded = true;
        _albums.SetAlbums(albums, albums.Count > 0 ? [albums[0].Id] : [], favorites: true);
        _albumsStatus.Text = string.Empty;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        // Ctrl+Tab / Ctrl+Shift+Tab obsługuje TabControl; Ctrl+1..4 wybiera zakładkę.
        if (e.Control && e.KeyCode is >= Keys.D1 and <= Keys.D4)
        {
            SelectTab(e.KeyCode - Keys.D1);
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_numbersSave.Enabled)
        {
            _numbersSave.Stop();
            SaveNumbers();
        }

        _closing.Cancel();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _closing.Dispose();
            _numbersSave.Dispose();
        }

        base.Dispose(disposing);
    }

    private static TabPage Tab(string text, Control content)
    {
        var page = new TabPage(text) { Padding = new Padding(10), UseVisualStyleBackColor = true };
        content.Dock = DockStyle.Fill;
        page.Controls.Add(content);
        return page;
    }

    private static TableLayoutPanel Column() => new() { ColumnCount = 1, AutoScroll = true, Margin = Padding.Empty };

    private static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 2) };
        row.Controls.AddRange(controls);
        return row;
    }

    private TableLayoutPanel BuildConnectionTab()
    {
        var page = new TableLayoutPanel { ColumnCount = 1, RowCount = 5, Margin = Padding.Empty };
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.Controls.Add(UiKit.Caption(Strings.ConnectAddressesLabel), 0, 0);
        page.Controls.Add(_addresses, 0, 1);
        page.Controls.Add(UiKit.Hint(Strings.AddressNetworkHint, ContentWidth + 150), 0, 2);
        page.Controls.Add(UiKit.Caption(Strings.SettingsAccount), 0, 3);
        page.Controls.Add(Row(_account, _signInAgain, _signOut), 0, 4);
        _account.Anchor = AnchorStyles.Left;
        _account.Margin = new Padding(3, 7, 12, 3);
        return page;
    }

    private TableLayoutPanel BuildAlbumsTab()
    {
        var page = new TableLayoutPanel { ColumnCount = 1, RowCount = 6, Margin = Padding.Empty };
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.Controls.Add(_albums, 0, 0);
        _albumsStatus.Margin = new Padding(3, 7, 12, 3);
        page.Controls.Add(Row(_reloadAlbums, _albumsStatus), 0, 1);
        page.Controls.Add(UiKit.Caption(Strings.ConnectQuality), 0, 2);
        page.Controls.Add(_quality, 0, 3);
        page.Controls.Add(UiKit.Caption(Strings.SettingsExcludedLabel), 0, 4);
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        buttons.Controls.Add(_restoreExcluded);
        buttons.Controls.Add(_openExcluded);
        page.Controls.Add(Row(_excluded, buttons), 0, 5);
        return page;
    }

    private TableLayoutPanel BuildDisplayTab()
    {
        var page = Column();
        page.Controls.Add(UiKit.Caption(Strings.DisplayInterval));
        page.Controls.Add(_interval);
        page.Controls.Add(_changeOnStartup);
        page.Controls.Add(_changeOnUnlock);
        page.Controls.Add(UiKit.Caption(Strings.DisplayFit));
        page.Controls.Add(_fit);
        page.Controls.Add(UiKit.Caption(Strings.DisplayBackground));
        page.Controls.Add(Row(_backgroundSwatch, _background));
        page.Controls.Add(UiKit.Hint(Strings.DisplayBackgroundHint, ContentWidth));
        return page;
    }

    private TableLayoutPanel BuildAdvancedTab()
    {
        var page = Column();
        page.Controls.Add(UiKit.Caption(Strings.AdvancedCache));
        page.Controls.Add(Row(new Label { Text = Strings.AdvancedCachePhotos, AutoSize = true, Margin = new Padding(3, 6, 3, 3) }, _cachePhotos, new Label { Text = Strings.AdvancedCacheSize, AutoSize = true, Margin = new Padding(16, 6, 3, 3) }, _cacheMegabytes));
        page.Controls.Add(UiKit.Hint(Strings.AdvancedCacheHint, ContentWidth));
        page.Controls.Add(_skipMetered);
        page.Controls.Add(_autostart);
        page.Controls.Add(UiKit.Caption(Strings.AdvancedNotifications));
        page.Controls.Add(Row(_notifyOffline, _notifyOfflineDays, new Label { Text = Strings.AdvancedNotifyOfflineDays, AutoSize = true, Margin = new Padding(3, 6, 3, 3) }));
        page.Controls.Add(_checkUpdates);
        page.Controls.Add(UiKit.Caption(Strings.AdvancedLanguage));
        page.Controls.Add(Row(_language, _restart));
        page.Controls.Add(UiKit.Caption(Strings.AdvancedTroubleshooting));
        page.Controls.Add(Row(_exportLogs, _diagnostics));
        page.Controls.Add(_dataFolder);
        page.Controls.Add(UiKit.Hint(Strings.Format(Strings.AdvancedVersion, AppInfo.Version), ContentWidth));
        return page;
    }

    private void WireEvents()
    {
        _addresses.Changed += (_, _) => Save(s => s with { ServerAddresses = _addresses.Addresses });
        _signInAgain.Click += (_, _) => _windows.ShowWizard();
        _signOut.Click += (_, _) => SignOut();

        _tabs.SelectedIndexChanged += (_, _) =>
        {
            if (_tabs.SelectedIndex == 1 && !_albumsLoaded)
            {
                _ = LoadAlbumsAsync();
            }
        };
        _reloadAlbums.Click += (_, _) => _ = LoadAlbumsAsync();
        _albums.SelectionChanged += (_, _) => SaveAlbums();
        _quality.SelectedIndexChanged += (_, _) => Save(s => s with { DownloadQuality = Choices.Selected(_quality, s.DownloadQuality) });
        _excluded.SelectedIndexChanged += (_, _) => UpdateExcludedButtons();
        _restoreExcluded.Click += (_, _) => RestoreExcluded();
        _openExcluded.Click += (_, _) => OpenExcluded();

        _interval.SelectedIndexChanged += (_, _) => Save(s => s with { IntervalMinutes = Choices.Selected(_interval, s.IntervalMinutes) });
        _fit.SelectedIndexChanged += (_, _) => Save(s => s with { Fit = Choices.Selected(_fit, s.Fit) });
        _changeOnStartup.CheckedChanged += (_, _) => Save(s => s with { ChangeOnStartup = _changeOnStartup.Checked });
        _changeOnUnlock.CheckedChanged += (_, _) => Save(s => s with { ChangeOnUnlock = _changeOnUnlock.Checked });
        _background.Click += (_, _) => ChooseBackground();

        _cachePhotos.ValueChanged += (_, _) => RestartNumbersSave();
        _cacheMegabytes.ValueChanged += (_, _) => RestartNumbersSave();
        _numbersSave.Tick += (_, _) =>
        {
            _numbersSave.Stop();
            SaveNumbers();
        };
        _skipMetered.CheckedChanged += (_, _) => Save(s => s with { SkipDownloadsOnMeteredConnection = _skipMetered.Checked });
        _autostart.CheckedChanged += (_, _) => SetAutostart();
        _notifyOffline.CheckedChanged += (_, _) =>
        {
            _notifyOfflineDays.Enabled = _notifyOffline.Checked;
            SaveOfflineNotify();
        };
        _notifyOfflineDays.ValueChanged += (_, _) => SaveOfflineNotify();
        _checkUpdates.CheckedChanged += (_, _) => Save(s => s with { CheckForUpdates = _checkUpdates.Checked });
        _language.SelectedIndexChanged += (_, _) =>
        {
            var language = Choices.Selected(_language, UiLanguage.System);
            _restart.Visible = language != _startupLanguage;
            Save(s => s with { Language = language });
        };
        _restart.Click += (_, _) => _windows.Restart();
        _exportLogs.Click += (_, _) => LogExportDialog.Run(this, _host);
        _diagnostics.Click += (_, _) => _windows.ShowDiagnostics();
        _dataFolder.LinkClicked += (_, _) => UiKit.OpenFolder(_host.Paths.DataDirectory, _host.Log);
    }

    private void LoadValues()
    {
        _loading = true;
        try
        {
            var s = _host.Settings;
            _addresses.SetAddresses(s.ServerAddresses);
            var signedIn = !string.IsNullOrEmpty(s.ProtectedApiKey);
            _account.Text = signedIn ? Strings.SettingsAccountSignedIn : Strings.SettingsAccountSignedOut;
            _signOut.Enabled = signedIn;
            _signInAgain.Text = signedIn ? Strings.SettingsSignInAgain : Strings.SettingsSignIn;

            Choices.Fill(_quality, Choices.Qualities(), s.DownloadQuality);
            _excluded.Items.Clear();
            foreach (var id in s.ExcludedPhotoIds)
            {
                _excluded.Items.Add(id);
            }

            UpdateExcludedButtons();
            if (!_albumsLoaded)
            {
                _albumsStatus.Text = signedIn ? Strings.SettingsAlbumsLoading : Strings.SettingsAlbumsSignInFirst;
            }

            Choices.Fill(_interval, Choices.Intervals(s.IntervalMinutes), s.IntervalMinutes);
            Choices.Fill(_fit, Choices.Fits(), s.Fit);
            _backgroundSwatch.BackColor = ToColor(s.BackgroundRgb);
            _changeOnStartup.Checked = s.ChangeOnStartup;
            _changeOnUnlock.Checked = s.ChangeOnUnlock;

            _cachePhotos.Value = Math.Clamp(s.CacheMaxPhotos, (int)_cachePhotos.Minimum, (int)_cachePhotos.Maximum);
            _cacheMegabytes.Value = Math.Clamp(s.CacheMaxBytes / MegaByte, (long)_cacheMegabytes.Minimum, (long)_cacheMegabytes.Maximum);
            _skipMetered.Checked = s.SkipDownloadsOnMeteredConnection;
            _autostart.Checked = ReadAutostart();
            _notifyOffline.Checked = s.OfflineNotifyDays > 0;
            _notifyOfflineDays.Value = s.OfflineNotifyDays > 0
                ? Math.Clamp(s.OfflineNotifyDays, (int)_notifyOfflineDays.Minimum, (int)_notifyOfflineDays.Maximum)
                : AppSettings.DefaultOfflineNotifyDays;
            _notifyOfflineDays.Enabled = _notifyOffline.Checked;
            _checkUpdates.Checked = s.CheckForUpdates;
            Choices.Fill(_language, Choices.Languages(), s.Language);
            _restart.Visible = s.Language != _startupLanguage;
        }
        finally
        {
            _loading = false;
        }
    }

    private bool ReadAutostart()
    {
        try
        {
            return Autostart.IsEnabled();
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            _host.Log.Warn($"Reading autostart failed: {ex.Message}");
            return false;
        }
    }

    private static Color ToColor(RgbColor color) => Color.FromArgb(color.R, color.G, color.B);

    private void Save(Func<AppSettings, AppSettings> change) => _ = SaveAsync(change);

    /// <summary>Zapis od razu; błąd (np. tylko do odczytu) widoczny na dole okna.</summary>
    private async Task SaveAsync(Func<AppSettings, AppSettings> change)
    {
        if (_loading)
        {
            return;
        }

        try
        {
            await _host.UpdateSettingsAsync(change).ConfigureAwait(true);
            UiKit.ShowStatus(_saveStatus, Strings.SettingsSaved, StatusKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _host.Log.Error("Saving settings failed.", ex);
            UiKit.ShowStatus(_saveStatus, Strings.Format(Strings.ConnectSaveFailed, ex.Message), StatusKind.Error);
        }
    }

    private void RestartNumbersSave()
    {
        if (!_loading)
        {
            _numbersSave.Stop();
            _numbersSave.Start();
        }
    }

    /// <summary>OFF-2: 0 dni = powiadomienie o braku połączenia wyłączone.</summary>
    private void SaveOfflineNotify() => Save(s => s with { OfflineNotifyDays = _notifyOffline.Checked ? (int)_notifyOfflineDays.Value : 0 });

    private void SaveNumbers() => Save(s => s with
    {
        CacheMaxPhotos = (int)_cachePhotos.Value,
        CacheMaxBytes = (long)_cacheMegabytes.Value * MegaByte,
    });

    private void SetAutostart()
    {
        if (_loading)
        {
            return;
        }

        try
        {
            Autostart.Set(_autostart.Checked);
            UiKit.ShowStatus(_saveStatus, Strings.SettingsSaved, StatusKind.Success);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            _host.Log.Warn($"Changing autostart failed: {ex.Message}");
            UiKit.ShowStatus(_saveStatus, Strings.Format(Strings.ConnectSaveFailed, ex.Message), StatusKind.Error);
        }
    }

    private void ChooseBackground()
    {
        using var dialog = new ColorDialog { Color = _backgroundSwatch.BackColor, FullOpen = true, AnyColor = true };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            var color = new RgbColor(dialog.Color.R, dialog.Color.G, dialog.Color.B);
            _backgroundSwatch.BackColor = ToColor(color);
            Save(s => s with { BackgroundColor = color.ToString() });
        }
    }

    /// <summary>ALB-1: lista albumów z serwera przez adres wybrany dla bieżącej sieci, zapisanym kluczem.</summary>
    private async Task LoadAlbumsAsync()
    {
        var settings = _host.Settings;
        var key = _host.Vault.ReadApiKey(settings);
        if (key is null || settings.ServerAddresses.Count == 0)
        {
            _albumsStatus.Text = Strings.SettingsAlbumsSignInFirst;
            _albums.SetAlbums([], settings.AlbumIds, settings.IncludeFavorites);
            return;
        }

        _reloadAlbums.Enabled = false;
        UiKit.ShowStatus(_albumsStatus, Strings.SettingsAlbumsLoading);
        try
        {
            var address = await _host.Router.GetActiveAsync(_closing.Token).ConfigureAwait(true)
                ?? throw new ImmichException(ImmichErrorKind.Unreachable, "No server address answers.");
            var client = _host.CreateClient(address.Uri, key);
            var albums = await client.GetAlbumsAsync(_closing.Token).ConfigureAwait(true);
            _albums.SetAlbums(albums, _host.Settings.AlbumIds, _host.Settings.IncludeFavorites);
            _albumsLoaded = true;
            var missing = _host.Settings.AlbumIds.Count(id => !albums.Any(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase)));
            UiKit.ShowStatus(_albumsStatus, missing > 0 ? Strings.Format(Strings.SettingsAlbumsMissing, missing) : string.Empty, missing > 0 ? StatusKind.Warning : StatusKind.Info);
            _ = LoadCoversAsync(client);
        }
        catch (ImmichException ex)
        {
            _host.Log.Warn($"Loading albums failed: {ex.Message}");
            UiKit.ShowStatus(_albumsStatus, ConnectionErrors.Describe(ex), StatusKind.Error);
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
        }
        finally
        {
            if (!IsDisposed)
            {
                _reloadAlbums.Enabled = true;
            }
        }
    }

    private async Task LoadCoversAsync(ImmichClient client)
    {
        try
        {
            await _albums.LoadCoversAsync((album, ct) => _host.Covers.GetAsync(client, album, ct), _closing.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void SaveAlbums()
    {
        var ids = _albums.SelectedAlbumIds;
        if (ids.Count == 0 && !_albums.IncludeFavorites)
        {
            UiKit.ShowStatus(_albumsStatus, Strings.ConnectSelectSomething, StatusKind.Error);
            return;
        }

        UiKit.ShowStatus(_albumsStatus, string.Empty);

        // Albumy, których serwer już nie zwraca (usunięte), nie są przenoszone dalej.
        Save(s => s with { AlbumIds = ids, IncludeFavorites = _albums.IncludeFavorites });
    }

    private void UpdateExcludedButtons() =>
        _restoreExcluded.Enabled = _openExcluded.Enabled = _excluded.SelectedItem is string;

    /// <summary>WP-11: zdjęcie wraca do rotacji przy najbliższej synchronizacji.</summary>
    private void RestoreExcluded()
    {
        if (_excluded.SelectedItem is not string id)
        {
            return;
        }

        var index = _excluded.SelectedIndex;
        _excluded.Items.Remove(id);
        if (_excluded.Items.Count > 0)
        {
            _excluded.SelectedIndex = Math.Min(index, _excluded.Items.Count - 1);
        }

        UpdateExcludedButtons();
        Save(s => s with { ExcludedPhotoIds = [.. s.ExcludedPhotoIds.Where(x => !string.Equals(x, id, StringComparison.OrdinalIgnoreCase))] });
    }

    private void OpenExcluded()
    {
        if (_excluded.SelectedItem is string id && _host.PreferredAddress is { } address)
        {
            UiKit.OpenInBrowser(ImmichConnector.GetPhotoPage(address.Uri, id), _host.Log);
        }
    }

    /// <summary>
    /// Wylogowanie usuwa klucz z tego komputera. Klucza nie da się usunąć z serwera (brak uprawnienia apiKey.delete),
    /// więc okno mówi, gdzie go usunąć w Immich. Zdjęcia z bufora dalej się zmieniają.
    /// </summary>
    private async void SignOut()
    {
        if (MessageBox.Show(this, Strings.SettingsSignOutConfirm, Strings.SettingsSignOut, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        var address = _host.PreferredAddress;
        await SaveAsync(s => s with { ProtectedApiKey = null }).ConfigureAwait(true);
        _host.Log.Info("Signed out: the API key was removed from this computer.");
        _albumsLoaded = false;
        LoadValues();
        _albums.SetAlbums([], [], favorites: false);

        var keyName = ImmichConnector.GetApiKeyName(Environment.MachineName);
        var open = MessageBox.Show(this, Strings.Format(Strings.SettingsSignedOutMessage, keyName), Strings.SettingsSignOut, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
        if (open == DialogResult.Yes && address is not null)
        {
            UiKit.OpenInBrowser(ImmichConnector.GetApiKeysPage(address.Uri), _host.Log);
        }
    }
}
