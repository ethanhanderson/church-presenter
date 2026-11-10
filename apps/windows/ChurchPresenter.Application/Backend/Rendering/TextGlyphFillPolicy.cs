namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Whether a text node paints a glyph fill (REQ-OBJ-021).
/// An empty fill list still paints <c>style.color</c>. A list whose entries are all
/// disabled does not; that color is not a substitute for the hidden fill.
/// </summary>
public static class TextGlyphFillPolicy
{
    public static bool DrawsGlyphFill(IReadOnlyList<SceneFill> fills) =>
        fills.Count == 0 || fills.Any(static fill => fill.Enabled);

    /// <summary>Strikethrough uses the text fill, so it paints only while that fill does.</summary>
    public static bool DrawsStrikethrough(IReadOnlyList<SceneFill> fills) =>
        DrawsGlyphFill(fills);

    /// <summary>
    /// An underline with its own fill still paints. One that follows the text fill
    /// paints only while that fill does.
    /// </summary>
    public static bool DrawsUnderline(IReadOnlyList<SceneFill> fills, bool hasOwnFill) =>
        hasOwnFill || DrawsGlyphFill(fills);
}
