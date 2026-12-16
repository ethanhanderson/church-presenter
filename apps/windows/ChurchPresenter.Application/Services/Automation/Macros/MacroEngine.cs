using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Pipeline.Commands;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>What started a macro run. Recorded on the run and in <c>LiveCommandSource.Actor</c> (see <see cref="MacroRunRequest.Actor"/>).</summary>
public enum MacroTriggerKind
{
    /// <summary>The Macros panel in Show Controls, or the macro editor's Run button.</summary>
    ShowControls,

    /// <summary>A slide action that references the macro.</summary>
    SlideAction,

    /// <summary>A playlist cue or header action that references the macro.</summary>
    PlaylistCue,

    /// <summary>Run on startup.</summary>
    Startup,

    /// <summary>A <see cref="MacroEventTrigger"/>.</summary>
    Event,

    /// <summary>A MIDI note map.</summary>
    Midi,

    /// <summary>A Stream Deck key.</summary>
    StreamDeck,

    /// <summary>The HTTP or TCP remote API.</summary>
    Remote,

    /// <summary>A DMX / Art-Net channel map (rising edge from 0, see <c>IControlInputResolver.ResolveDmx</c>).</summary>
    Dmx,
}

/// <summary>A request to run a macro.</summary>
/// <param name="MacroId">Stable macro id.</param>
/// <param name="Trigger">What started it.</param>
/// <param name="TriggerDetail">Optional detail: slide id, MIDI note, remote address, event trigger kind.</param>
/// <param name="CorrelationId">Caller correlation id. Null: the engine creates one. Every <c>ICueDispatcher</c> dispatch of the run carries it (I162).</param>
public sealed record MacroRunRequest(
    string MacroId,
    MacroTriggerKind Trigger,
    string? TriggerDetail = null,
    string? CorrelationId = null)
{
    /// <summary>
    /// The actor text of every dispatch of the run: <c>trigger:{kind}</c> when <see cref="TriggerDetail"/> is null, else
    /// <c>trigger:{kind}:{detail}</c>. <c>{kind}</c> is the <see cref="MacroTriggerKind"/> member name.
    /// </summary>
    public string Actor => TriggerDetail is null ? $"trigger:{Trigger}" : $"trigger:{Trigger}:{TriggerDetail}";
}

/// <summary>How a run ended.</summary>
public enum MacroRunOutcome
{
    /// <summary>Every reached action succeeded or was Skipped.</summary>
    Completed,

    /// <summary>The run reached the end, and at least one action failed on its own (the others still ran).</summary>
    CompletedWithErrors,

    /// <summary>
    /// Nothing was dispatched: the macro is unknown or unreadable, validation failed, the run would re-enter an active
    /// run chain, or <see cref="MacroLimits.MaxConcurrentRuns"/> runs are active. <see cref="MacroRunResult.Validation"/> says which.
    /// </summary>
    Rejected,

    /// <summary>The retrigger policy is Ignore and a run was active; nothing was dispatched.</summary>
    Ignored,

    /// <summary>
    /// Cancelled from outside the run: <see cref="IMacroAutomationService.Cancel"/>, <see cref="IMacroAutomationService.CancelAll"/>
    /// (operator Clear All, end live, shutdown), retrigger Restart, a <see cref="StopMacroAction"/> in another run, or the caller's token.
    /// </summary>
    Cancelled,

    /// <summary>
    /// The run ended itself: a <see cref="StopMacroAction"/> with a null id or its own top-level macro id, or a
    /// <see cref="WaitUntilAction"/> that timed out with <see cref="MacroTimeoutBehavior.StopMacro"/>.
    /// </summary>
    Stopped,

    /// <summary>A dispatch receipt failed: every step of that batch is Failed and the run ended after it (I162).</summary>
    Failed,
}

/// <summary>How one action ended.</summary>
public enum MacroStepOutcome
{
    /// <summary>Done.</summary>
    Succeeded,

    /// <summary>
    /// Not run, by design: a disabled action, an action in the <see cref="IfAction"/> branch that was not taken, or an
    /// action of an unsupported kind (I164). Never used for an action after a cancel or a stop; those are not listed.
    /// </summary>
    Skipped,

    /// <summary>Failed; <see cref="MacroStepResult.Error"/> says why. The run goes on unless the dispatch receipt failed.</summary>
    Failed,

    /// <summary>The action was running when the run was cancelled. It is the last listed step of the run.</summary>
    Cancelled,
}

/// <summary>Why one step failed. Macro-level reasons; a dispatch failure is DispatchFailed and the receipt text is in <see cref="MacroStepResult.Detail"/>.</summary>
public enum MacroStepError
{
    /// <summary>No error.</summary>
    None,

    /// <summary>A referenced id (layer, Look, timer, macro, slide, device entry) does not resolve at step time.</summary>
    UnknownReference,

    /// <summary>The referenced item exists but is disabled (a disabled layer or slide).</summary>
    DisabledReference,

    /// <summary>The machine-local device (MIDI output) is absent.</summary>
    DeviceAbsent,

    /// <summary>The dispatch receipt failed, or a service the step awaited returned a failure.</summary>
    DispatchFailed,

    /// <summary>The run was cancelled while this step ran.</summary>
    Cancelled,

    /// <summary>A parameter fails <see cref="IMacroActionHandler.ValidateShape"/> (an empty id, a value out of range).</summary>
    InvalidParameter,

    /// <summary>A macro run that this step started (a slide action of a taken slide) was rejected with MacroCycle (I126).</summary>
    CycleAtRuntime,

    /// <summary>A <see cref="WaitUntilAction"/> with <see cref="MacroTimeoutBehavior.Fail"/> timed out.</summary>
    TimedOut,
}

/// <summary>The result of one action.</summary>
/// <param name="ActionId">The action id.</param>
/// <param name="MacroId">The macro that holds the action (differs from the run's macro inside a nested macro).</param>
/// <param name="Outcome">How it ended.</param>
/// <param name="Error">Typed reason for a failure; None otherwise.</param>
/// <param name="Detail">Plain words for the operator, for example "id not found", "device absent", or "timed out".</param>
/// <param name="DispatchError">The receipt's error code when a dispatch failed. Always None today: <c>DispatchReceipt</c> has no code, only free text, which the engine puts in <paramref name="Detail"/>. Gap: C104.</param>
/// <param name="Receipt">The dispatch receipt, when the action dispatched.</param>
public sealed record MacroStepResult(
    string ActionId,
    string MacroId,
    MacroStepOutcome Outcome,
    MacroStepError Error = MacroStepError.None,
    string? Detail = null,
    LiveCommandErrorCode DispatchError = LiveCommandErrorCode.None,
    DispatchReceipt? Receipt = null);

/// <summary>The result of a run.</summary>
/// <param name="RunId">Run id.</param>
/// <param name="MacroId">The macro that was run.</param>
/// <param name="CorrelationId">The run correlation id.</param>
/// <param name="Outcome">How it ended.</param>
/// <param name="Steps">
/// One result per action reached, in run order (nested macro actions and both If branches included; the branch not taken
/// is listed as Skipped). After a cancel or a stop, the action that was running is the last entry; later actions are not listed. Command actions that a cancel stopped before their batch dispatched are listed as Cancelled (error Cancelled, nothing dispatched).
/// </param>
/// <param name="Validation">The validation result when <paramref name="Outcome"/> is Rejected.</param>
public sealed record MacroRunResult(
    Guid RunId,
    string MacroId,
    string CorrelationId,
    MacroRunOutcome Outcome,
    IReadOnlyList<MacroStepResult> Steps,
    MacroValidationResult? Validation = null);

/// <summary>A run that is still active (it is waiting or dispatching).</summary>
/// <param name="RunId">Run id.</param>
/// <param name="MacroId">The top-level macro of the run.</param>
/// <param name="Trigger">What started it.</param>
/// <param name="StartedAt">When it started.</param>
/// <param name="CurrentActionId">The action it is on, or null between actions.</param>
/// <param name="CurrentMacroId">The macro that holds <paramref name="CurrentActionId"/> (a nested macro inside a <see cref="RunMacroAction"/>), or null between actions.</param>
/// <param name="WaitingUntil">When a timed wait ends, or null.</param>
public sealed record MacroRunStatus(
    Guid RunId,
    string MacroId,
    MacroTriggerKind Trigger,
    DateTimeOffset StartedAt,
    string? CurrentActionId,
    string? CurrentMacroId,
    DateTimeOffset? WaitingUntil);

/// <summary>Reasons a macro is refused. Each value names the component that returns it.</summary>
public enum MacroValidationError
{
    /// <summary>Valid.</summary>
    None,

    /// <summary>The engine or validator: no macro has the run's top-level id. A <see cref="RunMacroAction"/> to an unknown id is not this error; that step fails at run time with UnknownReference.</summary>
    UnknownMacroId,

    /// <summary>Validator: a <see cref="RunMacroAction"/> chain returns to a macro already in the chain (A to B to A). Engine: a run would re-enter a macro of an active run chain (I126).</summary>
    MacroCycle,

    /// <summary>Validator: nesting passes <see cref="MacroLimits.MaxNestingDepth"/>.</summary>
    NestingTooDeep,

    /// <summary>Validator: the expanded action count passes <see cref="MacroLimits.MaxExpandedActions"/>.</summary>
    TooManyActions,

    /// <summary>
    /// Validator: a stored value breaks a structural rule (a <see cref="MacroEventTrigger.VariableChanged.When"/> with another
    /// condition kind, or an id that breaks the schema id rules). As a warning (<see cref="MacroValidationResult.Warnings"/>):
    /// a shape error that fails its step at run time.
    /// </summary>
    InvalidParameter,

    /// <summary>Validator: two actions of one macro (If branches included) have the same id, or an action id is empty.</summary>
    DuplicateActionId,

    /// <summary>The engine: the id names an unreadable macro (<see cref="MacroCatalog.Unreadable"/>); it never runs.</summary>
    Unreadable,

    /// <summary>The engine: <see cref="MacroLimits.MaxConcurrentRuns"/> runs are active.</summary>
    TooManyRuns,

    /// <summary>Validator, as a warning only (never an error): a reference id (layer, clear group, Look, timer, message, prop, audio cue, media item, input, screen, layout) does not resolve through <see cref="IMacroReferenceCatalog"/>.</summary>
    UnresolvedReference,

    /// <summary>
    /// Validator, as a warning only (never an error): an action has a known kind and no handler is registered for it
    /// (a kind that a later build phase adds, C802). The step runs as Skipped. An <see cref="UnsupportedMacroAction"/> gives no warning (I164).
    /// </summary>
    NoHandler,
}

/// <summary>A validation result. <paramref name="Path"/> names the failing place, for example <c>a/act-3/b</c>.</summary>
/// <param name="Error">The first error that refuses the macro, or None.</param>
/// <param name="Path">Where the error is.</param>
/// <param name="Message">Plain words for the operator.</param>
public sealed record MacroValidationResult(MacroValidationError Error, string? Path = null, string? Message = null)
{
    /// <summary>The valid result.</summary>
    public static MacroValidationResult Valid { get; } = new(MacroValidationError.None);

    /// <summary>Whether the macro is valid. Warnings do not make it invalid.</summary>
    public bool IsValid => Error == MacroValidationError.None;

    /// <summary>
    /// Findings that do not refuse the macro, for the editor: shape errors from <see cref="IMacroActionHandler.ValidateShape"/>,
    /// references that do not resolve through <see cref="IMacroReferenceCatalog"/>, and a trigger <c>MinInterval</c> under the floor.
    /// Each entry has its own error (InvalidParameter, UnresolvedReference, or NoHandler) and path; its own <see cref="Warnings"/> is empty.
    /// </summary>
    public IReadOnlyList<MacroValidationResult> Warnings { get; init; } = Array.Empty<MacroValidationResult>();
}

/// <summary>
/// Runs macros. The one entry point for every trigger source: Show Controls, slide and playlist actions, startup,
/// event triggers, MIDI, DMX, Stream Deck, and the remote API all call <see cref="RunAsync"/> or <see cref="Start"/> with a macro id (C640, I119).
/// </summary>
/// <remarks>
/// Run model (I162, I163):
/// <list type="bullet">
/// <item>A run walks the actions in order. Adjacent actions whose handler is an <see cref="IMacroCommandHandler"/> form one
/// segment and dispatch as one <c>ICueDispatcher.ExecuteMacroAsync</c> batch against one snapshot. Any other action ends the
/// segment, so the pipeline sees the actions in stored order. Any non-command action ends the segment, except a <see cref="RunMacroAction"/>, whose nested command actions join it.</item>
/// <item>A <see cref="RunMacroAction"/> is engine-native (<see cref="MacroEngineNativeKinds"/>): it expands inline when its step starts, from the catalog snapshot the run holds, taken at that moment; its command actions join the current segment.</item>
/// <item>A known kind with no registered handler that is not engine-native (a kind of a later phase) runs as Skipped, Detail "no handler for kind {kind}".</item>
/// <item>Every <c>ICueDispatcher</c> dispatch of a run carries the run correlation id and a <c>Macro</c> source whose <c>Id</c> is the
/// macro that holds the action and whose <c>Actor</c> is <see cref="MacroRunRequest.Actor"/>. A batch that holds commands of inlined RunMacro actions dispatches under one batch Source (that of its first command); each command keeps its own <c>Source</c> field, and the batch is not split. Gap: C807 (timer path).</item>
/// <item>When a batch receipt fails, every step of that batch is Failed with <see cref="MacroStepError.DispatchFailed"/> and the
/// receipt text in <see cref="MacroStepResult.Detail"/> (<see cref="MacroStepResult.DispatchError"/> stays None, Gap: C104); the run then ends with outcome Failed.</item>
/// <item>Waits hold no gate; the pipeline stays free during a wait.</item>
/// <item>A cancel takes effect before the next action. A batch already handed to <c>ExecuteMacroAsync</c> completes; the
/// effect handler that is running sees <c>MacroRunContext.CancellationToken</c> and its step is Cancelled.</item>
/// <item>Gap: C630 (stub, not in DI), C800 (callers still use the legacy path).</item>
/// </list>
/// </remarks>
public interface IMacroAutomationService
{
    /// <summary>
    /// Runs a macro to its end and returns the result. Equal to <c>Start(request, cancellationToken).Completion</c>.
    /// Ensures, in this order: (1) an unreadable id returns Rejected with Unreadable and an unknown id Rejected with UnknownMacroId;
    /// (2) <see cref="IMacroValidator.Validate"/> against <c>IMacroLibraryService.Current</c>; an error returns Rejected; warnings do not;
    /// (3) a macro id held by an ACTIVE run of the ambient run chain returns Rejected with MacroCycle (I126, runtime part). An entry
    /// is ignored only when the engine registered its run and that run has ended; an entry of a context the engine never registered counts as active;
    /// (4) the macro's <see cref="MacroRetriggerPolicy"/>; (5) more than <see cref="MacroLimits.MaxConcurrentRuns"/> active runs
    /// (runs that Restart cancels do not count) returns Rejected with TooManyRuns. Steps 4 and 5 and the run registration are one atomic step.
    /// Every Rejected or Ignored result dispatches nothing.
    /// Ensures: a failed step does not stop the run (outcome CompletedWithErrors); a failed batch receipt ends it (outcome Failed).
    /// Ensures: a step whose action fails <see cref="IMacroActionHandler.ValidateShape"/> fails with InvalidParameter and dispatches nothing.
    /// Ensures: a step whose action has a known kind that is not engine-native (<see cref="MacroEngineNativeKinds"/>) and no registered handler (<see cref="IMacroActionHandlerRegistry.TryGet"/> is false) runs as
    /// Skipped with <see cref="MacroStepResult.Detail"/> "no handler for kind {kind}" and error None; the run goes on and never throws (a build phase
    /// that has not added the kind yet, C802). An <see cref="UnsupportedMacroAction"/> runs as Skipped too (I164).
    /// Ensures: the same macro and the same live snapshot give the same dispatches from every trigger kind, up to the first wait (AC-AUT-001).
    /// Ensures: <paramref name="cancellationToken"/>, <see cref="Cancel"/>, <see cref="CancelAll"/>, and retrigger Restart end the run
    /// before its next action with outcome Cancelled; actions already dispatched stay (I163). Never throws <c>OperationCanceledException</c>.
    /// Ensures: raises <see cref="RunStatusChanged"/> for every run, Rejected and Ignored ones included.
    /// Ensures: passes <c>Source</c> to <c>ICueDispatcher.ExecuteMacroAsync</c> and stamps each command's <c>CorrelationId</c> with the run id; the real pipeline drops it for a batch (Gap: C104, I162).
    /// </summary>
    Task<MacroRunResult> RunAsync(MacroRunRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts a run and returns at once, for callers that must not wait (a slide take, a MIDI callback, the remote API).
    /// Ensures: captures <c>MacroRunContext.Ambient</c> from the caller synchronously, before it leaves the caller's flow.
    /// Ensures: checks 1 to 5 of <see cref="RunAsync"/> run before this returns, so a Rejected or Ignored handle already has a
    /// completed <see cref="MacroRunHandle.Completion"/>; otherwise the first action starts on the thread pool, never on the caller's thread.
    /// Ensures: with Restart, the old run is cancelled before the new run's first action. Same run semantics as <see cref="RunAsync"/>.
    /// </summary>
    MacroRunHandle Start(MacroRunRequest request, CancellationToken cancellationToken = default);

    /// <summary>The runs that are active now.</summary>
    IReadOnlyList<MacroRunStatus> ActiveRuns { get; }

    /// <summary>Raised when a run starts, moves to another action, or ends (for the panel highlight and the remote API). Raised for every run, Rejected and Ignored included.</summary>
    event EventHandler<MacroRunStatusChangedEventArgs>? RunStatusChanged;

    /// <summary>Cancels one run. Returns false when no active run has the id.</summary>
    bool Cancel(Guid runId);

    /// <summary>
    /// Cancels every active run, or every active run of <paramref name="macroId"/>. Returns the number cancelled.
    /// Ensures: with a null <paramref name="macroId"/>, also cancels every pending <see cref="IMacroDeferredEffects"/> effect (it calls <c>IMacroDeferredEffects.CancelAll()</c>, injected into the engine).
    /// The host calls it with null before it dispatches an operator Clear All or end live (any source that is not
    /// <c>LiveCommandSourceKind.Macro</c>: UI, MIDI, remote, Stream Deck), and at shutdown. The call site is the host and the
    /// Show Controls path, never Backend (I131, I163). Because the dispatcher serializes commands, a batch already in flight lands before the clear. Gap: C630.
    /// </summary>
    int CancelAll(string? macroId = null);
}

/// <summary>A started run.</summary>
/// <param name="RunId">Run id (also in <see cref="IMacroAutomationService.ActiveRuns"/> while active).</param>
/// <param name="CorrelationId">Run correlation id.</param>
/// <param name="Completion">Completes with the result when the run ends; never faults and never cancels (errors and cancels are outcomes).</param>
public sealed record MacroRunHandle(Guid RunId, string CorrelationId, Task<MacroRunResult> Completion);

/// <summary>Event data for <see cref="IMacroAutomationService.RunStatusChanged"/>.</summary>
/// <param name="status">The run status, or the last status when <paramref name="result"/> is set.</param>
/// <param name="result">The result when the run ended; else null.</param>
public sealed class MacroRunStatusChangedEventArgs(MacroRunStatus status, MacroRunResult? result) : EventArgs
{
    /// <summary>The run status.</summary>
    public MacroRunStatus Status { get; } = status;

    /// <summary>The result when the run ended.</summary>
    public MacroRunResult? Result { get; } = result;
}

/// <summary>
/// Validates a macro against a catalog without running anything. Used by the engine before a run and by the library before a save.
/// </summary>
public interface IMacroValidator
{
    /// <summary>Maximum nesting depth. Same value as <see cref="MacroLimits.MaxNestingDepth"/>.</summary>
    const int MaxNestingDepth = MacroLimits.MaxNestingDepth;

    /// <summary>
    /// Ensures: never dispatches and never reads live state (I126).
    /// Depth: the top-level macro is level 1, and <see cref="MacroLimits.MaxNestingDepth"/> is the most levels including the top (a macro chain or If block that makes a 9th level is NestingTooDeep).
    /// Count: <see cref="MacroLimits.MaxExpandedActions"/> counts every action, If and RunMacro included, and counts a nested macro once per occurrence (a repeat occurrence counts again).
    /// When several errors apply, the first in depth-first action order wins; at the same action the order is Unreadable, DuplicateActionId, MacroCycle, NestingTooDeep, TooManyActions.
    /// Errors (they refuse a save and reject a run), the first one in depth-first action order (Then before Else):
    /// UnknownMacroId for an unknown top-level <paramref name="macroId"/>; DuplicateActionId for an empty or repeated action id
    /// across the whole macro, If branches included; InvalidParameter for an id that breaks the schema id rules (a white-space-only
    /// id anywhere; an empty id where the schema needs one: condition, trigger, slide and presentation references, and the
    /// <see cref="ClearLayersAction.LayerIds"/> items; an empty <see cref="ClearLayersAction.LayerIds"/>), so a saved macro is always
    /// schema-valid; an empty single reference id of an action is the allowed placeholder (a warning, not an error); MacroCycle (A to B to A through <see cref="RunMacroAction"/>, in either
    /// <see cref="IfAction"/> branch, disabled actions included); NestingTooDeep; TooManyActions; InvalidParameter for a
    /// <see cref="MacroEventTrigger.VariableChanged.When"/> that holds a condition other than VariableCompare, All, Any, or Not.
    /// A <see cref="RunMacroAction"/> or <see cref="StopMacroAction"/> whose id is not in the catalog is not an error; its cycle walk stops there.
    /// Warnings (<see cref="MacroValidationResult.Warnings"/>, they refuse nothing): each enabled action's
    /// <see cref="IMacroActionHandler.ValidateShape"/> error (disabled actions are not shape-checked), each reference that
    /// does not resolve through <see cref="IMacroReferenceCatalog"/>, each trigger <c>MinInterval</c> under
    /// <see cref="MacroLimits.MinTriggerInterval"/> (it is clamped up, I168), and each enabled action of a known kind with no registered
    /// handler that is not in <see cref="MacroEngineNativeKinds.Types"/> (<see cref="MacroValidationError.NoHandler"/>, a warning, never an error), and each reference that does not resolve
    /// (<see cref="MacroValidationError.UnresolvedReference"/>, a warning, never an error). An <see cref="UnsupportedMacroAction"/>
    /// and an engine-native kind give no NoHandler warning (the first runs as Skipped, I164; the second is run by the engine).
    /// </summary>
    MacroValidationResult Validate(string macroId, MacroCatalog catalog);
}

/// <summary>
/// The state of one run, handed to each handler. Flows to code the run calls (slide actions of a taken slide) through
/// <see cref="Ambient"/>, so a nested trigger can see the run chain (I126).
/// </summary>
public sealed class MacroRunContext
{
    private static readonly AsyncLocal<MacroRunContext?> AmbientSlot = new();

    /// <summary>The run context of the current async flow, or null outside a run.</summary>
    public static MacroRunContext? Ambient => AmbientSlot.Value;

    /// <summary>Creates a context. Requires: <paramref name="chain"/> holds at least the run's macro id.</summary>
    public MacroRunContext(Guid runId, string correlationId, MacroRunRequest request, IReadOnlyList<string> chain, CancellationToken cancellationToken)
        : this(runId, correlationId, request, chain, null, cancellationToken)
    {
    }

    /// <summary>The engine's constructor: <paramref name="owners"/> is parallel to <paramref name="chain"/> and names the run that holds each entry.</summary>
    internal MacroRunContext(Guid runId, string correlationId, MacroRunRequest request, IReadOnlyList<string> chain, IReadOnlyList<MacroRunState?>? owners, CancellationToken cancellationToken)
    {
        RunId = runId;
        CorrelationId = correlationId;
        Request = request;
        Chain = chain;
        Owners = owners;
        CancellationToken = cancellationToken;
    }

    /// <summary>The run that holds each <see cref="Chain"/> entry; null for a context the engine did not build (every entry counts as active).</summary>
    internal IReadOnlyList<MacroRunState?>? Owners { get; }

    /// <summary>Run id.</summary>
    public Guid RunId { get; }

    /// <summary>Run correlation id.</summary>
    public string CorrelationId { get; }

    /// <summary>The request that started the run.</summary>
    public MacroRunRequest Request { get; }

    /// <summary>
    /// Macro ids from the outermost run to the macro that holds the current action, including runs that started this one.
    /// The engine records the run that holds each entry; the runtime cycle check ignores an entry whose run has ended (I126).
    /// </summary>
    public IReadOnlyList<string> Chain { get; }

    /// <summary>Cancelled when the run is cancelled.</summary>
    public CancellationToken CancellationToken { get; }

    /// <summary>The macro that holds the current action (last of <see cref="Chain"/>).</summary>
    public string CurrentMacroId => Chain[^1];

    /// <summary>The live command source for an action of <see cref="CurrentMacroId"/>: kind Macro, id the macro, actor <see cref="MacroRunRequest.Actor"/>.</summary>
    public LiveCommandSource Source => new()
    {
        Kind = LiveCommandSourceKind.Macro,
        Id = CurrentMacroId,
        Actor = Request.Actor,
    };

    /// <summary>Sets <see cref="Ambient"/> for the current async flow until the returned scope is disposed.</summary>
    public IDisposable EnterAmbient()
    {
        MacroRunContext? previous = AmbientSlot.Value;
        AmbientSlot.Value = this;
        return new AmbientScope(previous);
    }

    /// <summary>The root context of a run: the chain of the ambient context (when the run starts inside another run), then <paramref name="macroId"/> owned by <paramref name="owner"/>.</summary>
    internal static MacroRunContext ForRun(MacroRunState owner, MacroRunContext? ambient, string macroId)
    {
        IReadOnlyList<string> inherited = ambient?.Chain ?? [];
        MacroRunState?[] owners = ambient?.Owners is { } known ? [.. known] : new MacroRunState?[inherited.Count];
        return new MacroRunContext(owner.RunId, owner.CorrelationId, owner.Request, [.. inherited, macroId], [.. owners, owner], owner.Token);
    }

    /// <summary>The context for an action of macro <paramref name="holderMacroId"/> inside this run: the chain grows by one entry owned by <paramref name="owner"/>.</summary>
    internal MacroRunContext Enter(string holderMacroId, MacroRunState owner)
    {
        MacroRunState?[] owners = Owners is null ? new MacroRunState?[Chain.Count] : [.. Owners];
        return new MacroRunContext(RunId, CorrelationId, Request, [.. Chain, holderMacroId], [.. owners, owner], CancellationToken);
    }

    /// <summary>Whether <paramref name="macroId"/> is held by an active run of this chain (I126). An entry is ignored only when the engine registered its run and that run has ended.</summary>
    internal bool HoldsActive(string macroId)
    {
        for (int index = 0; index < Chain.Count; index++)
        {
            bool ended = Owners is not null && Owners[index] is { Ended: true };
            if (!ended && string.Equals(Chain[index], macroId, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private sealed class AmbientScope(MacroRunContext? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            AmbientSlot.Value = previous;
        }
    }
}
