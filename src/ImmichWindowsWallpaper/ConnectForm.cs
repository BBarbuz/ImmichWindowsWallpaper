using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Resources;

namespace ImmichWindowsWallpaper;

/// <summary>
/// M2–M3: tymczasowe, proste okno połączenia z Immich (do czasu kreatora z M4). Lista adresów z warunkami sieci
/// (NET-1, NET-2, NET-5), logowanie e-mailem i hasłem (CON-1) albo klucz API (CON-2), sprawdzenie połączenia
/// przez adres wybrany dla bieżącej sieci (CON-4, NET-4), akceptacja certyfikatu (CON-6), wybór albumów
/// i ulubionych (ALB-1), jakości (DL-1) i pobierania na połączeniu taryfowym (NET-7).
/// </summary>
internal sealed class ConnectForm : Form
{
    private const int ContentWidth = 520;

    private readonly AppHost _host;
    private readonly CancellationTokenSource _closing = new();
    private readonly ListView _addresses = new()
    {
        Width = ContentWidth,
        Height = 130,
        View = View.Details,
        FullRowSelect = true,
        MultiSelect = false,
        HideSelection = false,
        HeaderStyle = ColumnHeaderStyle.Nonclickable,
    };

    private readonly Button _addAddress = new() { Text = Strings.AddressAdd, AutoSize = true };
    private readonly Button _editAddress = new() { Text = Strings.AddressEdit, AutoSize = true };
    private readonly Button _removeAddress = new() { Text = Strings.AddressRemove, AutoSize = true };
    private readonly Button _moveUp = new() { Text = Strings.AddressUp, AutoSize = true };
    private readonly Button _moveDown = new() { Text = Strings.AddressDown, AutoSize = true };
    private readonly Button _addNetwork = new() { Text = Strings.AddressAddCurrentNetwork, AutoSize = true };
    private readonly Button _anyNetwork = new() { Text = Strings.AddressAnyNetworkButton, AutoSize = true };
    private readonly Label _addressWarning = new() { AutoSize = true, ForeColor = Color.DarkOrange, MaximumSize = new Size(ContentWidth, 0) };
    private readonly List<ServerAddress> _addressList = [];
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
    private readonly CheckBox _skipMetered = new() { Text = Strings.ConnectSkipMetered, AutoSize = true };
    private readonly Button _save = new() { Text = Strings.ConnectSave, AutoSize = true, Enabled = false };
    private readonly TableLayoutPanel _selection = new() { ColumnCount = 1, AutoSize = true, Enabled = false, Margin = Padding.Empty };
    private ServerAddress? _connectedAddress;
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
        _selection.Controls.Add(_skipMetered);

        _addresses.Columns.Add(Strings.AddressColumnName, 140);
        _addresses.Columns.Add(Strings.AddressColumnUrl, 220);
        _addresses.Columns.Add(Strings.AddressColumnNetwork, 140);
        var addressButtons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        foreach (var button in new[] { _addAddress, _editAddress, _removeAddress, _moveUp, _moveDown, _addNetwork, _anyNetwork })
        {
            button.MinimumSize = new Size(150, 0);
            button.Margin = new Padding(6, 0, 0, 3);
            addressButtons.Controls.Add(button);
        }

        var addressPanel = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = Padding.Empty };
        addressPanel.Controls.Add(_addresses, 0, 0);
        addressPanel.Controls.Add(addressButtons, 1, 0);

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(_save);

        var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
        layout.Controls.Add(Caption(Strings.ConnectAddressesLabel));
        layout.Controls.Add(addressPanel);
        layout.Controls.Add(Hint(Strings.AddressNetworkHint));
        layout.Controls.Add(_addressWarning);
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
        _addresses.SelectedIndexChanged += (_, _) => UpdateAddressButtons();
        _addresses.DoubleClick += (_, _) => EditAddress();
        _addAddress.Click += (_, _) => AddAddress();
        _editAddress.Click += (_, _) => EditAddress();
        _removeAddress.Click += (_, _) => RemoveAddress();
        _moveUp.Click += (_, _) => MoveAddress(-1);
        _moveDown.Click += (_, _) => MoveAddress(1);
        _addNetwork.Click += OnAddCurrentNetwork;
        _anyNetwork.Click += (_, _) => ReplaceSelected(a => a with { Networks = [] });

        var settings = host.Settings;
        _addressList.AddRange(settings.ServerAddresses);
        RefreshAddresses(_addressList.Count > 0 ? 0 : -1);
        _quality.SelectedIndex = (int)settings.DownloadQuality;
        _skipMetered.Checked = settings.SkipDownloadsOnMeteredConnection;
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
            var address = SelectedIndex is { } i ? _addressList[i] : _addressList.FirstOrDefault();
            if (address is null)
            {
                ShowStatus(Strings.ErrorNoAddresses, error: true);
                return;
            }

            var page = ImmichConnector.GetApiKeysPage(address.Uri);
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
        if (_addressList.Count == 0)
        {
            ShowStatus(Strings.ErrorNoAddresses, error: true);
            return;
        }

        var addresses = _addressList.ToList();
        var usePassword = _modePassword.Checked;
        var email = _email.Text.Trim();
        var password = _password.Text;
        var key = _apiKey.Text.Trim();
        var savedKey = KnownKey(addresses);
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
                    // NET-4, NET-5: dane logowania i klucz idą tylko pod adres, który w tej sieci odpowiedział na ping.
                    var network = await Task.Run(_host.Network.GetCurrent).ConfigureAwait(true);
                    var selection = await AddressSelector.SelectAsync(
                        addresses,
                        network,
                        (url, ct) => _host.CreateClient(url).PingAsync(ct),
                        TimeProvider.System,
                        "connect window",
                        _closing.Token).ConfigureAwait(true);
                    _host.Log.Info($"Connect window, network {network}: {AddressSelector.Describe(selection)}.");
                    var address = selection.Selected ?? throw NoAddressAnswers(selection);

                    var anonymous = _host.CreateClient(address.Uri);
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
                    ShowSelection(address, key, connection, albums);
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
            ShowStatus(ex.Kind == ImmichErrorKind.Unreachable && ex.Data.Contains(NoAddressMarker) ? Strings.ErrorNoAddressAnswers : ConnectionErrors.Describe(ex), error: true);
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

    private const string NoAddressMarker = "IWW.NoAddressAnswers";

    /// <summary>
    /// Żaden adres nie odpowiedział. Gdy sprawdzano jeden adres, jego błąd (np. niezaufany certyfikat) jest pokazany
    /// wprost; przy kilku adresach pierwszy błąd certyfikatu, a w pozostałych przypadkach ogólny komunikat.
    /// </summary>
    private static ImmichException NoAddressAnswers(AddressSelection selection)
    {
        var checkedProbes = selection.Probes.Where(p => p.Result is ProbeResult.Failed or ProbeResult.TimedOut).ToList();
        if (checkedProbes.Select(p => p.Exception).FirstOrDefault(x => x?.Certificate is not null) is { } certificateError)
        {
            return certificateError;
        }

        if (checkedProbes.Count == 1 && checkedProbes[0].Exception is { } single)
        {
            return single;
        }

        var error = new ImmichException(ImmichErrorKind.Unreachable, "None of the server addresses answers on this network.");
        error.Data[NoAddressMarker] = true;
        return error;
    }

    /// <summary>CON-8: zapisany klucz pasuje do listy, która ma co najmniej jeden adres zapisanego serwera.</summary>
    private string? KnownKey(IReadOnlyList<ServerAddress> addresses)
    {
        if (_connectedKey is not null && _connectedAddress is { } connected
            && addresses.Any(a => string.Equals(a.Url, connected.Url, StringComparison.OrdinalIgnoreCase)))
        {
            return _connectedKey;
        }

        var settings = _host.Settings;
        return IsSavedServer(settings, addresses) ? _host.Vault.ReadApiKey(settings) : null;
    }

    private static bool IsSavedServer(AppSettings settings, IReadOnlyList<ServerAddress> addresses) =>
        settings.ServerAddresses.Any(saved => addresses.Any(a => string.Equals(a.Url, saved.Url, StringComparison.OrdinalIgnoreCase)));

    private bool AskTrust(ServerCertificateInfo certificate, bool changed) =>
        MessageBox.Show(
            this,
            ConnectionErrors.DescribeCertificate(certificate, changed),
            Strings.CertificateTitle,
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private void ShowSelection(ServerAddress address, string key, ImmichConnection connection, IReadOnlyList<ImmichAlbum> albums)
    {
        _connectedAddress = address;
        _connectedKey = key;

        // CON-1: hasło nie jest dłużej potrzebne; kolejne „Połącz” używa utworzonego klucza.
        _password.Clear();
        _apiKey.Clear();
        _modeKey.Checked = true;

        var settings = _host.Settings;
        var sameServer = IsSavedServer(settings, _addressList);
        var selected = sameServer ? settings.AlbumIds.ToHashSet(StringComparer.OrdinalIgnoreCase) : [];

        _albums.Items.Clear();
        foreach (var album in albums)
        {
            _albums.Items.Add(new AlbumItem(album), selected.Contains(album.Id));
        }

        _favorites.Checked = sameServer && settings.IncludeFavorites;
        _connected.Text = Strings.Format(Strings.ConnectConnectedVia, connection.Version, address.Name);
        _selection.Enabled = true;
        ShowStatus(string.Empty, error: false);
        UpdateSaveState();
    }

    private async void OnSave(object? sender, EventArgs e)
    {
        if (_connectedAddress is null || _connectedKey is null)
        {
            return;
        }

        if (_addressList.Count == 0)
        {
            ShowStatus(Strings.ErrorNoAddresses, error: true);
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
            ServerAddresses = [.. _addressList],
            SkipDownloadsOnMeteredConnection = _skipMetered.Checked,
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

    private int? SelectedIndex => _addresses.SelectedIndices.Count > 0 ? _addresses.SelectedIndices[0] : null;

    private static string DescribeNetworks(ServerAddress address) =>
        address.Networks.Count == 0
            ? Strings.AddressAnyNetwork
            : string.Join(", ", address.Networks.Select(n => n.ProfileName ?? n.GatewayMac ?? "?"));

    private void RefreshAddresses(int select)
    {
        _addresses.BeginUpdate();
        _addresses.Items.Clear();
        foreach (var address in _addressList)
        {
            _addresses.Items.Add(new ListViewItem([address.Name, address.Url, DescribeNetworks(address)]));
        }

        if (select >= 0 && select < _addressList.Count)
        {
            _addresses.Items[select].Selected = true;
            _addresses.Items[select].Focused = true;
        }

        _addresses.EndUpdate();

        // NET-5: adres HTTP w sieci lokalnej bez warunku sieci: ostrzeżenie z propozycją powiązania.
        var risky = _addressList.Where(a => a.NeedsNetworkCondition).Select(a => Strings.Format(Strings.AddressNeedsNetworkWarning, a.Name));
        _addressWarning.Text = string.Join(Environment.NewLine, risky);
        _addressWarning.Visible = _addressWarning.Text.Length > 0;
        UpdateAddressButtons();
    }

    private void UpdateAddressButtons()
    {
        var index = SelectedIndex;
        _editAddress.Enabled = _removeAddress.Enabled = _addNetwork.Enabled = index is not null;
        _anyNetwork.Enabled = index is { } i && _addressList[i].HasNetworkCondition;
        _moveUp.Enabled = index is > 0;
        _moveDown.Enabled = index is { } j && j < _addressList.Count - 1;
    }

    private void AddAddress()
    {
        using var dialog = new AddressDialog(null);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result is { } address)
        {
            if (_addressList.FindIndex(a => string.Equals(a.Url, address.Url, StringComparison.OrdinalIgnoreCase)) is var existing and >= 0)
            {
                RefreshAddresses(existing);
                return;
            }

            _addressList.Add(address);
            RefreshAddresses(_addressList.Count - 1);
        }
    }

    private void EditAddress()
    {
        if (SelectedIndex is not { } index)
        {
            return;
        }

        using var dialog = new AddressDialog(_addressList[index]);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result is { } address)
        {
            _addressList[index] = address;
            RefreshAddresses(index);
        }
    }

    private void RemoveAddress()
    {
        if (SelectedIndex is { } index)
        {
            _addressList.RemoveAt(index);
            RefreshAddresses(Math.Min(index, _addressList.Count - 1));
        }
    }

    private void MoveAddress(int delta)
    {
        if (SelectedIndex is { } index && index + delta >= 0 && index + delta < _addressList.Count)
        {
            (_addressList[index], _addressList[index + delta]) = (_addressList[index + delta], _addressList[index]);
            RefreshAddresses(index + delta);
        }
    }

    private void ReplaceSelected(Func<ServerAddress, ServerAddress> change)
    {
        if (SelectedIndex is { } index)
        {
            _addressList[index] = change(_addressList[index]);
            RefreshAddresses(index);
        }
    }

    /// <summary>NET-2: „Dodaj bieżącą sieć” zapisuje odcisk sieci (profil Windows i MAC bramy) przy zaznaczonym adresie.</summary>
    private async void OnAddCurrentNetwork(object? sender, EventArgs e)
    {
        if (SelectedIndex is not { } index)
        {
            return;
        }

        _addNetwork.Enabled = false;
        try
        {
            var network = await Task.Run(_host.Network.GetCurrent).ConfigureAwait(true);
            if (IsDisposed)
            {
                return;
            }

            if (network.Primary is not { } current)
            {
                ShowStatus(Strings.AddressNoNetwork, error: true);
                return;
            }

            _host.Log.Info($"Network condition added to {_addressList[index].Name}: {current}.");
            var address = _addressList[index];
            if (!address.Networks.Any(n => n.Matches(current)))
            {
                _addressList[index] = address with { Networks = [.. address.Networks, current] };
            }

            ShowStatus(string.Empty, error: false);
            RefreshAddresses(index);
        }
        finally
        {
            if (!IsDisposed)
            {
                UpdateAddressButtons();
            }
        }
    }

    private sealed class AlbumItem(ImmichAlbum album)
    {
        public ImmichAlbum Album { get; } = album;

        public override string ToString() => Album.Shared && !string.IsNullOrEmpty(Album.OwnerName)
            ? Strings.Format(Strings.ConnectAlbumSharedItem, Album.Name, Album.AssetCount, Album.OwnerName)
            : Strings.Format(Strings.ConnectAlbumItem, Album.Name, Album.AssetCount);
    }
}
