using System.Drawing;
using System.Drawing.Imaging;

namespace ImmichWindowsWallpaper.Tests;

internal sealed class TestFiles : IDisposable
{
    public TestFiles()
    {
        Directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "iww-win-tests", Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Directory);
    }

    public string Directory { get; }

    public string Path(string name) => System.IO.Path.Combine(Directory, name);

    /// <summary>Prawdziwy obraz zapisany przez GDI+.</summary>
    public string CreateImage(string name, ImageFormat format, Color color, int width = 64, int height = 48)
    {
        var path = Path(name);
        using var bitmap = new Bitmap(width, height);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(color);
        }

        bitmap.Save(path, format);
        return path;
    }

    public void Dispose()
    {
        try
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
