using ImmichWindowsWallpaper.Core.Sources;

namespace ImmichWindowsWallpaper.Core.Tests.Support;

/// <summary>Źródło w pamięci: kontrola listy, błędów i równoległości pobrań.</summary>
public sealed class FakePhotoSource(string name = "Fake") : IPhotoSource
{
    private readonly Lock _gate = new();
    private int _active;

    public string Name => name;

    public List<string> Ids { get; } = [];

    public bool Unavailable { get; set; }

    /// <summary>Rodzaj problemu zgłaszany, gdy <see cref="Unavailable"/>.</summary>
    public SourceProblem Problem { get; set; } = SourceProblem.Unreachable;

    public string? ProblemDetail { get; set; }

    /// <summary>Albumy, których „serwer” już nie udostępnia.</summary>
    public List<string> MissingCollections { get; } = [];

    public IReadOnlyList<string> UnavailableCollections => [.. MissingCollections];

    /// <summary>Zdjęcia, których pobranie kończy się błędem pojedynczego zdjęcia.</summary>
    public HashSet<string> FailingIds { get; } = [];

    /// <summary>Po tylu udanych pobraniach źródło „znika” (np. brak sieci).</summary>
    public int? DisappearAfter { get; set; }

    public TimeSpan DownloadDelay { get; set; }

    public int MaxConcurrentDownloads { get; private set; }

    public int Downloads { get; private set; }

    public int ListCalls { get; private set; }

    public void Add(int count, string prefix)
    {
        for (var i = 0; i < count; i++)
        {
            Ids.Add($"{prefix}-{i:D3}");
        }
    }

    public Task<IReadOnlyList<PhotoSourceItem>> ListAsync(CancellationToken cancellationToken)
    {
        ListCalls++;
        if (Unavailable)
        {
            throw new PhotoSourceUnavailableException(Problem, "offline") { Detail = ProblemDetail };
        }

        return Task.FromResult<IReadOnlyList<PhotoSourceItem>>([.. Ids.Select(id => new PhotoSourceItem(id, null, id))]);
    }

    public async Task CopyToAsync(PhotoSourceItem item, Stream destination, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _active++;
            MaxConcurrentDownloads = Math.Max(MaxConcurrentDownloads, _active);
            if (DisappearAfter is { } limit && Downloads >= limit)
            {
                _active--;
                throw new PhotoSourceUnavailableException("server went away");
            }
        }

        try
        {
            if (DownloadDelay > TimeSpan.Zero)
            {
                await Task.Delay(DownloadDelay, cancellationToken);
            }

            if (FailingIds.Contains(item.Id))
            {
                throw new PhotoDownloadException("preview not ready");
            }

            await destination.WriteAsync(TestImages.Jpeg(item.Id.GetHashCode(StringComparison.Ordinal)), cancellationToken);
            lock (_gate)
            {
                Downloads++;
            }
        }
        finally
        {
            lock (_gate)
            {
                _active--;
            }
        }
    }
}
