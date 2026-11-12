namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>Where a dragged row lands. Pure geometry and list math for LIB-060 and LIB-069.</summary>
public static class SidebarInsertMath
{
    /// <summary>
    /// Insertion position in the original list for a pointer at <paramref name="y"/>. A pointer in the upper half
    /// of a row inserts before it; in the lower half, after it. Past the last row it appends.
    /// </summary>
    public static int InsertIndexFromPointer(double y, IReadOnlyList<(double Top, double Height)> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        for (var i = 0; i < rows.Count; i++)
        {
            var (top, height) = rows[i];
            if (y < top + (height / 2))
                return i;
        }

        return rows.Count;
    }

    /// <summary>Row position for an outline target: Before, Into (containers only), or After.</summary>
    public static SidebarDropPosition OutlinePosition(double y, double top, double height, bool canContain)
    {
        if (height <= 0)
            return SidebarDropPosition.After;

        var fraction = Math.Clamp((y - top) / height, 0, 1);
        if (!canContain)
            return fraction < 0.5 ? SidebarDropPosition.Before : SidebarDropPosition.After;

        if (fraction < 0.25)
            return SidebarDropPosition.Before;

        return fraction > 0.75 ? SidebarDropPosition.After : SidebarDropPosition.Into;
    }

    /// <summary>
    /// Turns one multi-row library reorder into single-row steps for <c>ReorderLibraryPresentationAsync</c>.
    /// Each step gives an insertion position in the list as it stands after the earlier steps.
    /// The moved rows keep their relative order and end up together at <paramref name="insertIndex"/> (LIB-069).
    /// </summary>
    public static IReadOnlyList<(string Id, int InsertIndex)> PlanSequentialMoves(
        IReadOnlyList<string> currentOrder,
        IReadOnlyList<string> moved,
        int insertIndex)
    {
        var order = currentOrder.ToList();
        var inOrder = order.Where(moved.Contains).ToList();
        var plan = new List<(string, int)>();
        var position = Math.Clamp(insertIndex, 0, order.Count);
        foreach (var id in inOrder)
        {
            var current = order.IndexOf(id);
            plan.Add((id, position));
            var final = position > current ? position - 1 : position;
            order.RemoveAt(current);
            order.Insert(final, id);
            position = final + 1;
        }

        return plan;
    }

    /// <summary>True when moving <paramref name="moved"/> to <paramref name="insertIndex"/> leaves the list unchanged.</summary>
    public static bool IsNoOpMove(IReadOnlyList<string> currentOrder, IReadOnlyList<string> moved, int insertIndex)
    {
        var order = currentOrder.ToList();
        var inOrder = order.Where(moved.Contains).ToList();
        if (inOrder.Count == 0)
            return true;

        var first = order.IndexOf(inOrder[0]);
        var contiguous = order.IndexOf(inOrder[^1]) - first == inOrder.Count - 1;
        return contiguous && insertIndex >= first && insertIndex <= first + inOrder.Count;
    }
}
