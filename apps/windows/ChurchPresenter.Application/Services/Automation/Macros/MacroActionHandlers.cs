using ChurchPresenter.Backend.Commands;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>
/// Handles one concrete <see cref="MacroAction"/> kind. One handler per kind, so no member switches over every kind (I132).
/// Handlers take <see cref="IMacroReferenceCatalog"/> by constructor and resolve stored ids through it when the step runs (I161);
/// they read no other configuration (I167), except that the audioCue, mediaItem, and videoInput handlers resolve media at step time through the read-only <see cref="IMacroMediaSource"/>. They change live state only through <c>ICueDispatcher</c> or an Application
/// service that dispatches through it (I118).
/// </summary>
public interface IMacroActionHandler
{
    /// <summary>The concrete action type this handler handles.</summary>
    Type ActionType { get; }

    /// <summary>
    /// Checks parameters that need no live state and no configuration: ranges, empty or white-space reference ids, the
    /// one-of rules (<see cref="TakePlaylistItemAction"/>), known names (<see cref="MacroTimerOverride.Kind"/>).
    /// Ensures: never reads configuration or dispatches. Returns <see cref="MacroValidationResult.Valid"/> when nothing is wrong,
    /// else InvalidParameter with a path. The validator reports it as a warning; at run time the step fails with
    /// <see cref="MacroStepError.InvalidParameter"/> and dispatches nothing.
    /// </summary>
    MacroValidationResult ValidateShape(MacroAction action);
}

/// <summary>
/// A handler whose action becomes one <see cref="LiveCommand"/>. The engine batches adjacent command actions into one
/// dispatch (I162). Kinds: clear layers, clear group, clear all, set Look, stage layout, stage message, message, next build (Phase 2).
/// A handler gets its command from <c>IShowControlCommandBuilder</c> (message, Look, stage message) or from <c>LiveCommandExecutor</c> (clear, stage layout). The builder takes the
/// <c>Source</c> and does not stamp the correlation id: the handler stamps <c>CorrelationId</c> with <c>with</c>.
/// </summary>
public interface IMacroCommandHandler : IMacroActionHandler
{
    /// <summary>
    /// Builds the command.
    /// Ensures: the command's <c>Source</c> is <c>context.Source</c> and its <c>CorrelationId</c> is <c>context.CorrelationId</c>.
    /// Ensures: an id that does not resolve through <see cref="IMacroReferenceCatalog"/> returns a Failed <see cref="MacroStepResult"/>
    /// (UnknownReference, or DisabledReference for a disabled layer) and a null command; nothing else changes.
    /// </summary>
    MacroStepResult Build(MacroAction action, MacroRunContext context, out LiveCommand? command);
}

/// <summary>
/// A handler whose action runs on its own: it awaits a service or changes live state outside the batch (take slide, playlist item,
/// media, audio cue, timer (<c>IShowTimerService</c>, I166), prop (it may schedule an auto-clear through <see cref="IMacroDeferredEffects"/>),
/// release clear (no LiveCommand kind exists), set variable, video input, set slide destination (no LiveCommand exists for it, C812); Phase 3: MIDI out, capture). The engine flushes the current command batch before it.
/// The kinds in <see cref="MacroEngineNativeKinds"/> (run macro, stop, wait, wait-until, if) have no handler: the engine runs them itself.
/// The message and stage message handlers expand <c>{variable}</c> tokens with <c>IMacroVariableStore.Expand</c>.
/// </summary>
public interface IMacroEffectHandler : IMacroActionHandler
{
    /// <summary>
    /// Runs the action.
    /// Ensures: every <c>ICueDispatcher</c> dispatch carries <c>context.Source</c> and <c>context.CorrelationId</c> (I162).
    /// Gap: C807 (a timer action without an override goes through <c>IShowTimerService</c>, which takes no source).
    /// Ensures: honours <c>context.CancellationToken</c>; on cancel returns a Cancelled result (error Cancelled) and does not throw.
    /// Ensures: a failure returns a Failed result with a <see cref="MacroStepError"/> and never throws.
    /// </summary>
    Task<MacroStepResult> ExecuteAsync(MacroAction action, MacroRunContext context, IMacroRunScope scope);
}

/// <summary>What an effect handler may ask of the running engine.</summary>
public interface IMacroRunScope
{
    /// <summary>
    /// Runs a list of actions inside the current run (If branches, nested macros) and returns their results in order.
    /// For a nested macro, the caller passes the actions of the catalog version current when the RunMacro step starts.
    /// </summary>
    Task<IReadOnlyList<MacroStepResult>> RunNestedAsync(IReadOnlyList<MacroAction> actions, string holderMacroId, MacroRunContext context);

    /// <summary>
    /// Requires: <paramref name="outcome"/> is Stopped.
    /// Ends the whole top-level run after this action with outcome Stopped (a <see cref="StopMacroAction"/> with a null id or
    /// the top-level macro id, or a wait-until timeout with StopMacro). Inside a nested macro it still ends the top-level run.
    /// </summary>
    void EndRun(MacroRunOutcome outcome);
}

/// <summary>
/// Owns effects that a macro schedules to happen after its step, outside the run (the <see cref="PropAction.AutoClearAfter"/> hide).
/// Effects survive the normal end of the run.
/// Ensures: <see cref="Schedule"/> never throws; an effect that throws is logged and dropped.
/// </summary>
/// <remarks>
/// Ensures: one pending effect per key (for example <c>prop:{propId}</c>); a new <see cref="Schedule"/> with the same key replaces
/// the pending one. Ensures: <see cref="Cancel"/> runs when any source (macro, operator panel, remote) shows or hides that prop,
/// so a later show or hide replaces the scheduled hide. Ensures: <see cref="CancelAll"/> runs from
/// <c>IMacroAutomationService.CancelAll(null)</c> (operator Clear All, end live, shutdown). The effect dispatches with the
/// source and correlation id of the run that scheduled it.
/// </remarks>
public interface IMacroDeferredEffects
{
    /// <summary>
    /// Schedules <paramref name="effect"/> after <paramref name="delay"/>, replacing a pending or running effect with the same key (its token is cancelled).
    /// Ensures: a negative delay (including <see cref="Timeout.InfiniteTimeSpan"/>) schedules nothing and changes nothing; a zero delay fires at once.
    /// </summary>
    void Schedule(string key, TimeSpan delay, Func<CancellationToken, Task> effect);

    /// <summary>Cancels the pending or running effect with the key, including its token. Returns false when none is held.</summary>
    bool Cancel(string key);

    /// <summary>Cancels every pending effect. Returns the number cancelled.</summary>
    int CancelAll();
}

/// <summary>
/// <see cref="IMacroDeferredEffects"/> over <see cref="TimeProvider.CreateTimer"/>, so a test drives it with a fake time provider.
/// Thread-safe: one lock guards the map. An entry stays in the map while its effect runs, so <see cref="Cancel"/>, <see cref="CancelAll"/>,
/// and a replacing <see cref="Schedule"/> also cancel the token of a running effect. The entry leaves the map when the effect ends
/// (only if it is still the same entry). Every timer and <see cref="CancellationTokenSource"/> is disposed when its entry ends or is cancelled.
/// A negative delay (including <see cref="Timeout.InfiniteTimeSpan"/>) schedules nothing; a zero delay fires at once.
/// </summary>
public sealed class MacroDeferredEffects(TimeProvider time) : IMacroDeferredEffects
{
    private readonly TimeProvider _time = time ?? throw new ArgumentNullException(nameof(time));
    private readonly object _gate = new();
    private readonly Dictionary<string, Pending> _pending = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public void Schedule(string key, TimeSpan delay, Func<CancellationToken, Task> effect)
    {
        if (key is null || effect is null || delay < TimeSpan.Zero)
            return;

        Pending? replaced = null;
        Pending pending = new(effect);
        try
        {
            lock (_gate)
            {
                _pending.Remove(key, out replaced);
                _pending[key] = pending;
                pending.Timer = _time.CreateTimer(_ => Fire(key, pending), null, delay, Timeout.InfiniteTimeSpan);
            }
        }
        catch (Exception exception)
        {
            bool owned;
            lock (_gate)
            {
                owned = _pending.TryGetValue(key, out Pending? current) && ReferenceEquals(current, pending);
                if (owned)
                    _pending.Remove(key);
            }

            // The timer was never created; stop the entry so its token source is disposed.
            pending.Stop();
            System.Diagnostics.Trace.TraceWarning($"Macro deferred effect '{key}' could not be scheduled: {exception.Message}");
        }
        finally
        {
            replaced?.Stop();
        }
    }

    /// <inheritdoc />
    public bool Cancel(string key)
    {
        if (key is null)
            return false;

        Pending? pending;
        lock (_gate)
        {
            if (!_pending.Remove(key, out pending))
                return false;
        }

        pending.Stop();
        return true;
    }

    /// <inheritdoc />
    public int CancelAll()
    {
        Pending[] all;
        lock (_gate)
        {
            all = [.. _pending.Values];
            _pending.Clear();
        }

        foreach (Pending pending in all)
            pending.Stop();

        return all.Length;
    }

    private void Fire(string key, Pending pending)
    {
        lock (_gate)
        {
            // A replace or cancel that won the race removed or swapped this entry; then the effect must not run.
            if (!_pending.TryGetValue(key, out Pending? current) || !ReferenceEquals(current, pending))
                return;

            pending.MarkStarted();
        }

        _ = RunAsync(key, pending);
    }

    private async Task RunAsync(string key, Pending pending)
    {
        try
        {
            await pending.Effect(pending.Token).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Trace.TraceWarning($"Macro deferred effect '{key}' failed and was dropped: {exception.Message}");
        }
        finally
        {
            lock (_gate)
            {
                if (_pending.TryGetValue(key, out Pending? current) && ReferenceEquals(current, pending))
                    _pending.Remove(key);
            }

            pending.Finish();
        }
    }

    private sealed class Pending(Func<CancellationToken, Task> effect)
    {
        private readonly CancellationTokenSource _cancellation = new();
        private readonly object _state = new();
        private bool _started;
        private bool _disposed;

        public Func<CancellationToken, Task> Effect { get; } = effect;

        public CancellationToken Token => _cancellation.Token;

        public ITimer? Timer { get; set; }

        public void MarkStarted()
        {
            lock (_state)
                _started = true;
        }

        /// <summary>Cancels the effect's token and disposes the timer. A pending effect (not started) also disposes the source now.</summary>
        public void Stop()
        {
            bool dispose;
            lock (_state)
            {
                dispose = !_started && !_disposed;
                _disposed |= dispose;
            }

            Timer?.Dispose();
            try
            {
                _cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The running effect already ended and disposed the source.
            }

            if (dispose)
                _cancellation.Dispose();
        }

        /// <summary>Called when a started effect ends: disposes the timer and the source once.</summary>
        public void Finish()
        {
            bool dispose;
            lock (_state)
            {
                dispose = !_disposed;
                _disposed = true;
            }

            Timer?.Dispose();
            if (dispose)
                _cancellation.Dispose();
        }
    }
}

/// <summary>
/// Finds the handler for an action.
/// Ensures: every concrete <see cref="MacroAction"/> type except <see cref="UnsupportedMacroAction"/> and the types in <see cref="MacroEngineNativeKinds.Types"/>
/// has exactly one handler (checked by a test over the hierarchy once Phase 2 ends); <see cref="UnsupportedMacroAction"/>, an engine-native type, and an unknown type give null.
/// Requires: a handler's <c>ActionType</c> is an expression-bodied <c>=> typeof(X)</c> (the coverage test reads it from an uninitialized instance).
/// Ensures: the constructor throws <see cref="InvalidOperationException"/> for two handlers of one action type, and for a handler of an engine-native type.
/// Until then a known kind whose phase has not been built has no handler, and the engine and validator tolerate that (Skipped, warning).
/// </summary>
public interface IMacroActionHandlerRegistry
{
    /// <summary>The handler, or null.</summary>
    IMacroActionHandler? Find(MacroAction action);

    /// <summary>
    /// Looks a handler up by the concrete action type.
    /// Ensures: returns false and a null <paramref name="handler"/> for a type with no registered handler, for <see cref="UnsupportedMacroAction"/>,
    /// and for a type that is not a <see cref="MacroAction"/>; never throws. Same answer as <see cref="Find"/> for an action of that type.
    /// The engine and validator treat false for a known kind as "no handler for kind {kind}" (Skipped step, validator warning, C802).
    /// </summary>
    bool TryGet(Type actionType, out IMacroActionHandler handler);

    /// <summary>Every registered handler.</summary>
    IReadOnlyList<IMacroActionHandler> All { get; }
}

/// <summary>The registry over the DI-registered handlers. The constructor rejects a duplicate action type and a handler of an engine-native type.</summary>
public sealed class MacroActionHandlerRegistry : IMacroActionHandlerRegistry
{
    private readonly IReadOnlyList<IMacroActionHandler> _handlers;
    private readonly Dictionary<Type, IMacroActionHandler> _byType = [];

    /// <summary>Builds the registry.</summary>
    /// <exception cref="InvalidOperationException">Two handlers share an action type, or a handler names an engine-native type.</exception>
    public MacroActionHandlerRegistry(IEnumerable<IMacroActionHandler> handlers)
    {
        _handlers = handlers?.ToList() ?? throw new ArgumentNullException(nameof(handlers));
        foreach (IMacroActionHandler handler in _handlers)
        {
            Type type = handler.ActionType;
            if (MacroEngineNativeKinds.Types.Contains(type))
                throw new InvalidOperationException($"{handler.GetType().Name} handles {type.Name}, which the engine runs itself.");

            if (!_byType.TryAdd(type, handler))
                throw new InvalidOperationException($"Two macro handlers handle {type.Name}.");
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<IMacroActionHandler> All => _handlers;

    /// <inheritdoc />
    public IMacroActionHandler? Find(MacroAction action) =>
        action is not null && TryGet(action.GetType(), out IMacroActionHandler handler) ? handler : null;

    /// <inheritdoc />
    public bool TryGet(Type actionType, out IMacroActionHandler handler)
    {
        handler = null!;
        if (actionType is null || actionType == typeof(UnsupportedMacroAction) || !typeof(MacroAction).IsAssignableFrom(actionType))
            return false;

        return _byType.TryGetValue(actionType, out handler!);
    }
}

/// <summary>
/// The action types that the engine runs itself, with no registered handler: run macro, stop macro, wait, wait-until, if.
/// The validator treats them as handled (no NoHandler warning); the registry never holds a handler for them.
/// RunMacro and StopMacro run in Phase 1; Wait, WaitUntil, and If run in Phase 2 (C802, C805).
/// </summary>
public static class MacroEngineNativeKinds
{
    /// <summary>The engine-native action types.</summary>
    public static IReadOnlySet<Type> Types { get; } = new HashSet<Type>
    {
        typeof(RunMacroAction),
        typeof(StopMacroAction),
        typeof(WaitAction),
        typeof(WaitUntilAction),
        typeof(IfAction),
    };
}

/// <summary>One entry of the Action Palette.</summary>
/// <param name="Kind">The <see cref="MacroActionKinds"/> value.</param>
/// <param name="Category">Palette group.</param>
/// <param name="DisplayName">Operator-facing name.</param>
/// <param name="Glyph">Icon glyph key.</param>
public sealed record MacroActionDescriptor(string Kind, MacroActionCategory Category, string DisplayName, string Glyph);

/// <summary>Palette groups.</summary>
public enum MacroActionCategory
{
    /// <summary>Clear layers, groups, all; release clear.</summary>
    Clear,

    /// <summary>Looks, stage layouts, stage message.</summary>
    Screens,

    /// <summary>Presentations, playlist items, builds, slide destination.</summary>
    Content,

    /// <summary>Media, audio, and live video inputs.</summary>
    Media,

    /// <summary>Timers, messages, props.</summary>
    Overlays,

    /// <summary>Wait, if, variables, stop, run macro.</summary>
    Logic,

    /// <summary>MIDI, capture, and other devices.</summary>
    Devices,
}
