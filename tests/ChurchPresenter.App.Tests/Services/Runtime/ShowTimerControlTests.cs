using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Runtime;

namespace ChurchPresenter.App.Tests.Services.Runtime;

/// <summary>The timer override and correlation port (C807, I166).</summary>
[TestClass]
public sealed class ShowTimerControlTests
{
    private static readonly LiveCommandSource MacroSource = new() { Kind = LiveCommandSourceKind.Macro, Id = "m", Actor = "trigger:Remote" };

    private readonly FakeShowTimerService _timers = new()
    {
        GetTimersAsyncHandler = _ => Task.FromResult<IReadOnlyList<ShowTimerDefinition>>(
        [
            new ShowTimerDefinition { Id = "t1", Name = "Welcome", Kind = "countdown", DurationSeconds = 120, AllowsOverrun = false },
            new ShowTimerDefinition { Id = "t2", Name = "Start", Kind = "countdownToTime", TargetTime = "11:00" },
            new ShowTimerDefinition { Id = "t3", Name = "Broken", Kind = "countdownToTime" },
        ]),
    };

    private readonly LooseFakeCueDispatcher _dispatcher = new()
    {
        DispatchAsyncHandler = (_, _) => Task.FromResult(new DispatchReceipt { Succeeded = true }),
    };

    private IShowTimerControl Control(string localNow = "2026-03-01T10:00:00") =>
        new ShowTimerControl(_timers, _dispatcher, new FixedClock(DateTime.Parse(localNow, System.Globalization.CultureInfo.InvariantCulture)));

    private static ShowTimerControlRequest Request(string id, ShowTimerVerb verb, ShowTimerOverride? over = null) =>
        new(id, verb, MacroSource, "run-1", over);

    private TimerSnapshot OnlySnapshot()
    {
        Assert.HasCount(1, _dispatcher.DispatchAsyncCalls);
        return _dispatcher.DispatchAsyncCalls[0].Command.Timer!;
    }

    [TestMethod]
    [DataRow(ShowTimerVerb.Start, "countdown", 60, DisplayName = "an override with Start is refused")]
    [DataRow(ShowTimerVerb.Reset, "lap", 60, DisplayName = "an unknown kind is refused")]
    [DataRow(ShowTimerVerb.Reset, "countdown", -1, DisplayName = "a negative duration is refused")]
    [DataRow(ShowTimerVerb.ResetAndStart, "countdownToTime", 0, DisplayName = "countdownToTime without a target time is refused")]
    public async Task A_bad_override_is_InvalidOverride_and_changes_nothing(ShowTimerVerb verb, string kind, int seconds)
    {
        var timers = new FakeShowTimerService();
        IShowTimerControl control = new ShowTimerControl(timers, new LooseFakeCueDispatcher());

        ShowTimerControlResult result = await control.ApplyAsync(Request("t1", verb, new ShowTimerOverride(kind, seconds)));

        Assert.AreEqual(ShowTimerControlError.InvalidOverride, result.Error);
        Assert.IsEmpty(timers.Invocations.Where(name => name is not ("GetTimersAsync" or "CurrentTimer")), "the override is checked before the timer id");
    }

    [TestMethod]
    public async Task A_target_time_with_a_kind_other_than_countdownToTime_is_refused_before_any_lookup()
    {
        ShowTimerControlResult result = await Control().ApplyAsync(Request("nope", ShowTimerVerb.Reset, new ShowTimerOverride("countdown", 30, new TimeOnly(10, 30))));

        Assert.AreEqual(ShowTimerControlError.InvalidOverride, result.Error);
        Assert.IsEmpty(_dispatcher.DispatchAsyncCalls);
    }

    [TestMethod]
    public async Task An_unknown_timer_is_UnknownTimer_and_dispatches_nothing()
    {
        ShowTimerControlResult result = await Control().ApplyAsync(Request("nope", ShowTimerVerb.Reset));

        Assert.AreEqual(ShowTimerControlError.UnknownTimer, result.Error);
        Assert.IsEmpty(_dispatcher.DispatchAsyncCalls);
    }

    [TestMethod]
    public async Task Countdown_override_dispatches_one_Running_snapshot_with_the_run_source_and_correlation_id()
    {
        ShowTimerControlResult result = await Control().ApplyAsync(Request("t1", ShowTimerVerb.ResetAndStart, new ShowTimerOverride("countdown", 300)));

        Assert.AreEqual(ShowTimerControlError.None, result.Error);
        LiveCommand command = _dispatcher.DispatchAsyncCalls[0].Command;
        Assert.AreEqual(LiveCommandKind.SetTimerState, command.Kind);
        Assert.AreEqual("run-1", command.CorrelationId);
        Assert.AreEqual(MacroSource, command.Source);
        TimerSnapshot snapshot = command.Timer!;
        Assert.AreEqual(GeneratedTimerStatus.Running, snapshot.Status);
        Assert.AreEqual(GeneratedTimerKind.Countdown, snapshot.Kind);
        Assert.AreEqual(TimeSpan.FromSeconds(300), snapshot.Remaining);
        Assert.AreEqual("05:00", snapshot.DisplayValue);
        Assert.AreEqual("Welcome", snapshot.Name);
    }

    [TestMethod]
    public async Task Reset_override_dispatches_a_Stopped_snapshot_and_never_saves_the_timer()
    {
        await Control().ApplyAsync(Request("t1", ShowTimerVerb.Reset, new ShowTimerOverride(DurationSeconds: 90)));

        Assert.AreEqual(GeneratedTimerStatus.Stopped, OnlySnapshot().Status);
        Assert.AreEqual("01:30", OnlySnapshot().DisplayValue);
        Assert.IsEmpty(_timers.SaveTimerAsyncCalls, "an override is never stored (I166, I167)");
        Assert.IsEmpty(_timers.StartTimerCalls);
        Assert.IsEmpty(_timers.ResetTimerCalls);
    }

    [TestMethod]
    public async Task Elapsed_override_counts_up_from_zero()
    {
        await Control().ApplyAsync(Request("t1", ShowTimerVerb.ResetAndStart, new ShowTimerOverride("elapsed")));

        TimerSnapshot snapshot = OnlySnapshot();
        Assert.AreEqual(GeneratedTimerKind.ElapsedTime, snapshot.Kind);
        Assert.AreEqual(TimeSpan.Zero, snapshot.Elapsed);
        Assert.IsNull(snapshot.Remaining);
        Assert.AreEqual("00:00", snapshot.DisplayValue);
    }

    [TestMethod]
    [DataRow("2026-03-01T10:00:00", "10:30", 30, DisplayName = "a target later today counts down to today")]
    [DataRow("2026-03-01T10:45:00", "10:30", 23 * 60 + 45, DisplayName = "a target already past counts down to tomorrow")]
    [DataRow("2026-03-01T10:30:00", "10:30", 0, DisplayName = "a target equal to now is zero today")]
    public async Task CountdownToTime_counts_down_to_the_next_occurrence_of_the_target(string now, string target, int minutes)
    {
        await Control(now).ApplyAsync(Request("t1", ShowTimerVerb.ResetAndStart, new ShowTimerOverride("countdownToTime", TargetTime: TimeOnly.Parse(target, System.Globalization.CultureInfo.InvariantCulture))));

        TimerSnapshot snapshot = OnlySnapshot();
        Assert.AreEqual(GeneratedTimerKind.CountdownToTime, snapshot.Kind);
        Assert.AreEqual(TimeSpan.FromMinutes(minutes), snapshot.Remaining);
    }

    private static readonly TimeZoneInfo NewYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    [TestMethod]
    [DataRow("2026-03-08T06:00:00Z", "03:30", 90, DisplayName = "spring forward: a valid target after the jump is 1.5 h away, not 2.5 h")]
    [DataRow("2026-03-08T06:00:00Z", "02:30", 90, DisplayName = "spring forward: a target in the gap falls after the gap (03:30 EDT)")]
    [DataRow("2026-11-01T04:30:00Z", "03:00", 210, DisplayName = "fall back: a target after the repeat is 3.5 h away, not 2.5 h")]
    [DataRow("2026-11-01T04:30:00Z", "01:30", 60, DisplayName = "fall back: a repeated target uses its first occurrence (01:30 EDT)")]
    [DataRow("2026-11-01T06:45:00Z", "01:30", 23 * 60 + 45, DisplayName = "fall back: both occurrences passed, so tomorrow")]
    [DataRow("2026-11-01T06:15:00Z", "01:30", 15, DisplayName = "fall back: the first occurrence passed, the second (01:30 EST) is next")]
    public async Task CountdownToTime_follows_the_zone_rules_across_daylight_saving_changes(string utcNow, string target, int minutes)
    {
        var clock = new FixedClock(DateTimeOffset.Parse(utcNow, System.Globalization.CultureInfo.InvariantCulture), NewYork);
        IShowTimerControl control = new ShowTimerControl(_timers, _dispatcher, clock);

        await control.ApplyAsync(Request("t1", ShowTimerVerb.Reset, new ShowTimerOverride("countdownToTime", TargetTime: TimeOnly.Parse(target, System.Globalization.CultureInfo.InvariantCulture))));

        Assert.AreEqual(TimeSpan.FromMinutes(minutes), OnlySnapshot().Remaining);
    }

    [TestMethod]
    public async Task Stop_keeps_the_last_shown_value_and_with_nothing_shown_uses_the_configured_value()
    {
        IShowTimerControl control = Control("2026-03-01T10:00:00");
        await control.ApplyAsync(Request("t1", ShowTimerVerb.Stop));
        await control.ApplyAsync(Request("t2", ShowTimerVerb.Reset));
        await control.ApplyAsync(Request("t2", ShowTimerVerb.Stop));

        Assert.AreEqual("02:00", _dispatcher.DispatchAsyncCalls[0].Command.Timer!.DisplayValue, "nothing shown yet: the configured start value");
        Assert.AreEqual(GeneratedTimerStatus.Paused, _dispatcher.DispatchAsyncCalls[2].Command.Timer!.Status);
        Assert.AreEqual("1:00:00", _dispatcher.DispatchAsyncCalls[2].Command.Timer!.DisplayValue, "the value shown at Reset, not rebuilt");
    }

    [TestMethod]
    public async Task A_stored_countdownToTime_timer_uses_its_stored_target_when_the_override_names_no_kind()
    {
        await Control().ApplyAsync(Request("t2", ShowTimerVerb.Reset, new ShowTimerOverride(AllowOverrun: true)));

        Assert.AreEqual(TimeSpan.FromHours(1), OnlySnapshot().Remaining);
    }

    [TestMethod]
    public async Task A_stored_countdownToTime_timer_with_no_target_is_InvalidOverride()
    {
        ShowTimerControlResult result = await Control().ApplyAsync(Request("t3", ShowTimerVerb.Reset, new ShowTimerOverride(AllowOverrun: true)));

        Assert.AreEqual(ShowTimerControlError.InvalidOverride, result.Error);
        Assert.IsEmpty(_dispatcher.DispatchAsyncCalls);
    }

    [TestMethod]
    public async Task A_target_time_without_a_kind_on_a_countdown_timer_is_InvalidOverride()
    {
        ShowTimerControlResult result = await Control().ApplyAsync(Request("t1", ShowTimerVerb.Reset, new ShowTimerOverride(TargetTime: new TimeOnly(9, 0))));

        Assert.AreEqual(ShowTimerControlError.InvalidOverride, result.Error);
    }

    [TestMethod]
    public async Task Cancel_is_a_Stop_that_keeps_the_override_value_and_a_plain_Reset_ends_the_override()
    {
        IShowTimerControl control = Control();
        await control.ApplyAsync(Request("t1", ShowTimerVerb.ResetAndStart, new ShowTimerOverride(DurationSeconds: 45)));
        await control.ApplyAsync(Request("t1", ShowTimerVerb.Stop));
        await control.ApplyAsync(Request("t1", ShowTimerVerb.Reset));

        TimerSnapshot stop = _dispatcher.DispatchAsyncCalls[1].Command.Timer!;
        Assert.AreEqual(GeneratedTimerStatus.Paused, stop.Status);
        Assert.AreEqual("00:45", stop.DisplayValue);
        TimerSnapshot reset = _dispatcher.DispatchAsyncCalls[2].Command.Timer!;
        Assert.AreEqual(GeneratedTimerStatus.Stopped, reset.Status);
        Assert.AreEqual("02:00", reset.DisplayValue, "a Reset without an override returns to the stored value");
    }

    [TestMethod]
    public async Task An_override_ends_when_the_stored_timer_changes()
    {
        IShowTimerControl control = Control();
        await control.ApplyAsync(Request("t1", ShowTimerVerb.ResetAndStart, new ShowTimerOverride(DurationSeconds: 45)));
        _timers.GetTimersAsyncHandler = _ => Task.FromResult<IReadOnlyList<ShowTimerDefinition>>([new ShowTimerDefinition { Id = "t1", Name = "Welcome", Kind = "countdown", DurationSeconds = 600 }]);

        await control.ApplyAsync(Request("t1", ShowTimerVerb.Start));

        Assert.AreEqual("10:00", _dispatcher.DispatchAsyncCalls[1].Command.Timer!.DisplayValue);
    }

    [TestMethod]
    public async Task A_failed_or_missing_receipt_is_DispatchFailed()
    {
        _dispatcher.DispatchAsyncHandler = (_, _) => Task.FromResult(new DispatchReceipt { Succeeded = false, Error = "pipeline said no" });
        ShowTimerControlResult failed = await Control().ApplyAsync(Request("t1", ShowTimerVerb.Start));
        _dispatcher.DispatchAsyncHandler = null;
        ShowTimerControlResult missing = await Control().ApplyAsync(Request("t1", ShowTimerVerb.Start));

        Assert.AreEqual(ShowTimerControlError.DispatchFailed, failed.Error);
        Assert.AreEqual("pipeline said no", failed.Detail);
        Assert.AreEqual(ShowTimerControlError.DispatchFailed, missing.Error);
    }

    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private (IShowTimerControl Control, UtcClock Clock) ControlWithClock()
    {
        var clock = new UtcClock();
        return (new ShowTimerControl(_timers, _dispatcher, clock), clock);
    }

    private TimerSnapshot Sent(int index) => _dispatcher.DispatchAsyncCalls[index].Command.Timer!;

    [TestMethod]
    [DataRow(ShowTimerVerb.ResetAndStart, true, DisplayName = "ResetAndStart sets StartedAt and EndsAt")]
    [DataRow(ShowTimerVerb.Reset, false, DisplayName = "Reset clears both")]
    public async Task EndsAt_is_set_only_when_the_verb_runs_a_countdown(ShowTimerVerb verb, bool running)
    {
        (IShowTimerControl control, _) = ControlWithClock();

        await control.ApplyAsync(Request("t1", verb, new ShowTimerOverride(DurationSeconds: 300)));

        Assert.AreEqual(running ? T0 : null, Sent(0).StartedAt);
        Assert.AreEqual(running ? T0.AddSeconds(300) : null, Sent(0).EndsAt);
    }

    [TestMethod]
    public async Task Stop_clears_EndsAt_and_keeps_the_time_that_was_left_and_a_later_Start_restarts_from_it()
    {
        (IShowTimerControl control, UtcClock clock) = ControlWithClock();
        await control.ApplyAsync(Request("t1", ShowTimerVerb.ResetAndStart, new ShowTimerOverride(DurationSeconds: 300)));
        clock.Advance(TimeSpan.FromSeconds(100));

        await control.ApplyAsync(Request("t1", ShowTimerVerb.Stop));

        Assert.AreEqual(GeneratedTimerStatus.Paused, Sent(1).Status);
        Assert.IsNull(Sent(1).EndsAt);
        Assert.IsNull(Sent(1).StartedAt);
        Assert.AreEqual<TimeSpan?>(TimeSpan.FromSeconds(200), Sent(1).Remaining);
        Assert.AreEqual("03:20", Sent(1).DisplayValue);
    }

    [TestMethod]
    public async Task Start_after_Stop_resumes_a_countdown_from_the_kept_value_and_ResetAndStart_restarts()
    {
        (IShowTimerControl control, UtcClock clock) = ControlWithClock();
        await control.ApplyAsync(Request("t1", ShowTimerVerb.ResetAndStart, new ShowTimerOverride(DurationSeconds: 300)));
        clock.Advance(TimeSpan.FromSeconds(100));
        await control.ApplyAsync(Request("t1", ShowTimerVerb.Stop));
        clock.Advance(TimeSpan.FromSeconds(50));

        await control.ApplyAsync(Request("t1", ShowTimerVerb.Start));

        Assert.AreEqual(GeneratedTimerStatus.Running, Sent(2).Status);
        Assert.AreEqual<TimeSpan?>(TimeSpan.FromSeconds(200), Sent(2).Remaining);
        Assert.AreEqual(T0.AddSeconds(150), Sent(2).StartedAt);
        Assert.AreEqual(T0.AddSeconds(350), Sent(2).EndsAt, "EndsAt is now plus Remaining, not the original end");
        Assert.AreEqual("03:20", Sent(2).DisplayValue);

        await control.ApplyAsync(Request("t1", ShowTimerVerb.ResetAndStart));
        Assert.AreEqual(T0.AddSeconds(150 + 120), Sent(3).EndsAt, "ResetAndStart starts from the stored start value");
    }

    [TestMethod]
    public async Task Start_after_Stop_resumes_an_elapsed_timer_from_the_kept_elapsed_time()
    {
        (IShowTimerControl control, UtcClock clock) = ControlWithClock();
        await control.ApplyAsync(Request("t1", ShowTimerVerb.ResetAndStart, new ShowTimerOverride("elapsed")));
        clock.Advance(TimeSpan.FromSeconds(75));
        await control.ApplyAsync(Request("t1", ShowTimerVerb.Stop));
        clock.Advance(TimeSpan.FromSeconds(500));

        await control.ApplyAsync(Request("t1", ShowTimerVerb.Start));

        Assert.AreEqual(GeneratedTimerStatus.Running, Sent(2).Status);
        Assert.AreEqual(TimeSpan.FromSeconds(75), Sent(2).Elapsed);
        Assert.AreEqual(T0.AddSeconds(575), Sent(2).StartedAt);
        Assert.IsNull(Sent(2).EndsAt);
        Assert.IsNull(Sent(2).Remaining);
        Assert.AreEqual("01:15", Sent(2).DisplayValue);
    }

    [TestMethod]
    public async Task An_elapsed_override_has_StartedAt_but_never_EndsAt_and_a_Stop_keeps_the_elapsed_time()
    {
        (IShowTimerControl control, UtcClock clock) = ControlWithClock();
        await control.ApplyAsync(Request("t1", ShowTimerVerb.ResetAndStart, new ShowTimerOverride("elapsed")));
        clock.Advance(TimeSpan.FromSeconds(75));

        await control.ApplyAsync(Request("t1", ShowTimerVerb.Stop));

        Assert.AreEqual(T0, Sent(0).StartedAt);
        Assert.IsNull(Sent(0).EndsAt);
        Assert.AreEqual(TimeSpan.FromSeconds(75), Sent(1).Elapsed);
        Assert.AreEqual("01:15", Sent(1).DisplayValue);
        Assert.IsNull(Sent(1).StartedAt);
    }

    [TestMethod]
    public async Task A_countdownToTime_override_ends_at_the_target_instant()
    {
        (IShowTimerControl control, _) = ControlWithClock();

        await control.ApplyAsync(Request("t1", ShowTimerVerb.ResetAndStart, new ShowTimerOverride("countdownToTime", TargetTime: new TimeOnly(10, 30))));

        Assert.AreEqual(T0.AddHours(10).AddMinutes(30), Sent(0).EndsAt);
    }

    private sealed class FixedClock(DateTimeOffset utcNow, TimeZoneInfo zone) : TimeProvider
    {
        public FixedClock(DateTime local)
            : this(new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Utc)), TimeZoneInfo.Utc)
        {
        }

        public override TimeZoneInfo LocalTimeZone => zone;

        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
