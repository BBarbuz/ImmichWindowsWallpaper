using ImmichWindowsWallpaper.Core.Sources;

namespace ImmichWindowsWallpaper.Platform;

/// <summary>DL-4: stan baterii z WinForms (GetSystemPowerStatus).</summary>
internal static class WindowsBattery
{
    public static BatteryStatus? Read()
    {
        var power = SystemInformation.PowerStatus;
        return new BatteryStatus(power.PowerLineStatus == PowerLineStatus.Offline, power.BatteryLifePercent);
    }
}
