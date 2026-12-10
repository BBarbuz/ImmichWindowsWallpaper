namespace ImmichWindowsWallpaper.Core.Cache;

/// <summary>Jedno zdjęcie w buforze.</summary>
public sealed record CacheEntry
{
    public required string Id { get; init; }

    public required string FileName { get; init; }

    public long SizeBytes { get; init; }

    public DateTimeOffset AddedUtc { get; init; }

    /// <summary>
    /// ALB-4: zdjęcie zniknęło ze źródła, ale jest teraz tapetą, więc plik zostaje do najbliższej zmiany (CACHE-5).
    /// Nie bierze udziału w rotacji.
    /// </summary>
    public bool RemovedFromSource { get; init; }
}

/// <summary>Plik <c>index.json</c> bufora. Zawsze da się go odbudować z samych plików zdjęć (CACHE-4).</summary>
public sealed class CacheIndex
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

#pragma warning disable CA2227 // Kolekcja jest serializowana do JSON.
    public List<CacheEntry> Entries { get; set; } = [];
#pragma warning restore CA2227
}

/// <summary>CACHE-2 i CACHE-3: limity bufora.</summary>
public sealed record CacheLimits(int MaxPhotos, long MaxBytes, int MinUnshown = CacheLimits.DefaultMinUnshown)
{
    /// <summary>CACHE-3: tyle zdjęć niepokazanych w bieżącym cyklu aplikacja stara się mieć zawsze.</summary>
    public const int DefaultMinUnshown = 30;

    /// <summary>Przy małym buforze zapas to najwyżej połowa limitu, żeby każda synchronizacja nie wymieniała całego bufora.</summary>
    public int EffectiveMinUnshown => Math.Min(MinUnshown, MaxPhotos / 2);
}
