using ImmichWindowsWallpaper.Core;

namespace ImmichWindowsWallpaper;

/// <summary>
/// Szkielet aplikacji w zasobniku (M0). Menu, teksty PL/EN (.resx) i ikona docelowa dochodzą w M1 i M4.
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;

    public TrayApplicationContext(bool showIcon)
    {
        _menu = new ContextMenuStrip();
        _menu.Items.Add("Exit", image: null, OnExit);

        _notifyIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = $"{AppInfo.ProductName} {AppInfo.Version}",
            ContextMenuStrip = _menu,
            Visible = showIcon,
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _menu.Dispose();
        }

        base.Dispose(disposing);
    }

    private void OnExit(object? sender, EventArgs e)
    {
        _notifyIcon.Visible = false;
        ExitThread();
    }
}
