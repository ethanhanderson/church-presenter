namespace ChurchPresenter.Services.Editor;

/// <summary>
/// Cap-height vertical trim (REQ-OBJ-024). The block runs from the first cap height to the last baseline.
/// </summary>
public static class VerticalTrimPolicy
{
    public readonly record struct Edges(double Top, double Bottom, double BlockHeight);

    /// <summary>
    /// <paramref name="firstBaseline"/> and <paramref name="lastBaseline"/> are distances from the
    /// top of the untrimmed line stack. <paramref name="blockHeight"/> is that full stack.
    /// Cap height is in the same pixels. The bottom edge is the last baseline, so a last-line
    /// descender may extend past it.
    /// </summary>
    public static Edges CapHeight(
        double firstBaseline,
        double capHeight,
        double lastBaseline,
        double blockHeight)
    {
        double top = Math.Max(0, firstBaseline - Math.Max(0, capHeight));
        double bottom = Math.Max(0, blockHeight - lastBaseline);
        if (top + bottom > blockHeight)
        {
            double scale = blockHeight <= 0 ? 0 : blockHeight / (top + bottom);
            top *= scale;
            bottom *= scale;
        }

        return new Edges(top, bottom, Math.Max(1, blockHeight - top - bottom));
    }

    /// <summary>
    /// Y of the untrimmed line-stack top so the trimmed block sits in the content box.
    /// Top alignment puts the cap height on the top edge. The line stack starts <c>Top</c> above that.
    /// </summary>
    public static double PlacedTop(double layoutTop, double layoutHeight, string? verticalAlignment, Edges edges)
    {
        double slack = Math.Max(0, layoutHeight - edges.BlockHeight);
        double align = (verticalAlignment ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "bottom" => slack,
            "middle" or "center" => slack / 2d,
            _ => 0,
        };

        return layoutTop + align - edges.Top;
    }
}
