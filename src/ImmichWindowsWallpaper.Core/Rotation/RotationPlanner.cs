using ImmichWindowsWallpaper.Core.State;

namespace ImmichWindowsWallpaper.Core.Rotation;

/// <summary>
/// WP-4: losowa kolejność bez powtórzeń, dopóki nie zostaną pokazane wszystkie zdjęcia z bufora.
/// Stan cyklu (<see cref="RotationState"/>) jest zapisywany na dysku, więc restart go nie zeruje.
/// </summary>
public static class RotationPlanner
{
    /// <summary>
    /// Uzgadnia cykl z bieżącą zawartością bufora: usuwa zdjęcia, których już nie ma, a nowe wstawia
    /// w losowe miejsca niepokazanej części cyklu.
    /// </summary>
    public static void Reconcile(RotationState state, IReadOnlyCollection<string> available, Random random)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(available);
        ArgumentNullException.ThrowIfNull(random);

        var availableSet = available as IReadOnlySet<string> ?? available.ToHashSet(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var position = Math.Clamp(state.Position, 0, state.Order.Count);
        var order = new List<string>(state.Order.Count);

        for (var i = 0; i < state.Order.Count; i++)
        {
            var id = state.Order[i];
            if (availableSet.Contains(id) && seen.Add(id))
            {
                order.Add(id);
            }
            else if (i < state.Position)
            {
                position--;
            }
        }

        foreach (var id in available.Where(id => !seen.Contains(id)).Order(StringComparer.Ordinal))
        {
            order.Insert(random.Next(position, order.Count + 1), id);
        }

        state.Order = order;
        state.Position = Math.Clamp(position, 0, order.Count);
    }

    /// <summary>Wybiera następne zdjęcie. Po zakończeniu cyklu losuje nowy, który nie zaczyna się od bieżącej tapety.</summary>
    public static string? Next(RotationState state, IReadOnlyCollection<string> available, string? currentId, Random random)
    {
        Reconcile(state, available, random);
        if (state.Order.Count == 0)
        {
            return null;
        }

        if (state.Position >= state.Order.Count)
        {
            var order = state.Order.Order(StringComparer.Ordinal).ToArray();
            random.Shuffle(order);
            if (order.Length > 1 && order[0] == currentId)
            {
                var swapWith = random.Next(1, order.Length);
                (order[0], order[swapWith]) = (order[swapWith], order[0]);
            }

            state.Order = [.. order];
            state.Position = 0;
            state.CycleNumber++;
        }

        return state.Order[state.Position++];
    }

    public static IReadOnlySet<string> Shown(RotationState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Order.Take(Math.Clamp(state.Position, 0, state.Order.Count)).ToHashSet(StringComparer.Ordinal);
    }

    public static IReadOnlySet<string> Unshown(RotationState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Order.Skip(Math.Clamp(state.Position, 0, state.Order.Count)).ToHashSet(StringComparer.Ordinal);
    }
}
