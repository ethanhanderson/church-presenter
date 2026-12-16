using System.Text.Json.Nodes;

using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Pipeline;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>The macro read models of the remote API and the run log feed (C634, I170). The library and the engine are fakes; the variable store is real.</summary>
[TestClass]
public sealed class RemoteQueryServiceTests
{
    [TestMethod]
    public async Task C634_macros_lists_the_documented_fields_with_the_top_level_action_count()
    {
        var macro = new MacroDefinition
        {
            Id = "m1",
            Name = "Clear",
            Color = "#FF0000",
            CollectionIds = ["c1"],
            Actions = [new ClearAllAction { Id = "a" }, new WaitAction(TimeSpan.FromSeconds(1)) { Id = "b" }],
        };

        JsonArray list = (JsonArray)(await Service(MacroTestRig.Catalog(macro)).QueryAsync(RemoteApiRoutes.Macros))!;

        JsonObject item = (JsonObject)Assert.ContainsSingle(list)!;
        Assert.AreEqual("""{"id":"m1","name":"Clear","color":"#FF0000","icon":null,"collectionIds":["c1"],"actionCount":2}""", item.ToJsonString());
    }

    [TestMethod]
    public async Task C634_the_router_writes_the_read_model_as_it_is()
    {
        RemoteQueryService queries = Service(MacroTestRig.Catalog(new MacroDefinition { Id = "m1", Name = "One" }));
        JsonNode model = (await queries.QueryAsync(RemoteApiRoutes.Macros))!;

        RemoteApiResponse response = RemoteApiJson.Ok(200, model);

        Assert.AreEqual(200, response.StatusCode);
        StringAssert.StartsWith(response.JsonBody, """[{"id":"m1","name":"One",""");
    }

    [TestMethod]
    public async Task C634_a_run_id_reads_the_active_run_first_and_then_the_ended_result()
    {
        Guid active = Guid.NewGuid();
        Guid ended = Guid.NewGuid();
        var engine = new ActiveRunsEngine();
        engine.Active.Add(new MacroRunStatus(active, "m1", MacroTriggerKind.Remote, DateTimeOffset.UnixEpoch, "a", "m1", null));
        var log = new RemoteMacroRunLog();
        log.Record(new MacroRunResult(ended, "m1", "corr", MacroRunOutcome.Completed, [new MacroStepResult("a", "m1", MacroStepOutcome.Succeeded)]));
        RemoteQueryService queries = Service(MacroCatalog.Empty, engine, log);

        var activeModel = (JsonObject)(await queries.QueryAsync($"{RemoteApiRoutes.MacroRuns}/{active}"))!;
        var endedModel = (JsonObject)(await queries.QueryAsync($"{RemoteApiRoutes.MacroRuns}/{ended}"))!;

        Assert.AreEqual("active", (string?)activeModel["state"]);
        Assert.AreEqual("remote", (string?)activeModel["trigger"]);
        Assert.AreEqual("ended", (string?)endedModel["state"]);
        Assert.AreEqual("completed", (string?)endedModel["outcome"]);
        Assert.AreEqual("corr", (string?)endedModel["correlationId"]);
        Assert.HasCount(1, ((JsonArray)endedModel["steps"]!));
        Assert.HasCount(1, (JsonArray)(await queries.QueryAsync(RemoteApiRoutes.MacroRuns))!);
    }

    [TestMethod]
    public async Task C634_an_ended_step_sends_the_error_and_a_fixed_text_never_the_detail()
    {
        Guid ended = Guid.NewGuid();
        var log = new RemoteMacroRunLog();
        const string secret = "System.IO.IOException: C:\\Users\\someone\\secret.json is locked";
        log.Record(new MacroRunResult(ended, "m1", "corr", MacroRunOutcome.CompletedWithErrors,
            [new MacroStepResult("a", "m1", MacroStepOutcome.Failed, MacroStepError.DispatchFailed, secret)]));

        var model = (JsonObject)(await Service(MacroCatalog.Empty, log: log).QueryAsync($"{RemoteApiRoutes.MacroRuns}/{ended}"))!;
        string json = model.ToJsonString();

        JsonObject step = (JsonObject)((JsonArray)model["steps"]!)[0]!;
        Assert.AreEqual("dispatchFailed", (string?)step["error"]);
        Assert.AreEqual(RemoteQueryService.StepErrorText(MacroStepError.DispatchFailed), (string?)step["message"]);
        Assert.IsFalse(json.Contains("secret", StringComparison.Ordinal), "a step detail must never reach a token-free route");
        Assert.IsFalse(json.Contains("IOException", StringComparison.Ordinal));
        foreach (MacroStepError error in Enum.GetValues<MacroStepError>().Where(e => e != MacroStepError.None))
            Assert.IsFalse(string.IsNullOrWhiteSpace(RemoteQueryService.StepErrorText(error)), $"{error} needs a fixed text");
    }

    [TestMethod]
    public async Task C634_an_unknown_run_id_an_unparsed_id_and_an_unknown_route_read_null()
    {
        RemoteQueryService queries = Service(MacroCatalog.Empty);

        Assert.IsNull(await queries.QueryAsync($"{RemoteApiRoutes.MacroRuns}/{Guid.NewGuid()}"));
        Assert.IsNull(await queries.QueryAsync($"{RemoteApiRoutes.MacroRuns}/not-a-guid"));
        Assert.IsNull(await queries.QueryAsync("/v1/looks"));
    }

    [TestMethod]
    public async Task C634_variables_read_as_plain_scalars()
    {
        var variables = new MacroVariableStore();
        variables.Apply("mood", MacroVariableOperation.Set, MacroValue.Of("blue"));
        variables.Apply("count", MacroVariableOperation.Set, MacroValue.Of(2));
        variables.Apply("on", MacroVariableOperation.Set, MacroValue.Of(true));

        var map = (JsonObject)(await Service(MacroCatalog.Empty, variables: variables).QueryAsync(RemoteApiRoutes.MacroVariables))!;

        Assert.AreEqual("""{"count":2,"mood":"blue","on":true}""", map.ToJsonString());
    }

    [TestMethod]
    public void C634_the_feed_records_only_ended_runs_and_stops_after_dispose()
    {
        var engine = new ActiveRunsEngine();
        var log = new RemoteMacroRunLog();
        using var feed = new RemoteMacroRunLogFeed(engine, log);
        Guid running = Guid.NewGuid();
        Guid ended = Guid.NewGuid();
        Guid late = Guid.NewGuid();

        feed.Start();
        feed.Start();
        engine.Raise(running, null);
        engine.Raise(ended, new MacroRunResult(ended, "m1", "c", MacroRunOutcome.Completed, []));
        feed.Dispose();
        engine.Raise(late, new MacroRunResult(late, "m1", "c", MacroRunOutcome.Completed, []));

        Assert.IsFalse(log.TryGet(running, out _));
        Assert.IsTrue(log.TryGet(ended, out _));
        Assert.IsFalse(log.TryGet(late, out _));
        Assert.AreEqual(0, engine.Subscribers);
    }

    [TestMethod]
    public void C634_a_run_log_failure_never_reaches_the_engine()
    {
        var engine = new ActiveRunsEngine();
        using var feed = new RemoteMacroRunLogFeed(engine, new ThrowingRunLog());
        feed.Start();

        Guid run = Guid.NewGuid();
        engine.Raise(run, new MacroRunResult(run, "m1", "c", MacroRunOutcome.Completed, []));
    }

    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public async Task C634_timers_list_a_running_countdown_with_its_end_time_and_rounded_up_remaining_seconds()
    {
        var live = new TimerSnapshot
        {
            Id = "t1",
            Name = "stale",
            Kind = GeneratedTimerKind.Countdown,
            Status = GeneratedTimerStatus.Running,
            Remaining = TimeSpan.FromMinutes(5),
            StartedAt = Now.AddMinutes(-3),
            EndsAt = Now.AddSeconds(90.4),
            ActiveColor = "#FF0000",
        };
        RemoteQueryService service = TimerService([Definition("t1", "Sermon", allowsOverrun: true)], live);

        JsonArray list = (JsonArray)(await service.QueryAsync(RemoteApiRoutes.Timers))!;

        Assert.AreEqual(
            """{"id":"t1","name":"Sermon","kind":"countdown","state":"running","remaining":91,"endsAt":"2026-01-01T12:01:30.400Z","allowOverrun":true,"shown":"01:31"}""",
            Assert.ContainsSingle(list)!.ToJsonString());
    }

    [TestMethod]
    public async Task C634_a_configured_timer_with_no_live_state_reads_as_stopped_with_its_length()
    {
        RemoteQueryService service = TimerService([Definition("t1", "Walk-in", durationSeconds: 300)]);

        JsonObject timer = (JsonObject)Assert.ContainsSingle((JsonArray)(await service.QueryAsync(RemoteApiRoutes.Timers))!)!;

        Assert.AreEqual("stopped", (string?)timer["state"]);
        Assert.AreEqual(300L, (long?)timer["remaining"]);
        Assert.IsNull(timer["endsAt"]);
        Assert.AreEqual("05:00", (string?)timer["shown"]);
        Assert.IsFalse((bool)timer["allowOverrun"]!);
    }

    [TestMethod]
    public async Task C634_a_countdown_past_its_end_shows_a_negative_value_only_with_overrun()
    {
        TimerSnapshot Past(string id) => new()
        {
            Id = id,
            Kind = GeneratedTimerKind.Countdown,
            Status = GeneratedTimerStatus.Running,
            StartedAt = Now.AddMinutes(-1),
            EndsAt = Now.AddSeconds(-5),
        };
        RemoteQueryService service = TimerService(
            [Definition("over", "Over", allowsOverrun: true), Definition("stop", "Stop")], Past("over"), Past("stop"));

        JsonArray list = (JsonArray)(await service.QueryAsync(RemoteApiRoutes.Timers))!;

        Assert.AreEqual(-5L, (long?)list[0]!["remaining"]);
        Assert.AreEqual("-00:05", (string?)list[0]!["shown"]);
        Assert.AreEqual("00:00", (string?)list[1]!["shown"]);
        Assert.AreEqual("overrun", (string?)list[0]!["state"]);
        Assert.AreEqual("completed", (string?)list[1]!["state"], "without overrun the timer stops at zero and is done");
        Assert.AreEqual(0L, (long?)list[1]!["remaining"]);
    }

    [TestMethod]
    public async Task C634_a_running_elapsed_timer_has_no_remaining_value_and_counts_from_its_start()
    {
        var live = new TimerSnapshot
        {
            Id = "e",
            Kind = GeneratedTimerKind.ElapsedTime,
            Status = GeneratedTimerStatus.Running,
            Elapsed = TimeSpan.FromSeconds(10),
            StartedAt = Now.AddSeconds(-20),
        };
        RemoteQueryService service = TimerService([Definition("e", "Up", kind: "elapsed")], live);

        JsonObject timer = (JsonObject)(await service.QueryAsync("/v1/timers/e"))!;

        Assert.AreEqual("elapsedTime", (string?)timer["kind"]);
        Assert.IsNull(timer["remaining"]);
        Assert.IsNull(timer["endsAt"]);
        Assert.AreEqual("00:30", (string?)timer["shown"]);
    }

    [TestMethod]
    public async Task C634_one_timer_reads_by_id_without_case_and_an_unknown_id_is_null()
    {
        RemoteQueryService service = TimerService([Definition("Main", "Main")]);

        JsonNode? found = await service.QueryAsync("/v1/timers/main");
        JsonNode? unknown = await service.QueryAsync("/v1/timers/nope");

        Assert.AreEqual("Main", (string?)found!["id"]);
        Assert.IsNull(unknown);
    }

    [TestMethod]
    public async Task C634_a_live_timer_with_no_configuration_comes_after_the_configured_ones()
    {
        var orphan = new TimerSnapshot { Id = "a-live", Name = "Live", Status = GeneratedTimerStatus.Paused, Remaining = TimeSpan.FromSeconds(42) };
        RemoteQueryService service = TimerService([Definition("z-config", "Configured")], orphan);

        JsonArray list = (JsonArray)(await service.QueryAsync(RemoteApiRoutes.Timers))!;

        Assert.AreEqual(2, list.Count);
        Assert.AreEqual("z-config", (string?)list[0]!["id"]);
        Assert.AreEqual("paused", (string?)list[1]!["state"]);
        Assert.AreEqual(42L, (long?)list[1]!["remaining"]);
    }

    [TestMethod]
    [DataRow("/v1/timersX", DisplayName = "C634 a path that only starts with /v1/timers")]
    [DataRow("/v1/timers/", DisplayName = "C634 an empty timer id")]
    [DataRow("/v1/timers/main/extra", DisplayName = "C634 a timer path with two segments")]
    public async Task C634_timer_routes_match_exactly(string route)
    {
        var timers = new FakeShowTimerService { GetTimersAsyncHandler = _ => Task.FromResult<IReadOnlyList<ShowTimerDefinition>>([Definition("main", "Main")]) };
        RemoteQueryService service = new(
            new FakeMacroLibrary(MacroTestRig.Catalog()), new ActiveRunsEngine(), new MacroVariableStore(), new RemoteMacroRunLog(),
            new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty }, timers, new FixedClock(Now));

        Assert.IsNull(await service.QueryAsync(route));
        Assert.IsEmpty(timers.GetTimersAsyncCalls);
    }

    private static ShowTimerDefinition Definition(
        string id, string name, string kind = "countdown", int durationSeconds = 60, bool allowsOverrun = false) =>
        new() { Id = id, Name = name, Kind = kind, DurationSeconds = durationSeconds, AllowsOverrun = allowsOverrun };

    private static RemoteQueryService TimerService(IReadOnlyList<ShowTimerDefinition> configured, params TimerSnapshot[] live) =>
        new(
            new FakeMacroLibrary(MacroTestRig.Catalog()),
            new ActiveRunsEngine(),
            new MacroVariableStore(),
            new RemoteMacroRunLog(),
            new FakeLiveSessionQueryService
            {
                Current = new LiveSessionQuerySnapshot
                {
                    Timers = live.ToDictionary(timer => timer.Id, StringComparer.OrdinalIgnoreCase),
                },
            },
            new FakeShowTimerService { GetTimersAsyncHandler = _ => Task.FromResult(configured) },
            new FixedClock(Now));

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class ThrowingRunLog : IRemoteMacroRunLog
    {
        public void Record(MacroRunResult result) => throw new InvalidOperationException("log is broken");

        public bool TryGet(Guid runId, out MacroRunResult? result) => throw new InvalidOperationException("log is broken");
    }

    private static RemoteQueryService Service(
        MacroCatalog catalog,
        ActiveRunsEngine? engine = null,
        RemoteMacroRunLog? log = null,
        MacroVariableStore? variables = null) =>
        new(
            new FakeMacroLibrary(catalog),
            engine ?? new ActiveRunsEngine(),
            variables ?? new MacroVariableStore(),
            log ?? new RemoteMacroRunLog(),
            new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty },
            new FakeShowTimerService(),
            TimeProvider.System);

    private sealed class ActiveRunsEngine : IMacroAutomationService
    {
        private EventHandler<MacroRunStatusChangedEventArgs>? _changed;

        public List<MacroRunStatus> Active { get; } = [];

        public int Subscribers => _changed?.GetInvocationList().Length ?? 0;

        public IReadOnlyList<MacroRunStatus> ActiveRuns => Active;

        public event EventHandler<MacroRunStatusChangedEventArgs>? RunStatusChanged
        {
            add => _changed += value;
            remove => _changed -= value;
        }

        public void Raise(Guid runId, MacroRunResult? result) =>
            _changed?.Invoke(this, new MacroRunStatusChangedEventArgs(new MacroRunStatus(runId, "m1", MacroTriggerKind.Remote, DateTimeOffset.UnixEpoch, null, null, null), result));

        public MacroRunHandle Start(MacroRunRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MacroRunResult> RunAsync(MacroRunRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public bool Cancel(Guid runId) => throw new NotSupportedException();

        public int CancelAll(string? macroId = null) => throw new NotSupportedException();
    }
}
