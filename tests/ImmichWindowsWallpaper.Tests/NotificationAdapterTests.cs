using System.Drawing;
using System.Globalization;
using System.Xml.Linq;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Notifications;
using ImmichWindowsWallpaper.Core.Wallpaper;
using ImmichWindowsWallpaper.Platform;
using ImmichWindowsWallpaper.Ui;
using Microsoft.Win32;

namespace ImmichWindowsWallpaper.Tests;

/// <summary>M5: adaptery Windows dla OFF-4 (powiadomienia, protokół), WP-9 (tryb tła, zasady) i UPD-1 (podpis instalatora).</summary>
public sealed class NotificationAdapterTests : IDisposable
{
    /// <summary>Test pokazujący prawdziwe powiadomienie uruchamia się tylko z tą zmienną (w CI).</summary>
    private const string AllowNotificationsVariable = "IWW_TEST_ALLOW_NOTIFICATIONS";
    private const string Token = "test-token-0123456789";
    private readonly TestFiles _files = new();

    public void Dispose() => _files.Dispose();

    [Theory]
    [InlineData(0, DesktopBackgroundMode.Picture)]
    [InlineData(1, DesktopBackgroundMode.SolidColor)]
    [InlineData(2, DesktopBackgroundMode.Slideshow)]
    [InlineData(3, DesktopBackgroundMode.Spotlight)]
    [InlineData(7, DesktopBackgroundMode.Unknown)]
    public void WP9_BackgroundType_MapsToMode(int type, DesktopBackgroundMode expected) =>
        Assert.Equal(expected, WindowsWallpaperEnvironment.FromBackgroundType(type));

    [Fact]
    public void WP9_Environment_ReadsWithoutThrowing()
    {
        var environment = new WindowsWallpaperEnvironment();

        var mode = environment.GetBackgroundMode();
        var locked = environment.IsWallpaperLockedByPolicy();
        var activated = WindowsActivation.IsActivated();

        TestContext.Current.SendDiagnosticMessage($"Background: {mode}, locked by policy: {locked}, activated: {activated?.ToString() ?? "unknown"}");
    }

    [Fact]
    public void UPD1_Authenticode_SignedRuntimeFile_IsAccepted_OnlyForItsPublisher()
    {
        // Pliki środowiska .NET mają osadzony podpis Microsoftu (nazwa podpisującego zależy od certyfikatu, np. „.NET”).
        var signed = typeof(object).Assembly.Location;
        Assert.SkipWhen(string.IsNullOrEmpty(signed) || !File.Exists(signed), "Runtime file not found.");
#pragma warning disable SYSLIB0057 // Tylko odczyt nazwy podpisującego do porównania.
        using var certificate = new System.Security.Cryptography.X509Certificates.X509Certificate2(
            System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(signed));
#pragma warning restore SYSLIB0057
        var publisher = certificate.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, forIssuer: false);
        TestContext.Current.SendDiagnosticMessage($"Runtime signed by '{publisher}', issued by '{certificate.Issuer}'.");
        Assert.Contains("Microsoft", certificate.Issuer, StringComparison.Ordinal);

        Assert.Null(new AuthenticodeVerifier(publisher).Verify(signed));
        var wrong = new AuthenticodeVerifier(AuthenticodeVerifier.SignPathPublisher).Verify(signed);
        Assert.NotNull(wrong);
        Assert.Contains($"signed by '{publisher}'", wrong, StringComparison.Ordinal);
    }

    [Fact]
    public void UPD1_Authenticode_UnsignedFile_IsRejected()
    {
        var unsigned = _files.Path("unsigned.exe");
        File.WriteAllBytes(unsigned, [0x4D, 0x5A, 0x90, 0x00, 1, 2, 3, 4]);

        Assert.NotNull(new AuthenticodeVerifier(AuthenticodeVerifier.SignPathPublisher).Verify(unsigned));
    }

    [Fact]
    public void OFF4_ToastXml_IsWellFormed_Escaped_AndButtonsCarryLinks()
    {
        var content = new NotificationContent(
            "Title <&> \"x\"",
            "Body & more",
            [("Open", NotificationAction.Settings), ("Don't remind", NotificationAction.Dismiss)],
            NotificationAction.Diagnostics,
            ToolTipIcon.Info);

        var xml = NotificationPresenter.BuildToastXml(content, "offline", Token);

        var toast = XDocument.Parse(xml).Root!;
        Assert.Equal("protocol", (string?)toast.Attribute("activationType"));
        Assert.True(NotificationLinks.TryParse((string?)toast.Attribute("launch"), Token, out var click, out _));
        Assert.Equal(NotificationAction.Diagnostics, click);
        Assert.Equal(["Title <&> \"x\"", "Body & more"], toast.Descendants("text").Select(t => t.Value));
        var actions = toast.Descendants("action").ToList();
        Assert.Equal(2, actions.Count);
        Assert.True(NotificationLinks.TryParse((string?)actions[1].Attribute("arguments"), Token, out var action, out var key));
        Assert.Equal(NotificationAction.Dismiss, action);
        Assert.Equal("offline", key);
        Assert.All(actions, a => Assert.Equal("protocol", (string?)a.Attribute("activationType")));
    }

    [Fact]
    public void OFF4_ToastXml_WithoutButtons_HasNoActions()
    {
        var content = new NotificationContent("T", "B", [], NotificationAction.Diagnostics, ToolTipIcon.Info);

        Assert.Empty(XDocument.Parse(NotificationPresenter.BuildToastXml(content, null, Token)).Descendants("actions"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public void OFF4_EveryAlertKind_HasFilledText_InBothLanguages(string language)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            foreach (var kind in Enum.GetValues<AlertKind>())
            {
                var alert = new Alert(kind, "key") { Days = 8, CachedPhotos = 120, Detail = "2", Conflict = WallpaperConflict.Spotlight };
                foreach (var (canInstall, activated) in new[] { (true, (bool?)true), (false, (bool?)false) })
                {
                    var content = NotificationPresenter.Describe(alert, canInstall, activated);
                    Assert.False(string.IsNullOrWhiteSpace(content.Title), $"{kind} title");
                    Assert.False(string.IsNullOrWhiteSpace(content.Body), $"{kind} body");
                    Assert.DoesNotContain("{0}", content.Body, StringComparison.Ordinal);
                    Assert.All(content.Buttons, b => Assert.False(string.IsNullOrWhiteSpace(b.Label)));
                    XDocument.Parse(NotificationPresenter.BuildToastXml(content, alert.Key, Token));
                }
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public void UPD1_UpdateAlert_PortableCopy_OffersDownloadPage()
    {
        var alert = new Alert(AlertKind.UpdateAvailable, "update:9.9.9") { Detail = "9.9.9" };

        Assert.Equal(NotificationAction.Install, NotificationPresenter.Describe(alert, canInstallUpdates: true, null).ClickAction);
        var portable = NotificationPresenter.Describe(alert, canInstallUpdates: false, null);
        Assert.Equal(NotificationAction.ReleasePage, portable.ClickAction);
        Assert.Equal(NotificationAction.ReleasePage, Assert.Single(portable.Buttons).Action);
    }

    [Fact]
    public void OFF4_Protocol_IsRegistered_OnlyWhenDifferent()
    {
        var path = $@"Software\ImmichWindowsWallpaperTests\{Guid.NewGuid():N}";
        try
        {
            using var classes = Registry.CurrentUser.CreateSubKey(path, writable: true);

            Assert.True(AppIdentity.RegisterProtocol(classes, @"C:\Apps\Immich Wallpaper.exe", NullLog.Instance));
            Assert.False(AppIdentity.RegisterProtocol(classes, @"C:\Apps\Immich Wallpaper.exe", NullLog.Instance));
            Assert.True(AppIdentity.RegisterProtocol(classes, @"D:\Moved\Immich Wallpaper.exe", NullLog.Instance));

            using var scheme = classes.OpenSubKey(NotificationLinks.Scheme);
            Assert.NotNull(scheme);
            Assert.Equal(string.Empty, scheme.GetValue("URL Protocol"));
            using var command = classes.OpenSubKey(NotificationLinks.Scheme + @"\shell\open\command");
            Assert.Equal("\"D:\\Moved\\Immich Wallpaper.exe\" \"%1\"", command?.GetValue(null));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void OFF4_Toast_IsAcceptedByWindows()
    {
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable(AllowNotificationsVariable) == "1",
            $"Shows a real Windows notification; set {AllowNotificationsVariable}=1 to run (CI does).");

        // Aplikacja bez pakietu: identyfikator zarejestrowany w HKCU (wersja zainstalowana używa skrótu w menu Start).
        const string Aumid = "BBarbuz.ImmichWindowsWallpaper.Tests";
        var keyPath = $@"Software\Classes\AppUserModelId\{Aumid}";
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(keyPath, writable: true))
            {
                key.SetValue("DisplayName", "ImmichWindowsWallpaper tests");
            }

            var content = new NotificationContent("Test", "Notification from the adapter tests.", [("Open", NotificationAction.Settings)], NotificationAction.Diagnostics, ToolTipIcon.Info);
            var setting = ToastInterop.Show(Aumid, NotificationPresenter.BuildToastXml(content, "test", Token));

            TestContext.Current.SendDiagnosticMessage($"Notification setting: {setting}");
            Assert.InRange(setting, 0, 4);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(keyPath, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void OFF1_OfflineIcon_HasTrayIconSize_AndDiffersFromNormal()
    {
        using var normal = AppIcon.GetSmall();
        using var offline = AppIcon.GetSmallOffline();
        using var a = normal.ToBitmap();
        using var b = offline.ToBitmap();

        Assert.Equal(SystemInformation.SmallIconSize, offline.Size);
        var diameter = Math.Max(6, b.Width / 2);
        var center = new Point(b.Width - (diameter / 2) - 1, b.Height - (diameter / 2) - 1);
        Assert.Equal(Color.FromArgb(128, 128, 128).ToArgb(), b.GetPixel(center.X, center.Y).ToArgb());
        Assert.NotEqual(a.GetPixel(center.X, center.Y).ToArgb(), b.GetPixel(center.X, center.Y).ToArgb());
    }
}
