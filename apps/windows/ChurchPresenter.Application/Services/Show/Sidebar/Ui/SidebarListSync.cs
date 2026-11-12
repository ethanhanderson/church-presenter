namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>What <see cref="SidebarListSync"/> changed. Tests use it to prove a refresh updated in place (LIB-075).</summary>
public readonly record struct SidebarSyncStats(int Inserted, int Removed, int Moved, int Updated);

/// <summary>
/// Updates a view-model collection in place from a new ordered list, matching entries by a stable key (LIB-075).
/// It never clears the collection, so selection, scroll position, and focus on unaffected rows survive.
/// </summary>
public static class SidebarListSync
{
    /// <summary>Makes <paramref name="target"/> match <paramref name="source"/> by key using insert, remove, and move.</summary>
    /// <remarks>
    /// Requires: keys are unique inside <paramref name="source"/> and inside <paramref name="target"/>.
    /// Ensures: after the call, target keys equal source keys in the same order.
    /// Ensures: a surviving entry keeps its instance; <paramref name="update"/> runs on it with the new item.
    /// </remarks>
    /// <param name="move">Optional in-place move (for example <c>ObservableCollection.Move</c>). Without it a move is remove plus insert.</param>
    public static SidebarSyncStats Sync<TView, TItem>(
        IList<TView> target,
        IReadOnlyList<TItem> source,
        Func<TItem, string> itemKey,
        Func<TView, string> viewKey,
        Func<TItem, int, TView> create,
        Action<TView, TItem, int> update,
        Action<int, int>? move = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(source);

        var wanted = new HashSet<string>(source.Select(itemKey), StringComparer.Ordinal);
        var removed = RemoveMissing(target, viewKey, wanted);
        int inserted = 0, moved = 0, updated = 0;

        for (var i = 0; i < source.Count; i++)
        {
            var key = itemKey(source[i]);
            if (i < target.Count && viewKey(target[i]) == key)
            {
                update(target[i], source[i], i);
                updated++;
                continue;
            }

            var found = IndexOfKey(target, viewKey, key, i + 1);
            if (found < 0)
            {
                target.Insert(i, create(source[i], i));
                inserted++;
                continue;
            }

            MoveItem(target, found, i, move);
            update(target[i], source[i], i);
            moved++;
        }

        return new SidebarSyncStats(inserted, removed, moved, updated);
    }

    private static int RemoveMissing<TView>(IList<TView> target, Func<TView, string> viewKey, HashSet<string> wanted)
    {
        var removed = 0;
        for (var i = target.Count - 1; i >= 0; i--)
        {
            if (wanted.Contains(viewKey(target[i])))
                continue;

            target.RemoveAt(i);
            removed++;
        }

        return removed;
    }

    private static int IndexOfKey<TView>(IList<TView> target, Func<TView, string> viewKey, string key, int from)
    {
        for (var i = from; i < target.Count; i++)
        {
            if (viewKey(target[i]) == key)
                return i;
        }

        return -1;
    }

    private static void MoveItem<TView>(IList<TView> target, int from, int to, Action<int, int>? move)
    {
        if (move != null)
        {
            move(from, to);
            return;
        }

        var item = target[from];
        target.RemoveAt(from);
        target.Insert(to, item);
    }
}
