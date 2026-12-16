using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.TestSupport.Fakes;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Automation.Macros.Handlers;
using ChurchPresenter.Services.Runtime;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros.Handlers;

/// <summary>Contract tests for the Phase 1 effect handlers: prop (auto-clear through deferred effects) and timer (I166, C807).</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroEffectHandlerTests
{
    private readonly ConfigurableReferenceCatalog _catalog = new();
    private readonly FakeCommandBuilder _builder = new();
    private readonly RecordingDeferredEffects _deferred = new();
    private readonly LooseFakeCueDispatcher _dispatcher = new()
    {
        DispatchAsyncHandler = (_, _) => Task.FromResult(new DispatchReceipt { Succeeded = true }),
    };

    private PropMacroHandler Prop() => new(_catalog, _builder, _dispatcher, _deferred);

    [TestMethod]
    public async Task Prop_show_dispatches_stamped_command_and_schedules_the_hide()
    {
        MacroRunContext context = HandlerRun.Context();

        MacroStepResult result = await Prop().ExecuteAsync(new PropAction("p1", true, TimeSpan.FromSeconds(5)) { Id = "a1" }, context, new NullRunScope());

        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Outcome);
        Assert.HasCount(1, _dispatcher.DispatchAsyncCalls);
        Assert.AreEqual("corr-1", _dispatcher.DispatchAsyncCalls[0].Command.CorrelationId);
        Assert.AreEqual(LiveCommandSourceKind.Macro, _dispatcher.DispatchAsyncCalls[0].Command.Source.Kind);
        Assert.IsTrue(_deferred.Scheduled.TryGetValue("prop:p1", out var pending));
        Assert.AreEqual(TimeSpan.FromSeconds(5), pending.Delay);

        // The hide still runs after the run ended and keeps the run's source and correlation id.
        await pending.Effect(CancellationToken.None);
        Assert.HasCount(2, _dispatcher.DispatchAsyncCalls);
        LiveCommand hide = _dispatcher.DispatchAsyncCalls[1].Command;
        Assert.IsFalse(hide.Overlay!.IsVisible);
        Assert.AreEqual("corr-1", hide.CorrelationId);
        Assert.AreEqual("m1", hide.Source.Id);
    }

    [TestMethod]
    public async Task Prop_without_auto_clear_schedules_nothing_and_hide_cancels_the_pending_hide()
    {
        PropMacroHandler handler = Prop();

        await handler.ExecuteAsync(new PropAction("p1", true) { Id = "a1" }, HandlerRun.Context(), new NullRunScope());
        await handler.ExecuteAsync(new PropAction("p1", true, TimeSpan.Zero) { Id = "a2" }, HandlerRun.Context(), new NullRunScope());
        Assert.IsEmpty(_deferred.Scheduled);

        await handler.ExecuteAsync(new PropAction("p1", true, TimeSpan.FromSeconds(3)) { Id = "a3" }, HandlerRun.Context(), new NullRunScope());
        _deferred.Cancelled.Clear();
        await handler.ExecuteAsync(new PropAction("p1", false, TimeSpan.FromSeconds(3)) { Id = "a4" }, HandlerRun.Context(), new NullRunScope());

        CollectionAssert.Contains(_deferred.Cancelled, "prop:p1");
        Assert.IsEmpty(_deferred.Scheduled);
        Assert.IsFalse(_dispatcher.DispatchAsyncCalls[^1].Command.Overlay!.IsVisible);
    }

    [TestMethod]
    public async Task Prop_fails_on_unknown_prop_negative_delay_and_failed_receipt_and_dispatches_nothing_for_the_first_two()
    {
        PropMacroHandler handler = Prop();
        _catalog.Missing.Add("gone");

        MacroStepResult unknown = await handler.ExecuteAsync(new PropAction("gone", true) { Id = "a1" }, HandlerRun.Context(), new NullRunScope());
        MacroStepResult negative = await handler.ExecuteAsync(new PropAction("p1", true, TimeSpan.FromSeconds(-1)) { Id = "a2" }, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(MacroStepError.UnknownReference, unknown.Error);
        Assert.AreEqual(MacroStepError.InvalidParameter, negative.Error);
        Assert.IsEmpty(_dispatcher.DispatchAsyncCalls);
        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new PropAction("", true)).Error);

        _dispatcher.DispatchAsyncHandler = (_, _) => Task.FromResult(new DispatchReceipt { Succeeded = false, Error = "nope" });
        MacroStepResult failed = await handler.ExecuteAsync(new PropAction("p1", true, TimeSpan.FromSeconds(1)) { Id = "a3" }, HandlerRun.Context(), new NullRunScope());
        Assert.AreEqual(MacroStepError.DispatchFailed, failed.Error);
        Assert.IsEmpty(_deferred.Scheduled);
    }

    [TestMethod]
    public async Task Prop_returns_cancelled_when_the_run_is_cancelled()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        MacroStepResult result = await Prop().ExecuteAsync(new PropAction("p1", true) { Id = "a1" }, HandlerRun.Context(cts.Token), new NullRunScope());

        Assert.AreEqual(MacroStepOutcome.Cancelled, result.Outcome);
        Assert.AreEqual(MacroStepError.Cancelled, result.Error);
        Assert.IsEmpty(_dispatcher.DispatchAsyncCalls);
    }

    [TestMethod]
    public async Task Timer_verbs_call_the_timer_service_and_reset_and_start_resets_first()
    {
        var timers = new FakeShowTimerService();
        var handler = new TimerMacroHandler(_catalog, timers);

        await handler.ExecuteAsync(new TimerAction("t1", MacroTimerVerb.Start) { Id = "a1" }, HandlerRun.Context(), new NullRunScope());
        await handler.ExecuteAsync(new TimerAction("t1", MacroTimerVerb.Stop) { Id = "a2" }, HandlerRun.Context(), new NullRunScope());
        await handler.ExecuteAsync(new TimerAction("t1", MacroTimerVerb.Reset) { Id = "a3" }, HandlerRun.Context(), new NullRunScope());
        timers.ClearInvocations();
        MacroStepResult both = await handler.ExecuteAsync(new TimerAction("t1", MacroTimerVerb.ResetAndStart) { Id = "a4" }, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(MacroStepOutcome.Succeeded, both.Outcome);
        CollectionAssert.AreEqual(new[] { "ResetTimer", "StartTimer" }, timers.Invocations);
        Assert.AreEqual("t1", timers.StartTimerCalls[0]);
    }

    private sealed class RecordingTimerControl(ShowTimerControlResult? result = null) : IShowTimerControl
    {
        public List<ShowTimerControlRequest> Requests { get; } = [];

        public Task<ShowTimerControlResult> ApplyAsync(ShowTimerControlRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(result ?? new ShowTimerControlResult(ShowTimerControlError.None));
        }
    }

    [TestMethod]
    public async Task Timer_override_without_a_control_port_fails_with_InvalidParameter_and_changes_nothing()
    {
        var timers = new FakeShowTimerService();
        var handler = new TimerMacroHandler(_catalog, timers);

        MacroStepResult result = await handler.ExecuteAsync(
            new TimerAction("t1", MacroTimerVerb.Reset, new MacroTimerOverride(DurationSeconds: 30)) { Id = "a1" }, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(MacroStepOutcome.Failed, result.Outcome);
        Assert.AreEqual(MacroStepError.InvalidParameter, result.Error);
        Assert.AreEqual("timer override is not available", result.Detail);
        Assert.IsEmpty(timers.Invocations);
    }

    [TestMethod]
    [DataRow(MacroTimerVerb.Reset, ShowTimerVerb.Reset, "countdown", 300, null)]
    [DataRow(MacroTimerVerb.ResetAndStart, ShowTimerVerb.ResetAndStart, "elapsed", null, null)]
    [DataRow(MacroTimerVerb.ResetAndStart, ShowTimerVerb.ResetAndStart, "countdownToTime", null, "10:30")]
    public async Task Timer_override_goes_through_the_control_port_with_the_run_source_and_correlation_id(MacroTimerVerb verb, ShowTimerVerb expected, string kind, int? seconds, string? target)
    {
        var timers = new FakeShowTimerService();
        var control = new RecordingTimerControl();
        TimeOnly? targetTime = target is null ? null : TimeOnly.Parse(target, System.Globalization.CultureInfo.InvariantCulture);

        MacroStepResult result = await new TimerMacroHandler(_catalog, timers, control).ExecuteAsync(
            new TimerAction("t1", verb, new MacroTimerOverride(kind, seconds, true, targetTime)) { Id = "a1" }, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(MacroStepOutcome.Succeeded, result.Outcome);
        Assert.HasCount(1, control.Requests);
        ShowTimerControlRequest request = control.Requests[0];
        Assert.AreEqual(expected, request.Verb);
        Assert.AreEqual("corr-1", request.CorrelationId);
        Assert.AreEqual(LiveCommandSourceKind.Macro, request.Source.Kind);
        Assert.AreEqual("m1", request.Source.Id);
        Assert.AreEqual(new ShowTimerOverride(kind, seconds, targetTime, true), request.Override);
        Assert.IsEmpty(timers.Invocations, "the override path never touches the stored-timer service (I166, I167)");
    }

    [TestMethod]
    [DataRow(ShowTimerControlError.UnknownTimer, MacroStepError.UnknownReference)]
    [DataRow(ShowTimerControlError.InvalidOverride, MacroStepError.InvalidParameter)]
    [DataRow(ShowTimerControlError.DispatchFailed, MacroStepError.DispatchFailed)]
    public async Task A_control_port_failure_fails_the_step_with_the_matching_error(ShowTimerControlError error, MacroStepError expected)
    {
        var control = new RecordingTimerControl(new ShowTimerControlResult(error, "why"));

        MacroStepResult result = await new TimerMacroHandler(_catalog, new FakeShowTimerService(), control).ExecuteAsync(
            new TimerAction("t1", MacroTimerVerb.Reset, new MacroTimerOverride(DurationSeconds: 5)) { Id = "a1" }, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(MacroStepOutcome.Failed, result.Outcome);
        Assert.AreEqual(expected, result.Error);
    }

    [TestMethod]
    public async Task A_past_target_time_is_handed_to_the_control_port_unchanged_and_the_port_rolls_it_to_tomorrow()
    {
        // The handler passes the time through; ShowTimerControlTests prove the tomorrow rule.
        var control = new RecordingTimerControl();

        await new TimerMacroHandler(_catalog, new FakeShowTimerService(), control).ExecuteAsync(
            new TimerAction("t1", MacroTimerVerb.Reset, new MacroTimerOverride("countdownToTime", TargetTime: new TimeOnly(0, 1))) { Id = "a1" }, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(new TimeOnly(0, 1), control.Requests[0].Override!.TargetTime);
    }

    [TestMethod]
    public async Task Timer_override_on_a_cancelled_token_returns_Cancelled_and_calls_nothing()
    {
        var control = new RecordingTimerControl();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        MacroStepResult result = await new TimerMacroHandler(_catalog, new FakeShowTimerService(), control).ExecuteAsync(
            new TimerAction("t1", MacroTimerVerb.Reset, new MacroTimerOverride(DurationSeconds: 5)) { Id = "a1" }, HandlerRun.Context(cts.Token), new NullRunScope());

        Assert.AreEqual(MacroStepOutcome.Cancelled, result.Outcome);
        Assert.IsEmpty(control.Requests);
    }

    [TestMethod]
    public void Timer_shape_rules_cover_the_target_time_and_the_verb()
    {
        var handler = new TimerMacroHandler(_catalog, new FakeShowTimerService());

        Assert.AreEqual("override/targetTime", handler.ValidateShape(new TimerAction("t1", MacroTimerVerb.Reset, new MacroTimerOverride("countdownToTime"))).Path);
        Assert.AreEqual("override/targetTime", handler.ValidateShape(new TimerAction("t1", MacroTimerVerb.Reset, new MacroTimerOverride("countdown", TargetTime: new TimeOnly(9, 0)))).Path);
        Assert.AreEqual("override/targetTime", handler.ValidateShape(new TimerAction("t1", MacroTimerVerb.Reset, new MacroTimerOverride(TargetTime: new TimeOnly(9, 0)))).Path);
        Assert.AreEqual("override", handler.ValidateShape(new TimerAction("t1", MacroTimerVerb.Stop, new MacroTimerOverride(DurationSeconds: 5))).Path);
        Assert.IsTrue(handler.ValidateShape(new TimerAction("t1", MacroTimerVerb.Reset, new MacroTimerOverride("countdownToTime", TargetTime: new TimeOnly(9, 0)))).IsValid);
        Assert.IsTrue(handler.ValidateShape(new TimerAction("t1", MacroTimerVerb.ResetAndStart, new MacroTimerOverride("countdown", 60))).IsValid);
    }

    [TestMethod]
    public async Task Timer_fails_on_unknown_timer_and_shape_rejects_blank_id_and_unknown_kind()
    {
        var timers = new FakeShowTimerService();
        var handler = new TimerMacroHandler(_catalog, timers);
        _catalog.Missing.Add("gone");

        MacroStepResult result = await handler.ExecuteAsync(new TimerAction("gone", MacroTimerVerb.Start) { Id = "a1" }, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(MacroStepError.UnknownReference, result.Error);
        Assert.IsEmpty(timers.Invocations);
        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new TimerAction(" ", MacroTimerVerb.Start)).Error);
        Assert.AreEqual(MacroValidationError.InvalidParameter, handler.ValidateShape(new TimerAction("t1", MacroTimerVerb.Reset, new MacroTimerOverride(Kind: "bogus"))).Error);
        Assert.IsTrue(handler.ValidateShape(new TimerAction("t1", MacroTimerVerb.Reset, new MacroTimerOverride(Kind: "elapsed"))).IsValid);
    }

    [TestMethod]
    public async Task Prop_with_a_builder_null_fails_with_UnknownReference()
    {
        _builder.NullIds.Add("p1");

        MacroStepResult result = await Prop().ExecuteAsync(new PropAction("p1", true) { Id = "a1" }, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(MacroStepError.UnknownReference, result.Error);
        Assert.IsEmpty(_dispatcher.DispatchAsyncCalls);
    }

    [TestMethod]
    public async Task Prop_dispatch_exception_fails_with_DispatchFailed_and_does_not_throw()
    {
        _dispatcher.DispatchAsyncHandler = (_, _) => throw new InvalidOperationException("boom");

        MacroStepResult result = await Prop().ExecuteAsync(new PropAction("p1", true, TimeSpan.FromSeconds(1)) { Id = "a1" }, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(MacroStepError.DispatchFailed, result.Error);
        Assert.AreEqual("boom", result.Detail);
        Assert.IsEmpty(_deferred.Scheduled);
    }

    [TestMethod]
    public async Task Prop_cancelled_during_dispatch_returns_Cancelled()
    {
        using var cts = new CancellationTokenSource();
        _dispatcher.DispatchAsyncHandler = (_, token) =>
        {
            cts.Cancel();
            token.ThrowIfCancellationRequested();
            return Task.FromResult(new DispatchReceipt { Succeeded = true });
        };

        MacroStepResult result = await Prop().ExecuteAsync(new PropAction("p1", true, TimeSpan.FromSeconds(1)) { Id = "a1" }, HandlerRun.Context(cts.Token), new NullRunScope());

        Assert.AreEqual(MacroStepOutcome.Cancelled, result.Outcome);
        Assert.IsEmpty(_deferred.Scheduled);
    }

    [TestMethod]
    public async Task A_failed_show_keeps_the_old_pending_hide()
    {
        PropMacroHandler handler = Prop();
        await handler.ExecuteAsync(new PropAction("p1", true, TimeSpan.FromSeconds(9)) { Id = "a1" }, HandlerRun.Context(), new NullRunScope());
        _deferred.Cancelled.Clear();
        _dispatcher.DispatchAsyncHandler = (_, _) => Task.FromResult(new DispatchReceipt { Succeeded = false, Error = "no" });

        MacroStepResult result = await handler.ExecuteAsync(new PropAction("p1", true, TimeSpan.FromSeconds(1)) { Id = "a2" }, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(MacroStepError.DispatchFailed, result.Error);
        Assert.IsEmpty(_deferred.Cancelled);
        Assert.AreEqual(TimeSpan.FromSeconds(9), _deferred.Scheduled["prop:p1"].Delay);
    }

    [TestMethod]
    public async Task The_deferred_hide_swallows_a_failed_receipt_and_a_missing_prop()
    {
        await Prop().ExecuteAsync(new PropAction("p1", true, TimeSpan.FromSeconds(1)) { Id = "a1" }, HandlerRun.Context(), new NullRunScope());
        var effect = _deferred.Scheduled["prop:p1"].Effect;

        _dispatcher.DispatchAsyncHandler = (_, _) => Task.FromResult(new DispatchReceipt { Succeeded = false, Error = "no" });
        await effect(CancellationToken.None);

        _builder.NullIds.Add("p1");
        await effect(CancellationToken.None);
    }

    [TestMethod]
    public async Task Timer_on_a_cancelled_token_returns_Cancelled_and_touches_nothing()
    {
        var timers = new FakeShowTimerService();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        MacroStepResult result = await new TimerMacroHandler(_catalog, timers).ExecuteAsync(
            new TimerAction("t1", MacroTimerVerb.Start) { Id = "a1" }, HandlerRun.Context(cts.Token), new NullRunScope());

        Assert.AreEqual(MacroStepOutcome.Cancelled, result.Outcome);
        Assert.IsEmpty(timers.Invocations);
    }

    [TestMethod]
    public async Task Timer_service_fault_fails_the_step_and_ResetAndStart_does_not_start_after_a_failed_reset()
    {
        var timers = new FakeShowTimerService { ResetTimerHandler = _ => throw new InvalidOperationException("reset broke") };

        MacroStepResult result = await new TimerMacroHandler(_catalog, timers).ExecuteAsync(
            new TimerAction("t1", MacroTimerVerb.ResetAndStart) { Id = "a1" }, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(MacroStepError.DispatchFailed, result.Error);
        Assert.AreEqual("reset broke", result.Detail);
        Assert.IsEmpty(timers.StartTimerCalls);
    }

    [TestMethod]
    public async Task Timer_with_a_bad_shape_fails_with_InvalidParameter_at_run_time()
    {
        var timers = new FakeShowTimerService();

        MacroStepResult result = await new TimerMacroHandler(_catalog, timers).ExecuteAsync(
            new TimerAction(" ", MacroTimerVerb.Start) { Id = "a1" }, HandlerRun.Context(), new NullRunScope());

        Assert.AreEqual(MacroStepError.InvalidParameter, result.Error);
        Assert.IsEmpty(timers.Invocations);
    }
}
