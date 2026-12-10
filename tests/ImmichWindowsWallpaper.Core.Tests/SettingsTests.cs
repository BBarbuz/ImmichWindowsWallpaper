using ImmichWindowsWallpaper.Core.IO;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Tests.Support;

namespace ImmichWindowsWallpaper.Core.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly TempDirectory _dir = new();
    private readonly ListLog _log = new();

    public void Dispose() => _dir.Dispose();

    private string SettingsPath => _dir.Combine("settings.json");

    [Fact]
    public void FieldsMissingFromFile_GetDefaults_NotZero()
    {
        File.WriteAllText(SettingsPath, """{ "schemaVersion": 2, "changeOnStartup": true }""");

        var settings = new SettingsStore(SettingsPath, _log).Load().Value;

        Assert.True(settings.ChangeOnStartup);
        Assert.Equal(AppSettings.DefaultIntervalMinutes, settings.IntervalMinutes);
        Assert.Equal(AppSettings.DefaultCacheMaxPhotos, settings.CacheMaxPhotos);
        Assert.Equal(AppSettings.DefaultCacheMaxBytes, settings.CacheMaxBytes);
        Assert.Equal(WallpaperFit.Fill, settings.Fit);
        Assert.True(settings.SkipDownloadsOnMeteredConnection);
    }

    [Fact]
    public void Missing_UsesDefaults_AndCreatesFile()
    {
        var result = new SettingsStore(SettingsPath, _log).Load();

        Assert.Equal(JsonLoadStatus.Missing, result.Status);
        Assert.Equal(30, result.Value.IntervalMinutes);
        Assert.Equal(WallpaperFit.Fill, result.Value.Fit);
        Assert.Equal(300, result.Value.CacheMaxPhotos);
        Assert.Equal(1024L * 1024 * 1024, result.Value.CacheMaxBytes);
        Assert.True(File.Exists(SettingsPath));
    }

    [Fact]
    public void SaveAndLoad_RoundTrips()
    {
        var store = new SettingsStore(SettingsPath, _log);
        var settings = new AppSettings { IntervalMinutes = 90, Fit = WallpaperFit.Span, BackgroundColor = "#102030", ChangeOnUnlock = true };

        store.Save(settings);
        var loaded = new SettingsStore(SettingsPath, _log).Load();

        Assert.Equal(JsonLoadStatus.Loaded, loaded.Status);
        Assert.Equal(settings, loaded.Value);
        Assert.Contains("\"fit\": \"Span\"", File.ReadAllText(SettingsPath), StringComparison.Ordinal);
    }

    [Fact]
    public void Corrupted_IsBackedUpAsBak_AndReplacedWithDefaults()
    {
        File.WriteAllText(SettingsPath, "{ \"intervalMinutes\": ");

        var result = new SettingsStore(SettingsPath, _log).Load();

        Assert.Equal(JsonLoadStatus.RecoveredFromCorruption, result.Status);
        Assert.Equal(new AppSettings(), result.Value);
        Assert.Equal("{ \"intervalMinutes\": ", File.ReadAllText(SettingsPath + ".bak"));
        Assert.Equal(new AppSettings(), new SettingsStore(SettingsPath, _log).Load().Value);
    }

    [Fact]
    public void WP1_OutOfRangeValues_AreNormalized()
    {
        File.WriteAllText(SettingsPath, """{ "intervalMinutes": 0, "backgroundColor": "red", "cacheMaxPhotos": 1, "localFolderPath": "  " }""");

        var settings = new SettingsStore(SettingsPath, _log).Load().Value;

        Assert.Equal(1, settings.IntervalMinutes);
        Assert.Equal("#000000", settings.BackgroundColor);
        Assert.Equal(AppSettings.MinCacheMaxPhotos, settings.CacheMaxPhotos);
        Assert.Null(settings.LocalFolderPath);
        Assert.Equal(24 * 60, new AppSettings { IntervalMinutes = 99_999 }.Normalize().IntervalMinutes);
    }

    [Fact]
    public void HandEditedFile_WithCommentsAndTrailingCommas_IsAccepted()
    {
        File.WriteAllText(SettingsPath, """
            {
              // edytowane ręcznie
              "intervalMinutes": 1,
              "localFolderPath": "C:\\Users\\me\\Pictures\\Test",
            }
            """);

        var result = new SettingsStore(SettingsPath, _log).Load();

        Assert.Equal(JsonLoadStatus.Loaded, result.Status);
        Assert.Equal(1, result.Value.IntervalMinutes);
        Assert.Equal(@"C:\Users\me\Pictures\Test", result.Value.LocalFolderPath);
    }

    [Fact]
    public void UPD3_FileWithoutVersion_IsTreatedAsVersion1_AndUnknownFieldsAreIgnored()
    {
        File.WriteAllText(SettingsPath, """{ "intervalMinutes": 15, "someFutureField": true }""");

        var result = new SettingsStore(SettingsPath, _log).Load();

        Assert.Equal(JsonLoadStatus.Loaded, result.Status);
        Assert.Equal(15, result.Value.IntervalMinutes);
    }

    [Fact]
    public void UPD3_FileFromNewerVersion_IsReadButNeverOverwritten()
    {
        const string Newer = """{ "schemaVersion": 99, "intervalMinutes": 15 }""";
        File.WriteAllText(SettingsPath, Newer);
        var store = new SettingsStore(SettingsPath, _log);

        var result = store.Load();
        var saved = store.Save(result.Value with { IntervalMinutes = 60 });

        Assert.Equal(JsonLoadStatus.FromNewerVersion, result.Status);
        Assert.Equal(15, result.Value.IntervalMinutes);
        Assert.False(saved);
        Assert.Equal(Newer, File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void CON7_ApiKey_IsNeverStoredInPlainText()
    {
        const string ApiKey = "abcdefghijklmnopqrstuvwxyz123456";
        var masker = new SecretMasker();
        var vault = new ApiKeyVault(new XorProtector(), masker);
        var store = new SettingsStore(SettingsPath, _log);

        store.Save(vault.WithApiKey(new AppSettings(), ApiKey));
        var loaded = store.Load().Value;

        Assert.DoesNotContain(ApiKey, File.ReadAllText(SettingsPath), StringComparison.Ordinal);
        Assert.Equal(ApiKey, vault.ReadApiKey(loaded));
        Assert.Equal("key=***", masker.Apply("key=" + ApiKey));
    }

    [Fact]
    public void CON7_KeyProtectedByAnotherUser_ReadsAsMissing()
    {
        var vault = new ApiKeyVault(new XorProtector(), new SecretMasker());

        Assert.Null(vault.ReadApiKey(new AppSettings { ProtectedApiKey = Convert.ToBase64String([0x02, 0x03]) }));
        Assert.Null(vault.ReadApiKey(new AppSettings { ProtectedApiKey = "not base64!" }));
        Assert.Null(vault.WithApiKey(new AppSettings { ProtectedApiKey = "x" }, null).ProtectedApiKey);
    }

    [Theory]
    [InlineData("#FF8000", 255, 128, 0)]
    [InlineData("#000000", 0, 0, 0)]
    public void WP5_BackgroundColor_ParsesAndConvertsToColorRef(string text, byte r, byte g, byte b)
    {
        Assert.True(RgbColor.TryParse(text, out var color));
        Assert.Equal(new RgbColor(r, g, b), color);
        Assert.Equal(text, color.ToString());
        Assert.Equal(color, RgbColor.FromColorRef(color.ToColorRef()));
        Assert.Equal((uint)(r | (g << 8) | (b << 16)), color.ToColorRef());
    }
}
