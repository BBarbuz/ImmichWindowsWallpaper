namespace ImmichWindowsWallpaper.Core.Cache;

/// <summary>CACHE-4: sprawdza, czy pobrany plik da się zdekodować, zanim trafi do bufora.</summary>
public interface IImageValidator
{
    bool CanDecode(string path);
}

/// <summary>Walidator bez dekodowania: wystarcza nagłówek sprawdzony przez <see cref="ImageFormatSniffer"/>.</summary>
public sealed class HeaderOnlyImageValidator : IImageValidator
{
    public static HeaderOnlyImageValidator Instance { get; } = new();

    public bool CanDecode(string path) => true;
}
