namespace ChurchPresenter.Backend.Stage;

/// <summary>
/// Starter templates offered when the operator creates a stage layout (REQ-STG-001).
/// </summary>
public enum StageLayoutTemplate
{
    /// <summary>Current and next slide text with a clock.</summary>
    CurrentNext,

    /// <summary>Current slide text, notes, and a timer.</summary>
    LyricsAndNotes,

    /// <summary>Chord chart for the current slide.</summary>
    Chords,

    /// <summary>Clock, timer, and stage message only.</summary>
    Clocks,
}

/// <summary>
/// Create, save, duplicate, and delete stage layout support documents (REQ-STG-001, REQ-STG-005).
/// Missing today: <c>IStageLayoutRegistryService</c> is read-only. Gap: C604.
/// </summary>
public interface IStageLayoutCommands
{
    /// <summary>
    /// Creates a layout from a starter template.
    /// Ensures: the new layout has a new unique id and is saved; live stage screens do not change.
    /// </summary>
    Task<StageCommandResult> CreateFromTemplateAsync(StageLayoutTemplate template, string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves a layout source document.
    /// Requires: <c>layout.Id</c> is not empty.
    /// Ensures: the saved document is the only change; every live stage screen keeps its last compiled layout
    /// until a <c>SetStageLayout</c> command or an explicit refresh (See I112).
    /// </summary>
    Task<StageCommandResult> SaveLayoutAsync(StageLayout layout, CancellationToken cancellationToken = default);

    /// <summary>
    /// Duplicates a layout.
    /// Ensures: the copy has a new layout id and new element ids; unknown id returns <see cref="StageCommandError.UnknownLayoutId"/>.
    /// </summary>
    Task<StageCommandResult> DuplicateLayoutAsync(string layoutId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a layout.
    /// Ensures: unknown id returns <see cref="StageCommandError.UnknownLayoutId"/> and changes nothing;
    /// a screen that shows the deleted layout keeps its compiled frame until reassigned.
    /// </summary>
    Task<StageCommandResult> DeleteLayoutAsync(string layoutId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Compiles a stage layout into a host-neutral stage scene that <c>IStageHostAdapter</c> applies (REQ-STG-072).
/// </summary>
public interface IStageSceneCompiler
{
    /// <summary>
    /// Compiles and caches one layout for one stage screen.
    /// Requires: <paramref name="layout"/> is not null.
    /// Ensures: returns the cached compile for an unchanged layout version; a saved source change does not
    /// replace a cached compile that a live screen uses until <see cref="Invalidate"/> is called (See I112).
    /// </summary>
    StageLayout Compile(string screenId, StageLayout layout);

    /// <summary>Drops the cached compile for a layout, so the next apply recompiles it.</summary>
    void Invalidate(string layoutId);
}

/// <summary>Skeleton stub for <see cref="IStageLayoutCommands"/>.</summary>
public sealed class StageLayoutCommands : IStageLayoutCommands
{
    /// <inheritdoc />
    public Task<StageCommandResult> CreateFromTemplateAsync(StageLayoutTemplate template, string name, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("Skeleton stub: stage layout create from template.");

    /// <inheritdoc />
    public Task<StageCommandResult> SaveLayoutAsync(StageLayout layout, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("Skeleton stub: stage layout save.");

    /// <inheritdoc />
    public Task<StageCommandResult> DuplicateLayoutAsync(string layoutId, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("Skeleton stub: stage layout duplicate.");

    /// <inheritdoc />
    public Task<StageCommandResult> DeleteLayoutAsync(string layoutId, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("Skeleton stub: stage layout delete.");
}
