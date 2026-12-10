using System.Globalization;
using ImmichWindowsWallpaper.Core.Sources;

namespace ImmichWindowsWallpaper.Platform;

/// <summary>DL-4: pobieranie wstrzymane na baterii poniżej 20%. Połączenie taryfowe (NET-7) dochodzi w M3.</summary>
internal sealed class WindowsDownloadConditions : IDownloadConditions
{
    public const float MinimumBatteryLevel = 0.20f;

    public string? GetBlockingReason()
    {
        var power = SystemInformation.PowerStatus;
        var level = power.BatteryLifePercent;
        return power.PowerLineStatus == PowerLineStatus.Offline && level is >= 0 and < MinimumBatteryLevel
            ? string.Create(CultureInfo.InvariantCulture, $"on battery at {level:P0}")
            : null;
    }
}
