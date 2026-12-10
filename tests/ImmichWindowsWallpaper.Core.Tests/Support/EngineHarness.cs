using ImmichWindowsWallpaper.Core.Cache;
using ImmichWindowsWallpaper.Core.Engine;
using ImmichWindowsWallpaper.Core.Settings;
using ImmichWindowsWallpaper.Core.Sources;
using ImmichWindowsWallpaper.Core.Wallpaper;
using Microsoft.Extensions.Time.Testing;

namespace ImmichWindowsWallpaper.Core.Tests.Support;

/// <summary>Silnik na udawanym zegarze z buforem i stanem w folderze tymczasowym; pozwala symulować restart.</summary>
public sealed class EngineHarness : IAsyncDisposable
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);

    private readonly TempDirectory _dir = new();
    private int _seed = 1;

    public EngineHarness()
    {
        Directory.CreateDirectory(SourceFolder);
    }

    public FakeTimeProvider Time { get; set; } = new(T0);

    public FakeWallpaperSetter Setter { get; } = new();

    public ListLog Log { get; } = new();

    public AppSettings Settings { get; set; } = new();

    public bool UseSource { get; set; }

    /// <summary>Źródło zamiast lokalnego folderu (gdy ustawione, <see cref="UseSource"/> nie ma znaczenia).</summary>
    public IPhotoSource? Source { get; set; }

    public IDownloadConditions? DownloadConditions { get; set; }

    public IWallpaperEnvironment? Environment { get; set; }

    public string AlertsFile => _dir.Combine("alerts.json");

    public WallpaperEngine? Engine { get; private set; }

    public PhotoCache? Cache { get; private set; }

    public string CacheFolder => _dir.Combine("cache");

    public string StateFile => _dir.Combine("state.json");

    public string SourceFolder => _dir.Combine("source");

    public int Changes => Setter.Requests.Count;

    public async Task SeedCacheAsync(int count)
    {
        var cache = PhotoCache.Open(CacheFolder, HeaderOnlyImageValidator.Instance, Time, Log);
        for (var i = 0; i < count; i++)
        {
            await cache.AddAsync($"photo-{i:D3}", TestImages.Writer(TestImages.Jpeg(i)), null, CancellationToken.None);
        }
    }

    public void AddSourcePhotos(int count, string prefix = "img")
    {
        for (var i = 0; i < count; i++)
        {
            File.WriteAllBytes(Path.Combine(SourceFolder, $"{prefix}{i:D3}.jpg"), TestImages.Jpeg(Interlocked.Increment(ref _seed)));
        }
    }

    public async Task<WallpaperEngine> StartAsync()
    {
        Cache = PhotoCache.Open(CacheFolder, HeaderOnlyImageValidator.Instance, Time, Log);
        Engine = new WallpaperEngine(
            Settings,
            Cache,
            StateFile,
            _dir.Combine("original"),
            Setter,
            Source ?? (UseSource ? new LocalFolderPhotoSource(SourceFolder) : null),
            Time,
            new Random(Interlocked.Increment(ref _seed)),
            Log,
            DownloadConditions,
            Environment);

        await Engine.StartAsync();
        await Engine.WhenIdleAsync();
        return Engine;
    }

    public async Task StopAsync()
    {
        if (Engine is not null)
        {
            await Engine.DisposeAsync();
            Engine = null;
        }
    }

    public async Task RestartAsync()
    {
        await StopAsync();
        await StartAsync();
    }

    /// <summary>Upływ czasu. Timer jednorazowy zadziała raz, jak po wybudzeniu z uśpienia.</summary>
    public async Task AdvanceAsync(TimeSpan delta)
    {
        Time.Advance(delta);
        await IdleAsync();
    }

    public async Task IdleAsync()
    {
        if (Engine is not null)
        {
            await Engine.WhenIdleAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _dir.Dispose();
    }
}
