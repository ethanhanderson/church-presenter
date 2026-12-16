using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Pipeline;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>Macro condition contract. Enforces I165.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroConditionTests
{
    [TestMethod]
    public void I165_unknown_references_are_false_and_evaluation_changes_nothing()
    {
        var variables = new MacroVariableStore();
        variables.Apply("seen", MacroVariableOperation.Set, MacroValue.Of(1));
        IMacroConditionEvaluator evaluator = CreateEvaluator(variables, new DateTimeOffset(2026, 1, 4, 10, 0, 0, TimeSpan.Zero));
        IReadOnlyDictionary<string, MacroValue> before = variables.Snapshot();
        int changes = 0;
        variables.Changed += (_, _) => changes++;

        MacroCondition[] unknown =
        [
            new MacroCondition.LayerOccupied("custom-nowhere"),
            new MacroCondition.LayerShows("custom-nowhere", "Presentations/None"),
            new MacroCondition.LookActive("no-such-look"),
            new MacroCondition.TimerIs("no-such-timer", MacroTimerState.Running),
        ];

        foreach (MacroCondition condition in unknown)
            Assert.IsFalse(evaluator.Evaluate(condition), condition.ToString());

        CollectionAssert.AreEquivalent(before.ToList(), variables.Snapshot().ToList(), "evaluation changes no variable");
        Assert.AreEqual(0, changes);
    }

    [TestMethod]
    public void TimeOfDay_wraps_past_midnight_and_excludes_the_end()
    {
        var window = new MacroCondition.TimeOfDay(new TimeOnly(22, 0), new TimeOnly(6, 0));

        Assert.IsTrue(At(23, 0).Evaluate(window));
        Assert.IsTrue(At(3, 0).Evaluate(window));
        Assert.IsTrue(At(22, 0).Evaluate(window), "the start is inside");
        Assert.IsFalse(At(6, 0).Evaluate(window), "the end is outside");
        Assert.IsFalse(At(12, 0).Evaluate(window));
    }

    [TestMethod]
    public void All_of_nothing_is_true_and_Any_of_nothing_is_false()
    {
        IMacroConditionEvaluator evaluator = At(12, 0);

        Assert.IsTrue(evaluator.Evaluate(new MacroCondition.All([])));
        Assert.IsFalse(evaluator.Evaluate(new MacroCondition.Any([])));
        Assert.IsFalse(evaluator.Evaluate(new MacroCondition.Not(new MacroCondition.All([]))));
    }

    [TestMethod]
    public void Ordering_operators_are_false_when_a_side_is_not_a_number()
    {
        var variables = new MacroVariableStore();
        variables.Apply("name", MacroVariableOperation.Set, MacroValue.Of("abc"));
        IMacroConditionEvaluator evaluator = CreateEvaluator(variables, DateTimeOffset.UnixEpoch);

        Assert.IsFalse(evaluator.Evaluate(new MacroCondition.VariableCompare("name", MacroCompareOperator.GreaterThan, MacroValue.Of(1))));
        Assert.IsTrue(evaluator.Evaluate(new MacroCondition.VariableCompare("name", MacroCompareOperator.Equal, MacroValue.Of("ABC"))), "strings compare case-insensitively");
    }

    [TestMethod]
    public void Unknown_reference_anywhere_makes_the_whole_condition_false_even_under_Not()
    {
        IMacroConditionEvaluator evaluator = At(12, 0);
        MacroCondition unknown = new MacroCondition.LookActive("no-such-look");

        Assert.IsFalse(evaluator.Evaluate(new MacroCondition.Not(unknown)));
        Assert.IsFalse(evaluator.Evaluate(new MacroCondition.All([new MacroCondition.All([]), unknown])));
        Assert.IsFalse(evaluator.Evaluate(new MacroCondition.Any([new MacroCondition.All([]), unknown])));
    }

    [TestMethod]
    public void Layer_look_and_timer_conditions_read_the_live_snapshot()
    {
        LayerId slide = BuiltInLayerIds.For(OutputLayerKind.Slide);
        var snapshot = LiveSessionQuerySnapshot.Empty with
        {
            ActiveLookId = "look-a",
            LayerSlots = new Dictionary<LayerId, LiveLayerSlotQuery>
            {
                [slide] = new() { Layer = slide, PayloadId = "p1", PresentationPath = "Presentations/Song", SlideId = "s2" },
            },
            Timers = new Dictionary<string, TimerSnapshot>(StringComparer.OrdinalIgnoreCase)
            {
                ["t-run"] = new() { Id = "t-run", Status = GeneratedTimerStatus.Running },
                ["t-done"] = new() { Id = "t-done", Status = GeneratedTimerStatus.Completed },
                ["t-over"] = new() { Id = "t-over", Status = GeneratedTimerStatus.Overrun },
            },
        };
        IMacroConditionEvaluator evaluator = With(snapshot);

        Assert.IsTrue(evaluator.Evaluate(new MacroCondition.LayerOccupied(slide.Value)));
        Assert.IsFalse(evaluator.Evaluate(new MacroCondition.LayerOccupied("custom-empty")), "no slot is not occupied");
        Assert.IsTrue(evaluator.Evaluate(new MacroCondition.LayerShows(null, "Presentations/Song")));
        Assert.IsTrue(evaluator.Evaluate(new MacroCondition.LayerShows(slide.Value, "presentations\\song", "s2")));
        Assert.IsFalse(evaluator.Evaluate(new MacroCondition.LayerShows(slide.Value, "Presentations/Song", "s9")));
        Assert.IsFalse(evaluator.Evaluate(new MacroCondition.LayerShows(slide.Value, "Presentations/Other")));
        Assert.IsTrue(evaluator.Evaluate(new MacroCondition.LookActive("look-a")));
        Assert.IsFalse(evaluator.Evaluate(new MacroCondition.LookActive("look-b")));
        Assert.IsTrue(evaluator.Evaluate(new MacroCondition.TimerIs("t-run", MacroTimerState.Running)));
        Assert.IsTrue(evaluator.Evaluate(new MacroCondition.TimerIs("t-done", MacroTimerState.Expired)));
        Assert.IsTrue(evaluator.Evaluate(new MacroCondition.TimerIs("t-over", MacroTimerState.Expired)));
        Assert.IsTrue(evaluator.Evaluate(new MacroCondition.TimerIs("t-never", MacroTimerState.Stopped)), "a timer with no entry is Stopped");
        Assert.IsFalse(evaluator.Evaluate(new MacroCondition.TimerIs("t-never", MacroTimerState.Running)));
    }

    [TestMethod]
    public void A_clear_override_empties_the_layer_for_occupied_and_shows()
    {
        LayerId slide = BuiltInLayerIds.For(OutputLayerKind.Slide);
        IMacroConditionEvaluator evaluator = With(LiveSessionQuerySnapshot.Empty with
        {
            LayerSlots = new Dictionary<LayerId, LiveLayerSlotQuery>
            {
                [slide] = new() { Layer = slide, PayloadId = "p1", PresentationPath = "P/S", ClearOverride = true },
            },
        });

        Assert.IsFalse(evaluator.Evaluate(new MacroCondition.LayerOccupied(slide.Value)));
        Assert.IsFalse(evaluator.Evaluate(new MacroCondition.LayerShows(null, "P/S")));
    }

    [TestMethod]
    public void VariableCompare_covers_numbers_text_flags_and_none()
    {
        var variables = new MacroVariableStore();
        variables.Apply("n", MacroVariableOperation.Set, MacroValue.Of(5));
        variables.Apply("f", MacroVariableOperation.Set, MacroValue.Of(true));
        IMacroConditionEvaluator evaluator = CreateEvaluator(variables, DateTimeOffset.UnixEpoch);

        bool Cmp(string name, MacroCompareOperator op, MacroValue value) => evaluator.Evaluate(new MacroCondition.VariableCompare(name, op, value));

        Assert.IsTrue(Cmp("n", MacroCompareOperator.GreaterThan, MacroValue.Of(4)));
        Assert.IsTrue(Cmp("n", MacroCompareOperator.LessOrEqual, MacroValue.Of(5)));
        Assert.IsFalse(Cmp("n", MacroCompareOperator.LessThan, MacroValue.Of(5)));
        Assert.IsTrue(Cmp("n", MacroCompareOperator.Equal, MacroValue.Of("5")), "number against text compares as text");
        Assert.IsTrue(Cmp("f", MacroCompareOperator.Equal, MacroValue.Of("TRUE")));
        Assert.IsFalse(Cmp("f", MacroCompareOperator.Equal, MacroValue.Of(1)), "flag against number is false");
        Assert.IsTrue(Cmp("f", MacroCompareOperator.NotEqual, MacroValue.Of(1)));
        Assert.IsTrue(Cmp("missing", MacroCompareOperator.Equal, MacroValue.None), "a missing variable is None");
        Assert.IsFalse(Cmp("missing", MacroCompareOperator.Equal, MacroValue.Of(0)));
        Assert.IsFalse(Cmp("missing", MacroCompareOperator.LessThan, MacroValue.Of(1)));
    }

    [TestMethod]
    public void TimeOfDay_honors_days_and_counts_a_wrapped_range_for_its_start_day()
    {
        var late = new MacroCondition.TimeOfDay(new TimeOnly(22, 0), new TimeOnly(2, 0), [DayOfWeek.Sunday]);
        var whole = new MacroCondition.TimeOfDay(new TimeOnly(8, 0), new TimeOnly(8, 0), [DayOfWeek.Sunday]);

        // 2026-01-04 is a Sunday.
        Assert.IsTrue(AtDay(4, 23, 0).Evaluate(late));
        Assert.IsTrue(AtDay(5, 1, 0).Evaluate(late), "Monday 01:00 counts for the Sunday start");
        Assert.IsFalse(AtDay(4, 1, 0).Evaluate(late), "Sunday 01:00 belongs to Saturday's start");
        Assert.IsFalse(AtDay(5, 23, 0).Evaluate(late));
        Assert.IsTrue(AtDay(4, 15, 0).Evaluate(whole));
        Assert.IsFalse(AtDay(5, 15, 0).Evaluate(whole));
    }

    [TestMethod]
    public async Task WaitUntilAsync_is_true_at_once_and_wakes_on_a_variable_change()
    {
        var variables = new MacroVariableStore();
        var clock = new ManualTimeProvider();
        IMacroConditionEvaluator evaluator = new MacroConditionEvaluator(new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty }, new Handlers.ConfigurableReferenceCatalog(), variables, clock);
        var ready = new MacroCondition.VariableCompare("go", MacroCompareOperator.Equal, MacroValue.Of(true));

        Assert.IsTrue(await evaluator.WaitUntilAsync(new MacroCondition.All([]), TimeSpan.FromMinutes(1), CancellationToken.None));

        Task<bool> wait = evaluator.WaitUntilAsync(ready, TimeSpan.FromMinutes(1), CancellationToken.None);
        Assert.IsFalse(wait.IsCompleted);
        variables.Apply("go", MacroVariableOperation.Set, MacroValue.Of(true));

        Assert.IsTrue(await wait.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [TestMethod]
    public async Task WaitUntilAsync_wakes_on_a_live_session_change()
    {
        LayerId slide = BuiltInLayerIds.For(OutputLayerKind.Slide);
        var live = new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty };
        var clock = new ManualTimeProvider();
        IMacroConditionEvaluator evaluator = new MacroConditionEvaluator(live, new Handlers.ConfigurableReferenceCatalog(), new MacroVariableStore(), clock);

        Task<bool> wait = evaluator.WaitUntilAsync(new MacroCondition.LayerOccupied(slide.Value), TimeSpan.FromMinutes(1), CancellationToken.None);
        live.Current = LiveSessionQuerySnapshot.Empty with
        {
            LayerSlots = new Dictionary<LayerId, LiveLayerSlotQuery> { [slide] = new() { Layer = slide, PayloadId = "p" } },
        };
        live.RaiseChanged(this, new LiveSessionQueryChangedEventArgs { Snapshot = live.Current });

        Assert.IsTrue(await wait.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [TestMethod]
    public async Task WaitUntilAsync_polls_for_state_that_raises_no_event_and_times_out_with_false()
    {
        var live = new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty };
        var clock = new ManualTimeProvider();
        IMacroConditionEvaluator evaluator = new MacroConditionEvaluator(live, new Handlers.ConfigurableReferenceCatalog(), new MacroVariableStore(), clock);
        var expired = new MacroCondition.TimerIs("t", MacroTimerState.Expired);

        Task<bool> polled = evaluator.WaitUntilAsync(expired, TimeSpan.FromMinutes(1), CancellationToken.None);
        await clock.WaitForPendingTimersAsync(2);
        Assert.IsFalse(polled.IsCompleted);
        live.Current = LiveSessionQuerySnapshot.Empty with
        {
            Timers = new Dictionary<string, TimerSnapshot> { ["t"] = new() { Id = "t", Status = GeneratedTimerStatus.Completed } },
        };
        clock.Advance(MacroLimits.ConditionPollInterval);

        Assert.IsTrue(await polled.WaitAsync(TimeSpan.FromSeconds(5)), "the poll sees the change without an event");
        live.Current = LiveSessionQuerySnapshot.Empty;
        Task<bool> never = evaluator.WaitUntilAsync(expired, TimeSpan.FromSeconds(5), CancellationToken.None);
        live.Current = LiveSessionQuerySnapshot.Empty;
        for (int second = 0; second < 5; second++)
        {
            await clock.WaitForPendingTimersAsync(2);
            clock.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.IsFalse(await never.WaitAsync(TimeSpan.FromSeconds(5)));
    }


    [TestMethod]
    public async Task WaitUntilAsync_ends_with_OperationCanceledException_when_cancelled()
    {
        var clock = new ManualTimeProvider();
        IMacroConditionEvaluator evaluator = new MacroConditionEvaluator(new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty }, new Handlers.ConfigurableReferenceCatalog(), new MacroVariableStore(), clock);
        using var cts = new CancellationTokenSource();

        Task<bool> wait = evaluator.WaitUntilAsync(new MacroCondition.Not(new MacroCondition.All([])), TimeSpan.FromHours(1), cts.Token);
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await wait.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [TestMethod]
    public async Task WaitUntilAsync_removes_both_Changed_handlers_on_true_timeout_and_cancel()
    {
        var live = new CountingLive();
        var store = new CountingStore();
        var clock = new ManualTimeProvider();
        IMacroConditionEvaluator evaluator = new MacroConditionEvaluator(live, new Handlers.ConfigurableReferenceCatalog(), store, clock);
        var never = new MacroCondition.Not(new MacroCondition.All([]));

        Assert.IsTrue(await evaluator.WaitUntilAsync(new MacroCondition.All([]), TimeSpan.FromMinutes(1), CancellationToken.None));
        Assert.AreEqual(0, live.Subscribers + store.Subscribers, "true at once");

        Task<bool> becomes = evaluator.WaitUntilAsync(new MacroCondition.VariableCompare("go", MacroCompareOperator.Equal, MacroValue.Of(true)), TimeSpan.FromMinutes(1), CancellationToken.None);
        await clock.WaitForPendingTimersAsync(2);
        Assert.AreEqual(1, live.Subscribers);
        Assert.AreEqual(1, store.Subscribers);
        store.Apply("go", MacroVariableOperation.Set, MacroValue.Of(true));
        Assert.IsTrue(await becomes.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.AreEqual(0, live.Subscribers + store.Subscribers, "true after a change");

        Task<bool> timeout = evaluator.WaitUntilAsync(never, TimeSpan.FromSeconds(2), CancellationToken.None);
        for (int second = 0; second < 2; second++)
        {
            await clock.WaitForPendingTimersAsync(2);
            clock.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.IsFalse(await timeout.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.AreEqual(0, live.Subscribers + store.Subscribers, "timeout");

        using var cts = new CancellationTokenSource();
        Task<bool> cancelled = evaluator.WaitUntilAsync(never, TimeSpan.FromHours(1), cts.Token);
        await clock.WaitForPendingTimersAsync(2);
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await cancelled.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.AreEqual(0, live.Subscribers + store.Subscribers, "cancel");
        Assert.AreEqual(0, clock.PendingTimers, "every timer is released");
    }

    [TestMethod]
    public void A_throwing_store_or_live_service_gives_false_and_never_throws()
    {
        var failingStore = new CountingStore { Fail = true };
        var okLive = new CountingLive();
        var failingLive = new CountingLive { Fail = true };
        var references = new Handlers.ConfigurableReferenceCatalog();

        Assert.IsFalse(new MacroConditionEvaluator(okLive, references, failingStore, new FixedClock(DateTimeOffset.UnixEpoch))
            .Evaluate(new MacroCondition.VariableCompare("x", MacroCompareOperator.Equal, MacroValue.None)));
        Assert.IsFalse(new MacroConditionEvaluator(failingLive, references, new MacroVariableStore(), new FixedClock(DateTimeOffset.UnixEpoch))
            .Evaluate(new MacroCondition.All([])));
    }

    private sealed class CountingLive : ILiveSessionQueryService
    {
        private EventHandler<LiveSessionQueryChangedEventArgs>? _changed;

        public int Subscribers => _changed?.GetInvocationList().Length ?? 0;

        public bool Fail { get; init; }

        public LiveSessionQuerySnapshot Current => Fail ? throw new InvalidOperationException("live failed") : LiveSessionQuerySnapshot.Empty;

        public event EventHandler<LiveSessionQueryChangedEventArgs>? Changed
        {
            add => _changed += value;
            remove => _changed -= value;
        }
    }

    /// <summary>A real store behind a subscriber count, with an optional failure on read.</summary>
    private sealed class CountingStore : IMacroVariableStore
    {
        private readonly MacroVariableStore _inner = new();
        private EventHandler<string>? _changed;

        public int Subscribers => _changed?.GetInvocationList().Length ?? 0;

        public bool Fail { get; init; }

        public event EventHandler<string>? Changed
        {
            add { _changed += value; _inner.Changed += value; }
            remove { _changed -= value; _inner.Changed -= value; }
        }

        public MacroValue Get(string name) => Fail ? throw new InvalidOperationException("store failed") : _inner.Get(name);

        public IReadOnlyDictionary<string, MacroValue> Snapshot() => _inner.Snapshot();

        public void Apply(string name, MacroVariableOperation operation, MacroValue value) => _inner.Apply(name, operation, value);

        public string Expand(string template) => _inner.Expand(template);
    }

    private static IMacroConditionEvaluator AtDay(int day, int hour, int minute) =>
        CreateEvaluator(new MacroVariableStore(), new DateTimeOffset(2026, 1, day, hour, minute, 0, TimeSpan.Zero));

    private static IMacroConditionEvaluator With(LiveSessionQuerySnapshot snapshot) =>
        new MacroConditionEvaluator(
            new FakeLiveSessionQueryService { Current = snapshot },
            new Handlers.ConfigurableReferenceCatalog { Missing = { "custom-nowhere", "no-such-look", "no-such-timer" } },
            new MacroVariableStore(),
            new FixedClock(DateTimeOffset.UnixEpoch));

    private static IMacroConditionEvaluator At(int hour, int minute) =>
        CreateEvaluator(new MacroVariableStore(), new DateTimeOffset(2026, 1, 4, hour, minute, 0, TimeSpan.Zero));

    private static IMacroConditionEvaluator CreateEvaluator(IMacroVariableStore variables, DateTimeOffset now)
    {
        return new MacroConditionEvaluator(
            new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty },
            new Handlers.ConfigurableReferenceCatalog { Missing = { "custom-nowhere", "no-such-look", "no-such-timer" } },
            variables,
            new FixedClock(now));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
