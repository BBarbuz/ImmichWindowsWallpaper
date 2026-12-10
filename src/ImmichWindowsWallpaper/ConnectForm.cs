using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Resources;

namespace ImmichWindowsWallpaper;

/// <summary>
/// M2: tymczasowe, proste okno połączenia z Immich (do czasu kreatora z M4). Adres, logowanie e-mailem i hasłem
/// (CON-1) albo klucz API (CON-2), sprawdzenie połączenia (CON-4), akceptacja certyfikatu (CON-6), wybór albumów
/// i ulubionych (ALB-1) oraz jakości (DL-1).
/// </summary>
internal sealed class ConnectForm : Form
{
    private const int ContentWidth = 520;

    private readonly AppHost _host;
    private readonly CancellationTokenSource _closing = new();
    private readonly TextBox _server = new() { Width = ContentWidth };
    private readonly RadioButton _modePassword = new() { Text = Strings.ConnectModePassword, AutoSize = true, Checked = true };
    private readonly RadioButton _modeKey = new() { Text = Strings.ConnectModeApiKey, AutoSize = true };
    private readonly TextBox _email = new() { Width = 300 };
    private readonly TextBox _password = new() { Width = 300, UseSystemPasswordChar = true };
    private readonly TextBox _apiKey = new() { Width = ContentWidth, UseSystemPasswordChar = true };
    private readonly LinkLabel _openKeysPage = new() { Text = Strings.ConnectOpenApiKeysPage, AutoSize = true };
    private readonly Button _connect = new() { Text = Strings.ConnectButton, AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(ContentWidth, 0) };
    private readonly Label _connected = new() { AutoSize = true, MaximumSize = new Size(ContentWidth, 0) };
    private readonly CheckBox _favorites = new() { Text = Strings.ConnectFavorites, AutoSize = true };
    private readonly CheckedListBox _albums = new() { Width = ContentWidth, Height = 180, CheckOnClick = true, IntegralHeight = false };
    private readonly ComboBox _quality = new() { Width = ContentWidth, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button _save = new() { Text = Strings.ConnectSave, AutoSize = true, Enabled = false };
    private readonly TableLayoutPanel _selection = new() { ColumnCount = 1, AutoSize = true, Enabled = false, Margin = Padding.Empty };
    private Uri? _connectedUrl;
    private string? _connectedKey;

    public ConnectForm(AppHost host)
    {
        _host = host;
        Text = Strings.ConnectTitle;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Font;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        var cancel = new Button { Text = Strings.ConnectCancel, AutoSize = true, DialogResult = DialogResult.Cancel };
        CancelButton = cancel;
        AcceptButton = _connect;

        var credentials = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = new Padding(20, 0, 0, 6) };
        credentials.Controls.Add(Caption(Strings.ConnectEmail), 0, 0);
        credentials.Controls.Add(_email, 1, 0);
        credentials.Controls.Add(Caption(Strings.ConnectPassword), 0, 1);
        credentials.Controls.Add(_password, 1, 1);

        var keyPanel = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Margin = new Padding(20, 0, 0, 6) };
        keyPanel.Controls.Add(_apiKey);
        keyPanel.Controls.Add(Hint(Strings.ConnectApiKeyHint));
        keyPanel.Controls.Add(_openKeysPage);

        var connectRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 6) };
        connectRow.Controls.Add(_connect);
        connectRow.Controls.Add(_status);

        _quality.Items.AddRange([Strings.QualityAuto, Strings.QualityStandard, Strings.QualityHigh]);
        _selection.Controls.Add(_connected);
        _selection.Controls.Add(_favorites);
        _selection.Controls.Add(_albums);
        _selection.Controls.Add(Caption(Strings.ConnectQuality));
        _selection.Controls.Add(_quality);

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(_save);

        var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
        layout.Controls.Add(Caption(Strings.ConnectServerLabel));
        layout.Controls.Add(_server);
        layout.Controls.Add(Hint(Strings.ConnectServerExample));
        layout.Controls.Add(_modePassword);
        layout.Controls.Add(credentials);
        layout.Controls.Add(_modeKey);
        layout.Controls.Add(keyPanel);
        layout.Controls.Add(connectRow);
        layout.Controls.Add(_selection);
        layout.Controls.Add(buttons);
        Controls.Add(layout);

        _modePassword.CheckedChanged += (_, _) => UpdateMode(credentials, keyPanel);
        _modeKey.CheckedChanged += (_, _) => UpdateMode(credentials, keyPanel);
        _openKeysPage.LinkClicked += OnOpenKeysPage;
        _connect.Click += OnConnect;
        _save.Click += OnSave;
        _albums.ItemCheck += (_, _) => BeginInvoke(UpdateSaveState);
        _favorites.CheckedChanged += (_, _) => UpdateSaveState();

        var settings = host.Settings;
        _server.Text = settings.ServerUrl ?? string.Empty;
        _quality.SelectedIndex = (int)settings.DownloadQuality;
        if (!string.IsNullOrEmpty(settings.ProtectedApiKey))
        {
            _modeKey.Checked = true;
        }

        UpdateMode(credentials, keyPanel);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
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

    private static Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(3, 8, 3, 2) };

    private static Label Hint(string text) =>
        new() { Text = text, AutoSize = true, ForeColor = SystemColors.GrayText, MaximumSize = new Size(ContentWidth, 0) };

    private void UpdateMode(Control credentials, Control keyPanel)
    {
        credentials.Enabled = _modePassword.Checked;
        keyPanel.Enabled = _modeKey.Checked;
    }

    private void OnOpenKeysPage(object? sender, LinkLabelLinkClickedEventArgs e)
    {
        try
        {
            var page = ImmichConnector.GetApiKeysPage(ImmichClient.NormalizeServerUrl(_server.Text));
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true })?.Dispose();
        }
        catch (ImmichException ex)
        {
            ShowStatus(ConnectionErrors.Describe(ex), error: true);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            _host.Log.Warn($"Opening the browser failed: {ex.Message}");
        }
    }

    private async void OnConnect(object? sender, EventArgs e)
    {
        Uri url;
        try
        {
            url = ImmichClient.NormalizeServerUrl(_server.Text);
        }
        catch (ImmichException ex)
        {
            ShowStatus(ConnectionErrors.Describe(ex), error: true);
            return;
        }

        // CON-6: HTTP dozwolony, ale z ostrzeżeniem.
        if (url.Scheme == Uri.UriSchemeHttp
            && MessageBox.Show(this, Strings.HttpWarningMessage, Strings.HttpWarningTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        var usePassword = _modePassword.Checked;
        var email = _email.Text.Trim();
        var password = _password.Text;
        var key = _apiKey.Text.Trim();
        var savedKey = KnownKey(url);
        if (usePassword ? email.Length == 0 || password.Length == 0 : key.Length == 0 && savedKey is null)
        {
            ShowStatus(Strings.ErrorNeedCredentials, error: true);
            return;
        }

        SetBusy(true);
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    var anonymous = _host.CreateClient(url);
                    if (usePassword)
                    {
                        key = await ImmichConnector.CreateApiKeyAsync(anonymous, email, password, Environment.MachineName, _host.Masker, _host.Log, _closing.Token)
                            .ConfigureAwait(true);
                        usePassword = false;
                    }
                    else if (key.Length == 0)
                    {
                        key = savedKey!;
                    }

                    _host.Masker.Register(key);
                    var client = anonymous.WithApiKey(key);
                    var connection = await ImmichConnector.ValidateAsync(client, _closing.Token).ConfigureAwait(true);
                    var albums = await client.GetAlbumsAsync(_closing.Token).ConfigureAwait(true);
                    ShowSelection(url, key, connection, albums);
                    return;
                }
                catch (ImmichException ex) when (ex.Certificate is { } certificate && attempt < 2 && AskTrust(certificate, ex.Kind == ImmichErrorKind.CertificateChanged))
                {
                    _host.Trust.Trust(new TrustedCertificate(certificate.Endpoint, certificate.Sha256));
                    _host.Log.Info($"Certificate of {certificate.Endpoint} trusted by the user (SHA-256 {certificate.Sha256}).");
                }
            }
        }
        catch (ImmichException ex)
        {
            _host.Log.Warn($"Connection check failed: {ex.Message}");
            ShowStatus(ConnectionErrors.Describe(ex), error: true);
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
        }
        finally
        {
            if (!IsDisposed)
            {
                SetBusy(false);
            }
        }
    }

    private string? KnownKey(Uri url)
    {
        if (_connectedKey is not null && _connectedUrl == url)
        {
            return _connectedKey;
        }

        var settings = _host.Settings;
        return IsSavedServer(settings, url) ? _host.Vault.ReadApiKey(settings) : null;
    }

    private static bool IsSavedServer(AppSettings settings, Uri url)
    {
        try
        {
            return settings.ServerUrl is { } saved && ImmichClient.NormalizeServerUrl(saved) == url;
        }
        catch (ImmichException)
        {
            return false;
        }
    }

    private bool AskTrust(ServerCertificateInfo certificate, bool changed) =>
        MessageBox.Show(
            this,
            ConnectionErrors.DescribeCertificate(certificate, changed),
            Strings.CertificateTitle,
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private void ShowSelection(Uri url, string key, ImmichConnection connection, IReadOnlyList<ImmichAlbum> albums)
    {
        _connectedUrl = url;
        _connectedKey = key;

        // CON-1: hasło nie jest dłużej potrzebne; kolejne „Połącz” używa utworzonego klucza.
        _password.Clear();
        _apiKey.Clear();
        _modeKey.Checked = true;

        var settings = _host.Settings;
        var sameServer = IsSavedServer(settings, url);
        var selected = sameServer ? settings.AlbumIds.ToHashSet(StringComparer.OrdinalIgnoreCase) : [];

        _albums.Items.Clear();
        foreach (var album in albums)
        {
            _albums.Items.Add(new AlbumItem(album), selected.Contains(album.Id));
        }

        _favorites.Checked = sameServer && settings.IncludeFavorites;
        _connected.Text = Strings.Format(Strings.ConnectConnected, connection.Version);
        _selection.Enabled = true;
        ShowStatus(string.Empty, error: false);
        UpdateSaveState();
    }

    private async void OnSave(object? sender, EventArgs e)
    {
        if (_connectedUrl is null || _connectedKey is null)
        {
            return;
        }

        var albumIds = _albums.CheckedItems.OfType<AlbumItem>().Select(a => a.Album.Id).ToList();
        if (albumIds.Count == 0 && !_favorites.Checked)
        {
            ShowStatus(Strings.ConnectSelectSomething, error: true);
            return;
        }

        var settings = _host.Vault.WithApiKey(_host.Settings, _connectedKey) with
        {
            ServerUrl = _connectedUrl.AbsoluteUri,
            AlbumIds = albumIds,
            IncludeFavorites = _favorites.Checked,
            DownloadQuality = (DownloadQuality)Math.Max(0, _quality.SelectedIndex),
            TrustedCertificates = _host.Trust.Trusted,
        };

        SetBusy(true);
        try
        {
            await _host.ApplySettingsAsync(settings).ConfigureAwait(true);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _host.Log.Error("Saving connection settings failed.", ex);
            ShowStatus(Strings.Format(Strings.ConnectSaveFailed, ex.Message), error: true);
            SetBusy(false);
        }
    }

    private void UpdateSaveState() =>
        _save.Enabled = _connectedKey is not null && (_favorites.Checked || _albums.CheckedItems.Count > 0);

    private void SetBusy(bool busy)
    {
        UseWaitCursor = busy;
        _connect.Enabled = !busy;
        _server.Enabled = !busy;
        _save.Enabled = !busy && _connectedKey is not null && (_favorites.Checked || _albums.CheckedItems.Count > 0);
        if (busy)
        {
            ShowStatus(Strings.ConnectConnecting, error: false);
        }
    }

    private void ShowStatus(string text, bool error)
    {
        _status.Text = text;
        _status.ForeColor = error ? Color.Firebrick : SystemColors.ControlText;
    }

    private sealed class AlbumItem(ImmichAlbum album)
    {
        public ImmichAlbum Album { get; } = album;

        public override string ToString() => Album.Shared && !string.IsNullOrEmpty(Album.OwnerName)
            ? Strings.Format(Strings.ConnectAlbumSharedItem, Album.Name, Album.AssetCount, Album.OwnerName)
            : Strings.Format(Strings.ConnectAlbumItem, Album.Name, Album.AssetCount);
    }
}
