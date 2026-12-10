using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Resources;
using ImmichWindowsWallpaper.Ui;

namespace ImmichWindowsWallpaper;

/// <summary>M3: nazwa i adres jednego wpisu z listy adresów serwera (NET-1). Warunek sieci zostaje bez zmian.</summary>
internal sealed class AddressDialog : Form
{
    private readonly TextBox _name = new() { Width = 420 };
    private readonly TextBox _url = new() { Width = 420 };
    private readonly Label _error = new() { AutoSize = true, ForeColor = Color.Firebrick, MaximumSize = new Size(420, 0) };
    private readonly ServerAddress? _original;

    public AddressDialog(ServerAddress? address)
    {
        _original = address;
        SuspendLayout();
        AutoScaleDimensions = UiKit.DesignFontDimensions;
        AutoScaleMode = AutoScaleMode.Font;
        Text = Strings.AddressDialogTitle;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        var ok = new Button { Text = Strings.AddressDialogOk, AutoSize = true };
        var cancel = new Button { Text = Strings.ConnectCancel, AutoSize = true, DialogResult = DialogResult.Cancel };
        AcceptButton = ok;
        CancelButton = cancel;

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);

        var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
        layout.Controls.Add(new Label { Text = Strings.AddressDialogName, AutoSize = true });
        layout.Controls.Add(_name);
        layout.Controls.Add(new Label { Text = Strings.ConnectServerLabel, AutoSize = true, Margin = new Padding(3, 8, 3, 2) });
        layout.Controls.Add(_url);
        layout.Controls.Add(new Label { Text = Strings.ConnectServerExample, AutoSize = true, ForeColor = SystemColors.GrayText, MaximumSize = new Size(420, 0) });
        layout.Controls.Add(_error);
        layout.Controls.Add(buttons);
        Controls.Add(layout);

        _name.Text = address?.Name ?? string.Empty;
        _url.Text = address?.Url ?? string.Empty;
        ok.Click += OnOk;
        ResumeLayout(false);
        PerformLayout();
    }

    public ServerAddress? Result { get; private set; }

    private void OnOk(object? sender, EventArgs e)
    {
        Uri url;
        try
        {
            url = ImmichClient.NormalizeServerUrl(_url.Text);
        }
        catch (ImmichException ex)
        {
            _error.Text = ConnectionErrors.Describe(ex);
            return;
        }

        // CON-6: HTTP dozwolony, ale z ostrzeżeniem.
        if (url.Scheme == Uri.UriSchemeHttp
            && _original?.Url != url.AbsoluteUri
            && MessageBox.Show(this, Strings.HttpWarningMessage, Strings.HttpWarningTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        var name = string.IsNullOrWhiteSpace(_name.Text) ? ServerAddress.DefaultName(url) : _name.Text.Trim();
        Result = new ServerAddress(name, url.AbsoluteUri, _original?.Networks);
        DialogResult = DialogResult.OK;
        Close();
    }
}
