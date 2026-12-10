using System.Globalization;
using System.Text;
using ImmichWindowsWallpaper.Core.Engine;
using ImmichWindowsWallpaper.Core.Immich;
using ImmichWindowsWallpaper.Core.Network;
using ImmichWindowsWallpaper.Core.Settings;

namespace ImmichWindowsWallpaper.Core.Diagnostics;

/// <summary>Dane okna diagnostyki (OFF-3).</summary>
public sealed record DiagnosticsInfo(
    string AppVersion,
    string OperatingSystem,
    ImmichServerVersion? ServerVersion,
    NetworkSnapshot Network,
    bool IsMetered,
    ConnectionStatus Connection,
    EngineStatus Engine,
    AppSettings Settings,
    DateTimeOffset NowUtc)
{
    /// <summary>UPD-1: nowsza wersja znaleziona na GitHubie (null = brak albo nie sprawdzano).</summary>
    public string? AvailableUpdate { get; init; }

    /// <summary>WP-9: Windows nieaktywowany blokuje zmianę tapety (null = nie sprawdzano).</summary>
    public bool? WindowsActivated { get; init; }
}

/// <summary>
/// OFF-3: tekst diagnostyki do okna, schowka i eksportu logów. Bez kluczy i tokenów: pokazuje tylko adresy, nazwy
/// i liczby. Tekst jest po angielsku, bo trafia do zgłoszeń błędów.
/// </summary>
public static class DiagnosticsReport
{
    public static string Build(DiagnosticsInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        var c = CultureInfo.InvariantCulture;
        var s = info.Settings;
        var b = new StringBuilder();
        b.AppendLine(c, $"{AppInfo.ProductName} {info.AppVersion}");
        b.AppendLine(c, $"Windows: {info.OperatingSystem}");
        b.AppendLine(c, $"Report time: {Format(info.NowUtc)}");
        b.AppendLine();

        b.AppendLine(c, $"Immich server: {(info.ServerVersion is { } v ? v.ToString() : "unknown")}");
        b.AppendLine(c, $"Connection: {info.Connection.State}{(info.Connection.Address is { } a ? " via " + a.Name : string.Empty)}");
        b.AppendLine(c, $"Network: {info.Network}{(info.IsMetered ? " (metered)" : string.Empty)}");
        b.AppendLine(c, $"Server addresses ({s.ServerAddresses.Count}):");
        foreach (var address in s.ServerAddresses)
        {
            var networks = address.Networks.Count == 0 ? "any network" : string.Join(", ", address.Networks);
            b.AppendLine(c, $"  - {address.Name} <{address.Url}> [{networks}]");
        }

        if (info.Connection.LastSelection is { } selection)
        {
            b.AppendLine(c, $"Last address check: {Format(selection.CheckedUtc)} ({selection.Reason}), network {selection.Network}");
            foreach (var probe in selection.Probes)
            {
                var error = probe.Error is null ? string.Empty : " – " + probe.Error;
                b.AppendLine(c, $"  - {probe.Address.Name}: {probe.Result}, {probe.Elapsed.TotalMilliseconds:0} ms{error}");
            }
        }

        b.AppendLine();
        var e = info.Engine;
        b.AppendLine(c, $"Last successful sync: {(e.LastSuccessfulSyncUtc is { } sync ? Format(sync) : "never")}{(e.SyncInProgress ? " (sync in progress)" : string.Empty)}");
        b.AppendLine(c, $"Last server contact: {(e.LastServerContactUtc is { } contact ? Format(contact) : "never")}");
        if (e.Health.Problem != Sources.SourceProblem.None)
        {
            var since = e.Health.ProblemSinceUtc is { } problemSince ? " since " + Format(problemSince) : string.Empty;
            var detail = string.IsNullOrEmpty(e.Health.Detail) ? string.Empty : " (" + e.Health.Detail + ")";
            b.AppendLine(c, $"Server problem: {e.Health.Problem}{detail}{since}, rejected key count: {e.Health.ConsecutiveAuthFailures}");
        }

        if (e.Health.UnavailableCollections.Count > 0)
        {
            b.AppendLine(c, $"Unavailable albums: {string.Join(", ", e.Health.UnavailableCollections)}");
        }

        b.AppendLine(c, $"Photos in cache: {e.CachedPhotos} (limit {s.CacheMaxPhotos} photos / {s.CacheMaxBytes / (1024 * 1024)} MB)");
        b.AppendLine(c, $"Current photo: {e.CurrentPhotoId ?? "none"}");
        b.AppendLine(c, $"Paused: {(e.IsPaused ? e.Pause.Kind.ToString() : "no")}");
        if (e.Conflict != Wallpaper.WallpaperConflict.None || e.ConflictPaused)
        {
            b.AppendLine(c, $"Wallpaper conflict: {e.Conflict}{(e.ConflictPaused ? " (rotation paused by Windows settings)" : string.Empty)}");
        }

        if (info.WindowsActivated == false)
        {
            b.AppendLine("Windows activation: not activated (Windows may block wallpaper changes)");
        }
        b.AppendLine(c, $"Albums: {s.AlbumIds.Count}, favorites: {(s.IncludeFavorites ? "yes" : "no")}, skipped photos: {s.ExcludedPhotoIds.Count}");
        b.AppendLine(c, $"Interval: {s.IntervalMinutes} min, fit: {s.Fit}, quality: {s.DownloadQuality}, skip on metered: {s.SkipDownloadsOnMeteredConnection}");
        b.AppendLine(c, $"API key saved: {(string.IsNullOrEmpty(s.ProtectedApiKey) ? "no" : "yes")}");
        var notify = s.OfflineNotifyDays > 0 ? $"after {s.OfflineNotifyDays} days" : "off";
        b.AppendLine(c, $"Offline notification: {notify}, update check: {(s.CheckForUpdates ? "on" : "off")}{(info.AvailableUpdate is { } update ? ", available: " + update : string.Empty)}");
        return b.ToString();
    }

    private static string Format(DateTimeOffset utc) => utc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture);
}
