namespace ChurchPresenter.Services.Editor;

/// <summary>
/// Kinds of selected-object Inspector values that participate in one live preview session
/// (REQ-EDT-026). Flags so one vsync can consume mixed geometry and paint samples.
/// </summary>
[Flags]
public enum EditorLivePropertyKind
{
    None = 0,
    Geometry = 1,
    Paint = 2,
    Effects = 4,
    Typography = 8,
}

/// <summary>
/// UI-free session for Inspector and canvas live layer-property preview (REQ-EDT-026).
/// The host mutates the in-memory document object; this type only tracks which kinds
/// changed so one vsync can update the overlay and inspector displayed digits without
/// cloning the slide. One session type serves every Inspector value gesture (geometry, paint, effects, typography,
/// type-settings and effect flyouts). Begin on scrub past threshold, first typed font-size change, or opening a color,
/// Stroke settings, effect settings, or type-settings flyout; End on pointer-up, flyout close, or Escape restore.
/// After <see cref="End"/> the host normalizes, calls <c>MarkDirty</c>, and refreshes navigator thumbnails. See I83.
/// </summary>
public sealed class EditorLivePropertySession
{
    private EditorLivePropertyKind _pending;

    public bool IsActive { get; private set; }

    public bool HasMutated { get; private set; }

    public void Begin()
    {
        IsActive = true;
        HasMutated = false;
        _pending = EditorLivePropertyKind.None;
    }

    /// <summary>
    /// Requires: <see cref="IsActive"/>; otherwise a no-op.
    /// Ensures: for a kind other than None, <see cref="HasMutated"/> is true and the kind is OR-ed into the pending set.
    /// </summary>
    public void Note(EditorLivePropertyKind kind)
    {
        if (!IsActive || kind == EditorLivePropertyKind.None)
            return;

        HasMutated = true;
        _pending |= kind;
    }

    /// <summary>
    /// Consumes pending kinds for one display frame. Returns false when nothing changed.
    /// Paint-only samples (no transform delta) still return true so inspector digits sync.
    /// Ensures: returns the pending kinds and clears them; true iff they are not None (REQ-EDT-026, AC-EDT-024).
    /// </summary>
    public bool TryConsumeFrame(out EditorLivePropertyKind kinds)
    {
        kinds = _pending;
        _pending = EditorLivePropertyKind.None;
        return kinds != EditorLivePropertyKind.None;
    }

    public static bool RequiresOverlayReraster(EditorLivePropertyKind kinds) =>
        kinds != EditorLivePropertyKind.None;

    public static EditorLivePropertyKind Classify(InspectorLiveProperty property) =>
        property switch
        {
            InspectorLiveProperty.X
                or InspectorLiveProperty.Y
                or InspectorLiveProperty.Width
                or InspectorLiveProperty.Height
                or InspectorLiveProperty.Rotation
                or InspectorLiveProperty.LayerOpacity
                or InspectorLiveProperty.CornerRadius => EditorLivePropertyKind.Geometry,
            InspectorLiveProperty.FillOpacity
                or InspectorLiveProperty.StrokeOpacity
                or InspectorLiveProperty.StrokeWidth
                or InspectorLiveProperty.PaintColor => EditorLivePropertyKind.Paint,
            InspectorLiveProperty.ShadowOpacity
                or InspectorLiveProperty.ShadowAngle
                or InspectorLiveProperty.ShadowOffset
                or InspectorLiveProperty.ShadowRadius
                or InspectorLiveProperty.FeatherRadius => EditorLivePropertyKind.Effects,
            InspectorLiveProperty.Typography => EditorLivePropertyKind.Typography,
            _ => EditorLivePropertyKind.Paint,
        };

    /// <summary>Ensures: not active; <see cref="HasMutated"/> false; pending kinds cleared.</summary>
    public void End()
    {
        IsActive = false;
        HasMutated = false;
        _pending = EditorLivePropertyKind.None;
    }
}

/// <summary>
/// Host inspector field identity mapped onto <see cref="EditorLivePropertyKind"/>.
/// Kept in Application so tests can lock classification without WinUI.
/// </summary>
public enum InspectorLiveProperty
{
    None,
    X,
    Y,
    Width,
    Height,
    Rotation,
    LayerOpacity,
    CornerRadius,
    FillOpacity,
    StrokeOpacity,
    StrokeWidth,
    PaintColor,
    ShadowOpacity,
    ShadowAngle,
    ShadowOffset,
    ShadowRadius,
    FeatherRadius,
    Typography,
}
