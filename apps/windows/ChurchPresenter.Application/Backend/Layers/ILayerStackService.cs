namespace ChurchPresenter.Backend.Layers;

/// <summary>Event data for a layer stack change.</summary>
public sealed class LayerStackChangedEventArgs(
    LayerStackDefinition before,
    LayerStackDefinition after,
    LayerStackDiff diff) : EventArgs
{
    /// <summary>The stack before the change.</summary>
    public LayerStackDefinition Before { get; } = before;

    /// <summary>The stack after the change.</summary>
    public LayerStackDefinition After { get; } = after;

    /// <summary>What changed. The runtime clears <see cref="LayerStackDiff.LayersToClear"/> (I154).</summary>
    public LayerStackDiff Diff { get; } = diff;
}

/// <summary>Why the stored layer stack cannot be used or the last save failed. Shown on the Layers page.</summary>
/// <param name="Code">InvalidDocument (the stored layerStack or Output.json is not valid) or IoFailed (the last save failed).</param>
/// <param name="Message">Plain words for the operator.</param>
public sealed record LayerStackDiagnostic(LayerStackErrorCode Code, string Message);

/// <summary>Owns the current layer stack and its persistence in Configurations/Output.json.</summary>
public interface ILayerStackService
{
    /// <summary>The current valid stack. The default stack at startup when the file has none.</summary>
    LayerStackDefinition Current { get; }

    /// <summary>
    /// The current problem, or null. InvalidDocument while the stored section or Output.json is not valid (the default stack
    /// runs and edits are refused). IoFailed after an edit could not be saved, until the next successful save or reload.
    /// An invalid stored section wins over a save failure.
    /// </summary>
    LayerStackDiagnostic? Diagnostic { get; }

    /// <summary>Raised when <see cref="Diagnostic"/> changes. It may run on any thread, in edit order with <see cref="Changed"/>.</summary>
    event EventHandler? DiagnosticChanged;

    /// <summary>Raised after a stack change is saved.</summary>
    event EventHandler<LayerStackChangedEventArgs>? Changed;

    /// <summary>
    /// Applies an edit to <see cref="Current"/>.
    /// Ensures: edits run one at a time in call order. Changed ordering (I154): each event is queued while the edit gate is held, so the queue order is the edit order, and one raiser at a time drains the queue after the gate is released. Handlers therefore see events in edit order and never concurrently; a caller may return before its own event is raised when another thread is draining, and a handler that edits queues its event behind the current one. While the stored section is invalid and unresolved, an edit gives
    /// InvalidDocument and writes nothing (<see cref="ReloadAsync"/> clears this once the file is valid). <see cref="Changed"/>
    /// handlers run after the edit is saved and after the edit gate is released; a throwing handler does not fail the edit. On success the stack is saved to the <c>layerStack</c> section
    /// of Configurations/Output.json before <see cref="Changed"/> is raised. On error nothing is written and
    /// <see cref="Changed"/> is not raised. A write failure gives IoFailed and changes nothing. A Remove also deletes
    /// that layer's routes in every Look and its id in every clear group's Layers list, in the same Output.json write.
    /// </summary>
    Task<LayerStackResult> ApplyEditAsync(
        Func<LayerStackDefinition, LayerStackResult> edit,
        CancellationToken ct = default);

    /// <summary>
    /// Replaces the stack with <see cref="LayerStackDefaults"/> (no custom layers, no default targets) and saves it.
    /// Ensures: works when the stored section is invalid, and clears that state on success. Version is the current Version plus 1.
    /// Routes and clear-group ids of removed layers are pruned in the same write; when the stored section was invalid the
    /// removed layers are not known, so their routes stay. A write failure gives IoFailed and changes nothing. On success it
    /// raises <see cref="Changed"/> (with the diff, I154) and, if the diagnostic cleared, <see cref="DiagnosticChanged"/>.
    /// </summary>
    Task<LayerStackResult> ResetToDefaultAsync(CancellationToken ct = default);

    /// <summary>
    /// Reloads the stack from disk.
    /// Ensures (I152): an invalid stored section, or an Output.json that is not valid JSON, sets <see cref="Diagnostic"/> to InvalidDocument
    /// and keeps <see cref="Current"/>; the stack is never partly applied. A valid file clears the diagnostic, a save failure too. A missing section gives the default stack. When the reloaded stack differs from
    /// <see cref="Current"/>, it raises <see cref="Changed"/> with the diff (I154).
    /// </summary>
    Task ReloadAsync(CancellationToken ct = default);
}
