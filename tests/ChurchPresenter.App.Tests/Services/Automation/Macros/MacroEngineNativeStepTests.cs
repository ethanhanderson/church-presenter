using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>Phase 2 engine-native steps: wait, wait-until, and if (C802, I162, I163).</summary>
[TestClass]
public sealed class MacroEngineNativeStepTests
{
    private static readonly MacroCondition Always = new MacroCondition.All([]);

    [TestMethod]
    public async Task I162_If_flushes_the_pending_batch_before_it_evaluates_and_runs_the_chosen_branch_inline()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        int batchesWhenEvaluated = -1;
        var conditions = new FakeConditionEvaluator { EvaluateHandler = _ => { batchesWhenEvaluated = dispatcher.ExecuteMacroAsyncCalls.Count; return true; } };
        MacroDefinition macro = new()
        {
            Id = "m",
            Actions =
            [
                new ClearAllAction { Id = "a1" },
                new IfAction(Always, [new ClearGroupAction("g") { Id = "t1" }, new ClearAllAction { Id = "t2" }], [new ClearAllAction { Id = "e1" }]) { Id = "if" },
            ],
        };

        MacroRunResult result = await Engine(macro, dispatcher, conditions).RunAsync(new MacroRunRequest("m", MacroTriggerKind.ShowControls));

        Assert.AreEqual(1, batchesWhenEvaluated, "the condition sees the commands before the If");
        Assert.HasCount(2, dispatcher.ExecuteMacroAsyncCalls, "the Then commands batch together after the flush");
        Assert.AreEqual(2, dispatcher.ExecuteMacroAsyncCalls[1].Macro.Commands.Count);
        Assert.AreEqual(MacroStepOutcome.Skipped, result.Steps.Single(step => step.ActionId == "e1").Outcome);
        Assert.AreEqual(MacroRunOutcome.Completed, result.Outcome);
    }

    [TestMethod]
    public async Task A_WaitUntil_timeout_with_Fail_fails_the_step_with_TimedOut_and_the_run_goes_on()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        var conditions = new FakeConditionEvaluator { WaitUntilHandler = (_, _, _) => Task.FromResult(false) };
        MacroDefinition macro = new()
        {
            Id = "m",
            Actions = [new WaitUntilAction(Always, TimeSpan.FromSeconds(1), MacroTimeoutBehavior.Fail) { Id = "w" }, new ClearAllAction { Id = "a2" }],
        };

        MacroRunResult result = await Engine(macro, dispatcher, conditions).RunAsync(new MacroRunRequest("m", MacroTriggerKind.ShowControls));

        MacroStepResult wait = result.Steps.Single(step => step.ActionId == "w");
        Assert.AreEqual(MacroStepOutcome.Failed, wait.Outcome);
        Assert.AreEqual(MacroStepError.TimedOut, wait.Error);
        Assert.HasCount(1, dispatcher.ExecuteMacroAsyncCalls, "the run goes on after the failed wait");
        Assert.AreEqual(MacroRunOutcome.CompletedWithErrors, result.Outcome);
    }

    [TestMethod]
    public async Task I163_a_cancel_ends_a_long_Wait_at_once_with_the_step_Cancelled()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        MacroDefinition macro = new() { Id = "m", Actions = [new WaitAction(TimeSpan.FromHours(4)) { Id = "w" }, new ClearAllAction { Id = "a2" }] };
        IMacroAutomationService engine = Engine(macro, dispatcher, new FakeConditionEvaluator());

        MacroRunHandle handle = engine.Start(new MacroRunRequest("m", MacroTriggerKind.ShowControls));
        Assert.IsTrue(await MacroTestRig.WaitForAsync(() => engine.ActiveRuns.Any(run => run.CurrentActionId == "w")));
        engine.Cancel(handle.RunId);
        MacroRunResult result = await handle.Completion.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.AreEqual(MacroRunOutcome.Cancelled, result.Outcome);
        Assert.AreEqual(MacroStepOutcome.Cancelled, result.Steps[^1].Outcome);
        Assert.IsEmpty(dispatcher.ExecuteMacroAsyncCalls);
    }

    [TestMethod]
    public async Task Wait_splits_the_batch_and_completes_when_fake_time_advances()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        var clock = new ManualTimeProvider();
        MacroDefinition macro = new()
        {
            Id = "m",
            Actions = [new ClearAllAction { Id = "a1" }, new WaitAction(TimeSpan.FromSeconds(30)) { Id = "w" }, new ClearAllAction { Id = "a2" }],
        };
        IMacroAutomationService engine = Engine(macro, dispatcher, new FakeConditionEvaluator(), clock);

        MacroRunHandle handle = engine.Start(new MacroRunRequest("m", MacroTriggerKind.ShowControls));
        Assert.IsTrue(await MacroTestRig.WaitForAsync(() => engine.ActiveRuns.Any(run => run.CurrentActionId == "w") && dispatcher.ExecuteMacroAsyncCalls.Count == 1));
        Assert.IsFalse(handle.Completion.IsCompleted);
        clock.Advance(TimeSpan.FromSeconds(30));
        MacroRunResult result = await handle.Completion.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.HasCount(2, dispatcher.ExecuteMacroAsyncCalls, "the wait ends the first batch");
        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Steps.Single(step => step.ActionId == "w").Outcome);
        Assert.AreEqual(MacroRunOutcome.Completed, result.Outcome);
    }

    [TestMethod]
    public async Task A_zero_Wait_succeeds_at_once()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        MacroDefinition macro = new() { Id = "m", Actions = [new WaitAction(TimeSpan.Zero) { Id = "w" }] };

        MacroRunResult result = await Engine(macro, dispatcher, new FakeConditionEvaluator(), new ManualTimeProvider())
            .RunAsync(new MacroRunRequest("m", MacroTriggerKind.ShowControls));

        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Steps.Single().Outcome);
    }

    [TestMethod]
    public async Task WaitUntil_that_is_true_succeeds_and_passes_the_run_token_and_timeout()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        TimeSpan seen = TimeSpan.Zero;
        var conditions = new FakeConditionEvaluator { WaitUntilHandler = (_, timeout, _) => { seen = timeout; return Task.FromResult(true); } };
        MacroDefinition macro = new() { Id = "m", Actions = [new ClearAllAction { Id = "a1" }, new WaitUntilAction(Always, TimeSpan.FromSeconds(7)) { Id = "w" }] };

        MacroRunResult result = await Engine(macro, dispatcher, conditions).RunAsync(new MacroRunRequest("m", MacroTriggerKind.ShowControls));

        Assert.AreEqual(TimeSpan.FromSeconds(7), seen);
        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Steps.Single(step => step.ActionId == "w").Outcome);
        Assert.HasCount(1, dispatcher.ExecuteMacroAsyncCalls, "the pending batch flushed before the wait");
    }

    [TestMethod]
    public async Task WaitUntil_with_the_real_evaluator_becomes_true_on_a_variable_change()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        var variables = new MacroVariableStore();
        var clock = new ManualTimeProvider();
        var evaluator = new MacroConditionEvaluator(
            new FakeLiveSessionQueryService { Current = ChurchPresenter.Services.Pipeline.LiveSessionQuerySnapshot.Empty },
            new FakeMacroReferenceCatalog(),
            variables,
            clock);
        var ready = new MacroCondition.VariableCompare("go", MacroCompareOperator.Equal, MacroValue.Of(true));
        MacroDefinition macro = new() { Id = "m", Actions = [new WaitUntilAction(ready, TimeSpan.FromMinutes(5)) { Id = "w" }, new ClearAllAction { Id = "a2" }] };
        IMacroAutomationService engine = Engine(macro, dispatcher, evaluator, clock);

        MacroRunHandle handle = engine.Start(new MacroRunRequest("m", MacroTriggerKind.ShowControls));
        Assert.IsTrue(await MacroTestRig.WaitForAsync(() => engine.ActiveRuns.Any(run => run.CurrentActionId == "w")));
        await clock.WaitForPendingTimersAsync(2);
        Assert.IsFalse(handle.Completion.IsCompleted);
        variables.Apply("go", MacroVariableOperation.Set, MacroValue.Of(true));
        MacroRunResult result = await handle.Completion.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.AreEqual(MacroRunOutcome.Completed, result.Outcome);
        Assert.HasCount(1, dispatcher.ExecuteMacroAsyncCalls);
    }

    [TestMethod]
    public async Task WaitUntil_timeout_with_Continue_succeeds_with_timed_out_and_the_run_goes_on()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        MacroDefinition macro = new() { Id = "m", Actions = [new WaitUntilAction(Always, TimeSpan.FromSeconds(1)) { Id = "w" }, new ClearAllAction { Id = "a2" }] };

        MacroRunResult result = await Engine(macro, dispatcher, new FakeConditionEvaluator { WaitUntilHandler = (_, _, _) => Task.FromResult(false) })
            .RunAsync(new MacroRunRequest("m", MacroTriggerKind.ShowControls));

        MacroStepResult wait = result.Steps.Single(step => step.ActionId == "w");
        Assert.AreEqual(MacroStepOutcome.Succeeded, wait.Outcome);
        Assert.AreEqual("timed out", wait.Detail);
        Assert.HasCount(1, dispatcher.ExecuteMacroAsyncCalls);
        Assert.AreEqual(MacroRunOutcome.Completed, result.Outcome);
    }

    [TestMethod]
    public async Task WaitUntil_timeout_with_StopMacro_ends_the_run_Stopped()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        MacroDefinition macro = new()
        {
            Id = "m",
            Actions = [new WaitUntilAction(Always, TimeSpan.FromSeconds(1), MacroTimeoutBehavior.StopMacro) { Id = "w" }, new ClearAllAction { Id = "a2" }],
        };

        MacroRunResult result = await Engine(macro, dispatcher, new FakeConditionEvaluator { WaitUntilHandler = (_, _, _) => Task.FromResult(false) })
            .RunAsync(new MacroRunRequest("m", MacroTriggerKind.ShowControls));

        Assert.AreEqual(MacroRunOutcome.Stopped, result.Outcome);
        Assert.AreEqual("timed out", result.Steps.Single(step => step.ActionId == "w").Detail);
        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Steps.Single(step => step.ActionId == "w").Outcome);
        Assert.IsEmpty(dispatcher.ExecuteMacroAsyncCalls);
    }

    [TestMethod]
    public async Task A_cancel_ends_a_WaitUntil_with_the_step_Cancelled()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        var conditions = new FakeConditionEvaluator { WaitUntilHandler = async (_, _, token) => { await Task.Delay(Timeout.Infinite, token); return true; } };
        MacroDefinition macro = new() { Id = "m", Actions = [new WaitUntilAction(Always, TimeSpan.FromHours(1)) { Id = "w" }, new ClearAllAction { Id = "a2" }] };
        IMacroAutomationService engine = Engine(macro, dispatcher, conditions);

        MacroRunHandle handle = engine.Start(new MacroRunRequest("m", MacroTriggerKind.ShowControls));
        Assert.IsTrue(await MacroTestRig.WaitForAsync(() => engine.ActiveRuns.Any(run => run.CurrentActionId == "w")));
        engine.Cancel(handle.RunId);
        MacroRunResult result = await handle.Completion.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.AreEqual(MacroRunOutcome.Cancelled, result.Outcome);
        Assert.AreEqual(MacroStepOutcome.Cancelled, result.Steps[^1].Outcome);
        Assert.IsEmpty(dispatcher.ExecuteMacroAsyncCalls);
    }

    [TestMethod]
    public async Task If_runs_the_Else_branch_when_the_condition_is_false_and_lists_Then_as_Skipped()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        MacroDefinition macro = new()
        {
            Id = "m",
            Actions = [new IfAction(Always, [new ClearAllAction { Id = "t1" }], [new ClearAllAction { Id = "e1" }, new ClearAllAction { Id = "e2" }]) { Id = "if" }],
        };

        MacroRunResult result = await Engine(macro, dispatcher, new FakeConditionEvaluator { EvaluateHandler = _ => false })
            .RunAsync(new MacroRunRequest("m", MacroTriggerKind.ShowControls));

        Assert.AreEqual("else", result.Steps.Single(step => step.ActionId == "if").Detail);
        Assert.AreEqual(MacroStepOutcome.Skipped, result.Steps.Single(step => step.ActionId == "t1").Outcome);
        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Steps.Single(step => step.ActionId == "e1").Outcome);
        Assert.HasCount(1, dispatcher.ExecuteMacroAsyncCalls);
        Assert.AreEqual(2, dispatcher.ExecuteMacroAsyncCalls[0].Macro.Commands.Count);
    }

    [TestMethod]
    public async Task If_with_a_false_condition_and_no_Else_does_nothing_but_succeed()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        MacroDefinition macro = new() { Id = "m", Actions = [new IfAction(Always, [new ClearAllAction { Id = "t1" }]) { Id = "if" }] };

        MacroRunResult result = await Engine(macro, dispatcher, new FakeConditionEvaluator { EvaluateHandler = _ => false })
            .RunAsync(new MacroRunRequest("m", MacroTriggerKind.ShowControls));

        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Steps.Single(step => step.ActionId == "if").Outcome);
        Assert.IsEmpty(dispatcher.ExecuteMacroAsyncCalls);
        Assert.AreEqual(MacroRunOutcome.Completed, result.Outcome);
    }

    [TestMethod]
    public async Task Without_an_evaluator_wait_until_and_if_and_both_branches_are_Skipped()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        MacroDefinition macro = new()
        {
            Id = "m",
            Actions = [new WaitUntilAction(Always, TimeSpan.FromSeconds(1)) { Id = "w" }, new IfAction(Always, [new ClearAllAction { Id = "t1" }], [new ClearAllAction { Id = "e1" }]) { Id = "if" }],
        };
        var registry = new MacroActionHandlerRegistry(MacroTestRig.StandardHandlers());
        var engine = new MacroAutomationService(new FakeMacroLibrary(MacroTestRig.Catalog(macro)), new MacroValidator(registry, new FakeMacroReferenceCatalog()), registry, dispatcher, TimeProvider.System, new FakeDeferredEffects());

        MacroRunResult result = await engine.RunAsync(new MacroRunRequest("m", MacroTriggerKind.ShowControls));

        Assert.IsTrue(result.Steps.All(step => step.Outcome == MacroStepOutcome.Skipped));
        Assert.HasCount(4, result.Steps);
        Assert.IsEmpty(dispatcher.ExecuteMacroAsyncCalls);
    }

    [TestMethod]
    public async Task A_cancel_inside_an_If_branch_marks_the_pending_branch_commands_Cancelled()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        IMacroAutomationService? engine = null;
        var registry = new MacroActionHandlerRegistry([new FakeCommandHandler(typeof(ClearAllAction)), new CancellingCommandHandler(typeof(ClearGroupAction), id => engine!.Cancel(id))]);
        MacroDefinition macro = new()
        {
            Id = "m",
            Actions =
            [
                new IfAction(Always, [new ClearAllAction { Id = "t1" }, new ClearGroupAction("g") { Id = "t2" }, new ClearAllAction { Id = "t3" }]) { Id = "if" },
            ],
        };
        engine = new MacroAutomationService(new FakeMacroLibrary(MacroTestRig.Catalog(macro)), new MacroValidator(registry, new FakeMacroReferenceCatalog()), registry, dispatcher, TimeProvider.System, new FakeDeferredEffects(), new FakeConditionEvaluator());

        MacroRunResult result = await engine.RunAsync(new MacroRunRequest("m", MacroTriggerKind.ShowControls));

        Assert.AreEqual(MacroRunOutcome.Cancelled, result.Outcome);
        Assert.AreEqual(MacroStepOutcome.Cancelled, result.Steps.Single(step => step.ActionId == "t1").Outcome);
        Assert.AreEqual(MacroStepOutcome.Cancelled, result.Steps.Single(step => step.ActionId == "t2").Outcome);
        Assert.IsFalse(result.Steps.Any(step => step.ActionId == "t3"), "later actions are not listed");
        Assert.IsEmpty(dispatcher.ExecuteMacroAsyncCalls);
    }

    [TestMethod]
    public async Task An_If_branch_the_runner_refuses_for_depth_lists_none_of_its_actions()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        MacroAction inner = new ClearAllAction { Id = "leaf" };
        for (int level = MacroLimits.MaxNestingDepth; level >= 0; level--)
            inner = new IfAction(Always, [inner], [new ClearAllAction { Id = $"else{level}" }]) { Id = $"if{level}" };

        MacroRunResult result = await PermissiveEngine(new MacroDefinition { Id = "m", Actions = [inner] }, dispatcher)
            .RunAsync(new MacroRunRequest("m", MacroTriggerKind.ShowControls));

        MacroStepResult refused = result.Steps.Single(step => step is { Outcome: MacroStepOutcome.Failed });
        Assert.AreEqual("nesting too deep", refused.Detail);
        Assert.AreEqual($"if{MacroLimits.MaxNestingDepth - 1}", refused.ActionId, "the If at level 8 would open level 9");
        Assert.IsFalse(result.Steps.Any(step => step.ActionId is "leaf" or "if8"));
        Assert.IsFalse(result.Steps.Any(step => step.ActionId == $"else{MacroLimits.MaxNestingDepth - 1}"), "a refused branch lists none of its actions");
        Assert.IsEmpty(dispatcher.ExecuteMacroAsyncCalls);
    }

    [TestMethod]
    public async Task An_If_branch_the_runner_refuses_for_size_fails_the_If_and_runs_nothing()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        MacroAction[] big = [.. Enumerable.Range(0, MacroLimits.MaxExpandedActions + 1).Select(index => (MacroAction)new ClearAllAction { Id = $"c{index}" })];
        MacroDefinition macro = new() { Id = "m", Actions = [new IfAction(Always, big, [new ClearAllAction { Id = "else" }]) { Id = "if" }] };

        MacroRunResult result = await PermissiveEngine(macro, dispatcher).RunAsync(new MacroRunRequest("m", MacroTriggerKind.ShowControls));

        MacroStepResult step = result.Steps.Single();
        Assert.AreEqual(MacroStepOutcome.Failed, step.Outcome);
        Assert.AreEqual("too many actions", step.Detail);
        Assert.IsEmpty(dispatcher.ExecuteMacroAsyncCalls);
    }

    [TestMethod]
    public async Task Without_an_evaluator_a_nested_If_and_its_actions_are_all_Skipped()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        MacroDefinition macro = new()
        {
            Id = "m",
            Actions = [new IfAction(Always, [new IfAction(Always, [new ClearAllAction { Id = "deep" }]) { Id = "inner" }]) { Id = "outer" }],
        };
        var registry = new MacroActionHandlerRegistry(MacroTestRig.StandardHandlers());
        var engine = new MacroAutomationService(new FakeMacroLibrary(MacroTestRig.Catalog(macro)), new MacroValidator(registry, new FakeMacroReferenceCatalog()), registry, dispatcher, TimeProvider.System, new FakeDeferredEffects());

        MacroRunResult result = await engine.RunAsync(new MacroRunRequest("m", MacroTriggerKind.ShowControls));

        CollectionAssert.AreEqual(new[] { "outer", "inner", "deep" }, result.Steps.Select(step => step.ActionId).ToArray());
        Assert.IsTrue(result.Steps.All(step => step.Outcome == MacroStepOutcome.Skipped));
    }

    private static IMacroAutomationService PermissiveEngine(MacroDefinition macro, LooseFakeCueDispatcher dispatcher)
    {
        var registry = new MacroActionHandlerRegistry(MacroTestRig.StandardHandlers());
        return new MacroAutomationService(new FakeMacroLibrary(MacroTestRig.Catalog(macro)), new PermissiveValidator(), registry, dispatcher, TimeProvider.System, new FakeDeferredEffects(), new FakeConditionEvaluator());
    }

    /// <summary>Accepts every macro, so the runner's own limits are reachable.</summary>
    private sealed class PermissiveValidator : IMacroValidator
    {
        public MacroValidationResult Validate(string macroId, MacroCatalog catalog) => MacroValidationResult.Valid;
    }

    /// <summary>A command handler that cancels the run while it builds its command.</summary>
    private sealed class CancellingCommandHandler(Type actionType, Action<Guid> cancel) : IMacroCommandHandler
    {
        private readonly FakeCommandHandler _inner = new(actionType);

        public Type ActionType => actionType;

        public MacroValidationResult ValidateShape(MacroAction action) => MacroValidationResult.Valid;

        public MacroStepResult Build(MacroAction action, MacroRunContext context, out ChurchPresenter.Backend.Commands.LiveCommand? command)
        {
            cancel(context.RunId);
            return _inner.Build(action, context, out command);
        }
    }

    private static IMacroAutomationService Engine(MacroDefinition macro, LooseFakeCueDispatcher dispatcher, IMacroConditionEvaluator conditions, TimeProvider? time = null)
    {
        var registry = new MacroActionHandlerRegistry(MacroTestRig.StandardHandlers());
        return new MacroAutomationService(
            new FakeMacroLibrary(MacroTestRig.Catalog(macro)),
            new MacroValidator(registry, new FakeMacroReferenceCatalog()),
            registry,
            dispatcher,
            time ?? TimeProvider.System,
            new FakeDeferredEffects(),
            conditions);
    }

    private sealed class FakeConditionEvaluator : IMacroConditionEvaluator
    {
        public Func<MacroCondition, bool> EvaluateHandler { get; init; } = _ => true;

        public Func<MacroCondition, TimeSpan, CancellationToken, Task<bool>> WaitUntilHandler { get; init; } = (_, _, _) => Task.FromResult(true);

        public bool Evaluate(MacroCondition condition) => EvaluateHandler(condition);

        public Task<bool> WaitUntilAsync(MacroCondition condition, TimeSpan timeout, CancellationToken cancellationToken) =>
            WaitUntilHandler(condition, timeout, cancellationToken);
    }
}
