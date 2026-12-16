using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Pipeline.Commands;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>
/// Walks the actions of one run. Adjacent command actions collect in a pending segment and dispatch as one
/// <c>ExecuteMacroAsync</c> batch (I162); any other action flushes the segment first. A <see cref="RunMacroAction"/> expands inline,
/// so its command actions join the current segment. One runner serves one run; it is not thread-safe, and the run walks it from one flow.
/// Ensures (Phase 2, engine-native steps; each first flushes the pending batch):
/// <see cref="WaitAction"/> waits on <paramref name="time"/> with the run token (Succeeded; a cancel is Cancelled, I163; never longer than
/// <see cref="MacroLimits.MaxWait"/>, which validation enforces). <see cref="WaitUntilAction"/> awaits
/// <see cref="IMacroConditionEvaluator.WaitUntilAsync"/> and applies <see cref="WaitUntilAction.OnTimeout"/> on false (Continue: Succeeded
/// "timed out"; StopMacro: Succeeded "timed out" and the run ends Stopped; Fail: Failed with TimedOut). <see cref="IfAction"/> evaluates once
/// with <see cref="IMacroConditionEvaluator.Evaluate"/>, then runs the chosen branch inline through the same walk as a nested macro (its
/// adjacent command actions batch together, I162) and lists the other branch as Skipped. With a null <paramref name="conditions"/>,
/// wait-until and if (and both branches, nested Ifs included) are Skipped with Detail "no condition evaluator (C805)". A branch the runner refuses
/// (nesting too deep, too many actions) lists none of its actions, like a refused <see cref="RunMacroAction"/>.
/// </summary>
internal sealed class MacroRunner(
    MacroRunState state,
    IMacroLibraryService library,
    IMacroActionHandlerRegistry handlers,
    ICueDispatcher dispatcher,
    TimeProvider time,
    IMacroConditionEvaluator? conditions,
    Func<string, Guid, int> cancelOtherRuns,
    Action<MacroRunStatus> moved) : IMacroRunScope
{
    private readonly List<MacroStepResult?> _steps = [];
    private readonly List<PendingCommand> _pending = [];
    private readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);
    private bool _stop;
    private bool _failed;
    private bool _cancelObserved;
    private int _depth = 1;
    private int _expanded;

    /// <summary>Runs <paramref name="macro"/> to its end. Never throws.</summary>
    public async Task<MacroRunResult> RunAsync(MacroDefinition macro, MacroRunContext root)
    {
        _names[macro.Id] = macro.Name;
        _expanded = macro.Actions.Count;
        try
        {
            await RunListAsync(macro.Actions, root).ConfigureAwait(false);
            await FinishPendingAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (state.Token.IsCancellationRequested)
        {
            _cancelObserved = true;
            DiscardPending();
        }
        catch (Exception exception)
        {
            DiscardPending();
            _failed = true;
            AddStep(new MacroStepResult(state.Status.CurrentActionId ?? macro.Id, state.Status.CurrentMacroId ?? macro.Id, MacroStepOutcome.Failed, MacroStepError.DispatchFailed, exception.Message));
        }

        return BuildResult();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MacroStepResult>> RunNestedAsync(IReadOnlyList<MacroAction> actions, string holderMacroId, MacroRunContext context)
    {
        int start = _steps.Count;
        bool sameHolder = string.Equals(context.CurrentMacroId, holderMacroId, StringComparison.OrdinalIgnoreCase);
        await FlushAsync().ConfigureAwait(false);
        await RunListAsync(actions, sameHolder ? context : context.Enter(holderMacroId, state)).ConfigureAwait(false);
        await FinishPendingAsync().ConfigureAwait(false);
        return [.. _steps.Skip(start).OfType<MacroStepResult>()];
    }

    /// <inheritdoc />
    public void EndRun(MacroRunOutcome outcome)
    {
        if (outcome != MacroRunOutcome.Stopped)
            throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Only Stopped ends a run from a handler.");

        _stop = true;
    }

    private bool ShouldEnd()
    {
        if (_failed || _stop)
            return true;

        if (!state.Token.IsCancellationRequested)
            return false;

        _cancelObserved = true;
        return true;
    }

    private async Task RunListAsync(IReadOnlyList<MacroAction> actions, MacroRunContext context)
    {
        foreach (MacroAction action in actions)
        {
            if (ShouldEnd())
                return;

            await RunActionAsync(action, context).ConfigureAwait(false);
        }
    }

    private async Task RunActionAsync(MacroAction action, MacroRunContext context)
    {
        moved(state.MoveTo(action.Id, context.CurrentMacroId));
        if (!action.Enabled)
        {
            AddStep(Step(action, context, MacroStepOutcome.Skipped, detail: "disabled"));
            return;
        }

        await (action switch
        {
            RunMacroAction run => InlineAsync(run, context),
            StopMacroAction stop => StopAsync(stop, context),
            WaitAction wait => WaitAsync(wait, context),
            WaitUntilAction until => WaitUntilAsync(until, context),
            IfAction branch => IfAsync(branch, context),
            UnsupportedMacroAction => SkipAsync(action, context, $"unsupported kind {action.Kind}"),
            _ => RunHandledAsync(action, context),
        }).ConfigureAwait(false);
    }

    private async Task SkipAsync(MacroAction action, MacroRunContext context, string detail)
    {
        await FlushAsync().ConfigureAwait(false);
        if (!_failed)
            AddStep(Step(action, context, MacroStepOutcome.Skipped, detail: detail));
    }

    private async Task WaitAsync(WaitAction wait, MacroRunContext context)
    {
        await FlushAsync().ConfigureAwait(false);
        if (_failed)
            return;

        try
        {
            await Task.Delay(ClampWait(wait.Duration), time, state.Token).ConfigureAwait(false);
            AddStep(Step(wait, context, MacroStepOutcome.Succeeded));
        }
        catch (OperationCanceledException) when (state.Token.IsCancellationRequested)
        {
            CancelStep(wait, context);
        }
    }

    private static TimeSpan ClampWait(TimeSpan duration) =>
        duration < TimeSpan.Zero ? TimeSpan.Zero : duration > MacroLimits.MaxWait ? MacroLimits.MaxWait : duration;

    private void CancelStep(MacroAction action, MacroRunContext context)
    {
        _cancelObserved = true;
        AddStep(Step(action, context, MacroStepOutcome.Cancelled, MacroStepError.Cancelled));
    }

    private async Task WaitUntilAsync(WaitUntilAction until, MacroRunContext context)
    {
        if (conditions is null)
        {
            await SkipAsync(until, context, NoEvaluator).ConfigureAwait(false);
            return;
        }

        await FlushAsync().ConfigureAwait(false);
        if (_failed)
            return;

        try
        {
            bool met = await conditions.WaitUntilAsync(until.Condition, ClampWait(until.Timeout), state.Token).ConfigureAwait(false);
            _stop |= !met && until.OnTimeout == MacroTimeoutBehavior.StopMacro;
            AddStep(met ? Step(until, context, MacroStepOutcome.Succeeded) : TimedOut(until, context));
        }
        catch (OperationCanceledException) when (state.Token.IsCancellationRequested)
        {
            CancelStep(until, context);
        }
        catch (Exception exception)
        {
            AddStep(Step(until, context, MacroStepOutcome.Failed, MacroStepError.DispatchFailed, exception.Message));
        }
    }

    private MacroStepResult TimedOut(WaitUntilAction until, MacroRunContext context)
    {
        if (until.OnTimeout == MacroTimeoutBehavior.Fail)
            return Step(until, context, MacroStepOutcome.Failed, MacroStepError.TimedOut, "timed out");

        return Step(until, context, MacroStepOutcome.Succeeded, detail: "timed out");
    }

    private const string NoEvaluator = "no condition evaluator (C805)";

    private async Task IfAsync(IfAction branch, MacroRunContext context)
    {
        if (conditions is null)
        {
            await SkipAsync(branch, context, NoEvaluator).ConfigureAwait(false);
            if (_failed)
                return;

            AddSkipped(branch.Then, context, NoEvaluator);
            AddSkipped(branch.Else ?? [], context, NoEvaluator);
            return;
        }

        await FlushAsync().ConfigureAwait(false);
        if (_failed)
            return;

        bool? taken = Evaluate(conditions, branch, context);
        if (taken is { } chosenThen)
            await RunBranchAsync(branch, chosenThen, context).ConfigureAwait(false);
    }

    private bool? Evaluate(IMacroConditionEvaluator evaluator, IfAction branch, MacroRunContext context)
    {
        try
        {
            return evaluator.Evaluate(branch.Condition);
        }
        catch (Exception exception)
        {
            AddStep(Step(branch, context, MacroStepOutcome.Failed, MacroStepError.InvalidParameter, exception.Message));
            return null;
        }
    }

    private async Task RunBranchAsync(IfAction branch, bool taken, MacroRunContext context)
    {
        IReadOnlyList<MacroAction> chosen = taken ? branch.Then : branch.Else ?? [];
        MacroStepResult? refused = RefuseBranch(branch, chosen, context);
        AddStep(refused ?? Step(branch, context, MacroStepOutcome.Succeeded, detail: taken ? "then" : "else"));
        if (refused is not null)
            return;

        AddSkipped(taken ? branch.Else ?? [] : branch.Then, context, "branch not taken");
        _expanded += chosen.Count;
        _depth++;
        try
        {
            await RunListAsync(chosen, context).ConfigureAwait(false);
            await FinishPendingAsync().ConfigureAwait(false);
        }
        finally
        {
            _depth--;
        }
    }

    private MacroStepResult? RefuseBranch(IfAction branch, IReadOnlyList<MacroAction> chosen, MacroRunContext context)
    {
        if (_depth >= MacroLimits.MaxNestingDepth)
            return Step(branch, context, MacroStepOutcome.Failed, MacroStepError.InvalidParameter, "nesting too deep");

        return _expanded + chosen.Count > MacroLimits.MaxExpandedActions
            ? Step(branch, context, MacroStepOutcome.Failed, MacroStepError.InvalidParameter, "too many actions")
            : null;
    }

    private void AddSkipped(IReadOnlyList<MacroAction> actions, MacroRunContext context, string detail)
    {
        foreach (MacroAction action in actions)
        {
            AddStep(Step(action, context, MacroStepOutcome.Skipped, detail: detail));
            if (action is IfAction nested)
            {
                AddSkipped(nested.Then, context, detail);
                AddSkipped(nested.Else ?? [], context, detail);
            }
        }
    }

    private async Task RunHandledAsync(MacroAction action, MacroRunContext context)
    {
        if (!handlers.TryGet(action.GetType(), out IMacroActionHandler handler))
        {
            await SkipAsync(action, context, $"no handler for kind {action.Kind}").ConfigureAwait(false);
            return;
        }

        MacroValidationResult shape = handler.ValidateShape(action);
        if (!shape.IsValid)
        {
            AddStep(Step(action, context, MacroStepOutcome.Failed, MacroStepError.InvalidParameter, shape.Message ?? "invalid parameter"));
            return;
        }

        switch (handler)
        {
            case IMacroCommandHandler command:
                AddCommand(command, action, context);
                break;
            case IMacroEffectHandler effect:
                await RunEffectAsync(effect, action, context).ConfigureAwait(false);
                break;
            default:
                await SkipAsync(action, context, $"handler for kind {action.Kind} cannot run").ConfigureAwait(false);
                break;
        }
    }

    private void AddCommand(IMacroCommandHandler handler, MacroAction action, MacroRunContext context)
    {
        MacroStepResult step;
        LiveCommand? command;
        try
        {
            step = handler.Build(action, context, out command);
        }
        catch (Exception exception)
        {
            command = null;
            step = Step(action, context, MacroStepOutcome.Failed, MacroStepError.InvalidParameter, exception.Message);
        }

        int index = AddStep(step);
        if (command is not null)
            _pending.Add(new PendingCommand(index, context, command));
    }

    private async Task RunEffectAsync(IMacroEffectHandler handler, MacroAction action, MacroRunContext context)
    {
        await FlushAsync().ConfigureAwait(false);
        if (_failed)
            return;

        MacroStepResult result = await InvokeEffectAsync(handler, action, context).ConfigureAwait(false);
        AddStep(result);
        if (result.Outcome == MacroStepOutcome.Cancelled)
            _cancelObserved = true;
    }

    private async Task<MacroStepResult> InvokeEffectAsync(IMacroEffectHandler handler, MacroAction action, MacroRunContext context)
    {
        try
        {
            using (context.EnterAmbient())
                return await handler.ExecuteAsync(action, context, this).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (state.Token.IsCancellationRequested)
        {
            return Step(action, context, MacroStepOutcome.Cancelled, MacroStepError.Cancelled);
        }
        catch (Exception exception)
        {
            return Step(action, context, MacroStepOutcome.Failed, MacroStepError.DispatchFailed, exception.Message);
        }
    }

    private async Task InlineAsync(RunMacroAction run, MacroRunContext context)
    {
        MacroDefinition? target = MacroValidationWalk.Find(library.Current, run.MacroId);
        if (target is null)
        {
            AddStep(Step(run, context, MacroStepOutcome.Failed, MacroStepError.UnknownReference, "macro not found"));
            return;
        }

        MacroStepResult? refused = RefuseInline(run, target, context);
        AddStep(refused ?? Step(run, context, MacroStepOutcome.Succeeded));
        if (refused is not null)
            return;

        _names[target.Id] = target.Name;
        _expanded += target.Actions.Count;
        _depth++;
        try
        {
            await RunListAsync(target.Actions, context.Enter(target.Id, state)).ConfigureAwait(false);
        }
        finally
        {
            _depth--;
        }
    }

    private MacroStepResult? RefuseInline(RunMacroAction run, MacroDefinition target, MacroRunContext context)
    {
        if (context.HoldsActive(target.Id))
            return Step(run, context, MacroStepOutcome.Failed, MacroStepError.CycleAtRuntime, "macro cycle");

        if (_depth >= MacroLimits.MaxNestingDepth)
            return Step(run, context, MacroStepOutcome.Failed, MacroStepError.InvalidParameter, "nesting too deep");

        return _expanded + target.Actions.Count > MacroLimits.MaxExpandedActions
            ? Step(run, context, MacroStepOutcome.Failed, MacroStepError.InvalidParameter, "too many actions")
            : null;
    }

    private async Task StopAsync(StopMacroAction stop, MacroRunContext context)
    {
        await FlushAsync().ConfigureAwait(false);
        if (_failed)
            return;

        bool self = string.IsNullOrWhiteSpace(stop.MacroId) || string.Equals(stop.MacroId, state.MacroId, StringComparison.OrdinalIgnoreCase);
        _stop |= self;
        string? detail = self ? null : $"cancelled {cancelOtherRuns(stop.MacroId!, state.RunId)} run(s)";
        AddStep(Step(stop, context, MacroStepOutcome.Succeeded, detail: detail));
    }

    private async Task FinishPendingAsync()
    {
        if (_cancelObserved)
            DiscardPending();
        else
            await FlushAsync().ConfigureAwait(false);
    }

    private void DiscardPending()
    {
        // A cancel stopped these commands before their batch dispatched: list them as Cancelled, never drop them.
        foreach (PendingCommand pending in _pending)
            _steps[pending.StepIndex] = _steps[pending.StepIndex]! with
            {
                Outcome = MacroStepOutcome.Cancelled,
                Error = MacroStepError.Cancelled,
                Detail = "cancelled before dispatch",
            };

        _pending.Clear();
    }

    private async Task FlushAsync()
    {
        if (_pending.Count == 0)
            return;

        PendingCommand[] batch = [.. _pending];
        _pending.Clear();
        string macroId = batch[0].Context.CurrentMacroId;
        LiveMacroDefinition macro = new()
        {
            Id = macroId,
            Name = _names.GetValueOrDefault(macroId, macroId),
            Commands = [.. batch.Select(entry => entry.Command)],
        };

        (DispatchReceipt? receipt, string? error) = await DispatchAsync(macro, batch[0].Context).ConfigureAwait(false);
        bool succeeded = receipt is { Succeeded: true };
        foreach (PendingCommand entry in batch)
            _steps[entry.StepIndex] = Resolve(_steps[entry.StepIndex]!, receipt, succeeded, error ?? receipt?.Error);

        _failed |= !succeeded;
    }

    // Each command keeps its own Source (inlined RunMacro commands included); the batch source only names the batch ids. The batch is dispatched
    // inside the first command's ambient context, so slide actions reached through the pipeline see the run chain (I126).
    private async Task<(DispatchReceipt? Receipt, string? Error)> DispatchAsync(LiveMacroDefinition macro, MacroRunContext context)
    {
        try
        {
            using (context.EnterAmbient())
            {
                // A batch handed to the pipeline completes: the run token is not passed (I163).
                return (await dispatcher.ExecuteMacroAsync(macro, context.Source, CancellationToken.None).ConfigureAwait(false), null);
            }
        }
        catch (Exception exception)
        {
            return (null, exception.Message);
        }
    }

    private static MacroStepResult Resolve(MacroStepResult step, DispatchReceipt? receipt, bool succeeded, string? error) =>
        succeeded
            ? step with { Receipt = receipt }
            : step with
            {
                Outcome = MacroStepOutcome.Failed,
                Error = MacroStepError.DispatchFailed,
                Detail = error ?? "dispatch failed",
                Receipt = receipt,
            };

    private MacroRunResult BuildResult() =>
        new(state.RunId, state.MacroId, state.CorrelationId, Outcome(), [.. _steps.OfType<MacroStepResult>()]);

    private MacroRunOutcome Outcome()
    {
        if (_cancelObserved)
            return MacroRunOutcome.Cancelled;

        if (_failed)
            return MacroRunOutcome.Failed;

        if (_stop)
            return MacroRunOutcome.Stopped;

        return _steps.Any(step => step is { Outcome: MacroStepOutcome.Failed }) ? MacroRunOutcome.CompletedWithErrors : MacroRunOutcome.Completed;
    }

    private int AddStep(MacroStepResult step)
    {
        _steps.Add(step);
        return _steps.Count - 1;
    }

    private static MacroStepResult Step(
        MacroAction action,
        MacroRunContext context,
        MacroStepOutcome outcome,
        MacroStepError error = MacroStepError.None,
        string? detail = null) =>
        new(action.Id, context.CurrentMacroId, outcome, error, detail);

    private sealed record PendingCommand(int StepIndex, MacroRunContext Context, LiveCommand Command);
}
