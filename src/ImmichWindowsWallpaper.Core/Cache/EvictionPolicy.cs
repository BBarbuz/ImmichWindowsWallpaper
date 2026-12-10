namespace ImmichWindowsWallpaper.Core.Cache;

/// <summary>
/// CACHE-5: wybór zdjęć do usunięcia po przekroczeniu limitów (CACHE-2).
/// Bez kontaktu ze źródłem nic nie jest usuwane, bieżąca tapeta nigdy, a w pierwszej kolejności
/// znikają zdjęcia już pokazane w bieżącym cyklu, żeby zachować zapas niepokazanych (CACHE-3).
/// </summary>
public static class EvictionPolicy
{
    public static IReadOnlyList<string> Select(
        IReadOnlyCollection<CacheEntry> entries,
        CacheLimits limits,
        IReadOnlySet<string> protectedIds,
        IReadOnlySet<string> shownInCycle,
        bool sourceReachable)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(protectedIds);
        ArgumentNullException.ThrowIfNull(shownInCycle);

        if (!sourceReachable)
        {
            return [];
        }

        var count = entries.Count;
        var bytes = entries.Sum(e => e.SizeBytes);
        if (count <= limits.MaxPhotos && bytes <= limits.MaxBytes)
        {
            return [];
        }

        var candidates = entries
            .Where(e => !protectedIds.Contains(e.Id))
            .OrderBy(e => e.RemovedFromSource ? 0 : shownInCycle.Contains(e.Id) ? 1 : 2)
            .ThenBy(e => e.AddedUtc)
            .ThenBy(e => e.Id, StringComparer.Ordinal);

        var selected = new List<string>();
        foreach (var entry in candidates)
        {
            if (count <= limits.MaxPhotos && bytes <= limits.MaxBytes)
            {
                break;
            }

            selected.Add(entry.Id);
            count--;
            bytes -= entry.SizeBytes;
        }

        return selected;
    }
}
