using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Resources;

namespace ImmichWindowsWallpaper.Ui;

/// <summary>Pozycja listy rozwijanej: wartość i tekst.</summary>
internal sealed record Choice<T>(T Value, string Text)
{
    public override string ToString() => Text;
}

/// <summary>Listy wyboru wspólne dla kreatora i ustawień (WP-1, WP-5, DL-1, język).</summary>
internal static class Choices
{
    /// <summary>WP-1: typowe interwały w minutach (1 min – 24 h).</summary>
    public static readonly int[] IntervalMinutes = [1, 5, 10, 15, 30, 60, 120, 180, 360, 720, 1440];

    public static string FormatInterval(int minutes) => minutes < 60
        ? Strings.Format(Strings.IntervalMinutesFormat, minutes)
        : Strings.Format(Strings.IntervalHoursFormat, minutes / 60);

    public static Choice<int>[] Intervals(int current)
    {
        var values = IntervalMinutes.Contains(current) ? IntervalMinutes : [.. IntervalMinutes.Append(current).Order()];
        return [.. values.Select(m => new Choice<int>(m, FormatInterval(m)))];
    }

    public static Choice<WallpaperFit>[] Fits() =>
    [
        new(WallpaperFit.Fill, Strings.FitFill),
        new(WallpaperFit.Fit, Strings.FitFit),
        new(WallpaperFit.Stretch, Strings.FitStretch),
        new(WallpaperFit.Center, Strings.FitCenter),
        new(WallpaperFit.Span, Strings.FitSpan),
    ];

    public static Choice<DownloadQuality>[] Qualities() =>
    [
        new(DownloadQuality.Auto, Strings.QualityAuto),
        new(DownloadQuality.Standard, Strings.QualityStandard),
        new(DownloadQuality.High, Strings.QualityHigh),
    ];

    public static Choice<UiLanguage>[] Languages() =>
    [
        new(UiLanguage.System, Strings.LanguageSystem),
        new(UiLanguage.English, "English"),
        new(UiLanguage.Polish, "Polski"),
    ];

    /// <summary>Wypełnia listę i zaznacza bieżącą wartość.</summary>
    public static void Fill<T>(ComboBox combo, IReadOnlyList<Choice<T>> items, T selected)
    {
        ArgumentNullException.ThrowIfNull(combo);
        combo.Items.Clear();
        foreach (var item in items)
        {
            combo.Items.Add(item);
        }

        var index = items.ToList().FindIndex(i => EqualityComparer<T>.Default.Equals(i.Value, selected));
        combo.SelectedIndex = index >= 0 ? index : 0;
    }

    public static T Selected<T>(ComboBox combo, T fallback) =>
        combo?.SelectedItem is Choice<T> choice ? choice.Value : fallback;
}
