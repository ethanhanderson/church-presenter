namespace ChurchPresenter.Services.Documents;

/// <summary>
/// Undo/redo for one open presentation session (AUTH-066 Ctrl+Z / Ctrl+Y, AUTH-067).
/// Gap: C419 (not built; no implementation is registered).
/// </summary>
public interface IDocumentUndoStack
{
    /// <summary>The presentation id this stack belongs to. One stack per open presentation session.</summary>
    string? PresentationId { get; }

    bool CanUndo { get; }

    bool CanRedo { get; }

    /// <summary>
    /// Records one committed document mutation (scene, notes, actions, theme binding).
    /// Requires: <paramref name="before"/> and <paramref name="after"/> belong to <see cref="PresentationId"/>.
    /// Ensures: <see cref="CanUndo"/> is true; the redo list is cleared. Stores deep copies, not live references.
    /// Ensures: live takes are never recorded (live has its own recovery and clear).
    /// </summary>
    void Push(PresentationProject before, PresentationProject after, string label);

    /// <summary>
    /// Ensures: returns the document state before the last pushed mutation, or null when <see cref="CanUndo"/> is false.
    /// Ensures: changes no live layer slot or frozen payload (I73); the caller commits it as a document mutation,
    /// marks dirty, and schedules autosave.
    /// </summary>
    PresentationProject? Undo();

    /// <summary>Ensures: the inverse of <see cref="Undo"/>; same live-output rule.</summary>
    PresentationProject? Redo();

    /// <summary>Ensures: both lists are empty and <see cref="PresentationId"/> is <paramref name="presentationId"/>.</summary>
    void Reset(string? presentationId);
}

/// <summary>Skeleton implementation of <see cref="IDocumentUndoStack"/>. Not registered in DI.</summary>
public sealed class DocumentUndoStack : IDocumentUndoStack
{
    /// <inheritdoc />
    public string? PresentationId => throw new NotImplementedException("Skeleton stub: undo stack.");

    /// <inheritdoc />
    public bool CanUndo => throw new NotImplementedException("Skeleton stub: undo stack.");

    /// <inheritdoc />
    public bool CanRedo => throw new NotImplementedException("Skeleton stub: undo stack.");

    /// <inheritdoc />
    public void Push(PresentationProject before, PresentationProject after, string label) =>
        throw new NotImplementedException("Skeleton stub: undo stack.");

    /// <inheritdoc />
    public PresentationProject? Undo() => throw new NotImplementedException("Skeleton stub: undo stack.");

    /// <inheritdoc />
    public PresentationProject? Redo() => throw new NotImplementedException("Skeleton stub: undo stack.");

    /// <inheritdoc />
    public void Reset(string? presentationId) => throw new NotImplementedException("Skeleton stub: undo stack.");
}
