using ImmichWindowsWallpaper.Core;

namespace ImmichWindowsWallpaper;

internal static class Program
{
    /// <summary>Argument dla CI: sprawdza, że opublikowany plik .exe startuje, i kończy działanie.</summary>
    private const string SmokeTestArgument = "--smoke-test";

    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        if (args.Contains(SmokeTestArgument, StringComparer.OrdinalIgnoreCase))
        {
            using var context = new TrayApplicationContext(showIcon: false);
            return string.IsNullOrEmpty(AppInfo.Version) ? 1 : 0;
        }

        Application.Run(new TrayApplicationContext(showIcon: true));
        return 0;
    }
}
