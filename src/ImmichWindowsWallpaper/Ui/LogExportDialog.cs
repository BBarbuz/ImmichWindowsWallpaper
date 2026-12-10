using System.Runtime.InteropServices;
using ImmichWindowsWallpaper.Core.Diagnostics;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Resources;

namespace ImmichWindowsWallpaper.Ui;

/// <summary>„Eksportuj logi”: ZIP z logami, diagnostyką i ustawieniami bez klucza, w miejscu wybranym przez użytkownika.</summary>
internal static class LogExportDialog
{
    public static async void Run(IWin32Window owner, AppHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        using var dialog = new SaveFileDialog
        {
            Title = Strings.AdvancedExportLogs,
            Filter = Strings.LogExportFilter,
            FileName = LogExport.DefaultFileName(DateTimeOffset.Now),
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            OverwritePrompt = true,
        };

        if (dialog.ShowDialog(owner) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var path = dialog.FileName;
            var info = await DiagnosticsSnapshot.TakeAsync(host, serverVersion: null).ConfigureAwait(true);
            await Task.Run(() => LogExport.CreateZip(host.Paths.LogsDirectory, DiagnosticsReport.Build(info), host.Settings, host.Masker, path)).ConfigureAwait(true);
            host.Log.Info("Logs exported.");
            MessageBox.Show(owner, Strings.Format(Strings.LogExportDone, dialog.FileName), Strings.AdvancedExportLogs, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            host.Log.Error("Exporting logs failed.", ex);
            MessageBox.Show(owner, Strings.Format(Strings.LogExportFailed, ex.Message), Strings.AdvancedExportLogs, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

/// <summary>Zbiera dane do raportu diagnostyki z działającej aplikacji.</summary>
internal static class DiagnosticsSnapshot
{
    /// <summary>Odczyt sieci (COM) idzie w tle, żeby nie blokować okna.</summary>
    public static async Task<DiagnosticsInfo> TakeAsync(AppHost host, Core.Immich.ImmichServerVersion? serverVersion)
    {
        ArgumentNullException.ThrowIfNull(host);
        var engine = host.Engine.Status;
        var (network, metered, activated) = await Task.Run(() => (
            host.Network.GetCurrent(),
            host.Network.IsMetered(),
            engine.Conflict == Core.Wallpaper.WallpaperConflict.NotApplied ? Platform.WindowsActivation.IsActivated() : (bool?)null)).ConfigureAwait(true);
        return new DiagnosticsInfo(
            Core.AppInfo.Version,
            $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})",
            serverVersion,
            network,
            metered,
            host.Router.Status,
            engine,
            host.Settings,
            DateTimeOffset.UtcNow)
        {
            AvailableUpdate = host.Settings.CheckForUpdates ? host.Updates.AvailableVersion : null,
            WindowsActivated = activated,
        };
    }
}
