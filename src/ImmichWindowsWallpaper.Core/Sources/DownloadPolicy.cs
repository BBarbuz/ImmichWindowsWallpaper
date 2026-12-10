using System.Globalization;
using ImmichWindowsWallpaper.Core.Network;

namespace ImmichWindowsWallpaper.Core.Sources;

/// <param name="OnBattery">Komputer działa na baterii.</param>
/// <param name="Level">Poziom naładowania 0–1; ujemny, gdy nieznany.</param>
public readonly record struct BatteryStatus(bool OnBattery, float Level);

/// <summary>
/// DL-4, NET-7: nowe zdjęcia nie są pobierane na baterii poniżej 20% ani na połączeniu taryfowym
/// (jeśli opcja jest włączona). Rotacja z bufora działa dalej.
/// </summary>
public sealed class DownloadPolicy(Func<BatteryStatus?> battery, INetworkInfo? network, Func<bool> skipOnMetered) : IDownloadConditions
{
    public const float MinimumBatteryLevel = 0.20f;

    private readonly Func<BatteryStatus?> _battery = battery ?? throw new ArgumentNullException(nameof(battery));
    private readonly Func<bool> _skipOnMetered = skipOnMetered ?? throw new ArgumentNullException(nameof(skipOnMetered));

    public string? GetBlockingReason()
    {
        if (_battery() is { OnBattery: true, Level: >= 0 and < MinimumBatteryLevel } status)
        {
            return string.Create(CultureInfo.InvariantCulture, $"on battery at {status.Level:P0}");
        }

        return network is not null && _skipOnMetered() && IsMetered(network) ? "metered connection" : null;
    }

    private static bool IsMetered(INetworkInfo network)
    {
        try
        {
            return network.IsMetered();
        }
#pragma warning disable CA1031 // Nieznany koszt połączenia nie blokuje pobierania.
        catch (Exception)
#pragma warning restore CA1031
        {
            return false;
        }
    }
}
