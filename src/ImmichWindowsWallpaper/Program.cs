using ImmichWindowsWallpaper.Core;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Core.Notifications;
using ImmichWindowsWallpaper.Platform;
using ImmichWindowsWallpaper.Resources;

namespace ImmichWindowsWallpaper;

internal static class Program
{
    /// <summary>Argument dla CI: sprawdza, że opublikowany plik .exe startuje (WinForms, zasoby, menu), i kończy działanie.</summary>
    private const string SmokeTestArgument = "--smoke-test";

    /// <summary>Nowa kopia po „Uruchom ponownie teraz” czeka, aż poprzednia się zamknie.</summary>
    public const string RestartArgument = "--restart";

    /// <summary>DIST-3: instalator zamyka działającą kopię przed podmianą plików. Kod 0 = nic nie działa.</summary>
    private const string ExitArgument = "--exit";

    /// <summary>DIST-4: deinstalator zamyka aplikację i przywraca tapetę sprzed pierwszego uruchomienia.</summary>
    private const string UninstallArgument = "--uninstall";

    private static readonly TimeSpan ExitWait = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan RestartWait = TimeSpan.FromSeconds(15);

    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(10);

    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        ApplicationConfiguration.Initialize();

        // Ciemny albo jasny motyw zgodnie z ustawieniem Windows.
        Application.SetColorMode(SystemColorMode.System);

        if (args.Contains(SmokeTestArgument, StringComparer.OrdinalIgnoreCase))
        {
            using var context = new TrayApplicationContext(host: null);
            return string.IsNullOrEmpty(AppInfo.Version) || string.IsNullOrEmpty(Strings.TrayExit) ? 1 : 0;
        }

        if (args.Contains(ExitArgument, StringComparer.OrdinalIgnoreCase))
        {
            return CloseRunningInstance() ? 0 : 1;
        }

        if (args.Contains(UninstallArgument, StringComparer.OrdinalIgnoreCase))
        {
            return Uninstall();
        }

        AppIdentity.ApplyToProcess();

        // OFF-4: przycisk natywnego powiadomienia uruchamia aplikację z adresem immich-wallpaper:…
        var link = args.FirstOrDefault(a => a.StartsWith(NotificationLinks.Scheme + ":", StringComparison.OrdinalIgnoreCase));
        var restarting = args.Contains(RestartArgument, StringComparer.OrdinalIgnoreCase);
        using var instance = SingleInstance.Acquire(restarting ? RestartWait : TimeSpan.Zero);
        if (!instance.IsFirst)
        {
            // Druga kopia przekazuje polecenie pierwszej (domyślnie: pokaż ustawienia) i kończy działanie.
            InstanceChannel.Send(link is null ? InstanceChannel.ShowSettingsCommand : InstanceChannel.LinkCommandPrefix + link, TimeSpan.FromSeconds(3));
            return 0;
        }

        AppHost host;
        try
        {
            host = AppHost.Create();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(Strings.Format(Strings.StartupErrorMessage, ex.Message), AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }

        // PL/EN: język z ustawień (domyślnie język Windows).
        UiCulture.Apply(host.Settings.Language);

        // NFR „Odporność”: nieobsłużony wyjątek jest logowany, a aplikacja działa dalej.
        Application.ThreadException += (_, e) => host.Log.Error("Unhandled UI exception.", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => host.Log.Error("Unhandled exception.", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            host.Log.Error("Unobserved task exception.", e.Exception);
            e.SetObserved();
        };

        using (var context = new TrayApplicationContext(host, link))
        {
            Application.Run(context);
        }

        if (!host.DisposeAsync().AsTask().Wait(ShutdownTimeout))
        {
            host.Log.Warn("Shutdown timed out.");
        }

        return 0;
    }

    /// <summary>Prosi działającą kopię o zamknięcie i czeka, aż zwolni blokadę jednej instancji.</summary>
    /// <returns>true, gdy żadna kopia już nie działa.</returns>
    private static bool CloseRunningInstance()
    {
        using (var probe = SingleInstance.Acquire())
        {
            if (probe.IsFirst)
            {
                return true;
            }
        }

        if (!InstanceChannel.Send(InstanceChannel.ExitCommand, TimeSpan.FromSeconds(5)))
        {
            return false;
        }

        using var instance = SingleInstance.Acquire(ExitWait);
        return instance.IsFirst;
    }

    private static int Uninstall()
    {
        var closed = CloseRunningInstance();
        try
        {
            var paths = AppHost.ResolvePaths();
            if (!Directory.Exists(paths.DataDirectory))
            {
                return closed ? 0 : 1;
            }

            var log = new FileLog(paths.LogsDirectory, TimeProvider.System, new SecretMasker());
            log.Info($"Uninstalling {AppInfo.ProductName} {AppInfo.Version}; running copy closed: {closed}.");
            Core.Wallpaper.UninstallCleanup.RestoreOriginalWallpaper(paths, new WindowsWallpaperSetter(log), log);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Deinstalacja idzie dalej także wtedy, gdy nie da się zapisać logu.
        }

        return closed ? 0 : 1;
    }
}
