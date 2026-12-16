using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Pipeline;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>The event subscription of the trigger service (C806, I168).</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroTriggerEventTests
{
    private const int FlushLimit = 8;

    private static readonly DateTimeOffset T0 = new(2026, 1, 4, 10, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public async Task The_baseline_fires_nothing_and_an_edge_starts_the_macro_with_trigger_Event()
    {
        var source = new FakeTriggerStateSource(State(occupied: ["slide"]));
        MacroCatalog catalog = AddSentinel(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.LayerBecameEmpty("slide")] }));
        var log = new RunLog();
        IMacroAutomationService engine = MacroTestRig.CreateEngine(catalog, [], MacroTestRig.AcceptingDispatcher());
        log.Attach(engine);
        using IMacroTriggerService service = CreateService(catalog, engine, source);

        await service.StartAsync();
        await source.WaitCaptureAsync();
        Assert.IsEmpty(engine.ActiveRuns, "the baseline fires nothing");
        Assert.IsEmpty(log.Results);

        await source.RaiseAndWaitAsync(State(occupied: []));
        await log.WaitForAsync("m", 1);

        Assert.AreEqual(MacroRunOutcome.Completed, Assert.ContainsSingle(log.Results).Outcome);
    }

    [TestMethod]
    public async Task A_macro_that_causes_its_own_trigger_is_not_rejected_as_a_cycle_and_is_bounded_by_MinInterval()
    {
        // The event consumer runs with no ambient run chain, so a self-trigger is not MacroCycle (I126); MinInterval bounds it (I168).
        var source = new FakeTriggerStateSource(State(occupied: ["slide"]));
        var trigger = new MacroEventTrigger.LayerBecameEmpty("slide") { MinInterval = TimeSpan.FromHours(1) };
        MacroCatalog catalog = AddSentinel(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [trigger] }));
        var log = new RunLog();
        IMacroAutomationService engine = MacroTestRig.CreateEngine(catalog, [], MacroTestRig.AcceptingDispatcher());
        log.Attach(engine);
        using IMacroTriggerService service = CreateService(catalog, engine, source);
        await service.StartAsync();
        await source.WaitCaptureAsync();

        // The run "causes" the next change: edge, back, edge again. Each change is read before the next one is raised.
        await source.RaiseAndWaitAsync(State(occupied: []));
        await source.RaiseAndWaitAsync(State(occupied: ["slide"]));
        await source.RaiseAndWaitAsync(State(occupied: []));
        await source.RaiseSentinelAsync();
        await log.WaitForAsync("sentinel", 1);

        Assert.IsFalse(log.Results.Any(r => r.Outcome == MacroRunOutcome.Rejected), "no MacroCycle and no other rejection");
        Assert.AreEqual(1, log.Results.Count(r => r.MacroId == "m"), "the second edge falls inside MinInterval");
    }

    [TestMethod]
    public async Task An_event_start_carries_the_trigger_kind_and_index_and_no_ambient_run_chain()
    {
        var source = new FakeTriggerStateSource(State(occupied: ["slide"]));
        MacroCatalog catalog = MacroTestRig.Catalog(new MacroDefinition
        {
            Id = "m",
            EventTriggers = [new MacroEventTrigger.LookActivated("look"), new MacroEventTrigger.LayerBecameEmpty("slide")],
        });
        var engine = new RecordingEngine();
        using IMacroTriggerService service = CreateService(catalog, engine, source);

        // StartAsync runs inside an ambient run chain. The consumer it starts must not inherit it.
        var chain = new MacroRunContext(Guid.NewGuid(), "c", new MacroRunRequest("outer", MacroTriggerKind.ShowControls), ["outer"], CancellationToken.None);
        using (chain.EnterAmbient())
            await service.StartAsync();
        await source.WaitCaptureAsync();

        await source.RaiseAndWaitAsync(State(occupied: []));
        await engine.WaitStartedAsync();

        MacroRunRequest request = Assert.ContainsSingle(engine.Started);
        Assert.AreEqual("m", request.MacroId);
        Assert.AreEqual(MacroTriggerKind.Event, request.Trigger);
        Assert.AreEqual("layerBecameEmpty:1", request.TriggerDetail, "the trigger kind and its index in EventTriggers");
        Assert.AreEqual("trigger:Event:layerBecameEmpty:1", request.Actor);
        Assert.IsNull(Assert.ContainsSingle(engine.AmbientAtStart), "no ambient run chain on the event path");
    }

    [TestMethod]
    public async Task A_level_and_a_repeated_state_start_nothing_and_a_second_edge_after_the_interval_starts_again()
    {
        var clock = new ManualTimeProvider();
        var source = new FakeTriggerStateSource(State(occupied: ["slide"]));
        MacroCatalog catalog = MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.LayerBecameEmpty("slide")] });
        var engine = new RecordingEngine();
        using IMacroTriggerService service = CreateService(catalog, engine, source, clock);
        await service.StartAsync();
        await source.WaitCaptureAsync();

        await source.RaiseAndWaitAsync(State(occupied: []));
        await engine.WaitStartedAsync();
        await source.RaiseAndWaitAsync(State(occupied: []));
        await source.RaiseAndWaitAsync(State(occupied: ["slide"]));
        await source.RaiseAndWaitAsync(State(occupied: []));
        await FlushAsync(source, engine);
        Assert.HasCount(1, engine.StartedIds("m"), "the level and the edge inside MinInterval start nothing");

        clock.Advance(TimeSpan.FromSeconds(1));
        await source.RaiseAndWaitAsync(State(occupied: ["slide"]));
        await source.RaiseAndWaitAsync(State(occupied: []));
        await FlushAsync(source, engine);

        Assert.HasCount(2, engine.StartedIds("m"));
    }

    [TestMethod]
    public async Task A_change_that_a_startup_macro_causes_can_fire_a_trigger()
    {
        var source = new FakeTriggerStateSource(State(occupied: ["slide"]));
        MacroCatalog catalog = MacroTestRig.Catalog(
            new MacroDefinition { Id = "boot", Name = "Boot", RunOnStartup = true },
            new MacroDefinition { Id = "watch", Name = "Watch", EventTriggers = [new MacroEventTrigger.LayerBecameEmpty("slide")] });
        var engine = new RecordingEngine();
        engine.OnStart = request =>
        {
            if (request.Trigger == MacroTriggerKind.Startup)
                source.Raise(State(occupied: []));
        };
        using IMacroTriggerService service = CreateService(catalog, engine, source);

        await service.StartAsync();
        await engine.WaitStartedAsync();
        await engine.WaitStartedAsync();

        CollectionAssert.AreEqual(new[] { MacroTriggerKind.Startup, MacroTriggerKind.Event }, engine.Started.Select(r => r.Trigger).ToArray());
        Assert.AreEqual("watch", engine.Started[1].MacroId);
    }

    [TestMethod]
    public async Task An_unreadable_state_is_not_diffed_and_makes_no_false_edge()
    {
        var source = new FakeTriggerStateSource(State(occupied: ["slide"]));
        MacroCatalog catalog = MacroTestRig.Catalog(
            new MacroDefinition { Id = "empty", Name = "A", EventTriggers = [new MacroEventTrigger.LayerBecameEmpty("slide")] },
            new MacroDefinition { Id = "look", Name = "B", EventTriggers = [new MacroEventTrigger.LookActivated("look")] });
        var engine = new RecordingEngine();
        using IMacroTriggerService service = CreateService(catalog, engine, source);
        await service.StartAsync();
        await source.WaitCaptureAsync();

        await source.RaiseAndWaitAsync(State(occupied: []) with { IsReadable = false });
        await source.RaiseAndWaitAsync(State(occupied: ["slide"]));
        await FlushAsync(source, engine);
        Assert.IsEmpty(engine.StartedIds("empty"), "the failed read is not a layer that became empty");

        await source.RaiseAndWaitAsync(State(occupied: []));
        await engine.WaitStartedAsync();
        Assert.AreEqual("empty", Assert.ContainsSingle(engine.Started.Where(r => r.MacroId != "sentinel")).MacroId, "a real edge after the failed read still fires");
    }

    [TestMethod]
    public async Task A_burst_of_changes_is_read_once_and_the_last_state_decides()
    {
        var source = new FakeTriggerStateSource(State(occupied: ["slide"]));
        MacroCatalog catalog = MacroTestRig.Catalog(
            new MacroDefinition { Id = "empty", Name = "A", EventTriggers = [new MacroEventTrigger.LayerBecameEmpty("slide")] },
            new MacroDefinition { Id = "look", Name = "B", EventTriggers = [new MacroEventTrigger.LookActivated("look")] });
        using var inStart = new SemaphoreSlim(0);
        using var gate = new ManualResetEventSlim(false);
        var engine = new RecordingEngine
        {
            OnStart = request =>
            {
                if (request.MacroId == "empty")
                {
                    inStart.Release();
                    gate.Wait(TimeSpan.FromSeconds(5));
                }
            },
        };
        using IMacroTriggerService service = CreateService(catalog, engine, source);
        await service.StartAsync();
        await source.WaitCaptureAsync();

        // The first change blocks the consumer inside Start, so the next changes pile up in the queue.
        await source.RaiseAndWaitAsync(State(occupied: []));
        Assert.IsTrue(await inStart.WaitAsync(TimeSpan.FromSeconds(5)));
        for (int i = 0; i < 5; i++)
            source.Raise(State(occupied: []) with { ActiveLookId = i == 4 ? "look" : $"step{i}" });

        gate.Set();
        await source.WaitCaptureAsync();
        await engine.WaitForStartedAsync("look", 1);

        Assert.AreEqual(3, source.CaptureCount, "the baseline, the first change, and ONE read for the burst of five");
        Assert.HasCount(1, engine.StartedIds("look"));
    }

    [TestMethod]
    public async Task A_start_that_throws_does_not_end_the_consumer()
    {
        var source = new FakeTriggerStateSource(State(occupied: ["slide"]));
        MacroCatalog catalog = MacroTestRig.Catalog(
            new MacroDefinition { Id = "a", Name = "A", EventTriggers = [new MacroEventTrigger.LayerBecameEmpty("slide")] },
            new MacroDefinition { Id = "b", Name = "B", EventTriggers = [new MacroEventTrigger.LayerBecameEmpty("slide")] });
        var engine = new RecordingEngine { ThrowFor = "a" };
        using IMacroTriggerService service = CreateService(catalog, engine, source);
        await service.StartAsync();
        await source.WaitCaptureAsync();

        await source.RaiseAndWaitAsync(State(occupied: []));
        await engine.WaitStartedAsync();
        await engine.WaitStartedAsync();

        CollectionAssert.AreEqual(new[] { "a", "b" }, engine.Started.Select(r => r.MacroId).ToArray());
        await FlushAsync(source, engine);
    }

    [TestMethod]
    public async Task Dispose_unsubscribes_and_a_later_change_starts_nothing()
    {
        var source = new FakeTriggerStateSource(State(occupied: ["slide"]));
        MacroCatalog catalog = MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.LayerBecameEmpty("slide")] });
        var engine = new RecordingEngine();
        IMacroTriggerService service = CreateService(catalog, engine, source);
        await service.StartAsync();
        await source.WaitCaptureAsync();
        Assert.AreEqual(1, source.Subscribers);

        service.Dispose();
        service.Dispose();

        Assert.AreEqual(0, source.Subscribers, "Dispose unsubscribes");
        source.Raise(State(occupied: []));
        Assert.IsEmpty(engine.Started, "a change after Dispose starts nothing");
    }

    [TestMethod]
    public async Task Dispose_before_StartAsync_ends_makes_StartAsync_start_nothing()
    {
        var source = new FakeTriggerStateSource(State(occupied: ["slide"]));
        MacroCatalog catalog = MacroTestRig.Catalog(new MacroDefinition { Id = "boot", RunOnStartup = true });
        var engine = new RecordingEngine();
        IMacroTriggerService service = CreateService(catalog, engine, source);

        service.Dispose();
        await service.StartAsync();

        Assert.AreEqual(0, source.Subscribers);
        Assert.IsEmpty(engine.Started);
    }

    [TestMethod]
    public async Task A_cancelled_token_leaves_the_startup_macros_unstarted()
    {
        var source = new FakeTriggerStateSource(State([]));
        MacroCatalog catalog = MacroTestRig.Catalog(new MacroDefinition { Id = "boot", RunOnStartup = true });
        var engine = new RecordingEngine();
        using IMacroTriggerService service = CreateService(catalog, engine, source);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await service.StartAsync(cts.Token);

        Assert.IsEmpty(engine.Started);
    }

    [TestMethod]
    public async Task Without_a_state_source_StartAsync_only_starts_the_startup_macros()
    {
        MacroCatalog catalog = MacroTestRig.Catalog(new MacroDefinition { Id = "boot", RunOnStartup = true });
        var engine = new RecordingEngine();
        using IMacroTriggerService service = new MacroTriggerService(
            new FakeMacroLibrary(catalog),
            engine,
            new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty },
            new FakeShowTimerService(),
            new MacroVariableStore(),
            TimeProvider.System);

        await service.StartAsync();

        Assert.AreEqual("boot", Assert.ContainsSingle(engine.Started).MacroId);
    }

    [TestMethod]
    public async Task A_variable_change_in_the_real_store_starts_the_macro_when_When_holds()
    {
        var clock = new ManualTimeProvider();
        var live = new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty };
        var store = new MacroVariableStore();
        using var source = new MacroTriggerStateSource(live, store, clock);
        var when = new MacroCondition.VariableCompare("song", MacroCompareOperator.Equal, MacroValue.Of("end"));
        MacroCatalog catalog = MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.VariableChanged("song", when)] });
        var engine = new RecordingEngine();
        using IMacroTriggerService service = CreateService(catalog, engine, source, clock);
        await service.StartAsync();

        store.Apply("song", MacroVariableOperation.Set, MacroValue.Of("verse"));
        store.Apply("other", MacroVariableOperation.Set, MacroValue.Of("x"));
        clock.Advance(TimeSpan.FromSeconds(1));
        store.Apply("song", MacroVariableOperation.Set, MacroValue.Of("end"));
        await engine.WaitStartedAsync();

        Assert.AreEqual("m", Assert.ContainsSingle(engine.Started).MacroId, "only the change to end fires");
        Assert.AreEqual("variableChanged:0", engine.Started[0].TriggerDetail);
    }

    [TestMethod]
    public async Task A_running_countdown_that_reaches_zero_starts_a_TimerEnded_macro_at_its_end()
    {
        var clock = new ManualTimeProvider();
        var live = new FakeLiveSessionQueryService
        {
            Current = new LiveSessionQuerySnapshot
            {
                Timers = new Dictionary<string, ChurchPresenter.Backend.Overlays.TimerSnapshot>
                {
                    ["t"] = new() { Id = "t", Kind = ChurchPresenter.Backend.Overlays.GeneratedTimerKind.Countdown, Status = ChurchPresenter.Backend.Overlays.GeneratedTimerStatus.Running, Remaining = TimeSpan.FromMilliseconds(400), EndsAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddMilliseconds(400) },
                },
            },
        };
        using var source = new MacroTriggerStateSource(live, new MacroVariableStore(), clock);
        MacroCatalog catalog = MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.TimerEnded("t")] });
        var engine = new RecordingEngine();
        using IMacroTriggerService service = CreateService(catalog, engine, source, clock);
        await service.StartAsync();
        await clock.WaitForPendingTimersAsync(1);

        clock.Advance(TimeSpan.FromMilliseconds(400));
        await engine.WaitStartedAsync();

        Assert.AreEqual("timerEnded:0", Assert.ContainsSingle(engine.Started).TriggerDetail);
    }

    [TestMethod]
    public async Task An_AtTime_trigger_fires_from_the_clock_tick_when_nothing_else_changes()
    {
        var clock = new ManualTimeProvider();
        var live = new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty };
        using var source = new MacroTriggerStateSource(live, new MacroVariableStore(), clock);
        TimeOnly inOneSecond = TimeOnly.FromDateTime(clock.GetLocalNow().DateTime.AddSeconds(1));
        MacroCatalog catalog = MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.AtTime(inOneSecond)] });
        var engine = new RecordingEngine();
        using IMacroTriggerService service = CreateService(catalog, engine, source, clock);
        await service.StartAsync();
        await clock.WaitForPendingTimersAsync(1);

        clock.Advance(MacroLimits.TriggerClockTick);
        await engine.WaitStartedAsync();

        Assert.AreEqual("atTime:0", Assert.ContainsSingle(engine.Started).TriggerDetail);
    }

    // A change that no trigger of the catalog matches but that the consumer still reads, so everything raised before it is done.
    private static async Task FlushAsync(FakeTriggerStateSource source, RecordingEngine engine)
    {
        int before = engine.StartedIds("sentinel").Count;
        await source.RaiseSentinelAsync();
        await engine.WaitForStartedAsync("sentinel", before + 1);
    }

    private static MacroTriggerState State(string[] occupied) => new(
        new HashSet<string>(occupied),
        new Dictionary<string, (string PresentationPath, string SlideId)>(),
        string.Empty,
        new HashSet<string>(),
        new Dictionary<string, MacroValue>(),
        T0);

    private static IMacroTriggerService CreateService(MacroCatalog catalog, IMacroAutomationService engine, IMacroTriggerStateSource source, TimeProvider? clock = null)
    {
        MacroCatalog withSentinel = AddSentinel(catalog);
        return new MacroTriggerService(
            new FakeMacroLibrary(withSentinel),
            engine,
            new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty },
            new FakeShowTimerService(),
            new MacroVariableStore(),
            clock ?? TimeProvider.System,
            source);
    }

    // The sentinel macro has one LookActivated trigger per flush, so each flush has its own interval and no real event matches one.
    private static MacroCatalog AddSentinel(MacroCatalog catalog)
    {
        MacroEventTrigger[] triggers = [.. Enumerable.Range(1, FlushLimit).Select(n => (MacroEventTrigger)new MacroEventTrigger.LookActivated($"flush{n}"))];
        var macros = new Dictionary<string, MacroDefinition>(catalog.Macros, StringComparer.OrdinalIgnoreCase)
        {
            ["sentinel"] = new MacroDefinition { Id = "sentinel", Name = "~sentinel", EventTriggers = triggers },
        };
        return catalog with { Macros = macros };
    }

    private sealed class RunLog
    {
        private readonly SemaphoreSlim _signal = new(0);
        private readonly List<MacroRunResult> _results = [];

        public IReadOnlyList<MacroRunResult> Results
        {
            get
            {
                lock (_results)
                    return [.. _results];
            }
        }

        public void Attach(IMacroAutomationService engine) => engine.RunStatusChanged += (_, e) =>
        {
            if (e.Result is null)
                return;

            lock (_results)
                _results.Add(e.Result);
            _signal.Release();
        };

        public async Task WaitForAsync(string macroId, int count)
        {
            while (Results.Count(r => r.MacroId == macroId) < count)
                Assert.IsTrue(await _signal.WaitAsync(TimeSpan.FromSeconds(5)), $"{macroId} did not end {count} times");
        }
    }

    private sealed class RecordingEngine : IMacroAutomationService
    {
        private readonly SemaphoreSlim _started = new(0);
        private readonly SemaphoreSlim _anyStart = new(0);

        public List<MacroRunRequest> Started { get; } = [];

        public List<MacroRunContext?> AmbientAtStart { get; } = [];

        public string? ThrowFor { get; init; }

        public Action<MacroRunRequest>? OnStart { get; set; }

        public IReadOnlyList<MacroRunStatus> ActiveRuns => [];

        public event EventHandler<MacroRunStatusChangedEventArgs>? RunStatusChanged { add { } remove { } }

        public IReadOnlyList<string> StartedIds(string macroId)
        {
            lock (Started)
                return Started.Where(r => r.MacroId == macroId).Select(r => r.MacroId).ToList();
        }

        public async Task WaitStartedAsync() =>
            Assert.IsTrue(await _started.WaitAsync(TimeSpan.FromSeconds(5)), "no macro was started");

        // Every Start signals, so this waits on the engine itself and never spins.
        public async Task WaitForStartedAsync(string macroId, int count)
        {
            while (StartedIds(macroId).Count < count)
                Assert.IsTrue(await _anyStart.WaitAsync(TimeSpan.FromSeconds(5)), $"{macroId} did not start {count} times");
        }

        public MacroRunHandle Start(MacroRunRequest request, CancellationToken cancellationToken = default)
        {
            lock (Started)
            {
                Started.Add(request);
                AmbientAtStart.Add(MacroRunContext.Ambient);
            }

            _anyStart.Release();
            OnStart?.Invoke(request);
            if (request.MacroId != "sentinel")
                _started.Release();

            if (request.MacroId == ThrowFor)
                throw new InvalidOperationException("start failed");

            return new MacroRunHandle(Guid.NewGuid(), "c", Task.FromResult(new MacroRunResult(Guid.NewGuid(), request.MacroId, "c", MacroRunOutcome.Completed, [])));
        }

        public Task<MacroRunResult> RunAsync(MacroRunRequest request, CancellationToken cancellationToken = default) => Start(request, cancellationToken).Completion;

        public bool Cancel(Guid runId) => false;

        public int CancelAll(string? macroId = null) => 0;
    }

    private sealed class FakeTriggerStateSource(MacroTriggerState initial) : IMacroTriggerStateSource
    {
        private readonly SemaphoreSlim _captured = new(0);
        private MacroTriggerState _current = initial;
        private int _sentinel;
        private int _captures;

        public int CaptureCount => Volatile.Read(ref _captures);

        public event EventHandler? Changed;

        public int Subscribers => Changed?.GetInvocationList().Length ?? 0;

        public MacroTriggerState Capture()
        {
            MacroTriggerState state = Volatile.Read(ref _current);
            Interlocked.Increment(ref _captures);
            _captured.Release();
            return state;
        }

        public void Raise(MacroTriggerState next)
        {
            Volatile.Write(ref _current, next);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public async Task RaiseAndWaitAsync(MacroTriggerState next)
        {
            Raise(next);
            await WaitCaptureAsync();
        }

        public Task RaiseSentinelAsync()
        {
            MacroTriggerState current = Volatile.Read(ref _current);
            return RaiseAndWaitAsync(current with { ActiveLookId = $"flush{Interlocked.Increment(ref _sentinel)}" });
        }

        public async Task WaitCaptureAsync() =>
            Assert.IsTrue(await TryWaitCaptureAsync(TimeSpan.FromSeconds(5)), "the consumer did not read the state");

        public Task<bool> TryWaitCaptureAsync(TimeSpan timeout) => _captured.WaitAsync(timeout);

        public void Dispose()
        {
        }
    }
}
