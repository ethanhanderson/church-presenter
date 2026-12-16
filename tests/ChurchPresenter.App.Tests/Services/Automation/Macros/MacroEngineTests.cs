using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>Macro engine contract: run model, cycle guard, retrigger, cancel. Enforces I126, I162, I163.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroEngineTests
{
    private static readonly TimeSpan LongWait = TimeSpan.FromSeconds(30);

    private static MacroRunRequest Request(string id, string? correlationId = null) =>
        new(id, MacroTriggerKind.ShowControls, null, correlationId);

    [TestMethod]
    public async Task I162_adjacent_command_actions_share_one_batch_and_the_run_correlation_id()
    {
        MacroDefinition macro = new()
        {
            Id = "m",
            Actions =
            [
                new ClearAllAction { Id = "a1" },
                new ClearGroupAction("g") { Id = "a2" },
                new WaitAction(TimeSpan.FromMilliseconds(1)) { Id = "w1" },
                new ClearAllAction { Id = "a3" },
            ],
        };
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        IMacroAutomationService engine = MacroTestRig.CreateEngine(MacroTestRig.Catalog(macro), MacroTestRig.StandardHandlers(), dispatcher);

        MacroRunResult result = await engine.RunAsync(Request("m", "corr-1"));

        Assert.AreEqual(MacroRunOutcome.Completed, result.Outcome);
        Assert.HasCount(2, dispatcher.ExecuteMacroAsyncCalls, "the wait ends the first batch");
        Assert.HasCount(2, dispatcher.ExecuteMacroAsyncCalls[0].Macro.Commands);
        Assert.HasCount(1, dispatcher.ExecuteMacroAsyncCalls[1].Macro.Commands);
        foreach (LiveCommand command in dispatcher.ExecuteMacroAsyncCalls.SelectMany(call => call.Macro.Commands))
        {
            Assert.AreEqual("corr-1", command.CorrelationId);
            Assert.AreEqual(LiveCommandSourceKind.Macro, command.Source.Kind);
            Assert.AreEqual("m", command.Source.Id);
        }
    }

    [TestMethod]
    [Ignore("Gap C802: Wait runs in Phase 2; the same contract is covered with a blocking effect in MacroEngineRunTests")]
    public async Task I163_a_cancelled_run_dispatches_nothing_after_its_wait()
    {
        MacroDefinition macro = new()
        {
            Id = "m",
            Actions =
            [
                new ClearAllAction { Id = "a1" },
                new WaitAction(LongWait) { Id = "w1" },
                new ClearGroupAction("g") { Id = "a2" },
            ],
        };
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        IMacroAutomationService engine = MacroTestRig.CreateEngine(MacroTestRig.Catalog(macro), MacroTestRig.StandardHandlers(), dispatcher);

        MacroRunHandle handle = engine.Start(Request("m"));
        Assert.IsTrue(await MacroTestRig.WaitForAsync(() => engine.ActiveRuns.Any(run => run.CurrentActionId == "w1")), "the run reaches its wait");
        Assert.IsTrue(engine.Cancel(handle.RunId));
        MacroRunResult result = await handle.Completion;

        Assert.AreEqual(MacroRunOutcome.Cancelled, result.Outcome);
        Assert.HasCount(1, dispatcher.ExecuteMacroAsyncCalls, "the action before the wait stays; nothing after it dispatches");
        Assert.IsEmpty(engine.ActiveRuns);
    }

    [TestMethod]
    public async Task I126_a_run_started_inside_the_same_macro_chain_is_rejected_with_MacroCycle()
    {
        MacroDefinition macro = new() { Id = "a", Actions = [new ClearAllAction { Id = "a1" }] };
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        IMacroAutomationService engine = MacroTestRig.CreateEngine(MacroTestRig.Catalog(macro), MacroTestRig.StandardHandlers(), dispatcher);
        var outer = new MacroRunContext(Guid.NewGuid(), "outer", Request("a"), ["a"], CancellationToken.None);

        MacroRunHandle handle;
        using (outer.EnterAmbient())
            handle = engine.Start(Request("a"));
        MacroRunResult result = await handle.Completion;

        Assert.AreEqual(MacroRunOutcome.Rejected, result.Outcome);
        Assert.AreEqual(MacroValidationError.MacroCycle, result.Validation!.Error);
        Assert.IsEmpty(dispatcher.ExecuteMacroAsyncCalls);
    }

    [TestMethod]
    [Ignore("Gap C802: Wait runs in Phase 2; the same contract is covered with a blocking effect in MacroEngineRunTests")]
    public async Task Retrigger_Restart_cancels_the_active_run_and_starts_a_new_one()
    {
        IMacroAutomationService engine = Engine(MacroRetriggerPolicy.Restart);

        MacroRunHandle first = engine.Start(Request("m"));
        Assert.IsTrue(await MacroTestRig.WaitForAsync(() => engine.ActiveRuns.Any(run => run.RunId == first.RunId && run.CurrentActionId == "w1")));
        MacroRunHandle second = engine.Start(Request("m"));

        Assert.AreEqual(MacroRunOutcome.Cancelled, (await first.Completion).Outcome);
        Assert.AreNotEqual(first.RunId, second.RunId);
        Assert.AreEqual(1, engine.CancelAll("m"));
        await second.Completion;
    }

    [TestMethod]
    [Ignore("Gap C802: Wait runs in Phase 2; the same contract is covered with a blocking effect in MacroEngineRunTests")]
    public async Task Retrigger_Ignore_returns_a_completed_Ignored_handle_and_leaves_the_active_run()
    {
        IMacroAutomationService engine = Engine(MacroRetriggerPolicy.Ignore);

        MacroRunHandle first = engine.Start(Request("m"));
        Assert.IsTrue(await MacroTestRig.WaitForAsync(() => engine.ActiveRuns.Any(run => run.CurrentActionId == "w1")));
        MacroRunHandle second = engine.Start(Request("m"));

        Assert.IsTrue(second.Completion.IsCompleted);
        Assert.AreEqual(MacroRunOutcome.Ignored, (await second.Completion).Outcome);
        Assert.HasCount(1, engine.ActiveRuns);
        Assert.AreEqual(1, engine.CancelAll());
        await first.Completion;
    }

    [TestMethod]
    [Ignore("Gap C802: Wait runs in Phase 2; the same contract is covered with a blocking effect in MacroEngineRunTests")]
    public async Task Retrigger_Parallel_runs_a_second_run_next_to_the_active_one()
    {
        IMacroAutomationService engine = Engine(MacroRetriggerPolicy.Parallel);

        MacroRunHandle first = engine.Start(Request("m"));
        Assert.IsTrue(await MacroTestRig.WaitForAsync(() => engine.ActiveRuns.Any(run => run.CurrentActionId == "w1")));
        MacroRunHandle second = engine.Start(Request("m"));

        Assert.IsTrue(await MacroTestRig.WaitForAsync(() => engine.ActiveRuns.Count == 2));
        Assert.AreEqual(2, engine.CancelAll("m"));
        Assert.AreEqual(MacroRunOutcome.Cancelled, (await first.Completion).Outcome);
        Assert.AreEqual(MacroRunOutcome.Cancelled, (await second.Completion).Outcome);
    }

    [TestMethod]
    public async Task A_failed_action_does_not_stop_the_run()
    {
        MacroDefinition macro = new()
        {
            Id = "m",
            Actions = [new ClearLayersAction(["slide"]) { Id = "bad" }, new ClearAllAction { Id = "ok" }],
        };
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        IMacroAutomationService engine = MacroTestRig.CreateEngine(MacroTestRig.Catalog(macro), MacroTestRig.StandardHandlers(), dispatcher);

        MacroRunResult result = await engine.RunAsync(Request("m"));

        Assert.AreEqual(MacroRunOutcome.CompletedWithErrors, result.Outcome);
        Assert.HasCount(2, result.Steps);
        Assert.AreEqual(MacroStepOutcome.Failed, result.Steps[0].Outcome);
        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Steps[1].Outcome);
        Assert.HasCount(1, dispatcher.ExecuteMacroAsyncCalls);
    }

    [TestMethod]
    public void Start_returns_a_completed_Rejected_handle_for_an_unknown_macro_id()
    {
        var dispatcher = MacroTestRig.AcceptingDispatcher();
        IMacroAutomationService engine = MacroTestRig.CreateEngine(MacroTestRig.Catalog(), MacroTestRig.StandardHandlers(), dispatcher);

        MacroRunHandle handle = engine.Start(Request("missing"));

        Assert.IsTrue(handle.Completion.IsCompleted);
        MacroRunResult result = handle.Completion.Result;
        Assert.AreEqual(MacroRunOutcome.Rejected, result.Outcome);
        Assert.AreEqual(MacroValidationError.UnknownMacroId, result.Validation!.Error);
        Assert.IsEmpty(dispatcher.ExecuteMacroAsyncCalls);
    }

    private static IMacroAutomationService Engine(MacroRetriggerPolicy policy)
    {
        MacroDefinition macro = new()
        {
            Id = "m",
            Retrigger = policy,
            Actions = [new WaitAction(LongWait) { Id = "w1" }],
        };
        return MacroTestRig.CreateEngine(MacroTestRig.Catalog(macro), MacroTestRig.StandardHandlers(), MacroTestRig.AcceptingDispatcher());
    }
}
