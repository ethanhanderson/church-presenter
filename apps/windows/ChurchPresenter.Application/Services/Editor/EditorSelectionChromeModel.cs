namespace ChurchPresenter.Services.Editor;

/// <summary>One selected layer as input to <see cref="EditorSelectionChromeBuilder.Build"/>.</summary>
public readonly record struct EditorChromeLayerInput(
    string LayerId,
    EditorLayerTransform Transform,
    bool Locked,
    bool IsLineShape);

/// <summary>One per-object OBB outline in artboard-local DIPs.</summary>
public readonly record struct EditorObjectOutline(string LayerId, OrientedBox Obb);

/// <summary>
/// Everything the selection adorner draws, computed by Application (SEL §4.1, PAT-SEL-002).
/// The host adorner only draws these points and never calls geometry mutators (INF-SEL-002).
/// Gap: C413 (host builds chrome from <see cref="EditorHandleLayout"/> plus VM flags; this type is a stub).
/// </summary>
public sealed record EditorSelectionChromeModel(
    IReadOnlyList<EditorObjectOutline> PerObjectOutlines,
    EditorHandleLayout? ActiveHandles,
    EditorDimensionBadgePlacement? DimensionBadge,
    bool HandlesDisabled,
    EditorTransformHandleMode Mode);

/// <summary>Builds <see cref="EditorSelectionChromeModel"/> from selected layers (stub).</summary>
public static class EditorSelectionChromeBuilder
{
    /// <summary>
    /// Requires: <paramref name="layers"/> holds only selected, not <c>editorHidden</c> layers, in z-order.
    /// Ensures: empty input gives no outlines, no handles, no badge.
    /// Ensures: one layer gives one OBB outline and <see cref="EditorTransformHandleMode.SingleObject"/>
    /// (or <see cref="EditorTransformHandleMode.LineEndpoints"/> for a line) with four corner handles or two endpoints (REQ-SEL-012, REQ-SEL-037).
    /// Ensures: two or more give one OBB outline each without handles, plus one union AABB with four corner handles and
    /// the union badge (<see cref="EditorTransformHandleMode.MultiUnion"/>, REQ-SEL-031).
    /// Ensures: <see cref="EditorSelectionChromeModel.HandlesDisabled"/> is true iff every layer is locked; then mode is
    /// <see cref="EditorTransformHandleMode.DisabledLocked"/> (REQ-SEL-035). <c>RotationHandle</c> is always null (REQ-SEL-030).
    /// Ensures: all points are artboard-local DIPs (presentation × zoom, REQ-EDT-021). Pure: no document change.
    /// </summary>
    public static EditorSelectionChromeModel Build(
        IReadOnlyList<EditorChromeLayerInput> layers,
        EditorCanvasTransform viewport,
        IEditorCanvasGeometryService geometry) =>
        throw new NotImplementedException("Skeleton stub: EditorSelectionChromeBuilder.Build.");
}
