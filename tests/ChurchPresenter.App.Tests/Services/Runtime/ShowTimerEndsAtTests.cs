using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Models.Show;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Runtime;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Runtime;

/// <summary>EndsAt and StartedAt on the timer state: set by the producers at start, cleared by a pause, and shown by the Timers panel row (I166, C806).</summary>
[TestClass]
public sealed class ShowTimerEndsAtTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static async Task<(ShowTimerService Service, FakeCueDispatcher Dispatcher, UtcClock Clock, string Id)> CreateAsync(string kind = "countdown", string? target = null)
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        var settings = new SettingsService(paths, new SharedConfigService(paths, NullLogger<SharedConfigService>.Instance), new MachineStateService(paths, NullLogger<MachineStateService>.Instance), NullLogger<SettingsService>.Instance);
        FakeCueDispatcher dispatcher = new();
        var clock = new UtcClock();
        var service = new ShowTimerService(settings, NullLogger<ShowTimerService>.Instance, dispatcher, clock);
        ShowTimerDefinition timer = await service.SaveTimerAsync(new ShowTimerDefinition { Name = "Welcome", Kind = kind, DurationSeconds = 90, TargetTime = target });
        return (service, dispatcher, clock, timer.Id);
    }

    [TestMethod]
    public async Task Start_sets_StartedAt_and_EndsAt_from_the_clock()
    {
        (ShowTimerService service, FakeCueDispatcher dispatcher, _, string id) = await CreateAsync();

        service.StartTimer(id);

        Assert.AreEqual(T0, dispatcher.LastTimer!.StartedAt);
        Assert.AreEqual(T0.AddSeconds(90), dispatcher.LastTimer.EndsAt);
        Assert.AreEqual(T0, service.CurrentTimerStartedAt);
    }

    [TestMethod]
    public async Task Stop_clears_EndsAt_and_keeps_the_remaining_time_and_Reset_clears_both()
    {
        (ShowTimerService service, FakeCueDispatcher dispatcher, UtcClock clock, string id) = await CreateAsync();
        service.StartTimer(id);
        clock.Advance(TimeSpan.FromSeconds(30));

        service.StopTimer(id);

        Assert.AreEqual(GeneratedTimerStatus.Paused, dispatcher.LastTimer!.Status);
        Assert.IsNull(dispatcher.LastTimer.EndsAt);
        Assert.IsNull(dispatcher.LastTimer.StartedAt);
        Assert.AreEqual<TimeSpan?>(TimeSpan.FromSeconds(60), dispatcher.LastTimer.Remaining);
        Assert.AreEqual("01:00", dispatcher.LastTimer.DisplayValue);

        service.ResetTimer(id);
        Assert.AreEqual(GeneratedTimerStatus.Stopped, dispatcher.LastTimer.Status);
        Assert.IsNull(dispatcher.LastTimer.EndsAt);
        Assert.AreEqual<TimeSpan?>(TimeSpan.FromSeconds(90), dispatcher.LastTimer.Remaining);
    }

    [TestMethod]
    public async Task Start_after_Stop_resumes_a_countdown_from_the_held_remaining_time_and_Reset_discards_it()
    {
        (ShowTimerService service, FakeCueDispatcher dispatcher, UtcClock clock, string id) = await CreateAsync();
        service.StartTimer(id);
        clock.Advance(TimeSpan.FromSeconds(30));
        service.StopTimer(id);
        clock.Advance(TimeSpan.FromSeconds(100));

        service.StartTimer(id);

        Assert.AreEqual(GeneratedTimerStatus.Running, dispatcher.LastTimer!.Status);
        Assert.AreEqual<TimeSpan?>(TimeSpan.FromSeconds(60), dispatcher.LastTimer.Remaining);
        Assert.AreEqual(T0.AddSeconds(130), dispatcher.LastTimer.StartedAt);
        Assert.AreEqual(T0.AddSeconds(190), dispatcher.LastTimer.EndsAt);

        service.StopTimer(id);
        service.ResetTimer(id);
        service.StartTimer(id);
        Assert.AreEqual<TimeSpan?>(TimeSpan.FromSeconds(90), dispatcher.LastTimer.Remaining, "a Reset forgets the held value");
    }

    [TestMethod]
    public async Task An_elapsed_timer_keeps_Elapsed_with_no_Remaining_and_a_Stop_holds_the_elapsed_time_for_the_next_Start()
    {
        (ShowTimerService service, FakeCueDispatcher dispatcher, UtcClock clock, string id) = await CreateAsync("elapsed");
        service.StartTimer(id);
        Assert.IsNull(dispatcher.LastTimer!.Remaining);
        Assert.AreEqual(TimeSpan.Zero, dispatcher.LastTimer.Elapsed);
        clock.Advance(TimeSpan.FromSeconds(75));

        service.StopTimer(id);

        Assert.AreEqual(GeneratedTimerStatus.Paused, dispatcher.LastTimer.Status);
        Assert.AreEqual(TimeSpan.FromSeconds(75), dispatcher.LastTimer.Elapsed);
        Assert.IsNull(dispatcher.LastTimer.Remaining);
        Assert.AreEqual("01:15", dispatcher.LastTimer.DisplayValue);

        clock.Advance(TimeSpan.FromSeconds(10));
        service.StartTimer(id);
        Assert.AreEqual(TimeSpan.FromSeconds(75), dispatcher.LastTimer.Elapsed);
        Assert.AreEqual(T0.AddSeconds(85), dispatcher.LastTimer.StartedAt);
        clock.Advance(TimeSpan.FromSeconds(5));
        service.StopTimer(id);
        Assert.AreEqual(TimeSpan.FromSeconds(80), dispatcher.LastTimer.Elapsed);
    }

    [TestMethod]
    public async Task An_elapsed_timer_has_StartedAt_and_no_EndsAt()
    {
        (ShowTimerService service, FakeCueDispatcher dispatcher, _, string id) = await CreateAsync("elapsed");

        service.StartTimer(id);

        Assert.AreEqual(T0, dispatcher.LastTimer!.StartedAt);
        Assert.IsNull(dispatcher.LastTimer.EndsAt);
    }

    [TestMethod]
    public async Task A_stored_countdownToTime_timer_ends_at_its_next_target_time()
    {
        (ShowTimerService service, FakeCueDispatcher dispatcher, _, string id) = await CreateAsync("countdownToTime", "09:30");

        service.StartTimer(id);

        Assert.AreEqual(T0.AddHours(9).AddMinutes(30), dispatcher.LastTimer!.EndsAt);
    }

    [TestMethod]
    public void A_row_stops_ticking_when_a_countdown_that_cannot_overrun_passes_EndsAt_but_not_with_overrun_or_elapsed()
    {
        TimerSnapshot countdown = new() { Kind = GeneratedTimerKind.Countdown, Status = GeneratedTimerStatus.Running, Remaining = TimeSpan.FromSeconds(10), StartedAt = T0, EndsAt = T0.AddSeconds(10) };
        var row = new ShowTimerPanelItem { Id = "t", Live = countdown };
        Assert.IsTrue(row.IsTicking, "running before the first refresh");

        row.Refresh(T0.AddSeconds(9));
        Assert.IsTrue(row.IsTicking);
        row.Refresh(T0.AddSeconds(10));
        Assert.AreEqual("Done", row.StateText);
        Assert.IsFalse(row.IsTicking);

        ShowTimerPanelItem overrun = row with { AllowsOverrun = true };
        overrun.Refresh(T0.AddSeconds(20));
        Assert.IsTrue(overrun.IsTicking, "an allowed overrun keeps counting");

        var elapsed = new ShowTimerPanelItem { Id = "e", Live = new TimerSnapshot { Kind = GeneratedTimerKind.ElapsedTime, Status = GeneratedTimerStatus.Running, StartedAt = T0 } };
        elapsed.Refresh(T0.AddHours(5));
        Assert.IsTrue(elapsed.IsTicking);

        var paused = new ShowTimerPanelItem { Id = "p", Live = countdown with { Status = GeneratedTimerStatus.Paused, StartedAt = null, EndsAt = null } };
        Assert.IsFalse(paused.IsTicking);
    }

    [TestMethod]
    public void The_row_text_a_screen_reader_reads_is_name_state_and_the_current_value()
    {
        var countdown = new TimerSnapshot { Kind = GeneratedTimerKind.Countdown, Status = GeneratedTimerStatus.Running, Remaining = TimeSpan.FromSeconds(10), StartedAt = T0, EndsAt = T0.AddSeconds(10) };
        var row = new ShowTimerPanelItem { Id = "t", Name = "Welcome", Status = GeneratedTimerStatus.Running, DisplayValue = "00:10", Live = countdown };

        row.Refresh(T0.AddSeconds(15));

        Assert.AreEqual($"Welcome, Done, {row.LiveText}", row.ToString());
        Assert.IsFalse(row.ToString().Contains("IsTicking", StringComparison.Ordinal));
    }

    [TestMethod]
    public void A_countdown_past_its_end_is_Completed_at_zero_without_overrun_and_Overrun_with_it()
    {
        var timer = new TimerSnapshot { Kind = GeneratedTimerKind.Countdown, Status = GeneratedTimerStatus.Running, Remaining = TimeSpan.FromSeconds(10), StartedAt = T0, EndsAt = T0.AddSeconds(10) };
        DateTimeOffset late = T0.AddSeconds(31);

        Assert.AreEqual(GeneratedTimerStatus.Running, TimerDisplayFormat.StatusAt(timer, false, T0.AddSeconds(9)));
        Assert.AreEqual(GeneratedTimerStatus.Completed, TimerDisplayFormat.StatusAt(timer, false, late));
        Assert.AreEqual(GeneratedTimerStatus.Overrun, TimerDisplayFormat.StatusAt(timer, true, late));
        Assert.AreEqual<long?>(0, TimerDisplayFormat.RemainingSecondsAt(timer, false, late));
        Assert.AreEqual<long?>(-21, TimerDisplayFormat.RemainingSecondsAt(timer, true, late));
        Assert.AreEqual<long?>(7, TimerDisplayFormat.RemainingSecondsAt(timer, false, T0.AddSeconds(3)));
        Assert.IsTrue(MacroTimerExpiry.IsExpired(timer, late), "the expiry rule stays true, and the trigger edge still fires once");

        var elapsed = new TimerSnapshot { Kind = GeneratedTimerKind.ElapsedTime, Status = GeneratedTimerStatus.Running, StartedAt = T0 };
        Assert.AreEqual(GeneratedTimerStatus.Running, TimerDisplayFormat.StatusAt(elapsed, false, late));
        Assert.IsNull(TimerDisplayFormat.RemainingSecondsAt(elapsed, false, late));
    }

    [TestMethod]
    [DataRow(75, false, "01:15")]
    [DataRow(5, false, "00:05")]
    [DataRow(-5, true, "-00:05")]
    [DataRow(-5, false, "00:00")]
    [DataRow(4500, false, "1:15:00")]
    [DataRow(0, true, "00:00")]
    public void Format_shows_mm_ss_h_mm_ss_and_a_minus_only_in_an_allowed_overrun(int seconds, bool allowsOverrun, string expected) =>
        Assert.AreEqual(expected, TimerDisplayFormat.Format(TimeSpan.FromSeconds(seconds), allowsOverrun));

    [TestMethod]
    public void A_running_countdown_shows_EndsAt_minus_now_rounded_up_and_goes_negative_past_the_end()
    {
        var timer = new TimerSnapshot { Kind = GeneratedTimerKind.Countdown, Status = GeneratedTimerStatus.Running, Remaining = TimeSpan.FromSeconds(10), StartedAt = T0, EndsAt = T0.AddSeconds(10) };

        Assert.AreEqual("00:10", TimerDisplayFormat.Format(timer, false, T0));
        Assert.AreEqual("00:10", TimerDisplayFormat.Format(timer, false, T0.AddMilliseconds(200)), "9.8 s left rounds up");
        Assert.AreEqual("00:01", TimerDisplayFormat.Format(timer, false, T0.AddMilliseconds(9500)));
        Assert.AreEqual("00:00", TimerDisplayFormat.Format(timer, false, T0.AddSeconds(10)));
        Assert.AreEqual("-00:05", TimerDisplayFormat.Format(timer, true, T0.AddSeconds(15)));
        Assert.AreEqual("00:00", TimerDisplayFormat.Format(timer, false, T0.AddSeconds(15)));
    }

    [TestMethod]
    public void A_running_elapsed_timer_counts_up_and_a_paused_countdown_shows_its_held_value()
    {
        var elapsed = new TimerSnapshot { Kind = GeneratedTimerKind.ElapsedTime, Status = GeneratedTimerStatus.Running, Elapsed = TimeSpan.FromSeconds(10), StartedAt = T0 };
        var paused = new TimerSnapshot { Kind = GeneratedTimerKind.Countdown, Status = GeneratedTimerStatus.Paused, Remaining = TimeSpan.FromSeconds(42) };

        Assert.AreEqual("01:10", TimerDisplayFormat.Format(elapsed, false, T0.AddSeconds(60)));
        Assert.AreEqual("00:42", TimerDisplayFormat.Format(paused, false, T0.AddHours(1)), "a pause keeps its value whatever the clock says");
    }

    [TestMethod]
    public void The_panel_row_refreshes_its_text_and_state_from_the_snapshot_and_raises_PropertyChanged()
    {
        var row = new ShowTimerPanelItem
        {
            Id = "t",
            Name = "Welcome",
            Status = GeneratedTimerStatus.Running,
            DisplayValue = "00:10",
            AllowsOverrun = true,
            Live = new TimerSnapshot { Kind = GeneratedTimerKind.Countdown, Status = GeneratedTimerStatus.Running, Remaining = TimeSpan.FromSeconds(10), StartedAt = T0, EndsAt = T0.AddSeconds(10) },
        };
        var raised = new List<string?>();
        row.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        row.Refresh(T0.AddSeconds(4));
        Assert.AreEqual("00:06", row.LiveText);
        Assert.AreEqual("Running", row.StateText);
        row.Refresh(T0.AddSeconds(4));
        Assert.HasCount(1, raised, "no change, no event (the state text did not change)");
        row.Refresh(T0.AddSeconds(13));

        Assert.AreEqual("-00:03", row.LiveText);
        Assert.AreEqual("Overrun", row.StateText);
        Assert.IsTrue(row.IsTicking);
        ShowTimerPanelItem noOverrun = row with { AllowsOverrun = false };
        noOverrun.Refresh(T0.AddSeconds(13));
        Assert.AreEqual("Done", noOverrun.StateText);
        Assert.AreEqual("00:00", noOverrun.LiveText);
    }

    [TestMethod]
    public void A_row_with_no_snapshot_shows_its_stored_value_as_Stopped_and_does_not_tick()
    {
        var row = new ShowTimerPanelItem { Id = "t", DisplayValue = "01:30" };

        row.Refresh(T0);

        Assert.AreEqual("01:30", row.LiveText);
        Assert.AreEqual("Stopped", row.StateText);
        Assert.IsFalse(row.IsTicking);
    }
}

/// <summary>A hand-moved clock in UTC, so a target time of day has one meaning in every test machine zone.</summary>
internal sealed class UtcClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}
