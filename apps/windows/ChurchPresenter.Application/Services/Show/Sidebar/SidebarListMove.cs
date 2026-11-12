namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>
/// List moves with an insertion index in the ORIGINAL list coordinates, the way a drag insertion line reads.
/// Moving to the item's own position, or to the position right after it, changes nothing.
/// </summary>
internal static class SidebarListMove
{
    /// <summary>
    /// Places <paramref name="item"/> inside <paramref name="all"/> so it lands at <paramref name="insertIndex"/>
    /// among <paramref name="group"/>, the displayed siblings before the move. <paramref name="group"/> holds the item
    /// when it already lives in that group. The index is clamped to the group size.
    /// </summary>
    public static void PlaceInGroup<T>(List<T> all, T item, IReadOnlyList<T> group, int insertIndex) where T : class
    {
        var clamped = Math.Clamp(insertIndex, 0, group.Count);
        var originalPosition = IndexOfReference(group, item);
        if (originalPosition >= 0 && originalPosition < clamped)
            clamped--;

        var remaining = group.Where(x => !ReferenceEquals(x, item)).ToList();
        all.RemoveAll(x => ReferenceEquals(x, item));
        if (remaining.Count == 0)
        {
            all.Add(item);
            return;
        }

        var anchorIndex = clamped >= remaining.Count
            ? all.FindIndex(x => ReferenceEquals(x, remaining[^1])) + 1
            : all.FindIndex(x => ReferenceEquals(x, remaining[clamped]));
        all.Insert(anchorIndex, item);
    }

    /// <summary>
    /// Moves many items so the first lands at <paramref name="insertIndex"/> (original coordinates), keeping the
    /// moved items in their current relative order.
    /// </summary>
    public static void MoveMany<T>(List<T> list, IReadOnlyCollection<T> movedItems, int insertIndex) where T : class
    {
        var clamped = Math.Clamp(insertIndex, 0, list.Count);
        var moved = list.Where(x => movedItems.Contains(x)).ToList();
        var movedBefore = 0;
        for (var index = 0; index < clamped; index++)
        {
            if (movedItems.Contains(list[index]))
                movedBefore++;
        }

        list.RemoveAll(x => movedItems.Contains(x));
        list.InsertRange(clamped - movedBefore, moved);
    }

    private static int IndexOfReference<T>(IReadOnlyList<T> list, T item) where T : class
    {
        for (var index = 0; index < list.Count; index++)
        {
            if (ReferenceEquals(list[index], item))
                return index;
        }

        return -1;
    }
}
