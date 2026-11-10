namespace ChurchPresenter.Services.Editor;

/// <summary>
/// Document/inspector index 0 is the top of a fill, stroke, or shadow stack (REQ-OBJ-010, REQ-OBJ-013, REQ-OBJ-014).
/// Raster paints later indices first so index 0 composites last.
/// </summary>
public static class PaintStackOrder
{
    public static IEnumerable<T> BottomToTop<T>(IReadOnlyList<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        for (int i = items.Count - 1; i >= 0; i--)
            yield return items[i];
    }
}
