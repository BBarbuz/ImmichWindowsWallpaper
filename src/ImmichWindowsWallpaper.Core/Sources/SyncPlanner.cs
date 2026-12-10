using ImmichWindowsWallpaper.Core.Cache;

namespace ImmichWindowsWallpaper.Core.Sources;

/// <param name="ToDelete">ALB-4: zdjęcia usunięte ze źródła, do natychmiastowego skasowania.</param>
/// <param name="ToMarkRemoved">ALB-4: usunięte ze źródła, ale będące tapetą: znikają przy najbliższej zmianie (CACHE-5).</param>
/// <param name="ToAdd">Nowe zdjęcia do pobrania, w kolejności pobierania.</param>
public sealed record SyncPlan(IReadOnlyList<string> ToDelete, IReadOnlyList<string> ToMarkRemoved, IReadOnlyList<PhotoSourceItem> ToAdd);

/// <summary>
/// Plan synchronizacji bufora ze źródłem (różnica, ALB-3). Uzupełnia wolne miejsca w buforze, a gdy bufor jest pełny,
/// dobiera tyle nowych zdjęć, żeby zapas niepokazanych wynosił co najmniej <see cref="CacheLimits.EffectiveMinUnshown"/> (CACHE-3).
/// Nadmiar usuwa później <see cref="EvictionPolicy"/>.
/// </summary>
public static class SyncPlanner
{
    public static SyncPlan Plan(
        IReadOnlyCollection<PhotoSourceItem> sourceItems,
        IReadOnlyCollection<CacheEntry> cached,
        IReadOnlySet<string> unshownInCycle,
        string? currentPhotoId,
        CacheLimits limits,
        Random random)
    {
        ArgumentNullException.ThrowIfNull(sourceItems);
        ArgumentNullException.ThrowIfNull(cached);
        ArgumentNullException.ThrowIfNull(unshownInCycle);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(random);

        var sourceIds = sourceItems.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        var cachedIds = cached.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);

        var toDelete = new List<string>();
        var toMarkRemoved = new List<string>();
        foreach (var entry in cached)
        {
            if (sourceIds.Contains(entry.Id))
            {
                continue;
            }

            if (entry.Id == currentPhotoId)
            {
                if (!entry.RemovedFromSource)
                {
                    toMarkRemoved.Add(entry.Id);
                }
            }
            else
            {
                toDelete.Add(entry.Id);
            }
        }

        var remaining = cached.Count - toDelete.Count;
        var unshownRemaining = unshownInCycle.Count(id => cachedIds.Contains(id) && sourceIds.Contains(id));
        var freeSlots = Math.Max(0, limits.MaxPhotos - remaining);
        var refresh = Math.Max(0, limits.EffectiveMinUnshown - unshownRemaining);
        var wanted = Math.Max(freeSlots, refresh);

        var candidates = sourceItems
            .Where(i => !cachedIds.Contains(i.Id) && PhotoCache.IsValidId(i.Id))
            .DistinctBy(i => i.Id)
            .OrderBy(i => i.Id, StringComparer.Ordinal)
            .ToArray();
        random.Shuffle(candidates);

        return new SyncPlan(toDelete, toMarkRemoved, [.. candidates.Take(wanted)]);
    }
}
