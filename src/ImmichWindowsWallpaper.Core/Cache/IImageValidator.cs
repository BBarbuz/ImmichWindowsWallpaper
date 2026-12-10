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

/// <summary>DL-2: konwersja formatu innego niż JPEG/PNG (np. WebP) do JPEG. Na Windows przez wbudowany WIC.</summary>
public interface IImageConverter
{
    /// <summary>false, gdy formatu nie da się zdekodować; wtedy plik jest pomijany i logowany.</summary>
    bool TryConvertToJpeg(string sourcePath, string destinationPath);
}
