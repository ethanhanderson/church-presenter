using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Pipeline;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>The state source of the trigger service: <c>Capture</c> and the <c>Changed</c> signals (C806, I168).</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroTriggerStateSourceTests
{
    [TestMethod]
    public void Capture_reads_layers_content_look_timers_variables_and_the_local_clock()
    {
        var clock = new ManualTimeProvider();
        var store = new MacroVariableStore();
        store.Apply("song", MacroVariableOperation.Set, MacroValue.Of("a"));
        var live = new FakeLiveSessionQueryService
        {
            Current = new LiveSessionQuerySnapshot
            {
                ActiveLookId = "look1",
                LayerSlots = new Dictionary<LayerId, LiveLayerSlotQuery>
                {
                    [new LayerId("slide")] = new() { PayloadId = "p1", PresentationPath = "Presentations/Song/slides.json", SlideId = "s1" },
                    [new LayerId("props")] = new() { PayloadId = "p2", ClearOverride = true },
                    [new LayerId("messages")] = new() { PayloadId = null },
                    [new LayerId("media")] = new() { PayloadId = "p3", PresentationPath = "Presentations/Song/slides.json", SlideId = null },
                },
                Timers = new Dictionary<string, TimerSnapshot>(StringComparer.OrdinalIgnoreCase)
                {
                    ["done"] = new() { Id = "done", Status = GeneratedTimerStatus.Completed },
                    ["over"] = new() { Id = "over", Status = GeneratedTimerStatus.Overrun },
                    ["running"] = new() { Id = "running", Status = GeneratedTimerStatus.Running },
                    ["stopped"] = new() { Id = "stopped", Status = GeneratedTimerStatus.Stopped },
                },
            },
        };
        using var source = new MacroTriggerStateSource(live, store, clock);

        MacroTriggerState state = source.Capture();

        CollectionAssert.AreEquivalent(new[] { "slide", "media" }, state.OccupiedLayerIds.ToArray(), "a payload and no clear override");
        KeyValuePair<string, (string PresentationPath, string SlideId)> content = Assert.ContainsSingle(state.LiveContentByLayer);
        Assert.AreEqual("slide", content.Key, "only a slot with a path and a slide id");
        Assert.AreEqual(("Presentations/Song/slides.json", "s1"), content.Value);
        Assert.AreEqual("look1", state.ActiveLookId);
        CollectionAssert.AreEquivalent(new[] { "done", "over" }, state.ExpiredTimerIds.ToArray());
        Assert.AreEqual(MacroValue.Of("a"), state.Variables["song"]);
        Assert.AreEqual(clock.GetLocalNow(), state.LocalTime);
    }

    [TestMethod]
    public void Capture_never_throws_when_the_live_query_fails()
    {
        var live = new ThrowingLiveQuery();
        using var source = new MacroTriggerStateSource(live, new MacroVariableStore(), new ManualTimeProvider());

        MacroTriggerState state = source.Capture();

        Assert.IsFalse(state.IsReadable, "a failed read is marked, so the service never diffs it");
        Assert.IsEmpty(state.OccupiedLayerIds);
    }

    [TestMethod]
    public void Changed_is_raised_for_a_live_session_change_and_a_variable_change()
    {
        var live = new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty };
        var store = new MacroVariableStore();
        using var source = new MacroTriggerStateSource(live, store, new ManualTimeProvider());
        int raised = 0;
        source.Changed += (_, _) => Interlocked.Increment(ref raised);

        live.RaiseChanged(this, new LiveSessionQueryChangedEventArgs());
        store.Apply("x", MacroVariableOperation.Set, MacroValue.Of(1));
        store.Apply("x", MacroVariableOperation.Set, MacroValue.Of(1));

        Assert.AreEqual(2, raised, "the repeated value is no change, so the store raises no event");
    }

    [TestMethod]
    public async Task Changed_is_raised_on_every_clock_tick()
    {
        var clock = new ManualTimeProvider();
        using var source = new MacroTriggerStateSource(new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty }, new MacroVariableStore(), clock);
        int raised = 0;
        source.Changed += (_, _) => Interlocked.Increment(ref raised);
        await clock.WaitForPendingTimersAsync(1);

        clock.Advance(MacroLimits.TriggerClockTick);
        await clock.WaitForPendingTimersAsync(1);
        clock.Advance(MacroLimits.TriggerClockTick);

        Assert.AreEqual(2, raised, "one tick per TriggerClockTick, the next tick armed by the last");
    }

    [TestMethod]
    public async Task Removing_the_last_handler_releases_the_timer_and_the_subscriptions()
    {
        var clock = new ManualTimeProvider();
        var live = new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty };
        var store = new MacroVariableStore();
        using var source = new MacroTriggerStateSource(live, store, clock);
        int raised = 0;
        EventHandler handler = (_, _) => Interlocked.Increment(ref raised);
        source.Changed += handler;
        await clock.WaitForPendingTimersAsync(1);

        source.Changed -= handler;
        live.RaiseChanged(this, new LiveSessionQueryChangedEventArgs());
        store.Apply("x", MacroVariableOperation.Set, MacroValue.Of(1));
        clock.Advance(MacroLimits.TriggerClockTick);

        Assert.AreEqual(0, raised);
        Assert.AreEqual(0, clock.PendingTimers, "no tick timer without a handler");
    }

    [TestMethod]
    public async Task Dispose_releases_the_timer_and_a_later_handler_attaches_nothing()
    {
        var clock = new ManualTimeProvider();
        var live = new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty };
        var source = new MacroTriggerStateSource(live, new MacroVariableStore(), clock);
        int raised = 0;
        source.Changed += (_, _) => Interlocked.Increment(ref raised);
        await clock.WaitForPendingTimersAsync(1);

        source.Dispose();
        source.Changed += (_, _) => Interlocked.Increment(ref raised);
        live.RaiseChanged(this, new LiveSessionQueryChangedEventArgs());

        Assert.AreEqual(0, raised);
        Assert.AreEqual(0, clock.PendingTimers);
    }

    private sealed class ThrowingLiveQuery : ILiveSessionQueryService
    {
        public event EventHandler<LiveSessionQueryChangedEventArgs>? Changed { add { } remove { } }

        public LiveSessionQuerySnapshot Current => throw new InvalidOperationException("query failed");
    }
}
