using System.Collections;
using System.Globalization;
using ImmichWindowsWallpaper.Resources;

namespace ImmichWindowsWallpaper.Tests;

public sealed class StringsTests
{
    private static Dictionary<string, string> Read(CultureInfo culture)
    {
        var set = Strings.ResourceManager.GetResourceSet(culture, createIfNotExists: true, tryParents: false)
            ?? throw new InvalidOperationException($"No resources for '{culture.Name}'.");
        return set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);
    }

    [Fact]
    public void Polish_HasEveryEnglishText_AndAllAreFilled()
    {
        var english = Read(CultureInfo.InvariantCulture);
        var polish = Read(CultureInfo.GetCultureInfo("pl"));

        Assert.Equal(english.Keys.Order(), polish.Keys.Order());
        Assert.All(english.Concat(polish), e => Assert.False(string.IsNullOrWhiteSpace(e.Value), e.Key));
    }

    [Fact]
    public void EveryResource_HasAccessorProperty()
    {
        var properties = typeof(Strings).GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(string))
            .Select(p => p.Name);

        Assert.Equal(Read(CultureInfo.InvariantCulture).Keys.Order(), properties.Order());
    }

    [Fact]
    public void UiLanguage_FollowsWindowsCulture()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("pl-PL");
            Assert.Equal("Zamknij", Strings.TrayExit);

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.Equal("Exit", Strings.TrayExit);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public void FormatStrings_HavePlaceholdersInBothLanguages()
    {
        foreach (var culture in new[] { CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("pl") })
        {
            var texts = Read(culture);
            Assert.Contains("{0}", texts[nameof(Strings.TooltipPhotosInCache)], StringComparison.Ordinal);
            Assert.Contains("{0}", texts[nameof(Strings.SettingsResetMessage)], StringComparison.Ordinal);
        }
    }
}
