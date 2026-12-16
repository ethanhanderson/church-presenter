using ChurchPresenter.Backend.Pipeline.Commands;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>
/// The macro engine: validates, registers, and starts runs, and cancels them. A run walks its actions in a <see cref="MacroRunner"/>.
/// Implements <see cref="IMacroAutomationService"/> (I126, I162, I163). In DI (<c>Hosting/MacroServiceRegistration.cs</c>).
/// Ensures: passes <paramref name="time"/> and <paramref name="conditions"/> to each <see cref="MacroRunner"/> for the engine-native
/// wait, wait-until, and if steps. <paramref name="conditions"/> is optional; the host registration passes the registered
/// <c>MacroConditionEvaluator</c> (C805). With null, wait-until and if run as Skipped. The runner runs wait, wait-until, and if itself (C802).
/// </summary>
public sealed class MacroAutomationService(
    IMacroLibraryService library,
    IMacroValidator validator,
    IMacroActionHandlerRegistry handlers,
    ICueDispatcher dispatcher,
    TimeProvider time,
    IMacroDeferredEffects deferredEffects,
    IMacroConditionEvaluator? conditions = null) : IMacroAutomationService
{
    private readonly IMacroConditionEvaluator? _conditions = conditions;
    private readonly IMacroDeferredEffects _deferredEffects = deferredEffects ?? throw new ArgumentNullException(nameof(deferredEffects));
    private readonly IMacroLibraryService _library = library ?? throw new ArgumentNullException(nameof(library));
    private readonly IMacroValidator _validator = validator ?? throw new ArgumentNullException(nameof(validator));
    private readonly IMacroActionHandlerRegistry _handlers = handlers ?? throw new ArgumentNullException(nameof(handlers));
    private readonly ICueDispatcher _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    private readonly TimeProvider _time = time ?? throw new ArgumentNullException(nameof(time));
    private readonly object _gate = new();
    private readonly Dictionary<Guid, MacroRunState> _runs = [];

    /// <inheritdoc />
    public IReadOnlyList<MacroRunStatus> ActiveRuns
    {
        get
        {
            lock (_gate)
                return [.. _runs.Values.Select(run => run.Status).OrderBy(status => status.StartedAt)];
        }
    }

    /// <inheritdoc />
    public event EventHandler<MacroRunStatusChangedEventArgs>? RunStatusChanged;

    /// <inheritdoc />
    public Task<MacroRunResult> RunAsync(MacroRunRequest request, CancellationToken cancellationToken = default) =>
        Start(request, cancellationToken).Completion;

    /// <inheritdoc />
    public MacroRunHandle Start(MacroRunRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        MacroRunContext? ambient = MacroRunContext.Ambient;
        MacroCatalog catalog = _library.Current;
        MacroValidationResult validation = _validator.Validate(request.MacroId, catalog);
        MacroDefinition? macro = validation.IsValid ? MacroValidationWalk.Find(catalog, request.MacroId) : null;
        if (macro is null)
            return Refuse(request, MacroRunOutcome.Rejected, validation.IsValid ? new MacroValidationResult(MacroValidationError.UnknownMacroId, request.MacroId, "No macro has this id.") : validation);

        if (ambient?.HoldsActive(macro.Id) == true)
            return Refuse(request, MacroRunOutcome.Rejected, new MacroValidationResult(MacroValidationError.MacroCycle, macro.Id, "The macro is already running in this run chain."));

        Admission admission = Admit(request, macro, cancellationToken);
        if (admission.State is null)
            return Refuse(request, admission.RefusalOutcome, admission.Validation);

        return Launch(admission.State, macro, MacroRunContext.ForRun(admission.State, ambient, macro.Id));
    }

    /// <inheritdoc />
    public bool Cancel(Guid runId)
    {
        MacroRunState? run;
        lock (_gate)
        {
            if (!_runs.TryGetValue(runId, out run) || run.Ended)
                return false;

            run.CancelMarked = true;
        }

        run.Cancel();
        return true;
    }

    /// <inheritdoc />
    public int CancelAll(string? macroId = null)
    {
        int cancelled = CancelRuns(run => macroId is null || Same(run.MacroId, macroId));
        if (macroId is null)
            _deferredEffects.CancelAll();

        return cancelled;
    }

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private int CancelRuns(Func<MacroRunState, bool> select)
    {
        List<MacroRunState> targets;
        lock (_gate)
        {
            targets = [.. _runs.Values.Where(run => !run.CancelMarked && !run.Ended && select(run))];
            foreach (MacroRunState target in targets)
                target.CancelMarked = true;
        }

        foreach (MacroRunState target in targets)
            target.Cancel();

        return targets.Count;
    }

    private Admission Admit(MacroRunRequest request, MacroDefinition macro, CancellationToken cancellationToken)
    {
        MacroRunState state;
        List<MacroRunState> restarted = [];
        lock (_gate)
        {
            List<MacroRunState> same = [.. _runs.Values.Where(run => !run.CancelMarked && Same(run.MacroId, macro.Id))];
            if (same.Count > 0 && macro.Retrigger == MacroRetriggerPolicy.Ignore)
                return Admission.Refused(MacroRunOutcome.Ignored, null);

            if (same.Count > 0 && macro.Retrigger == MacroRetriggerPolicy.Restart)
                restarted = same;

            int counting = _runs.Values.Count(run => !run.CancelMarked) - restarted.Count;
            if (counting >= MacroLimits.MaxConcurrentRuns)
                return Admission.Refused(MacroRunOutcome.Rejected, new MacroValidationResult(MacroValidationError.TooManyRuns, macro.Id, "Too many macro runs are active."));

            state = Register(request, macro, cancellationToken);
            foreach (MacroRunState old in restarted)
                old.CancelMarked = true;
        }

        foreach (MacroRunState old in restarted)
            old.Cancel();

        return new Admission(state, MacroRunOutcome.Rejected, null);
    }

    private MacroRunState Register(MacroRunRequest request, MacroDefinition macro, CancellationToken cancellationToken)
    {
        Guid runId = Guid.NewGuid();
        string correlationId = request.CorrelationId ?? runId.ToString("N");
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var state = new MacroRunState(runId, macro.Id, correlationId, request, _time.GetUtcNow(), cancellation);
        _runs.Add(runId, state);
        return state;
    }

    private MacroRunHandle Launch(MacroRunState state, MacroDefinition macro, MacroRunContext root)
    {
        Task<MacroRunResult> completion = Task.Run(() => ExecuteAsync(state, macro, root));
        return new MacroRunHandle(state.RunId, state.CorrelationId, completion);
    }

    private async Task<MacroRunResult> ExecuteAsync(MacroRunState state, MacroDefinition macro, MacroRunContext root)
    {
        MacroRunResult result;
        try
        {
            result = await RunGuardedAsync(state, macro, root).ConfigureAwait(false);
        }
        finally
        {
            // Ended is set inside the gate that removes the run, so Cancel never sees a run that has ended but is still listed.
            lock (_gate)
            {
                state.End();
                _runs.Remove(state.RunId);
            }

            state.Dispose();
        }

        Raise(state.MoveTo(null, null), result);
        return result;
    }

    private async Task<MacroRunResult> RunGuardedAsync(MacroRunState state, MacroDefinition macro, MacroRunContext root)
    {
        try
        {
            // The run owns its ambient context: code the run calls (a nested Start, a slide action) sees the chain of this run.
            using (root.EnterAmbient())
            {
                Raise(state.Status, null);
                var runner = new MacroRunner(state, _library, _handlers, _dispatcher, _time, _conditions, CancelOthers, status => Raise(status, null));
                return await runner.RunAsync(macro, root).ConfigureAwait(false);
            }
        }
        catch (Exception exception)
        {
            var step = new MacroStepResult(macro.Id, macro.Id, MacroStepOutcome.Failed, MacroStepError.DispatchFailed, exception.Message);
            return new MacroRunResult(state.RunId, state.MacroId, state.CorrelationId, MacroRunOutcome.Failed, [step]);
        }
    }
    private int CancelOthers(string macroId, Guid exceptRunId) =>
        CancelRuns(run => run.RunId != exceptRunId && Same(run.MacroId, macroId));

    private MacroRunHandle Refuse(MacroRunRequest request, MacroRunOutcome outcome, MacroValidationResult? validation)
    {
        Guid runId = Guid.NewGuid();
        string correlationId = request.CorrelationId ?? runId.ToString("N");
        var result = new MacroRunResult(runId, request.MacroId, correlationId, outcome, [], validation);
        var status = new MacroRunStatus(runId, request.MacroId, request.Trigger, _time.GetUtcNow(), null, null, null);
        Raise(status, result);
        return new MacroRunHandle(runId, correlationId, Task.FromResult(result));
    }

    private void Raise(MacroRunStatus status, MacroRunResult? result)
    {
        EventHandler<MacroRunStatusChangedEventArgs>? subscribers = RunStatusChanged;
        if (subscribers is null)
            return;

        var args = new MacroRunStatusChangedEventArgs(status, result);
        foreach (EventHandler<MacroRunStatusChangedEventArgs> subscriber in subscribers.GetInvocationList())
        {
            try
            {
                subscriber(this, args);
            }
            catch (Exception exception)
            {
                System.Diagnostics.Trace.TraceWarning($"A macro run status subscriber failed: {exception.Message}");
            }
        }
    }

    private sealed record Admission(MacroRunState? State, MacroRunOutcome RefusalOutcome, MacroValidationResult? Validation)
    {
        public static Admission Refused(MacroRunOutcome outcome, MacroValidationResult? validation) => new(null, outcome, validation);
    }
}
