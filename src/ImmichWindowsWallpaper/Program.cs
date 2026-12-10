using ImmichWindowsWallpaper.Core;
using ImmichWindowsWallpaper.Core.Logging;
using ImmichWindowsWallpaper.Platform;
using ImmichWindowsWallpaper.Resources;

namespace ImmichWindowsWallpaper;

internal static class Program
{
    /// <summary>Argument dla CI: sprawdza, że opublikowany plik .exe startuje (WinForms, zasoby, menu), i kończy działanie.</summary>
    private const string SmokeTestArgument = "--smoke-test";

    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(10);

    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        ApplicationConfiguration.Initialize();

        if (args.Contains(SmokeTestArgument, StringComparer.OrdinalIgnoreCase))
        {
            using var context = new TrayApplicationContext(host: null);
            return string.IsNullOrEmpty(AppInfo.Version) || string.IsNullOrEmpty(Strings.TrayExit) ? 1 : 0;
        }

        using var instance = SingleInstance.Acquire();
        if (!instance.IsFirst)
        {
            // M4: druga kopia otworzy okno ustawień pierwszej.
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

        // NFR „Odporność”: nieobsłużony wyjątek jest logowany, a aplikacja działa dalej.
        Application.ThreadException += (_, e) => host.Log.Error("Unhandled UI exception.", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => host.Log.Error("Unhandled exception.", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            host.Log.Error("Unobserved task exception.", e.Exception);
            e.SetObserved();
        };

        using (var context = new TrayApplicationContext(host))
        {
            Application.Run(context);
        }

        if (!host.DisposeAsync().AsTask().Wait(ShutdownTimeout))
        {
            host.Log.Warn("Shutdown timed out.");
        }

        return 0;
    }
}
