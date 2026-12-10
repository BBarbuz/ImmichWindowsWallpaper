using System.IO.Compression;
using ImmichWindowsWallpaper.Core.Diagnostics;
using ImmichWindowsWallpaper.Core.Engine;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.State;
using ImmichWindowsWallpaper.Core.Tests.Support;
using ImmichWindowsWallpaper.Core.Wallpaper;
using Microsoft.Extensions.Time.Testing;

namespace ImmichWindowsWallpaper.Core.Tests;

public sealed class DiagnosticsTests : IDisposable
{
    private const string Secret = "secret-api-key-value";
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void OFF3_Report_ListsProbedAddresses_NetworkAndLastSync()
    {
        var home = new ServerAddress("Dom", "http://192.168.1.10:2283/", [new NetworkFingerprint("Dom", "aa-bb-cc-dd-ee-ff")]);
        var internet = new ServerAddress("Internet", "https://photos.example.org/");
        var network = new NetworkSnapshot([new NetworkFingerprint("Dom", "aa-bb-cc-dd-ee-ff")]);
        var selection = new AddressSelection(
            internet,
            [new AddressProbe(home, ProbeResult.TimedOut, TimeSpan.FromSeconds(3), "timeout"), new AddressProbe(internet, ProbeResult.Answered, TimeSpan.FromMilliseconds(120))],
            network,
            Now.AddMinutes(-5),
            "network change");

        var report = DiagnosticsReport.Build(Info(
            new AppSettings { ServerAddresses = [home, internet], AlbumIds = ["a"], ProtectedApiKey = "ENCRYPTED" },
            new ConnectionStatus(ConnectionState.Connected, internet, selection)));

        Assert.Contains("Immich server: 3.4.2", report, StringComparison.Ordinal);
        Assert.Contains("Connection: Connected via Internet", report, StringComparison.Ordinal);
        Assert.Contains("Dom: TimedOut, 3000 ms – timeout", report, StringComparison.Ordinal);
        Assert.Contains("Internet: Answered, 120 ms", report, StringComparison.Ordinal);
        Assert.Contains("Last successful sync: 2026-12-10 11:00:00 UTC", report, StringComparison.Ordinal);
        Assert.Contains("Photos in cache: 42", report, StringComparison.Ordinal);
        Assert.Contains("API key saved: yes", report, StringComparison.Ordinal);
        Assert.DoesNotContain("ENCRYPTED", report, StringComparison.Ordinal);
    }

    [Fact]
    public void OFF3_Report_ShowsServerProblem_UnavailableAlbums_ConflictAndUpdate()
    {
        var engine = new EngineStatus(42, "photo", PauseState.None, false, Now.AddHours(-1), true, false)
        {
            LastServerContactUtc = Now.AddDays(-3),
            Health = new SourceHealth(SourceProblem.AuthRejected, null, 2, ["album-x"], Now.AddDays(-2)),
            Conflict = WallpaperConflict.Slideshow,
            ConflictPaused = true,
        };
        var info = Info(new AppSettings { OfflineNotifyDays = 5 }, new ConnectionStatus(ConnectionState.Connected, null, null)) with
        {
            Engine = engine,
            AvailableUpdate = "1.4.0",
            WindowsActivated = false,
        };

        var report = DiagnosticsReport.Build(info);

        Assert.Contains("Last server contact: 2026-12-07 12:00:00 UTC", report, StringComparison.Ordinal);
        Assert.Contains("Server problem: AuthRejected since 2026-12-08 12:00:00 UTC, rejected key count: 2", report, StringComparison.Ordinal);
        Assert.Contains("Unavailable albums: album-x", report, StringComparison.Ordinal);
        Assert.Contains("Wallpaper conflict: Slideshow (rotation paused by Windows settings)", report, StringComparison.Ordinal);
        Assert.Contains("Windows activation: not activated", report, StringComparison.Ordinal);
        Assert.Contains("Offline notification: after 5 days, update check: on, available: 1.4.0", report, StringComparison.Ordinal);
    }

    [Fact]
    public void OFF3_Report_Healthy_HasNoProblemLines()
    {
        var report = DiagnosticsReport.Build(Info(new AppSettings { OfflineNotifyDays = 0, CheckForUpdates = false }, new ConnectionStatus(ConnectionState.Connected, null, null)));

        Assert.DoesNotContain("Server problem", report, StringComparison.Ordinal);
        Assert.DoesNotContain("Wallpaper conflict", report, StringComparison.Ordinal);
        Assert.DoesNotContain("Windows activation", report, StringComparison.Ordinal);
        Assert.Contains("Offline notification: off, update check: off", report, StringComparison.Ordinal);
    }

    [Fact]
    public void LogExport_Zip_HasLogsReportAndSettings_WithoutKey_AndMasked()
    {
        var masker = new SecretMasker();
        masker.Register(Secret);
        var logs = _dir.Combine("logs");
        var log = new FileLog(logs, new FakeTimeProvider(Now), masker);
        log.Info("hello from the log");
        var zipPath = _dir.Combine("export.zip");

        // Log jest wciąż otwarty przez FileLog; eksport musi go przeczytać.
        LogExport.CreateZip(logs, $"report with {Secret}", new AppSettings { ProtectedApiKey = "ENCRYPTED-KEY", AlbumIds = ["album-1"] }, masker, zipPath);

        using var zip = ZipFile.OpenRead(zipPath);
        var names = zip.Entries.Select(e => e.FullName).ToList();
        Assert.Contains("diagnostics.txt", names);
        Assert.Contains("settings.json", names);
        Assert.Contains(names, n => n.StartsWith("logs/log-", StringComparison.Ordinal));
        var all = string.Concat(zip.Entries.Select(Read));
        Assert.Contains("hello from the log", all, StringComparison.Ordinal);
        Assert.Contains("album-1", all, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, all, StringComparison.Ordinal);
        Assert.DoesNotContain("ENCRYPTED-KEY", all, StringComparison.Ordinal);
        Assert.False(File.Exists(zipPath + ".tmp"));
    }

    [Fact]
    public void LogExport_NoLogsFolder_StillWritesReport()
    {
        var zipPath = _dir.Combine("export.zip");

        LogExport.CreateZip(_dir.Combine("missing"), "report", new AppSettings(), new SecretMasker(), zipPath);

        using var zip = ZipFile.OpenRead(zipPath);
        Assert.Equal(2, zip.Entries.Count);
    }

    [Fact]
    public void WP11_PhotoPage_IsServerPhotosRoute()
    {
        var id = "5a019023-5c3b-46f1-8806-518fcc13cc86";

        Assert.Equal($"https://photos.example.org/photos/{id}", ImmichConnector.GetPhotoPage(new Uri("https://photos.example.org"), id).AbsoluteUri);
        Assert.Equal($"https://example.org/immich/photos/{id}", ImmichConnector.GetPhotoPage(new Uri("https://example.org/immich"), id).AbsoluteUri);
        Assert.Throws<ArgumentException>(() => ImmichConnector.GetPhotoPage(new Uri("https://example.org"), "../admin"));
    }

    private static string Read(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    private static DiagnosticsInfo Info(AppSettings settings, ConnectionStatus connection) => new(
        "1.2.3",
        "Windows 11",
        new ImmichServerVersion(3, 4, 2),
        connection.LastSelection?.Network ?? NetworkSnapshot.None,
        IsMetered: false,
        connection,
        new EngineStatus(42, "photo", PauseState.None, false, Now.AddHours(-1), true, false),
        settings,
        Now);
}
