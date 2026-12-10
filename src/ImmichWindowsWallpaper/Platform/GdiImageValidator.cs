using System.Drawing;
using System.Runtime.InteropServices;
using ImmichWindowsWallpaper.Core.Cache;

namespace ImmichWindowsWallpaper.Platform;

/// <summary>CACHE-4: sprawdza dekodowanie obrazu dekoderem wbudowanym w Windows (GDI+), bez dodatkowych bibliotek.</summary>
internal sealed class GdiImageValidator : IImageValidator
{
    public bool CanDecode(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var image = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
            return image.Width > 0 && image.Height > 0;
        }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or OutOfMemoryException or IOException)
        {
            // GDI+ zgłasza uszkodzony obraz jako ArgumentException albo (historycznie) OutOfMemoryException.
            return false;
        }
    }
}
