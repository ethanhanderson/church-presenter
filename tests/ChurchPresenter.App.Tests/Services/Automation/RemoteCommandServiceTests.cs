using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>The remote command service and the ended-run log (C634, I170, I163). The macro engine is a recording fake; the variable store is real.</summary>
[TestClass]
public sealed class RemoteCommandServiceTests
{
    [TestMethod]
    public async Task I170_a_remote_run_starts_through_the_engine_with_trigger_remote_and_the_address()
    {
        var macros = new RecordingMacroEngine();
        using var request = new CancellationTokenSource();

        MacroRunHandle handle = await Service(macros).RunMacroAsync("m", "10.0.0.5", request.Token);

        (MacroRunRequest started, CancellationToken token) = Assert.ContainsSingle(macros.Started);
        Assert.AreEqual(new MacroRunRequest("m", MacroTriggerKind.Remote, "10.0.0.5"), started);
        Assert.AreEqual("trigger:Remote:10.0.0.5", started.Actor);
        Assert.IsFalse(token.CanBeCanceled, "A client disconnect must not cancel the run (I163).");
        Assert.AreEqual(macros.LastRunId, handle.RunId);
    }

    [TestMethod]
    public async Task I170_a_run_with_no_address_has_no_actor_detail()
    {
        var macros = new RecordingMacroEngine();

        await Service(macros).RunMacroAsync("m", null);

        Assert.AreEqual("trigger:Remote", Assert.ContainsSingle(macros.Started).Request.Actor);
    }

    [TestMethod]
    public async Task I163_cancel_cancels_only_the_named_macro_and_a_blank_id_cancels_nothing()
    {
        var macros = new RecordingMacroEngine { CancelAllResult = 2 };
        RemoteCommandService service = Service(macros);

        Assert.AreEqual(2, await service.CancelMacroAsync("m"));
        Assert.AreEqual(0, await service.CancelMacroAsync(" "));

        Assert.AreEqual("m", Assert.ContainsSingle(macros.CancelAllCalls));
    }

    [TestMethod]
    public async Task I163_cancel_all_runs_cancels_each_active_run_and_never_the_deferred_effects()
    {
        var macros = new RecordingMacroEngine();
        Guid a = Guid.NewGuid();
        Guid b = Guid.NewGuid();
        macros.Active.AddRange([Status(a), Status(b)]);
        macros.CancelResults[b] = false;

        int cancelled = await Service(macros).CancelAllMacroRunsAsync();

        Assert.AreEqual(1, cancelled);
        CollectionAssert.AreEqual(new[] { a, b }, macros.Cancelled);
        Assert.IsEmpty(macros.CancelAllCalls);
    }

    [TestMethod]
    public async Task I170_set_variable_sets_the_value_and_a_blank_name_fails_with_no_change()
    {
        var variables = new MacroVariableStore();
        RemoteCommandService service = Service(new RecordingMacroEngine(), variables);

        RemoteCommandResult ok = await service.SetMacroVariableAsync("mood", MacroValue.Of("blue"));
        RemoteCommandResult blank = await service.SetMacroVariableAsync("  ", MacroValue.Of(1));

        Assert.IsTrue(ok.Succeeded);
        Assert.AreEqual(MacroValue.Of("blue"), variables.Get("mood"));
        Assert.IsFalse(blank.Succeeded);
        Assert.IsNotNull(blank.Error);
        Assert.HasCount(1, variables.Snapshot());
    }

    [TestMethod]
    public async Task I118_a_remote_look_goes_through_the_dispatcher()
    {
        var dispatcher = new LooseFakeCueDispatcher { SetLookAsyncHandler = (_, _) => Task.FromResult(new DispatchReceipt { Succeeded = true }) };
        var service = new RemoteCommandService(new RecordingMacroEngine(), new MacroVariableStore(), dispatcher);

        DispatchReceipt receipt = await service.MakeLookLiveAsync("look-1", new LiveCommandSource { Kind = LiveCommandSourceKind.Remote });

        Assert.IsTrue(receipt.Succeeded);
        Assert.AreEqual("look-1", Assert.ContainsSingle(dispatcher.SetLookAsyncCalls).LookId);
    }

    [TestMethod]
    public void C634_the_run_log_keeps_the_newest_results_up_to_capacity()
    {
        var log = new RemoteMacroRunLog();
        List<MacroRunResult> results = Enumerable.Range(0, IRemoteMacroRunLog.Capacity + 1).Select(_ => Result(Guid.NewGuid())).ToList();

        results.ForEach(log.Record);

        Assert.IsFalse(log.TryGet(results[0].RunId, out MacroRunResult? dropped));
        Assert.IsNull(dropped);
        Assert.IsTrue(log.TryGet(results[^1].RunId, out MacroRunResult? newest));
        Assert.AreSame(results[^1], newest);
        Assert.IsTrue(log.TryGet(results[1].RunId, out _));
    }

    [TestMethod]
    public void C634_a_second_result_for_a_run_replaces_the_first_and_counts_as_newest()
    {
        var log = new RemoteMacroRunLog();
        Guid run = Guid.NewGuid();
        log.Record(Result(run));
        MacroRunResult second = Result(run) with { Outcome = MacroRunOutcome.Cancelled };
        log.Record(second);
        for (int i = 0; i < IRemoteMacroRunLog.Capacity - 1; i++)
            log.Record(Result(Guid.NewGuid()));

        Assert.IsTrue(log.TryGet(run, out MacroRunResult? kept));
        Assert.AreSame(second, kept);
    }

    [TestMethod]
    public void C634_the_run_log_is_thread_safe()
    {
        var log = new RemoteMacroRunLog();
        List<MacroRunResult> results = Enumerable.Range(0, 200).Select(_ => Result(Guid.NewGuid())).ToList();

        Parallel.ForEach(results, log.Record);

        Assert.AreEqual(IRemoteMacroRunLog.Capacity, results.Count(r => log.TryGet(r.RunId, out _)));
    }

    private static RemoteCommandService Service(RecordingMacroEngine macros, MacroVariableStore? variables = null) =>
        new(macros, variables ?? new MacroVariableStore(), new LooseFakeCueDispatcher());

    private static MacroRunStatus Status(Guid runId) => new(runId, "m", MacroTriggerKind.Remote, DateTimeOffset.UnixEpoch, null, null, null);

    private static MacroRunResult Result(Guid runId) => new(runId, "m", "c", MacroRunOutcome.Completed, []);

    private sealed class RecordingMacroEngine : IMacroAutomationService
    {
        public List<(MacroRunRequest Request, CancellationToken Token)> Started { get; } = [];

        public List<MacroRunStatus> Active { get; } = [];

        public Dictionary<Guid, bool> CancelResults { get; } = [];

        public List<Guid> Cancelled { get; } = [];

        public List<string?> CancelAllCalls { get; } = [];

        public int CancelAllResult { get; init; }

        public Guid LastRunId { get; private set; }

        public IReadOnlyList<MacroRunStatus> ActiveRuns => Active;

        public event EventHandler<MacroRunStatusChangedEventArgs>? RunStatusChanged { add { } remove { } }

        public MacroRunHandle Start(MacroRunRequest request, CancellationToken cancellationToken = default)
        {
            Started.Add((request, cancellationToken));
            LastRunId = Guid.NewGuid();
            return new MacroRunHandle(LastRunId, "c", Task.FromResult(Result(LastRunId)));
        }

        public Task<MacroRunResult> RunAsync(MacroRunRequest request, CancellationToken cancellationToken = default) => Start(request, cancellationToken).Completion;

        public bool Cancel(Guid runId)
        {
            Cancelled.Add(runId);

            // Like the engine, a cancelled run leaves the active list at once, so the service must read a copy.
            Active.RemoveAll(run => run.RunId == runId);
            return CancelResults.GetValueOrDefault(runId, true);
        }

        public int CancelAll(string? macroId = null)
        {
            CancelAllCalls.Add(macroId);
            return CancelAllResult;
        }
    }
}
