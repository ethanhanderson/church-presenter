namespace ChurchPresenter.Services.Editor;

/// <summary>
/// Permutes fill, stroke, and shadow stacks to match inspector drag-reorder
/// (AUTH-083, REQ-OBJ-010, REQ-OBJ-013, REQ-OBJ-014).
/// </summary>
public static class PaintStackReorder
{
    /// <summary>
    /// Requires: <paramref name="fromIndices"/> is a permutation of 0..count−1 and count ≥ 2 (index 0 = top of the stack).
    /// Ensures: true and items reordered when the map is a real permutation; false and no change for identity or invalid maps.
    /// </summary>
    public static bool TryApply<T>(IList<T> items, IReadOnlyList<int> fromIndices)
    {
        if (items.Count < 2 || fromIndices.Count != items.Count)
            return false;

        var seen = new bool[items.Count];
        bool changed = false;
        for (int i = 0; i < fromIndices.Count; i++)
        {
            int from = fromIndices[i];
            if ((uint)from >= (uint)items.Count || seen[from])
                return false;

            seen[from] = true;
            if (from != i)
                changed = true;
        }

        if (!changed)
            return false;

        var next = new T[items.Count];
        for (int i = 0; i < fromIndices.Count; i++)
            next[i] = items[fromIndices[i]];

        items.Clear();
        foreach (T item in next)
            items.Add(item);

        return true;
    }
}
