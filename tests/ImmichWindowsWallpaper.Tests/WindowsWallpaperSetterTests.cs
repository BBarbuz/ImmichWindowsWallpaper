using System.Drawing;
using System.Drawing.Imaging;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Wallpaper;
using ImmichWindowsWallpaper.Platform;

namespace ImmichWindowsWallpaper.Tests;

public sealed class WindowsWallpaperSetterTests : IDisposable
{
    /// <summary>
    /// Test zmieniający tapetę uruchamia się tylko z tą zmienną (w CI), żeby lokalne `dotnet test` nie zmieniało tapety programisty.
    /// </summary>
    private const string AllowWallpaperChangeVariable = "IWW_TEST_ALLOW_WALLPAPER_CHANGE";

    private readonly TestFiles _files = new();

    public void Dispose() => _files.Dispose();

    [Theory]
    [InlineData(WallpaperFit.Fill, 4, "10")]
    [InlineData(WallpaperFit.Fit, 3, "6")]
    [InlineData(WallpaperFit.Stretch, 2, "2")]
    [InlineData(WallpaperFit.Center, 0, "0")]
    [InlineData(WallpaperFit.Span, 5, "22")]
    public void WP5_FitModes_MapToWindowsValues(WallpaperFit fit, int position, string registryStyle)
    {
        Assert.Equal((DesktopWallpaperPosition)position, WindowsWallpaperSetter.ToPosition(fit));
        Assert.Equal(registryStyle, WindowsWallpaperSetter.ToRegistryStyle(WindowsWallpaperSetter.ToPosition(fit)));
    }

    [Fact]
    public void WP10_CaptureCurrent_DoesNotThrow_AndDoesNotChangeWallpaper()
    {
        var setter = new WindowsWallpaperSetter(NullLog.Instance);

        var original = setter.CaptureCurrent(_files.Path("original"), DateTimeOffset.UtcNow);

        Assert.NotNull(original);
        if (original.BackupPath is not null)
        {
            Assert.True(File.Exists(original.BackupPath));
        }
    }

    [Fact]
    public void WP5_SetWallpaper_ChangesDesktopWallpaper()
    {
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable(AllowWallpaperChangeVariable) == "1",
            $"Changes the desktop wallpaper; set {AllowWallpaperChangeVariable}=1 to run (CI does).");

        var log = new RecordingLog();
        var setter = new WindowsWallpaperSetter(log);
        var image = _files.CreateImage("wallpaper.jpg", ImageFormat.Jpeg, Color.MediumPurple, 320, 200);

        setter.SetWallpaper(new WallpaperRequest(image, WallpaperFit.Fill, new RgbColor(10, 20, 30)));

        var current = setter.CaptureCurrent(_files.Path("after"), DateTimeOffset.UtcNow);
        TestContext.Current.SendDiagnosticMessage($"Wallpaper after change: {current?.SourcePath}; log: {string.Join(" | ", log.Messages)}");
        Assert.Equal(Path.GetFullPath(image), Path.GetFullPath(current!.SourcePath!), ignoreCase: true);
    }

    [Fact]
    public void WP10_RestoreOriginal_BringsBackWallpaperFromBeforeTheApp()
    {
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable(AllowWallpaperChangeVariable) == "1",
            $"Changes the desktop wallpaper; set {AllowWallpaperChangeVariable}=1 to run (CI does).");

        var setter = new WindowsWallpaperSetter(NullLog.Instance);
        var original = setter.CaptureCurrent(_files.Path("original"), DateTimeOffset.UtcNow)!;
        var image = _files.CreateImage("ours.jpg", ImageFormat.Jpeg, Color.OrangeRed, 320, 200);
        setter.SetWallpaper(new WallpaperRequest(image, WallpaperFit.Fit, new RgbColor(1, 2, 3)));

        setter.RestoreOriginal(original);

        var restored = setter.CaptureCurrent(_files.Path("restored"), DateTimeOffset.UtcNow);
        TestContext.Current.SendDiagnosticMessage($"Original: {original.SourcePath} / {original.BackupPath}; restored: {restored?.SourcePath}");
        Assert.NotEqual(Path.GetFullPath(image), Path.GetFullPath(restored?.SourcePath ?? "none"), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(original.Fit, restored?.Fit);
    }

    private sealed class RecordingLog : IAppLog
    {
        public List<string> Messages { get; } = [];

        public void Write(LogLevel level, string message, Exception? exception = null) =>
            Messages.Add($"{level}: {message} {exception?.Message}");
    }
}
