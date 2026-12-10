namespace ImmichWindowsWallpaper.Ui;

/// <summary>Ikona aplikacji z zasobów, w rozmiarze dopasowanym do DPI.</summary>
internal static class AppIcon
{
    private const string ResourceName = "ImmichWindowsWallpaper.AppIcon.ico";

    /// <summary>Ikona okna (Windows wybiera rozmiar z pliku .ico).</summary>
    public static Icon Get() => Load(SystemInformation.IconSize);

    /// <summary>Ikona zasobnika: mały rozmiar systemowy (16 px przy 100%, 32 px przy 200%).</summary>
    public static Icon GetSmall() => Load(SystemInformation.SmallIconSize);

    private static Icon Load(Size size)
    {
        using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The application icon resource is missing.");
        return new Icon(stream, size);
    }
}
