using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>Macro engine run model: segments, inline macros, stop, cancel, limits, and refusals. Enforces I126, I162, I163.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroEngineRunTests
{
    private static MacroRunRequest Request(string id, string? correlationId = null, MacroTriggerKind trigger = MacroTriggerKind.ShowControls, string? detail = null) =>
        new(id, trigger, detail, correlationId);

    private static IMacroAutomationService Engine(MacroCatalog catalog, LooseFakeCueDispatcher dispatcher, params IMacroActionHandler[] extra) =>
        MacroTestRig.CreateEngine(catalog, [.. MacroTestRig.StandardHandlers(), .. extra], dispatcher);

    private static MacroDefinition Blocking(string id, MacroRetriggerPolicy policy = MacroRetriggerPolicy.Restart) =>
        new() { Id = id, Retrigger = policy, Actions = [new NextBuildAction { Id = "block" }] };

    [TestMethod]
    public async Task I162_a_command_effect_command_sequence_dispatches_two_batches_around_the_effect()
    {
        List<string> log = [];
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        dispatcher.ExecuteMacroAsyncHandler = (macro, _, _) =>
        {
            log.Add($"batch:{macro.Commands.Count}");
            return Task.FromResult(new DispatchReceipt { Succeeded = true });
        };
        MacroDefinition macro = new()
        {
            Id = "m",
            Actions =
            [
                new ClearAllAction { Id = "c1" },
                new ClearGroupAction("g") { Id = "c2" },
                new NextBuildAction { Id = "e1" },
                new ClearAllAction { Id = "c3" },
            ],
        };

        MacroRunResult result = await Engine(MacroTestRig.Catalog(macro), dispatcher, new FakeRecordingEffectHandler(typeof(NextBuildAction), log)).RunAsync(Request("m"));

        Assert.AreEqual(MacroRunOutcome.Completed, result.Outcome);
        CollectionAssert.AreEqual(new[] { "batch:2", "effect:e1", "batch:1" }, log);
        CollectionAssert.AreEqual(new[] { "c1", "c2", "e1", "c3" }, result.Steps.Select(step => step.ActionId).ToArray());
        Assert.IsTrue(result.Steps.All(step => step.Outcome == MacroStepOutcome.Succeeded));
        Assert.IsTrue(result.Steps.Where(step => step.ActionId != "e1").All(step => step.Receipt is not null));
    }

    [TestMethod]
    public async Task I162_RunMacro_inlines_the_nested_command_actions_into_the_current_batch()
    {
        MacroDefinition a = new() { Id = "a", Actions = [new ClearAllAction { Id = "a1" }, new RunMacroAction("b") { Id = "a2" }, new ClearGroupAction("g") { Id = "a3" }] };
        MacroDefinition b = new() { Id = "b", Actions = [new ClearAllAction { Id = "b1" }, new ClearGroupAction("g") { Id = "b2" }] };
        var dispatcher = MacroTestRig.AcceptingDispatcher();

        MacroRunResult result = await Engine(MacroTestRig.Catalog(a, b), dispatcher).RunAsync(Request("a", "corr"));

        Assert.AreEqual(MacroRunOutcome.Completed, result.Outcome);
        Assert.HasCount(1, dispatcher.ExecuteMacroAsyncCalls, "the nested commands join the one segment");
        LiveMacroDefinition batch = dispatcher.ExecuteMacroAsyncCalls[0].Macro;
        CollectionAssert.AreEqual(new[] { "a", "b", "b", "a" }, batch.Commands.Select(command => command.Source.Id).ToArray());
        Assert.IsTrue(batch.Commands.All(command => command.CorrelationId == "corr"));
        CollectionAssert.AreEqual(new[] { "a1", "a2", "b1", "b2", "a3" }, result.Steps.Select(step => step.ActionId).ToArray());
        CollectionAssert.AreEqual(new[] { "a", "a", "b", "b", "a" }, result.Steps.Select(step => step.MacroId).ToArray());
    }

    [TestMethod]
    public async Task I126_a_catalog_that_changes_during_the_run_cannot_make_RunMacro_re_enter_the_chain()
    {
        MacroDefinition aStart = new() { Id = "a", Actions = [new RunMacroAction("b") { Id = "a1" }] };
        MacroDefinition bStart = new() { Id = "b" };
        MacroDefinition bLater = new() { Id = "b", Actions = [new RunMacroAction("a") { Id = "b1" }, new ClearAllAction { Id = "b2" }] };
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        var library = new SwitchingMacroLibrary(MacroTestRig.Catalog(aStart, bStart), MacroTestRig.Catalog(aStart, bLater));

        MacroRunResult result = await MacroTestRig.CreateEngine(library, MacroTestRig.StandardHandlers(), dispatcher, new FakeDeferredEffects()).RunAsync(Request("a"));

        Assert.AreEqual(MacroRunOutcome.CompletedWithErrors, result.Outcome);
        MacroStepResult cycle = result.Steps.Single(step => step.ActionId == "b1");
        Assert.AreEqual(MacroStepError.CycleAtRuntime, cycle.Error);
        Assert.AreEqual(MacroStepOutcome.Failed, cycle.Outcome);
        Assert.HasCount(1, dispatcher.ExecuteMacroAsyncCalls, "the rest of macro b still runs");
    }

    [TestMethod]
    public async Task I126_runtime_nesting_past_the_limit_fails_the_RunMacro_step()
    {
        MacroDefinition Level(int index, bool last) => new()
        {
            Id = $"m{index}",
            Actions = last ? [new ClearAllAction { Id = $"x{index}" }] : [new RunMacroAction($"m{index + 1}") { Id = $"r{index}" }],
        };

        MacroDefinition shallow = new() { Id = "m1", Actions = [new RunMacroAction("m2") { Id = "r1" }] };
        MacroDefinition leaf = new() { Id = "m2" };
        MacroCatalog first = MacroTestRig.Catalog(shallow, leaf);
        MacroCatalog deep = MacroTestRig.Catalog([Level(1, false), .. Enumerable.Range(2, 9).Select(index => Level(index, index == 10))]);
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        var library = new SwitchingMacroLibrary(first, deep);

        MacroRunResult result = await MacroTestRig.CreateEngine(library, MacroTestRig.StandardHandlers(), dispatcher, new FakeDeferredEffects()).RunAsync(Request("m1"));

        MacroStepResult refused = result.Steps.Single(step => step.Outcome == MacroStepOutcome.Failed);
        Assert.AreEqual("r8", refused.ActionId, "m1 is level 1; the RunMacro in m8 would make a 9th level");
        Assert.AreEqual("nesting too deep", refused.Detail);
        Assert.IsEmpty(dispatcher.ExecuteMacroAsyncCalls);
    }

    [TestMethod]
    public async Task I163_StopMacro_cancels_the_other_active_runs_of_the_named_macro_and_never_its_own_run()
    {
        MacroDefinition target = Blocking("target", MacroRetriggerPolicy.Parallel);
        MacroDefinition stopper = new() { Id = "stopper", Actions = [new StopMacroAction("target") { Id = "s1" }, new ClearAllAction { Id = "after" }] };
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        IMacroAutomationService engine = Engine(MacroTestRig.Catalog(target, stopper), dispatcher, new FakeBlockingEffectHandler());

        MacroRunHandle one = engine.Start(Request("target"));
        MacroRunHandle two = engine.Start(Request("target"));
        Assert.IsTrue(await MacroTestRig.WaitForAsync(() => engine.ActiveRuns.Count(run => run.CurrentActionId == "block") == 2));
        MacroRunResult stopperResult = await engine.RunAsync(Request("stopper"));

        Assert.AreEqual(MacroRunOutcome.Completed, stopperResult.Outcome, "a stop of another macro does not end the stopper run");
        Assert.AreEqual(MacroRunOutcome.Cancelled, (await one.Completion).Outcome);
        Assert.AreEqual(MacroRunOutcome.Cancelled, (await two.Completion).Outcome);
        Assert.HasCount(1, dispatcher.ExecuteMacroAsyncCalls, "the action after the stop still runs");
    }

    [TestMethod]
    public async Task I163_StopMacro_with_no_id_ends_the_run_as_Stopped_after_dispatching_the_earlier_commands()
    {
        MacroDefinition macro = new() { Id = "m", Actions = [new ClearAllAction { Id = "a1" }, new StopMacroAction { Id = "s" }, new ClearAllAction { Id = "a2" }] };
        var dispatcher = MacroTestRig.AcceptingDispatcher();

        MacroRunResult result = await Engine(MacroTestRig.Catalog(macro), dispatcher).RunAsync(Request("m"));

        Assert.AreEqual(MacroRunOutcome.Stopped, result.Outcome);
        Assert.HasCount(1, dispatcher.ExecuteMacroAsyncCalls);
        Assert.HasCount(1, dispatcher.ExecuteMacroAsyncCalls[0].Macro.Commands);
        CollectionAssert.AreEqual(new[] { "a1", "s" }, result.Steps.Select(step => step.ActionId).ToArray());
    }

    [TestMethod]
    public async Task I163_Cancel_mid_run_ends_it_after_the_running_effect_and_keeps_the_dispatched_batch()
    {
        MacroDefinition macro = new() { Id = "m", Actions = [new ClearAllAction { Id = "a1" }, new NextBuildAction { Id = "block" }, new ClearGroupAction("g") { Id = "a2" }] };
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        IMacroAutomationService engine = Engine(MacroTestRig.Catalog(macro), dispatcher, new FakeBlockingEffectHandler());

        MacroRunHandle handle = engine.Start(Request("m"));
        Assert.IsTrue(await MacroTestRig.WaitForAsync(() => engine.ActiveRuns.Any(run => run.CurrentActionId == "block")));
        Assert.IsTrue(engine.Cancel(handle.RunId));
        MacroRunResult result = await handle.Completion;

        Assert.AreEqual(MacroRunOutcome.Cancelled, result.Outcome);
        Assert.HasCount(1, dispatcher.ExecuteMacroAsyncCalls);
        Assert.AreEqual(MacroStepOutcome.Cancelled, result.Steps[^1].Outcome);
        Assert.AreEqual("block", result.Steps[^1].ActionId);
        Assert.IsEmpty(engine.ActiveRuns);
        Assert.IsFalse(engine.Cancel(handle.RunId), "an ended run is not active");
    }

    [TestMethod]
    public async Task I163_a_caller_token_cancel_ends_the_run_as_Cancelled_without_throwing()
    {
        using var cts = new CancellationTokenSource();
        var engine = Engine(MacroTestRig.Catalog(Blocking("m")), MacroTestRig.AcceptingDispatcher(), new FakeBlockingEffectHandler());

        MacroRunHandle handle = engine.Start(Request("m"), cts.Token);
        Assert.IsTrue(await MacroTestRig.WaitForAsync(() => engine.ActiveRuns.Any(run => run.CurrentActionId == "block")));
        await cts.CancelAsync();

        Assert.AreEqual(MacroRunOutcome.Cancelled, (await handle.Completion).Outcome);
    }

    [TestMethod]
    public async Task I163_CancelAll_with_no_id_also_cancels_the_pending_deferred_effects()
    {
        var effects = new FakeDeferredEffects();
        var library = new FakeMacroLibrary(MacroTestRig.Catalog(Blocking("m")));
        var engine = MacroTestRig.CreateEngine(library, [.. MacroTestRig.StandardHandlers(), new FakeBlockingEffectHandler()], MacroTestRig.AcceptingDispatcher(), effects);

        MacroRunHandle handle = engine.Start(Request("m"));
        Assert.IsTrue(await MacroTestRig.WaitForAsync(() => engine.ActiveRuns.Any(run => run.CurrentActionId == "block")));
        Assert.AreEqual(0, engine.CancelAll("other"));
        Assert.AreEqual(0, effects.CancelAllCalls, "a named cancel leaves deferred effects alone");
        Assert.AreEqual(1, engine.CancelAll());

        Assert.AreEqual(1, effects.CancelAllCalls);
        Assert.AreEqual(MacroRunOutcome.Cancelled, (await handle.Completion).Outcome);
        Assert.AreEqual(0, engine.CancelAll(), "nothing is left to cancel");
        Assert.AreEqual(2, effects.CancelAllCalls);
    }

    [TestMethod]
    public async Task I168_the_seventeenth_active_run_is_Rejected_with_TooManyRuns()
    {
        MacroDefinition[] macros = [.. Enumerable.Range(0, 17).Select(index => Blocking($"m{index}"))];
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        IMacroAutomationService engine = Engine(MacroTestRig.Catalog(macros), dispatcher, new FakeBlockingEffectHandler());

        List<MacroRunHandle> handles = [.. macros.Take(16).Select(macro => engine.Start(Request(macro.Id)))];
        Assert.HasCount(16, engine.ActiveRuns);
        MacroRunHandle seventeenth = engine.Start(Request("m16"));

        Assert.IsTrue(seventeenth.Completion.IsCompleted);
        MacroRunResult rejected = seventeenth.Completion.Result;
        Assert.AreEqual(MacroRunOutcome.Rejected, rejected.Outcome);
        Assert.AreEqual(MacroValidationError.TooManyRuns, rejected.Validation!.Error);
        Assert.AreEqual(16, engine.CancelAll());
        foreach (MacroRunHandle handle in handles)
            Assert.AreEqual(MacroRunOutcome.Cancelled, (await handle.Completion).Outcome);
    }

    [TestMethod]
    public async Task A_validator_error_rejects_the_run_with_the_result_and_dispatches_nothing()
    {
        MacroDefinition macro = new() { Id = "m", Actions = [new ClearAllAction { Id = "same" }, new ClearAllAction { Id = "same" }] };
        var dispatcher = MacroTestRig.AcceptingDispatcher();

        MacroRunResult result = await Engine(MacroTestRig.Catalog(macro), dispatcher).RunAsync(Request("m"));

        Assert.AreEqual(MacroRunOutcome.Rejected, result.Outcome);
        Assert.AreEqual(MacroValidationError.DuplicateActionId, result.Validation!.Error);
        Assert.IsEmpty(result.Steps);
        Assert.IsEmpty(dispatcher.ExecuteMacroAsyncCalls);
    }

    [TestMethod]
    public async Task An_unreadable_macro_is_Rejected_with_Unreadable()
    {
        MacroCatalog catalog = MacroTestRig.Catalog() with { Unreadable = [new UnreadableMacro("bad", "{}", "schemaVersion 3")] };
        var dispatcher = MacroTestRig.AcceptingDispatcher();

        MacroRunResult result = await Engine(catalog, dispatcher).RunAsync(Request("bad"));

        Assert.AreEqual(MacroRunOutcome.Rejected, result.Outcome);
        Assert.AreEqual(MacroValidationError.Unreadable, result.Validation!.Error);
    }

    [TestMethod]
    public async Task A_known_kind_with_no_handler_runs_as_Skipped_and_the_run_goes_on()
    {
        MacroDefinition macro = new() { Id = "m", Actions = [new ReleaseClearAction(["slide"]) { Id = "r" }, new ClearAllAction { Id = "c" }] };
        var dispatcher = MacroTestRig.AcceptingDispatcher();

        MacroRunResult result = await Engine(MacroTestRig.Catalog(macro), dispatcher).RunAsync(Request("m"));

        Assert.AreEqual(MacroRunOutcome.Completed, result.Outcome);
        Assert.AreEqual(MacroStepOutcome.Skipped, result.Steps[0].Outcome);
        Assert.AreEqual(MacroStepError.None, result.Steps[0].Error);
        Assert.AreEqual("no handler for kind releaseClear", result.Steps[0].Detail);
        Assert.HasCount(1, dispatcher.ExecuteMacroAsyncCalls);
    }

    [TestMethod]
    public async Task An_UnsupportedMacroAction_and_a_Phase_2_native_kind_run_as_Skipped()
    {
        MacroDefinition macro = new()
        {
            Id = "m",
            Actions = [new UnsupportedMacroAction("future", "{}") { Id = "u" }, new IfAction(new MacroCondition.All([]), [], []) { Id = "i" }],
        };

        MacroRunResult result = await Engine(MacroTestRig.Catalog(macro), MacroTestRig.AcceptingDispatcher()).RunAsync(Request("m"));

        Assert.AreEqual(MacroRunOutcome.Completed, result.Outcome);
        Assert.IsTrue(result.Steps.All(step => step.Outcome == MacroStepOutcome.Skipped));
        StringAssert.Contains(result.Steps[1].Detail, "no condition evaluator (C805)");
    }

    [TestMethod]
    public async Task A_disabled_action_is_Skipped_and_does_not_split_the_batch()
    {
        MacroDefinition macro = new()
        {
            Id = "m",
            Actions = [new ClearAllAction { Id = "a" }, new ClearAllAction { Id = "off", Enabled = false }, new ClearAllAction { Id = "b" }],
        };
        var dispatcher = MacroTestRig.AcceptingDispatcher();

        MacroRunResult result = await Engine(MacroTestRig.Catalog(macro), dispatcher).RunAsync(Request("m"));

        Assert.AreEqual(MacroStepOutcome.Skipped, result.Steps[1].Outcome);
        Assert.AreEqual("disabled", result.Steps[1].Detail);
        Assert.HasCount(1, dispatcher.ExecuteMacroAsyncCalls);
        Assert.HasCount(2, dispatcher.ExecuteMacroAsyncCalls[0].Macro.Commands);
    }

    [TestMethod]
    public async Task I162_a_failed_batch_fails_every_step_of_the_batch_and_ends_the_run()
    {
        List<string> log = [];
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        dispatcher.ExecuteMacroAsyncHandler = (_, _, _) => Task.FromResult(new DispatchReceipt { Succeeded = false, Error = "boom" });
        MacroDefinition macro = new()
        {
            Id = "m",
            Actions = [new ClearAllAction { Id = "c1" }, new ClearGroupAction("g") { Id = "c2" }, new NextBuildAction { Id = "e" }, new ClearAllAction { Id = "c3" }],
        };

        MacroRunResult result = await Engine(MacroTestRig.Catalog(macro), dispatcher, new FakeRecordingEffectHandler(typeof(NextBuildAction), log)).RunAsync(Request("m"));

        Assert.AreEqual(MacroRunOutcome.Failed, result.Outcome);
        Assert.HasCount(2, result.Steps, "the effect and the later command never run");
        Assert.IsTrue(result.Steps.All(step => step is { Outcome: MacroStepOutcome.Failed, Error: MacroStepError.DispatchFailed, Detail: "boom", DispatchError: LiveCommandErrorCode.None }), "the receipt has no code, so DispatchError stays None (C104)");
        Assert.IsEmpty(log);
    }

    [TestMethod]
    public async Task A_shape_error_fails_the_step_with_InvalidParameter_and_dispatches_nothing()
    {
        MacroDefinition macro = new() { Id = "m", Actions = [new NextBuildAction { Id = "e" }] };
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        List<string> log = [];

        MacroRunResult result = await Engine(MacroTestRig.Catalog(macro), dispatcher, new FakeRecordingEffectHandler(typeof(NextBuildAction), log, shapeError: true)).RunAsync(Request("m"));

        Assert.AreEqual(MacroRunOutcome.CompletedWithErrors, result.Outcome);
        Assert.AreEqual(MacroStepError.InvalidParameter, result.Steps[0].Error);
        Assert.IsEmpty(log);
        Assert.IsEmpty(dispatcher.ExecuteMacroAsyncCalls);
    }

    [TestMethod]
    public async Task I162_the_batch_carries_the_source_actor_and_the_run_correlation_id()
    {
        MacroDefinition macro = new() { Id = "m", Actions = [new ClearAllAction { Id = "a" }] };
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        var engine = Engine(MacroTestRig.Catalog(macro), dispatcher);

        MacroRunResult explicitId = await engine.RunAsync(Request("m", "corr-9", MacroTriggerKind.SlideAction, "slide-7"));
        MacroRunResult generated = await engine.RunAsync(Request("m"));

        LiveCommandSource source = dispatcher.ExecuteMacroAsyncCalls[0].Source!;
        Assert.AreEqual(LiveCommandSourceKind.Macro, source.Kind);
        Assert.AreEqual("m", source.Id);
        Assert.AreEqual("trigger:SlideAction:slide-7", source.Actor);
        Assert.AreEqual("corr-9", explicitId.CorrelationId);
        Assert.AreEqual("trigger:ShowControls", dispatcher.ExecuteMacroAsyncCalls[1].Source!.Actor);
        Assert.AreEqual(generated.CorrelationId, dispatcher.ExecuteMacroAsyncCalls[1].Macro.Commands[0].CorrelationId);
        Assert.IsFalse(string.IsNullOrEmpty(generated.CorrelationId));
    }

    [TestMethod]
    public async Task I126_a_run_started_inside_an_effect_sees_the_parent_chain_plus_itself()
    {
        MacroDefinition parent = new() { Id = "parent", Actions = [new NextBuildAction { Id = "e" }] };
        MacroDefinition child = new() { Id = "child", Actions = [new NextBuildAction { Id = "e2" }] };
        List<string> chains = [];
        IMacroAutomationService? engine = null;
        var hook = new FakeHookEffectHandler(async context =>
        {
            chains.Add($"{context.CurrentMacroId}:{string.Join(">", MacroRunContext.Ambient!.Chain)}");
            if (context.CurrentMacroId == "parent")
                await engine!.RunAsync(Request("child"));
        });
        engine = Engine(MacroTestRig.Catalog(parent, child), MacroTestRig.AcceptingDispatcher(), hook);

        MacroRunResult result = await engine.RunAsync(Request("parent"));

        Assert.AreEqual(MacroRunOutcome.Completed, result.Outcome);
        CollectionAssert.AreEqual(new[] { "parent:parent", "child:parent>child" }, chains);
        Assert.IsNull(MacroRunContext.Ambient);
    }

    [TestMethod]
    public async Task I126_a_macro_that_starts_itself_from_its_own_effect_is_refused_as_a_cycle()
    {
        MacroDefinition macro = new() { Id = "a", Actions = [new NextBuildAction { Id = "e" }] };
        MacroRunResult? inner = null;
        IMacroAutomationService? engine = null;
        var hook = new FakeHookEffectHandler(async _ => inner = await engine!.RunAsync(Request("a")));
        engine = Engine(MacroTestRig.Catalog(macro), MacroTestRig.AcceptingDispatcher(), hook);

        await engine.RunAsync(Request("a"));

        Assert.IsNotNull(inner);
        Assert.AreEqual(MacroRunOutcome.Rejected, inner.Outcome);
        Assert.AreEqual(MacroValidationError.MacroCycle, inner.Validation!.Error);
    }

    [TestMethod]
    public async Task I163_a_cancel_before_dispatch_lists_the_pending_commands_as_Cancelled()
    {
        using var cts = new CancellationTokenSource();
        MacroDefinition macro = new() { Id = "m", Actions = [new ClearAllAction { Id = "a1" }, new ClearGroupAction("g") { Id = "a2" }] };
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        var cancelling = new FakeHookCommandHandler(typeof(ClearAllAction), cts.Cancel);
        var engine = MacroTestRig.CreateEngine(
            MacroTestRig.Catalog(macro),
            [cancelling, new FakeCommandHandler(typeof(ClearGroupAction))],
            dispatcher);

        MacroRunResult result = await engine.RunAsync(Request("m"), cts.Token);

        Assert.AreEqual(MacroRunOutcome.Cancelled, result.Outcome);
        Assert.IsEmpty(dispatcher.ExecuteMacroAsyncCalls);
        Assert.HasCount(1, result.Steps, "a2 was never reached");
        Assert.AreEqual(MacroStepOutcome.Cancelled, result.Steps[0].Outcome);
        Assert.AreEqual(MacroStepError.Cancelled, result.Steps[0].Error);
    }

    [TestMethod]
    public async Task A_dispatcher_that_throws_fails_the_batch_steps_and_the_run()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        dispatcher.ExecuteMacroAsyncHandler = (_, _, _) => throw new InvalidOperationException("pipe down");
        MacroDefinition macro = new() { Id = "m", Actions = [new ClearAllAction { Id = "a" }] };

        MacroRunResult result = await Engine(MacroTestRig.Catalog(macro), dispatcher).RunAsync(Request("m"));

        Assert.AreEqual(MacroRunOutcome.Failed, result.Outcome);
        Assert.AreEqual(MacroStepOutcome.Failed, result.Steps[0].Outcome);
        Assert.AreEqual("pipe down", result.Steps[0].Detail);
        Assert.IsNull(result.Steps[0].Receipt);
    }

    [TestMethod]
    public async Task An_effect_handler_that_throws_fails_its_step_and_the_run_goes_on()
    {
        MacroDefinition macro = new() { Id = "m", Actions = [new NextBuildAction { Id = "e" }, new ClearAllAction { Id = "c" }] };
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        var hook = new FakeHookEffectHandler(_ => throw new InvalidOperationException("handler broke"));

        MacroRunResult result = await Engine(MacroTestRig.Catalog(macro), dispatcher, hook).RunAsync(Request("m"));

        Assert.AreEqual(MacroRunOutcome.CompletedWithErrors, result.Outcome);
        Assert.AreEqual(MacroStepOutcome.Failed, result.Steps[0].Outcome);
        Assert.AreEqual("handler broke", result.Steps[0].Detail);
        Assert.HasCount(1, dispatcher.ExecuteMacroAsyncCalls);
    }

    [TestMethod]
    public async Task I168_concurrent_Parallel_starts_admit_exactly_sixteen_runs()
    {
        IMacroAutomationService engine = Engine(MacroTestRig.Catalog(Blocking("m", MacroRetriggerPolicy.Parallel)), MacroTestRig.AcceptingDispatcher(), new FakeBlockingEffectHandler());

        MacroRunHandle[] handles = await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => Task.Run(() => engine.Start(Request("m")))));

        MacroRunHandle[] rejected = [.. handles.Where(handle => handle.Completion.IsCompleted)];
        Assert.HasCount(24, rejected);
        Assert.IsTrue(rejected.All(handle => handle.Completion.Result.Validation?.Error == MacroValidationError.TooManyRuns));
        Assert.HasCount(16, engine.ActiveRuns);
        Assert.AreEqual(16, engine.CancelAll());
        await Task.WhenAll(handles.Except(rejected).Select(handle => handle.Completion));
    }
    [TestMethod]
    public async Task RunStatusChanged_is_raised_for_a_started_run_each_action_and_a_Rejected_run()
    {
        MacroDefinition macro = new() { Id = "m", Actions = [new ClearAllAction { Id = "a" }, new ClearAllAction { Id = "b" }] };
        var engine = Engine(MacroTestRig.Catalog(macro), MacroTestRig.AcceptingDispatcher());
        List<MacroRunStatusChangedEventArgs> events = [];
        engine.RunStatusChanged += (_, args) => events.Add(args);

        await engine.RunAsync(Request("m"));
        await engine.RunAsync(Request("missing"));

        Assert.IsNotNull(events[^1].Result);
        Assert.AreEqual(MacroRunOutcome.Rejected, events[^1].Result!.Outcome);
        Assert.IsTrue(events.Any(args => args.Status.CurrentActionId == "b"));
        Assert.IsTrue(events.Any(args => args.Result?.Outcome == MacroRunOutcome.Completed));
    }

    [TestMethod]
    public async Task Retrigger_Restart_cancels_the_active_run_and_starts_a_new_one_with_a_blocking_effect()
    {
        IMacroAutomationService engine = Engine(MacroTestRig.Catalog(Blocking("m", MacroRetriggerPolicy.Restart)), MacroTestRig.AcceptingDispatcher(), new FakeBlockingEffectHandler());

        MacroRunHandle first = engine.Start(Request("m"));
        Assert.IsTrue(await MacroTestRig.WaitForAsync(() => engine.ActiveRuns.Any(run => run.RunId == first.RunId && run.CurrentActionId == "block")));
        MacroRunHandle second = engine.Start(Request("m"));

        Assert.AreEqual(MacroRunOutcome.Cancelled, (await first.Completion).Outcome);
        Assert.AreNotEqual(first.RunId, second.RunId);
        Assert.AreEqual(1, engine.CancelAll("m"));
        await second.Completion;
    }

    [TestMethod]
    public async Task Retrigger_Ignore_returns_a_completed_Ignored_handle_with_a_blocking_effect()
    {
        IMacroAutomationService engine = Engine(MacroTestRig.Catalog(Blocking("m", MacroRetriggerPolicy.Ignore)), MacroTestRig.AcceptingDispatcher(), new FakeBlockingEffectHandler());

        MacroRunHandle first = engine.Start(Request("m"));
        Assert.IsTrue(await MacroTestRig.WaitForAsync(() => engine.ActiveRuns.Any(run => run.CurrentActionId == "block")));
        MacroRunHandle second = engine.Start(Request("m"));

        Assert.IsTrue(second.Completion.IsCompleted);
        Assert.AreEqual(MacroRunOutcome.Ignored, (await second.Completion).Outcome);
        Assert.HasCount(1, engine.ActiveRuns);
        Assert.AreEqual(1, engine.CancelAll());
        await first.Completion;
    }

    [TestMethod]
    public async Task Retrigger_Parallel_runs_a_second_run_next_to_the_active_one_with_a_blocking_effect()
    {
        IMacroAutomationService engine = Engine(MacroTestRig.Catalog(Blocking("m", MacroRetriggerPolicy.Parallel)), MacroTestRig.AcceptingDispatcher(), new FakeBlockingEffectHandler());

        MacroRunHandle first = engine.Start(Request("m"));
        MacroRunHandle second = engine.Start(Request("m"));

        Assert.HasCount(2, engine.ActiveRuns);
        Assert.AreEqual(2, engine.CancelAll("m"));
        Assert.AreEqual(MacroRunOutcome.Cancelled, (await first.Completion).Outcome);
        Assert.AreEqual(MacroRunOutcome.Cancelled, (await second.Completion).Outcome);
    }
}

/// <summary>Library double whose first <c>Current</c> read gives one catalog and every later read gives another (a catalog that changes during a run).</summary>
internal sealed class SwitchingMacroLibrary(MacroCatalog first, MacroCatalog later) : IMacroLibraryService
{
    private int _reads;

    public MacroCatalog Current => Interlocked.Increment(ref _reads) == 1 ? first : later;

    public event EventHandler<MacroCatalog>? Changed { add { } remove { } }

    public Task<MacroCatalog> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(first);

    public Task<MacroLibraryResult> SaveMacroAsync(MacroDefinition macro, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<MacroLibraryResult> DeleteMacroAsync(string macroId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<MacroLibraryResult> DuplicateMacroAsync(string macroId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<MacroLibraryResult> SaveCollectionAsync(MacroCollection collection, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<MacroLibraryResult> DeleteCollectionAsync(string collectionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task ExportAsync(IReadOnlyList<string> macroIds, Stream destination, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<MacroLibraryResult> ImportAsync(Stream source, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}

/// <summary>Effect handler double that never ends until its run is cancelled; then it returns a Cancelled step.</summary>
internal sealed class FakeBlockingEffectHandler : IMacroEffectHandler
{
    public Type ActionType => typeof(NextBuildAction);

    public MacroValidationResult ValidateShape(MacroAction action) => MacroValidationResult.Valid;

    public async Task<MacroStepResult> ExecuteAsync(MacroAction action, MacroRunContext context, IMacroRunScope scope)
    {
        try
        {
            await Task.Delay(Timeout.Infinite, context.CancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new MacroStepResult(action.Id, context.CurrentMacroId, MacroStepOutcome.Cancelled, MacroStepError.Cancelled);
        }

        return new MacroStepResult(action.Id, context.CurrentMacroId, MacroStepOutcome.Succeeded);
    }
}

/// <summary>Effect handler double that appends <c>effect:{id}</c> to a shared log and succeeds. Optionally fails its shape check.</summary>
internal sealed class FakeRecordingEffectHandler(Type actionType, List<string> log, bool shapeError = false) : IMacroEffectHandler
{
    public Type ActionType => actionType;

    public MacroValidationResult ValidateShape(MacroAction action) =>
        shapeError ? new MacroValidationResult(MacroValidationError.InvalidParameter, action.Id, "bad value") : MacroValidationResult.Valid;

    public Task<MacroStepResult> ExecuteAsync(MacroAction action, MacroRunContext context, IMacroRunScope scope)
    {
        log.Add($"effect:{action.Id}");
        return Task.FromResult(new MacroStepResult(action.Id, context.CurrentMacroId, MacroStepOutcome.Succeeded));
    }
}

/// <summary>Effect handler double that runs a hook inside the run (the hook sees <see cref="MacroRunContext.Ambient"/>), then succeeds.</summary>
internal sealed class FakeHookEffectHandler(Func<MacroRunContext, Task> hook) : IMacroEffectHandler
{
    public Type ActionType => typeof(NextBuildAction);

    public MacroValidationResult ValidateShape(MacroAction action) => MacroValidationResult.Valid;

    public async Task<MacroStepResult> ExecuteAsync(MacroAction action, MacroRunContext context, IMacroRunScope scope)
    {
        await hook(context);
        return new MacroStepResult(action.Id, context.CurrentMacroId, MacroStepOutcome.Succeeded);
    }
}

/// <summary>Command handler double that runs a hook while it builds, then returns a Clear command.</summary>
internal sealed class FakeHookCommandHandler(Type actionType, Action hook) : IMacroCommandHandler
{
    public Type ActionType => actionType;

    public MacroValidationResult ValidateShape(MacroAction action) => MacroValidationResult.Valid;

    public MacroStepResult Build(MacroAction action, MacroRunContext context, out LiveCommand? command)
    {
        hook();
        command = new LiveCommand { Kind = LiveCommandKind.Clear, Source = context.Source, CorrelationId = context.CorrelationId };
        return new MacroStepResult(action.Id, context.CurrentMacroId, MacroStepOutcome.Succeeded);
    }
}