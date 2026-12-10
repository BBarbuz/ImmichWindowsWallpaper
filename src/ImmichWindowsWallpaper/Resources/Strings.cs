using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace ImmichWindowsWallpaper.Resources;

/// <summary>
/// Teksty UI z plików .resx: angielski (domyślny) i polski. Język wybiera Windows (bieżąca kultura UI).
/// Nowy tekst trzeba dodać do Strings.resx, Strings.pl.resx i tutaj; test sprawdza kompletność.
/// </summary>
internal static class Strings
{
    private static readonly ResourceManager Manager = new(typeof(Strings).FullName!, typeof(Strings).Assembly);

    public static string TrayNextPhoto => Get();

    public static string TrayPause => Get();

    public static string TrayPauseOneHour => Get();

    public static string TrayPauseUntilTomorrow => Get();

    public static string TrayPauseIndefinitely => Get();

    public static string TrayResume => Get();

    public static string TrayRefreshNow => Get();

    public static string TrayExit => Get();

    public static string TooltipPhotosInCache => Get();

    public static string TooltipNoPhotos => Get();

    public static string TooltipSyncing => Get();

    public static string TooltipPausedUntil => Get();

    public static string TooltipPausedIndefinitely => Get();

    public static string SettingsResetTitle => Get();

    public static string SettingsResetMessage => Get();

    public static string StartupErrorMessage => Get();

    public static string Format(string format, params object?[] args) => string.Format(CultureInfo.CurrentCulture, format, args);

    internal static ResourceManager ResourceManager => Manager;

    private static string Get([CallerMemberName] string name = "") =>
        Manager.GetString(name, CultureInfo.CurrentUICulture) ?? name;
}
