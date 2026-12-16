using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Pipeline;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>Timer end: the shared expiry rule, the TimerEnded trigger, and the timerIs condition (I165, I168).</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroTriggerTimerTests
{
    [TestMethod]
    public void A_running_countdown_that_reaches_zero_fires_TimerEnded_once()
    {
        using var rig = new Rig();
        rig.Start(Countdown(TimeSpan.FromSeconds(10)));

        Assert.IsEmpty(rig.Step(TimeSpan.FromSeconds(5)), "five seconds are left");
        Assert.AreEqual("m", Assert.ContainsSingle(rig.Step(TimeSpan.FromSeconds(5))).MacroId, "at zero");
        Assert.IsEmpty(rig.Step(TimeSpan.FromSeconds(1)), "the timer stays ended: a level");
        Assert.IsEmpty(rig.Step(TimeSpan.FromMinutes(5)));
    }

    [TestMethod]
    public void A_paused_stopped_or_elapsed_timer_never_expires_by_time()
    {
        using var rig = new Rig();
        rig.Start(
            Countdown(TimeSpan.FromSeconds(10)) with { Id = "paused", Status = GeneratedTimerStatus.Paused, EndsAt = null },
            Countdown(TimeSpan.FromSeconds(10)) with { Id = "stopped", Status = GeneratedTimerStatus.Stopped, EndsAt = null },
            Countdown(TimeSpan.FromSeconds(10)) with { Id = "elapsed", Kind = GeneratedTimerKind.ElapsedTime, EndsAt = null },
            Countdown(TimeSpan.FromSeconds(10)) with { Id = "noEnd", Remaining = null, EndsAt = null });

        rig.Step(TimeSpan.FromHours(1));

        Assert.IsEmpty(rig.Last.ExpiredTimerIds);
    }

    [TestMethod]
    public void A_countdownToTime_timer_ends_when_its_target_is_reached()
    {
        using var rig = new Rig();
        rig.Start(Countdown(TimeSpan.FromSeconds(30)) with { Kind = GeneratedTimerKind.CountdownToTime });

        Assert.IsEmpty(rig.Step(TimeSpan.FromSeconds(29)));
        Assert.ContainsSingle(rig.Step(TimeSpan.FromSeconds(1)));
    }

    [TestMethod]
    public void A_timer_that_goes_past_zero_into_overrun_counts_as_ended_once()
    {
        using var rig = new Rig();
        rig.Start(Countdown(TimeSpan.FromSeconds(5)));
        rig.Live.Current = Snapshot(Countdown(TimeSpan.Zero) with { Status = GeneratedTimerStatus.Overrun, IsOverrun = true });

        Assert.ContainsSingle(rig.Step(TimeSpan.FromSeconds(1)));
        Assert.IsEmpty(rig.Step(TimeSpan.FromSeconds(1)), "the overrun is the same end");
    }

    [TestMethod]
    public void A_running_countdown_that_allows_overrun_stays_ended_while_it_keeps_running()
    {
        using var rig = new Rig();
        rig.Start(Countdown(TimeSpan.FromSeconds(5)) with { Status = GeneratedTimerStatus.Running, IsOverrun = false });

        Assert.ContainsSingle(rig.Step(TimeSpan.FromSeconds(5)));
        Assert.IsEmpty(rig.Step(TimeSpan.FromMinutes(2)), "still running past zero: no second end");
        CollectionAssert.AreEqual(new[] { "t" }, rig.Last.ExpiredTimerIds.ToArray());
    }

    [TestMethod]
    public void Restarting_the_timer_makes_a_new_edge_at_its_next_end()
    {
        using var rig = new Rig();
        rig.Start(Countdown(TimeSpan.FromSeconds(10)));
        Assert.ContainsSingle(rig.Step(TimeSpan.FromSeconds(10)));

        rig.Live.Current = Snapshot(Countdown(TimeSpan.FromSeconds(10), rig.Clock.GetUtcNow()));
        Assert.IsEmpty(rig.Step(TimeSpan.Zero), "the restarted timer is running again (its EndsAt is ten seconds out)");
        Assert.IsEmpty(rig.Last.ExpiredTimerIds);
        Assert.IsEmpty(rig.Step(TimeSpan.FromSeconds(9)));
        Assert.ContainsSingle(rig.Step(TimeSpan.FromSeconds(1)));
    }

    [TestMethod]
    public void The_timerIs_condition_reads_a_running_countdown_past_zero_as_Expired()
    {
        var clock = new ManualTimeProvider();
        var live = new FakeLiveSessionQueryService { Current = Snapshot(Countdown(TimeSpan.FromSeconds(10))) };
        var evaluator = new MacroConditionEvaluator(live, new FakeMacroReferenceCatalog(), new MacroVariableStore(), clock);

        Assert.IsTrue(evaluator.Evaluate(new MacroCondition.TimerIs("t", MacroTimerState.Running)));
        clock.Advance(TimeSpan.FromSeconds(9));
        Assert.IsFalse(evaluator.Evaluate(new MacroCondition.TimerIs("t", MacroTimerState.Expired)));
        clock.Advance(TimeSpan.FromSeconds(1));

        Assert.IsTrue(evaluator.Evaluate(new MacroCondition.TimerIs("t", MacroTimerState.Expired)));
        Assert.IsFalse(evaluator.Evaluate(new MacroCondition.TimerIs("t", MacroTimerState.Running)));
    }

    [TestMethod]
    public async Task The_tick_falls_on_the_earliest_running_timer_end_before_the_next_clock_tick()
    {
        var clock = new ManualTimeProvider();
        var live = new FakeLiveSessionQueryService { Current = Snapshot(Countdown(TimeSpan.FromMilliseconds(500))) };
        using var source = new MacroTriggerStateSource(live, new MacroVariableStore(), clock);
        int raised = 0;
        source.Changed += (_, _) => Interlocked.Increment(ref raised);
        await clock.WaitForPendingTimersAsync(1);

        source.Capture();
        clock.Advance(TimeSpan.FromMilliseconds(499));
        Assert.AreEqual(0, raised, "not yet");
        clock.Advance(TimeSpan.FromMilliseconds(1));

        Assert.AreEqual(1, raised, "raised at the end, half a second before the 1 s clock tick");
        Assert.IsTrue(source.Capture().ExpiredTimerIds.Contains("t"));
    }

    [TestMethod]
    public void IsExpired_is_pure_over_its_arguments_and_reads_EndsAt()
    {
        TimerSnapshot timer = Countdown(TimeSpan.FromSeconds(10));

        Assert.IsFalse(MacroTimerExpiry.IsExpired(timer, T0.AddSeconds(9)));
        Assert.IsTrue(MacroTimerExpiry.IsExpired(timer, T0.AddSeconds(10)));
        Assert.IsTrue(MacroTimerExpiry.IsExpired(timer with { Status = GeneratedTimerStatus.Completed, EndsAt = null }, T0));
        Assert.AreEqual(T0.AddSeconds(10), MacroTimerExpiry.EndsAt(timer));
        Assert.IsNull(MacroTimerExpiry.EndsAt(timer with { Status = GeneratedTimerStatus.Paused, EndsAt = null }));
        Assert.IsNull(MacroTimerExpiry.EndsAt(timer with { Kind = GeneratedTimerKind.ElapsedTime }), "an elapsed timer has no end by time");
    }

    [TestMethod]
    public void A_running_timer_with_no_EndsAt_has_no_end_and_is_not_guessed_from_Remaining()
    {
        TimerSnapshot noEnd = Countdown(TimeSpan.FromSeconds(1)) with { EndsAt = null };

        Assert.IsNull(MacroTimerExpiry.EndsAt(noEnd));
        Assert.IsFalse(MacroTimerExpiry.IsExpired(noEnd, T0.AddHours(5)));
    }

    [TestMethod]
    public void The_same_snapshot_read_at_two_times_gives_the_same_end_so_a_read_never_moves_it()
    {
        TimerSnapshot timer = Countdown(TimeSpan.FromSeconds(10));

        Assert.AreEqual(MacroTimerExpiry.EndsAt(timer), MacroTimerExpiry.EndsAt(timer));
        Assert.IsFalse(MacroTimerExpiry.IsExpired(timer, T0.AddSeconds(5)));
        Assert.IsTrue(MacroTimerExpiry.IsExpired(timer, T0.AddSeconds(10)), "no first-read time shifts the end");
    }

    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    // A running countdown that the producer started at startedAt (the test clock start by default): EndsAt is the end instant.
    private static TimerSnapshot Countdown(TimeSpan remaining, DateTimeOffset? startedAt = null) => new()
    {
        StartedAt = startedAt ?? T0,
        EndsAt = (startedAt ?? T0) + remaining,
        Id = "t",
        Kind = GeneratedTimerKind.Countdown,
        Status = GeneratedTimerStatus.Running,
        Remaining = remaining,
    };

    private static LiveSessionQuerySnapshot Snapshot(params TimerSnapshot[] timers) => new()
    {
        Timers = timers.ToDictionary(timer => timer.Id, timer => timer, StringComparer.OrdinalIgnoreCase),
    };

    private sealed class Rig : IDisposable
    {
        private readonly MacroTriggerStateSource _source;
        private readonly IMacroTriggerService _service;

        public Rig()
        {
            Clock = new ManualTimeProvider();
            Live = new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty };
            _source = new MacroTriggerStateSource(Live, new MacroVariableStore(), Clock);
            MacroCatalog catalog = MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.TimerEnded("t")] });
            _service = new MacroTriggerService(
                new FakeMacroLibrary(catalog),
                MacroTestRig.CreateEngine(catalog, [], MacroTestRig.AcceptingDispatcher()),
                Live,
                new FakeShowTimerService(),
                new MacroVariableStore(),
                Clock);
            Last = _source.Capture();
        }

        public ManualTimeProvider Clock { get; }

        public FakeLiveSessionQueryService Live { get; }

        public MacroTriggerState Last { get; private set; }

        public void Start(params TimerSnapshot[] timers)
        {
            Live.Current = Snapshot(timers);
            Last = _source.Capture();
        }

        public IReadOnlyList<(string MacroId, MacroEventTrigger Trigger)> Step(TimeSpan advance)
        {
            Clock.Advance(advance);
            MacroTriggerState next = _source.Capture();
            var fired = _service.Detect(Last, next, Clock.GetUtcNow());
            Last = next;
            return fired;
        }

        public void Dispose()
        {
            _service.Dispose();
            _source.Dispose();
        }
    }
}
