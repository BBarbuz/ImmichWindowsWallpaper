using System.Globalization;
using ImmichWindowsWallpaper.Core.Settings;

namespace ImmichWindowsWallpaper.Platform;

/// <summary>PL/EN: język z ustawień albo z Windows. Zmiana działa po ponownym uruchomieniu aplikacji.</summary>
internal static class UiCulture
{
    public static void Apply(UiLanguage language)
    {
        CultureInfo? culture = language switch
        {
            UiLanguage.English => CultureInfo.GetCultureInfo("en"),
            UiLanguage.Polish => CultureInfo.GetCultureInfo("pl"),
            _ => null,
        };

        if (culture is null)
        {
            return;
        }

        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }
}
