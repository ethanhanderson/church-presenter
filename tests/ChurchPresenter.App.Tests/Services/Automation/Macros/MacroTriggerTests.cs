using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Services.Pipeline;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>Macro event trigger contract (<c>Detect</c> and the fire log). Enforces I168.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroTriggerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 4, 10, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void I168_a_trigger_fires_once_per_edge_and_not_within_its_min_interval()
    {
        var trigger = new MacroEventTrigger.LayerBecameEmpty("slide") { MinInterval = TimeSpan.FromSeconds(1) };
        MacroDefinition macro = new() { Id = "m", EventTriggers = [trigger] };
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(macro));
        MacroTriggerState occupied = State(occupied: ["slide"]);
        MacroTriggerState empty = State(occupied: []);

        Assert.AreEqual("m", Assert.ContainsSingle(service.Detect(occupied, empty, T0)).MacroId, "the edge fires once");
        Assert.IsEmpty(service.Detect(empty, empty, T0.AddSeconds(10)), "a level does not fire");
        Assert.IsEmpty(service.Detect(occupied, empty, T0.AddMilliseconds(200)), "a second edge inside MinInterval is left out");
        Assert.ContainsSingle(service.Detect(occupied, empty, T0.AddSeconds(2)));
    }

    [TestMethod]
    public void I168_a_MinInterval_below_the_floor_acts_as_the_floor()
    {
        var trigger = new MacroEventTrigger.LayerBecameEmpty("slide") { MinInterval = TimeSpan.FromMilliseconds(100) };
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [trigger] }));
        MacroTriggerState occupied = State(occupied: ["slide"]);
        MacroTriggerState empty = State(occupied: []);

        Assert.ContainsSingle(service.Detect(occupied, empty, T0));
        Assert.IsEmpty(service.Detect(occupied, empty, T0.AddMilliseconds(300)), "300 ms is inside the 500 ms floor");
        Assert.ContainsSingle(service.Detect(occupied, empty, T0.AddMilliseconds(500)));
    }

    [TestMethod]
    public void I168_a_level_does_not_use_up_the_interval()
    {
        var trigger = new MacroEventTrigger.LayerBecameEmpty("slide") { MinInterval = TimeSpan.FromHours(1) };
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [trigger] }));
        MacroTriggerState empty = State(occupied: []);

        Assert.IsEmpty(service.Detect(empty, empty, T0));
        Assert.ContainsSingle(service.Detect(State(occupied: ["slide"]), empty, T0.AddMilliseconds(1)), "the first real edge still fires");
    }

    [TestMethod]
    public void The_opposite_edge_fires_the_occupied_trigger_only()
    {
        MacroDefinition macro = new()
        {
            Id = "m",
            EventTriggers = [new MacroEventTrigger.LayerBecameEmpty("slide"), new MacroEventTrigger.LayerBecameOccupied("slide")],
        };
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(macro));

        var fired = service.Detect(State(occupied: []), State(occupied: ["slide"]), T0);

        Assert.IsInstanceOfType<MacroEventTrigger.LayerBecameOccupied>(Assert.ContainsSingle(fired).Trigger);
    }

    [TestMethod]
    public void A_layer_trigger_ignores_other_layers_and_the_case_of_the_id()
    {
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.LayerBecameOccupied("Slide")] }));

        Assert.IsEmpty(service.Detect(State(occupied: []), State(occupied: ["props"]), T0), "another layer");
        Assert.ContainsSingle(service.Detect(State(occupied: []), State(occupied: ["slide"]), T0.AddSeconds(1)));
    }

    [TestMethod]
    public void TimerEnded_fires_when_the_timer_enters_the_expired_set_and_not_while_it_stays_there()
    {
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.TimerEnded("t1")] }));
        MacroTriggerState running = State([]);
        MacroTriggerState expired = State([]) with { ExpiredTimerIds = new HashSet<string> { "t1" } };

        Assert.IsEmpty(service.Detect(running, State([]) with { ExpiredTimerIds = new HashSet<string> { "t2" } }, T0), "another timer");
        Assert.ContainsSingle(service.Detect(running, expired, T0.AddSeconds(1)));
        Assert.IsEmpty(service.Detect(expired, expired, T0.AddSeconds(10)), "a timer that stays expired is a level");
        Assert.IsEmpty(service.Detect(expired, running, T0.AddSeconds(20)), "a reset is not an end");
    }

    [TestMethod]
    public void LookActivated_fires_when_the_active_look_becomes_the_named_one()
    {
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.LookActivated("look")] }));

        Assert.IsEmpty(service.Detect(State([]), State([]) with { ActiveLookId = "other" }, T0));
        Assert.ContainsSingle(service.Detect(State([]) with { ActiveLookId = "other" }, State([]) with { ActiveLookId = "LOOK" }, T0.AddSeconds(1)));
        Assert.IsEmpty(service.Detect(State([]) with { ActiveLookId = "look" }, State([]) with { ActiveLookId = "look" }, T0.AddSeconds(5)), "the look stays active");
    }

    [TestMethod]
    public void PresentationWentLive_fires_when_the_live_pair_changes_to_a_match_and_not_for_a_retake()
    {
        var trigger = new MacroEventTrigger.PresentationWentLive("Presentations/Song/slides.json", "slide", "s2");
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [trigger] }));
        MacroTriggerState nothing = State([]);
        MacroTriggerState one = Live("slide", "Presentations\\Song\\slides.json", "s1");
        MacroTriggerState two = Live("slide", "Presentations/Song/slides.json", "s2");

        Assert.IsEmpty(service.Detect(nothing, one, T0), "another slide of the presentation");
        Assert.ContainsSingle(service.Detect(one, two, T0.AddSeconds(1)));
        Assert.IsEmpty(service.Detect(two, two, T0.AddSeconds(5)), "retaking the live slide is not an edge");
        Assert.IsEmpty(service.Detect(one, Live("props", "Presentations/Song/slides.json", "s2"), T0.AddSeconds(10)), "another layer");
    }

    [TestMethod]
    public void PresentationWentLive_without_a_layer_or_slide_matches_any_slide_of_the_presentation()
    {
        var trigger = new MacroEventTrigger.PresentationWentLive("Presentations/Song/slides.json");
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [trigger] }));
        MacroTriggerState one = Live("slide", "Presentations/Song/slides.json", "s1");
        MacroTriggerState two = Live("slide", "Presentations/Song/slides.json", "s2");

        Assert.ContainsSingle(service.Detect(State([]), one, T0));
        Assert.ContainsSingle(service.Detect(one, two, T0.AddSeconds(1)), "a new slide of the same presentation is a new live pair");
        Assert.IsEmpty(service.Detect(State([]), Live("slide", "Presentations/Other/slides.json", "s1"), T0.AddSeconds(5)));
    }

    [TestMethod]
    public void VariableChanged_fires_on_a_value_change_only()
    {
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.VariableChanged("Song")] }));
        MacroTriggerState a = Variables(("song", MacroValue.Of("a")));
        MacroTriggerState b = Variables(("song", MacroValue.Of("b")));

        Assert.IsEmpty(service.Detect(a, Variables(("song", MacroValue.Of("a"))), T0), "same value");
        Assert.ContainsSingle(service.Detect(a, Variables(("other", MacroValue.Of("b"))), T0.AddSeconds(1)), "the watched variable is gone: it changed to None");
        Assert.ContainsSingle(service.Detect(a, b, T0.AddSeconds(2)));
        Assert.ContainsSingle(service.Detect(State([]), a, T0.AddSeconds(4)), "a variable that appears changed from None");
    }

    [TestMethod]
    public void I165_VariableChanged_When_reads_the_new_variables_only()
    {
        var when = new MacroCondition.VariableCompare("song", MacroCompareOperator.Equal, MacroValue.Of("end"));
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.VariableChanged("song", when)] }));
        MacroTriggerState before = State([]) with { Variables = new Dictionary<string, MacroValue> { ["song"] = MacroValue.Of("end") } };
        MacroTriggerState middle = State([]) with { Variables = new Dictionary<string, MacroValue> { ["song"] = MacroValue.Of("verse") } };

        Assert.IsEmpty(service.Detect(before, middle, T0), "the value changed, but When is false for the new value");
        Assert.ContainsSingle(service.Detect(middle, before, T0.AddSeconds(5)));
    }

    [TestMethod]
    public void VariableChanged_When_supports_All_Any_and_Not_over_the_new_variables()
    {
        MacroCondition when = new MacroCondition.All([
            new MacroCondition.VariableCompare("n", MacroCompareOperator.GreaterThan, MacroValue.Of(2)),
            new MacroCondition.Not(new MacroCondition.VariableCompare("mode", MacroCompareOperator.Equal, MacroValue.Of("off"))),
        ]);
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.VariableChanged("n", when)] }));
        MacroTriggerState start = Variables(("n", MacroValue.Of(1)), ("mode", MacroValue.Of("on")));

        Assert.IsEmpty(service.Detect(start, Variables(("n", MacroValue.Of(2)), ("mode", MacroValue.Of("on"))), T0), "2 is not above 2");
        Assert.IsEmpty(service.Detect(start, Variables(("n", MacroValue.Of(5)), ("mode", MacroValue.Of("off"))), T0.AddSeconds(1)), "Not fails");
        Assert.ContainsSingle(service.Detect(start, Variables(("n", MacroValue.Of(5)), ("mode", MacroValue.Of("on"))), T0.AddSeconds(2)));
    }

    [TestMethod]
    public void AtTime_fires_at_the_minute_once_and_only_on_a_listed_day()
    {
        // 2026-01-04 is a Sunday.
        DateTimeOffset before = new(2026, 1, 4, 9, 59, 59, 500, TimeSpan.Zero);
        DateTimeOffset at = new(2026, 1, 4, 10, 0, 0, TimeSpan.Zero);
        IMacroTriggerService everyDay = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.AtTime(new TimeOnly(10, 0))] }));
        IMacroTriggerService mondays = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.AtTime(new TimeOnly(10, 0), [DayOfWeek.Monday])] }));
        IMacroTriggerService sundays = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.AtTime(new TimeOnly(10, 0), [DayOfWeek.Sunday])] }));

        Assert.ContainsSingle(everyDay.Detect(AtClock(before), AtClock(at), at));
        Assert.IsEmpty(everyDay.Detect(AtClock(at), AtClock(at.AddSeconds(1)), at.AddSeconds(1)), "the crossing is over");
        Assert.IsEmpty(mondays.Detect(AtClock(before), AtClock(at), at), "Sunday is not listed");
        Assert.ContainsSingle(sundays.Detect(AtClock(before), AtClock(at), at));
    }

    [TestMethod]
    public void AtTime_fires_after_a_short_stall_and_not_after_a_sleep_beyond_the_grace()
    {
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.AtTime(new TimeOnly(10, 0))] }));
        DateTimeOffset before = new(2026, 1, 4, 9, 50, 0, TimeSpan.Zero);

        DateTimeOffset withinGrace = new(2026, 1, 4, 10, 0, 30, TimeSpan.Zero);
        Assert.ContainsSingle(service.Detect(AtClock(before), AtClock(withinGrace), withinGrace), "30 s late is inside the grace");

        IMacroTriggerService fresh = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.AtTime(new TimeOnly(10, 0))] }));
        DateTimeOffset afterSleep = new(2026, 1, 4, 10, 30, 0, TimeSpan.Zero);
        Assert.IsEmpty(fresh.Detect(AtClock(before), AtClock(afterSleep), afterSleep), "30 min late is a missed time (no catch-up)");
    }

    [TestMethod]
    public void AtTime_fires_across_midnight_once_and_not_after_the_grace()
    {
        var trigger = new MacroEventTrigger.AtTime(new TimeOnly(0, 0));
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [trigger] }));
        DateTimeOffset beforeMidnight = new(2026, 1, 4, 23, 59, 59, TimeSpan.Zero);

        Assert.ContainsSingle(service.Detect(State([]) with { LocalTime = beforeMidnight }, State([]) with { LocalTime = beforeMidnight.AddSeconds(2) }, beforeMidnight.AddSeconds(2)));
        DateTimeOffset longAfter = beforeMidnight.AddDays(1).AddMinutes(10);
        Assert.IsEmpty(service.Detect(State([]) with { LocalTime = beforeMidnight.AddDays(1) }, State([]) with { LocalTime = longAfter }, longAfter), "an occurrence older than AtTimeGrace is skipped");
    }

    [TestMethod]
    public void AtTime_does_not_refire_after_a_backward_clock_jump_inside_the_interval()
    {
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.AtTime(new TimeOnly(10, 0))] }));
        DateTimeOffset before = new(2026, 1, 4, 9, 59, 59, TimeSpan.Zero);
        DateTimeOffset at = new(2026, 1, 4, 10, 0, 0, TimeSpan.Zero);

        Assert.ContainsSingle(service.Detect(AtClock(before), AtClock(at), at));
        Assert.IsEmpty(service.Detect(AtClock(before), AtClock(at), at.AddSeconds(-30)), "the instant is before the last fire: no refire");
    }

    [TestMethod]
    public void AtTime_fires_once_on_a_daylight_saving_fall_back_day_when_the_wall_clock_passes_the_time_twice()
    {
        TimeZoneInfo zone = FindNewYork();
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.AtTime(new TimeOnly(1, 30))] }));
        // 2026-11-01: 02:00 EDT falls back to 01:00 EST, so 01:30 happens at 05:30Z and again at 06:30Z.
        DateTimeOffset firstPass = new(2026, 11, 1, 5, 30, 0, TimeSpan.Zero);
        DateTimeOffset secondPass = firstPass.AddHours(1);

        Assert.ContainsSingle(service.Detect(Local(firstPass.AddSeconds(-1), zone), Local(firstPass, zone), firstPass));
        Assert.IsEmpty(service.Detect(Local(secondPass.AddSeconds(-1), zone), Local(secondPass, zone), secondPass), "the repeated hour does not fire twice");
        DateTimeOffset nextDay = firstPass.AddDays(1).AddHours(1);
        Assert.ContainsSingle(service.Detect(Local(nextDay.AddSeconds(-1), zone), Local(nextDay, zone), nextDay), "the next day is a new occurrence");
    }

    [TestMethod]
    public void I168_a_removed_macro_leaves_the_fire_log_and_a_reloaded_one_keeps_its_interval()
    {
        var trigger = new MacroEventTrigger.LayerBecameEmpty("slide") { MinInterval = TimeSpan.FromHours(1) };
        MacroCatalog with(long version) => MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [trigger] }) with { Version = version };
        var library = new SwappableLibrary(with(1));
        IMacroTriggerService service = CreateService(library);
        MacroTriggerState occupied = State(occupied: ["slide"]);
        MacroTriggerState empty = State(occupied: []);

        Assert.ContainsSingle(service.Detect(occupied, empty, T0));
        library.Current = with(2);
        Assert.IsEmpty(service.Detect(occupied, empty, T0.AddSeconds(1)), "a reload keeps the interval");
        library.Current = MacroTestRig.Catalog() with { Version = 3 };
        Assert.IsEmpty(service.Detect(occupied, empty, T0.AddSeconds(2)));
        library.Current = with(4);

        Assert.ContainsSingle(service.Detect(occupied, empty, T0.AddSeconds(3)), "the macro left the catalog, so its key was pruned");
    }

    [TestMethod]
    public void A_state_that_could_not_be_read_fires_nothing_on_either_side()
    {
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [new MacroEventTrigger.LayerBecameEmpty("slide")] }));
        MacroTriggerState occupied = State(occupied: ["slide"]);
        MacroTriggerState empty = State(occupied: []);

        Assert.IsEmpty(service.Detect(occupied, empty with { IsReadable = false }, T0));
        Assert.IsEmpty(service.Detect(occupied with { IsReadable = false }, empty, T0.AddSeconds(1)));
        Assert.ContainsSingle(service.Detect(occupied, empty, T0.AddSeconds(2)));
    }

    [TestMethod]
    public void I168_the_fire_log_survives_a_catalog_change_and_a_trigger_keeps_its_own_index()
    {
        var first = new MacroEventTrigger.LayerBecameEmpty("slide") { MinInterval = TimeSpan.FromHours(1) };
        var second = new MacroEventTrigger.LayerBecameEmpty("slide") { MinInterval = TimeSpan.FromMilliseconds(500) };
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(new MacroDefinition { Id = "m", EventTriggers = [first, second] }));
        MacroTriggerState occupied = State(occupied: ["slide"]);
        MacroTriggerState empty = State(occupied: []);

        Assert.HasCount(2, service.Detect(occupied, empty, T0));
        var later = service.Detect(occupied, empty, T0.AddSeconds(1));
        Assert.AreSame(second, Assert.ContainsSingle(later).Trigger, "only the short interval is over");
    }

    [TestMethod]
    public void Detect_walks_macros_in_catalog_order_and_triggers_in_stored_order()
    {
        MacroDefinition b = new() { Id = "b", Name = "Bravo", EventTriggers = [new MacroEventTrigger.LayerBecameEmpty("slide")] };
        MacroDefinition a = new() { Id = "a", Name = "Alpha", EventTriggers = [new MacroEventTrigger.LayerBecameEmpty("slide"), new MacroEventTrigger.LayerBecameEmpty("Slide")] };
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(b, a));

        var fired = service.Detect(State(occupied: ["slide"]), State(occupied: []), T0);

        CollectionAssert.AreEqual(new[] { "a", "a", "b" }, fired.Select(f => f.MacroId).ToArray());
    }

    [TestMethod]
    public void An_unreadable_macro_never_fires()
    {
        MacroCatalog catalog = MacroTestRig.Catalog(new MacroDefinition { Id = "ok", EventTriggers = [new MacroEventTrigger.LookActivated("look")] }) with
        {
            Unreadable = [new UnreadableMacro("bad", """{"id":"bad","schemaVersion":3}""", "schemaVersion 3 is newer than this build")],
        };
        IMacroTriggerService service = CreateService(catalog);

        var fired = service.Detect(State([]), State([]) with { ActiveLookId = "look" }, T0);

        Assert.AreEqual("ok", Assert.ContainsSingle(fired).MacroId);
    }

    [TestMethod]
    public void Detect_never_throws_and_one_broken_macro_does_not_hide_the_others()
    {
        MacroDefinition broken = new() { Id = "a", Name = "Alpha", EventTriggers = null! };
        MacroDefinition fine = new() { Id = "b", Name = "Bravo", EventTriggers = [new MacroEventTrigger.LookActivated("look")] };
        IMacroTriggerService service = CreateService(MacroTestRig.Catalog(broken, fine));

        var fired = service.Detect(State([]), State([]) with { ActiveLookId = "look" }, T0);

        Assert.AreEqual("b", Assert.ContainsSingle(fired).MacroId);
    }

    [TestMethod]
    [DataRow(0, 500, DisplayName = "I168 zero clamps to the floor")]
    [DataRow(-100, 500, DisplayName = "I168 negative clamps to the floor")]
    [DataRow(200, 500, DisplayName = "I168 below the floor clamps up")]
    [DataRow(500, 500, DisplayName = "I168 the floor is kept")]
    [DataRow(2000, 2000, DisplayName = "I168 above the floor is kept")]
    public void I168_the_interval_is_clamped_up_to_the_floor(int storedMs, int expectedMs) =>
        Assert.AreEqual(TimeSpan.FromMilliseconds(expectedMs), MacroTriggerFireLog.ClampInterval(TimeSpan.FromMilliseconds(storedMs)));

    [TestMethod]
    public void I168_the_fire_log_keys_by_macro_and_trigger_index_and_ignores_id_case()
    {
        var log = new MacroTriggerFireLog();
        TimeSpan interval = TimeSpan.FromSeconds(1);

        Assert.IsTrue(log.TryFire(new MacroTriggerKey("m", 0), interval, T0));
        Assert.IsFalse(log.TryFire(new MacroTriggerKey("M", 0), interval, T0.AddMilliseconds(500)), "same key, other case, inside the interval");
        Assert.IsTrue(log.TryFire(new MacroTriggerKey("m", 1), interval, T0.AddMilliseconds(500)), "another trigger index has its own time");
        Assert.IsFalse(log.TryFire(new MacroTriggerKey("m", 0), interval, T0.AddSeconds(-30)), "a backward clock jump does not refire");
        Assert.IsTrue(log.TryFire(new MacroTriggerKey("m", 0), interval, T0.AddSeconds(1)));
    }

    [TestMethod]
    public void I168_a_refused_fire_changes_nothing()
    {
        var log = new MacroTriggerFireLog();
        TimeSpan interval = TimeSpan.FromSeconds(1);
        var key = new MacroTriggerKey("m", 0);

        Assert.IsTrue(log.TryFire(key, interval, T0));
        Assert.IsFalse(log.TryFire(key, interval, T0.AddMilliseconds(900)));
        Assert.IsTrue(log.TryFire(key, interval, T0.AddMilliseconds(1000)), "the interval counts from the last fire, not from the refused try");
    }

    private static MacroTriggerState State(string[] occupied) => new(
        new HashSet<string>(occupied),
        new Dictionary<string, (string PresentationPath, string SlideId)>(),
        string.Empty,
        new HashSet<string>(),
        new Dictionary<string, MacroValue>(),
        T0);

    private static TimeZoneInfo FindNewYork()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
        }
    }

    private static MacroTriggerState Local(DateTimeOffset utc, TimeZoneInfo zone) => State([]) with { LocalTime = TimeZoneInfo.ConvertTime(utc, zone) };

    private static MacroTriggerState AtClock(DateTimeOffset local) => State([]) with { LocalTime = local };

    private static MacroTriggerState Live(string layer, string path, string slide) =>
        State([]) with { LiveContentByLayer = new Dictionary<string, (string PresentationPath, string SlideId)> { [layer] = (path, slide) } };

    private static MacroTriggerState Variables(params (string Name, MacroValue Value)[] values) =>
        State([]) with { Variables = values.ToDictionary(v => v.Name, v => v.Value) };

    private static IMacroTriggerService CreateService(MacroCatalog catalog) => CreateService(new FakeMacroLibrary(catalog));

    private static IMacroTriggerService CreateService(IMacroLibraryService library)
    {
        var registry = new MacroActionHandlerRegistry([]);
        var engine = new MacroAutomationService(library, new MacroValidator(registry, new FakeMacroReferenceCatalog()), registry, new LooseFakeCueDispatcher(), TimeProvider.System, new FakeDeferredEffects());
        return new MacroTriggerService(
            library,
            engine,
            new FakeLiveSessionQueryService { Current = LiveSessionQuerySnapshot.Empty },
            new FakeShowTimerService(),
            new MacroVariableStore(),
            TimeProvider.System);
    }

    private sealed class SwappableLibrary(MacroCatalog initial) : IMacroLibraryService
    {
        public MacroCatalog Current { get; set; } = initial;

        public event EventHandler<MacroCatalog>? Changed { add { } remove { } }

        public Task<MacroCatalog> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);

        public Task<MacroLibraryResult> SaveMacroAsync(MacroDefinition macro, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MacroLibraryResult> DeleteMacroAsync(string macroId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MacroLibraryResult> DuplicateMacroAsync(string macroId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MacroLibraryResult> SaveCollectionAsync(MacroCollection collection, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MacroLibraryResult> DeleteCollectionAsync(string collectionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task ExportAsync(IReadOnlyList<string> macroIds, Stream destination, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<MacroLibraryResult> ImportAsync(Stream source, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
