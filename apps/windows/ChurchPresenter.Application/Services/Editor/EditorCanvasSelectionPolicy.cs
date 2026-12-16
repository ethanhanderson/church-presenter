namespace ChurchPresenter.Services.Editor;

/// <summary>Two endpoints of a line shape in presentation pixels.</summary>
public readonly record struct LineEndpoints(double X1, double Y1, double X2, double Y2);

/// <summary>
/// Canvas hit and selection rules that move from the host view model into Application (stubs).
/// Gap: C415, C416, C417, C418.
/// </summary>
public static class EditorCanvasSelectionPolicy
{
    /// <summary>
    /// True when a canvas click or marquee may select the layer (REQ-SEL-035, REQ-SEL-036). See I82.
    /// Ensures: false for <c>Locked</c> or <c>EditorHidden</c> layers; true otherwise.
    /// Ensures: Object List selection does not use this gate (locked layers stay selectable there, with
    /// <see cref="EditorTransformHandleMode.DisabledLocked"/>).
    /// </summary>
    public static bool IsCanvasSelectable(SlideLayer layer) =>
        throw new NotImplementedException("Skeleton stub: EditorCanvasSelectionPolicy.IsCanvasSelectable (moves from EWVM.Canvas).");

    /// <summary>
    /// Resolves which id a canvas click selects when groups exist (REQ-SEL-021).
    /// Requires: <paramref name="hitLayerId"/> is in <paramref name="layers"/>.
    /// Ensures: without Ctrl, returns the id of the outermost <see cref="GroupLayer"/> whose <c>ChildIds</c> (transitively)
    /// hold the hit, or the hit id if no group holds it. With Ctrl, returns the hit child id (deep select).
    /// Ensures: never returns a locked or <c>editorHidden</c> id; then returns null.
    /// </summary>
    public static string? ResolveCanvasHit(IReadOnlyList<SlideLayer> layers, string hitLayerId, bool ctrlHeld) =>
        throw new NotImplementedException("Skeleton stub: EditorCanvasSelectionPolicy.ResolveCanvasHit (group deep-select).");

    /// <summary>
    /// Moves one endpoint of a line (REQ-SEL-037).
    /// Requires: <paramref name="endpointIndex"/> is 0 or 1.
    /// Ensures: the other endpoint does not move; the result length is at least 8 px (REQ-SEL-016);
    /// with <paramref name="snap15"/>, the line angle is a multiple of 15°.
    /// </summary>
    public static LineEndpoints MoveLineEndpoint(LineEndpoints start, int endpointIndex, double deltaX, double deltaY, bool snap15) =>
        throw new NotImplementedException("Skeleton stub: EditorCanvasSelectionPolicy.MoveLineEndpoint.");

    /// <summary>
    /// Object List <c>editorHidden</c> toggle (AUTH-023, AUTH-016).
    /// Ensures: flips only <c>EditorHidden</c> of the layer and returns true; never changes <c>outputVisibility</c>
    /// or <c>Visible</c> (I76); returns false and changes nothing when the id is not on the slide.
    /// Ensures: the caller commits through <see cref="IEditorMutationService"/> (debounced scene mutation).
    /// </summary>
    public static bool ToggleEditorHidden(PresentationSlide slide, string layerId) =>
        throw new NotImplementedException("Skeleton stub: EditorCanvasSelectionPolicy.ToggleEditorHidden.");
}
