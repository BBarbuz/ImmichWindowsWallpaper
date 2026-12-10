namespace ImmichWindowsWallpaper.Platform;

internal static class DisplayInfo
{
    /// <summary>DL-1: szerokość najszerszego monitora w pikselach fizycznych (proces jest PerMonitorV2).</summary>
    public static int WidestMonitorPixels()
    {
        try
        {
            return Screen.AllScreens.Length == 0 ? 0 : Screen.AllScreens.Max(s => s.Bounds.Width);
        }
        catch (InvalidOperationException)
        {
            return 0;
        }
    }
}
