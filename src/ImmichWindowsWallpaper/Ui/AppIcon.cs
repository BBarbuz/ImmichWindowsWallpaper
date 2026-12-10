using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace ImmichWindowsWallpaper.Ui;

/// <summary>Ikona aplikacji z zasobów, w rozmiarze dopasowanym do DPI.</summary>
internal static partial class AppIcon
{
    private const string ResourceName = "ImmichWindowsWallpaper.AppIcon.ico";

    /// <summary>Ikona okna (Windows wybiera rozmiar z pliku .ico).</summary>
    public static Icon Get() => Load(SystemInformation.IconSize);

    /// <summary>Ikona zasobnika: mały rozmiar systemowy (16 px przy 100%, 32 px przy 200%).</summary>
    public static Icon GetSmall() => Load(SystemInformation.SmallIconSize);

    /// <summary>Tabela trybu offline: ≥ 24 h bez połączenia = ikona z szarą kropką.</summary>
    public static Icon GetSmallOffline()
    {
        using var baseIcon = GetSmall();
        using var bitmap = baseIcon.ToBitmap();
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var diameter = Math.Max(6, bitmap.Width / 2);
            var dot = new Rectangle(bitmap.Width - diameter, bitmap.Height - diameter, diameter - 1, diameter - 1);
            using var fill = new SolidBrush(Color.FromArgb(128, 128, 128));
            using var outline = new Pen(Color.White, Math.Max(1f, diameter / 6f));
            graphics.FillEllipse(fill, dot);
            graphics.DrawEllipse(outline, dot);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var owned = Icon.FromHandle(handle);
            return (Icon)owned.Clone();
        }
        finally
        {
            _ = DestroyIcon(handle);
        }
    }

    private static Icon Load(Size size)
    {
        using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The application icon resource is missing.");
        return new Icon(stream, size);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(IntPtr handle);
}
