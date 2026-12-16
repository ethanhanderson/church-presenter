namespace ChurchPresenter.Services.Editor;

/// <summary>
/// One canvas transform gesture (move, resize, rotate, line endpoint) from pointer-down to
/// pointer-up or Escape (REQ-EDT-009, REQ-SEL-002, REQ-SEL-003, PAT-SEL-001, SEL §4.4).
/// UI-free. The host holds one instance per pointer capture.
/// Gap: C414 (host keeps its own <c>_geometryPreviewStart</c> snapshots; this type is a stub).
/// See I84.
/// </summary>
public sealed class EditorTransformSession
{
    /// <summary>Start transforms keyed by layer id, captured at pointer-down. Empty when inactive.</summary>
    public IReadOnlyDictionary<string, EditorLayerTransform> StartTransforms { get; private set; } =
        new Dictionary<string, EditorLayerTransform>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The handle that started the gesture (<see cref="EditorTransformHandle.Move"/> for a body drag).</summary>
    public EditorTransformHandle ActiveHandle { get; private set; }

    /// <summary>True between <see cref="Begin"/> and <see cref="Commit"/> or <see cref="CancelRestore"/>.</summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Starts the session.
    /// Requires: not <see cref="IsActive"/>; <paramref name="startTransforms"/> not empty; no locked layer in it (REQ-SEL-035).
    /// Ensures: <see cref="IsActive"/>; <see cref="StartTransforms"/> is a copy, later document edits do not change it.
    /// Ensures: no document write and no autosave schedule (disk unchanged while the pointer is down, AC-EDT-004).
    /// </summary>
    public void Begin(IReadOnlyDictionary<string, EditorLayerTransform> startTransforms, EditorTransformHandle handle) =>
        throw new NotImplementedException("Skeleton stub: EditorTransformSession.Begin.");

    /// <summary>
    /// Ends the gesture with one document commit (pointer-up).
    /// Requires: <see cref="IsActive"/>.
    /// Ensures: returns the live transforms of exactly the ids in <see cref="StartTransforms"/>, with X/Y/W/H rounded by
    /// <see cref="EditorNumericPrecision.RoundPresentationPixel"/> (I81); <see cref="IsActive"/> is false.
    /// Ensures: the caller commits the result once through <see cref="IEditorMutationService"/> and schedules autosave.
    /// </summary>
    public IReadOnlyDictionary<string, EditorLayerTransform> Commit(IReadOnlyDictionary<string, EditorLayerTransform> liveTransforms) =>
        throw new NotImplementedException("Skeleton stub: EditorTransformSession.Commit.");

    /// <summary>
    /// Cancels the gesture (Escape, REQ-SEL-063).
    /// Requires: <see cref="IsActive"/>.
    /// Ensures: every id in <see cref="StartTransforms"/> has its start value in <paramref name="liveTransforms"/>;
    /// ids not in the session are not changed; <see cref="IsActive"/> is false; no commit is issued.
    /// </summary>
    public void CancelRestore(IDictionary<string, EditorLayerTransform> liveTransforms) =>
        throw new NotImplementedException("Skeleton stub: EditorTransformSession.CancelRestore.");
}
