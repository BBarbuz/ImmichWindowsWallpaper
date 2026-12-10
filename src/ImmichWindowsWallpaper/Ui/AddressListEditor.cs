using System.Globalization;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Resources;

namespace ImmichWindowsWallpaper.Ui;

/// <summary>
/// NET-1, NET-2, NET-5: lista adresów serwera z kolejnością (przeciąganie albo przyciski/Alt+strzałki), warunkami sieci
/// i przyciskiem „Testuj” (ping i wersja z wynikiem w kolumnie). Każda zmiana od razu wywołuje <see cref="Changed"/>.
/// </summary>
internal sealed class AddressListEditor : UserControl
{
    private readonly AppHost _host;
    private readonly List<ServerAddress> _addresses = [];
    private readonly Dictionary<string, string> _results = new(StringComparer.OrdinalIgnoreCase);
    private readonly ListView _list = new()
    {
        Dock = DockStyle.Fill,
        View = View.Details,
        FullRowSelect = true,
        MultiSelect = false,
        HideSelection = false,
        AllowDrop = true,
        HeaderStyle = ColumnHeaderStyle.Nonclickable,
    };

    private readonly Button _add = MakeButton(Strings.AddressAdd);
    private readonly Button _edit = MakeButton(Strings.AddressEdit);
    private readonly Button _remove = MakeButton(Strings.AddressRemove);
    private readonly Button _up = MakeButton(Strings.AddressUp, HalfButtonWidth);
    private readonly Button _down = MakeButton(Strings.AddressDown, HalfButtonWidth);
    private readonly Button _test = MakeButton(Strings.AddressTest);
    private readonly Button _addNetwork = MakeButton(Strings.AddressAddCurrentNetwork);
    private readonly Button _anyNetwork = MakeButton(Strings.AddressAnyNetworkButton);
    private readonly Label _warning = new() { AutoSize = true, Dock = DockStyle.Fill };

    public AddressListEditor(AppHost host)
    {
        _host = host;
        AutoScaleMode = AutoScaleMode.Inherit;
        _list.AccessibleName = Strings.ConnectAddressesLabel;
        _list.Columns.Add(Strings.AddressColumnName, 120);
        _list.Columns.Add(Strings.AddressColumnUrl, 200);
        _list.Columns.Add(Strings.AddressColumnNetwork, 110);
        _list.Columns.Add(Strings.AddressColumnResult, 150);

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty, Dock = DockStyle.Fill };
        // „W górę” i „W dół” w jednym wierszu: osiem przycisków jeden pod drugim nie mieści się w niskim oknie.
        var order = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        order.Controls.AddRange([_up, _down]);
        buttons.Controls.AddRange([_add, _edit, _remove, order, _test, _addNetwork, _anyNetwork]);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(_list, 0, 0);
        layout.Controls.Add(buttons, 1, 0);
        layout.Controls.Add(_warning, 0, 1);
        layout.SetColumnSpan(_warning, 2);
        Controls.Add(layout);

        _list.SelectedIndexChanged += (_, _) => UpdateButtons();
        _list.DoubleClick += (_, _) => EditAddress();
        _list.KeyDown += OnListKeyDown;
        _list.ItemDrag += (_, e) => _list.DoDragDrop(e.Item!, DragDropEffects.Move);
        _list.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(typeof(ListViewItem)) == true ? DragDropEffects.Move : DragDropEffects.None;
        _list.DragOver += OnDragOver;
        _list.DragDrop += OnDragDrop;
        _add.Click += (_, _) => AddAddress();
        _edit.Click += (_, _) => EditAddress();
        _remove.Click += (_, _) => RemoveAddress();
        _up.Click += (_, _) => MoveSelected(-1);
        _down.Click += (_, _) => MoveSelected(1);
        _test.Click += OnTest;
        _addNetwork.Click += OnAddCurrentNetwork;
        _anyNetwork.Click += (_, _) => Replace(a => a with { Networks = [] });
    }

    /// <summary>Lista zmieniona przez użytkownika: do zapisania od razu.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<ServerAddress> Addresses => [.. _addresses];

    public void SetAddresses(IReadOnlyList<ServerAddress> addresses)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        _addresses.Clear();
        _addresses.AddRange(addresses);
        Rebuild(_addresses.Count > 0 ? 0 : -1);
    }

    private const int ButtonWidth = 150;
    private const int HalfButtonWidth = (ButtonWidth - 6) / 2;

    private static Button MakeButton(string text, int width = ButtonWidth) =>
        new() { Text = text, AutoSize = true, MinimumSize = new Size(width, 0), Margin = new Padding(6, 0, 0, 3) };

    private static string DescribeNetworks(ServerAddress address) =>
        address.Networks.Count == 0
            ? Strings.AddressAnyNetwork
            : string.Join(", ", address.Networks.Select(n => n.ProfileName ?? n.GatewayMac ?? "?"));

    private int? SelectedIndex => _list.SelectedIndices.Count > 0 ? _list.SelectedIndices[0] : null;

    private void Rebuild(int select)
    {
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var address in _addresses)
        {
            _results.TryGetValue(address.Url, out var result);
            _list.Items.Add(new ListViewItem([address.Name, address.Url, DescribeNetworks(address), result ?? string.Empty]));
        }

        if (select >= 0 && select < _addresses.Count)
        {
            _list.Items[select].Selected = true;
            _list.Items[select].Focused = true;
            _list.EnsureVisible(select);
        }

        _list.EndUpdate();

        // NET-5: adres HTTP w sieci lokalnej bez warunku sieci: ostrzeżenie z propozycją powiązania.
        var warnings = _addresses.Where(a => a.NeedsNetworkCondition).Select(a => Strings.Format(Strings.AddressNeedsNetworkWarning, a.Name)).ToList();
        if (_addresses.Count == 0)
        {
            warnings.Add(Strings.ErrorNoAddresses);
        }

        _warning.Text = string.Join(Environment.NewLine, warnings);
        _warning.ForeColor = UiKit.WarningColor;
        _warning.MaximumSize = new Size(Math.Max(200, Width - 10), 0);
        _warning.Visible = _warning.Text.Length > 0;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        var index = SelectedIndex;
        _edit.Enabled = _remove.Enabled = _addNetwork.Enabled = _test.Enabled = index is not null;
        _anyNetwork.Enabled = index is { } i && _addresses[i].HasNetworkCondition;
        _up.Enabled = index is > 0;
        _down.Enabled = index is { } j && j < _addresses.Count - 1;
    }

    private void Commit(int select)
    {
        Rebuild(select);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void AddAddress()
    {
        using var dialog = new AddressDialog(null);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result is { } address)
        {
            var existing = _addresses.FindIndex(a => string.Equals(a.Url, address.Url, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0)
            {
                Rebuild(existing);
                return;
            }

            _addresses.Add(address);
            Commit(_addresses.Count - 1);
        }
    }

    private void EditAddress()
    {
        if (SelectedIndex is not { } index)
        {
            return;
        }

        using var dialog = new AddressDialog(_addresses[index]);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Result is { } address)
        {
            _addresses[index] = address;
            Commit(index);
        }
    }

    private void RemoveAddress()
    {
        if (SelectedIndex is { } index
            && MessageBox.Show(this, Strings.Format(Strings.AddressRemoveConfirm, _addresses[index].Name), Strings.AddressRemove, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            _addresses.RemoveAt(index);
            Commit(Math.Min(index, _addresses.Count - 1));
        }
    }

    private void MoveSelected(int delta)
    {
        if (SelectedIndex is { } index && index + delta >= 0 && index + delta < _addresses.Count)
        {
            (_addresses[index], _addresses[index + delta]) = (_addresses[index + delta], _addresses[index]);
            Commit(index + delta);
        }
    }

    private void Replace(Func<ServerAddress, ServerAddress> change)
    {
        if (SelectedIndex is { } index)
        {
            _addresses[index] = change(_addresses[index]);
            Commit(index);
        }
    }

    /// <summary>Klawiatura: Alt+↑/↓ zmienia kolejność, Delete usuwa, Enter edytuje.</summary>
    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Up when e.Alt:
                MoveSelected(-1);
                e.Handled = true;
                break;
            case Keys.Down when e.Alt:
                MoveSelected(1);
                e.Handled = true;
                break;
            case Keys.Delete:
                RemoveAddress();
                e.Handled = true;
                break;
            case Keys.Enter:
                EditAddress();
                e.Handled = true;
                break;
        }
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.Effect = DragDropEffects.Move;
        var point = _list.PointToClient(new Point(e.X, e.Y));
        var target = _list.GetItemAt(point.X, point.Y);
        _list.InsertionMark.Index = target?.Index ?? -1;
    }

    private void OnDragDrop(object? sender, DragEventArgs e)
    {
        _list.InsertionMark.Index = -1;
        if (e.Data?.GetData(typeof(ListViewItem)) is not ListViewItem dragged)
        {
            return;
        }

        var point = _list.PointToClient(new Point(e.X, e.Y));
        var target = _list.GetItemAt(point.X, point.Y)?.Index ?? _addresses.Count - 1;
        var from = dragged.Index;
        if (from < 0 || target < 0 || from == target)
        {
            return;
        }

        var address = _addresses[from];
        _addresses.RemoveAt(from);
        _addresses.Insert(target, address);
        Commit(target);
    }

    /// <summary>„Testuj”: ping i wersja przez ten adres (bez klucza API), wynik w kolumnie.</summary>
    private async void OnTest(object? sender, EventArgs e)
    {
        if (SelectedIndex is not { } index)
        {
            return;
        }

        var address = _addresses[index];
        _test.Enabled = false;
        _results[address.Url] = Strings.AddressTesting;
        Rebuild(index);
        var started = DateTimeOffset.UtcNow;
        try
        {
            var version = await UiKit.WithCertificateTrustAsync(
                this,
                _host,
                () => ImmichConnector.CheckServerAsync(_host.CreateClient(address.Uri), CancellationToken.None)).ConfigureAwait(true);
            var elapsed = (DateTimeOffset.UtcNow - started).TotalMilliseconds;
            _results[address.Url] = Strings.Format(Strings.AddressTestOk, version, elapsed.ToString("0", CultureInfo.CurrentCulture));
        }
        catch (ImmichException ex)
        {
            _results[address.Url] = ConnectionErrors.Describe(ex);
        }

        if (!IsDisposed)
        {
            Rebuild(_addresses.IndexOf(address));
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
        var network = await Task.Run(_host.Network.GetCurrent).ConfigureAwait(true);
        if (IsDisposed)
        {
            return;
        }

        if (network.Primary is not { } current)
        {
            MessageBox.Show(this, Strings.AddressNoNetwork, Strings.AddressAddCurrentNetwork, MessageBoxButtons.OK, MessageBoxIcon.Information);
            UpdateButtons();
            return;
        }

        var address = _addresses[index];
        if (!address.Networks.Any(n => n.Matches(current)))
        {
            _host.Log.Info($"Network condition added to {address.Name}: {current}.");
            _addresses[index] = address with { Networks = [.. address.Networks, current] };
        }

        Commit(index);
    }
}
