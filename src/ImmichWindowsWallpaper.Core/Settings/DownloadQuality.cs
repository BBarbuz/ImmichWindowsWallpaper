using ImmichWindowsWallpaper.Core.Immich;

namespace ImmichWindowsWallpaper.Core.Settings;

/// <summary>DL-1: jakość pobieranych zdjęć.</summary>
public enum DownloadQuality
{
    /// <summary>„Wysoka”, gdy któryś monitor ma szerokość powyżej 2560 px, w przeciwnym razie „Standardowa”.</summary>
    Auto,

    /// <summary>Podgląd serwera (ok. 1440 px).</summary>
    Standard,

    /// <summary>Pełny rozmiar, jeśli serwer go generuje; w przeciwnym razie podgląd.</summary>
    High,
}

public static class DownloadQualityResolver
{
    /// <summary>DL-1: próg szerokości monitora dla trybu automatycznego.</summary>
    public const int HighQualityMonitorWidth = 2560;

    public static ImmichImageSize Resolve(DownloadQuality quality, int widestMonitorPixels) => quality switch
    {
        DownloadQuality.High => ImmichImageSize.FullSize,
        DownloadQuality.Standard => ImmichImageSize.Preview,
        _ => widestMonitorPixels > HighQualityMonitorWidth ? ImmichImageSize.FullSize : ImmichImageSize.Preview,
    };
}
