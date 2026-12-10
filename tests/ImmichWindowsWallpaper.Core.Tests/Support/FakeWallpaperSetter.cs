using ImmichWindowsWallpaper.Core.State;
using ImmichWindowsWallpaper.Core.Wallpaper;

namespace ImmichWindowsWallpaper.Core.Tests.Support;

public sealed class FakeWallpaperSetter : IWallpaperSetter
{
    private readonly Lock _gate = new();
    private readonly List<WallpaperRequest> _requests = [];

    public bool Fail { get; set; }

    /// <summary>WP-9: Windows „przyjmuje” polecenie, ale tapeta się nie zmienia.</summary>
    public bool NotApplied { get; set; }

    public OriginalWallpaper? Original { get; set; } = new() { SourcePath = @"C:\Windows\Web\Wallpaper\Windows\img0.jpg" };

    public int CaptureCalls { get; private set; }

    public IReadOnlyList<WallpaperRequest> Requests
    {
        get
        {
            lock (_gate)
            {
                return [.. _requests];
            }
        }
    }

    public IReadOnlyList<string> SetPhotoIds => [.. Requests.Select(r => Path.GetFileNameWithoutExtension(r.ImagePath))];

    public void SetWallpaper(WallpaperRequest request)
    {
        if (Fail)
        {
            throw new InvalidOperationException("Simulated failure.");
        }

        if (NotApplied)
        {
            throw new WallpaperNotAppliedException("Simulated: wallpaper unchanged after setting it.");
        }

        lock (_gate)
        {
            _requests.Add(request);
        }
    }

    public List<OriginalWallpaper> Restored { get; } = [];

    public void RestoreOriginal(OriginalWallpaper original)
    {
        if (Fail)
        {
            throw new InvalidOperationException("Simulated failure.");
        }

        lock (_gate)
        {
            Restored.Add(original);
        }
    }

    public OriginalWallpaper? CaptureCurrent(string backupDirectory, DateTimeOffset nowUtc)
    {
        CaptureCalls++;
        return Original is null ? null : Original with { CapturedUtc = nowUtc };
    }
}
