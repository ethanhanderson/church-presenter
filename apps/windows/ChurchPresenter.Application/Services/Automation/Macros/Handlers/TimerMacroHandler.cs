using ChurchPresenter.Services.Runtime;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>
/// Handles <see cref="TimerAction"/>: an effect handler (I166). Without an override it calls <see cref="IShowTimerService"/>; ResetAndStart is Reset, then Start.
/// With an override (Reset or ResetAndStart only) it calls <see cref="IShowTimerControl"/> with the run's source and correlation id; the override is never stored (I167).
/// Ensures: an override with no <see cref="IShowTimerControl"/> fails the step with InvalidParameter and changes nothing.
/// Gap: C807 (a timer action without an override goes through the timer service, which takes no source or correlation id).
/// </summary>
public sealed class TimerMacroHandler : IMacroEffectHandler
{
    private readonly IMacroReferenceCatalog _catalog;
    private readonly IShowTimerService _timers;
    private readonly IShowTimerControl? _control;

    /// <summary>Creates a handler with no override support: an override fails the step.</summary>
    public TimerMacroHandler(IMacroReferenceCatalog catalog, IShowTimerService timers)
        : this(catalog, timers, null)
    {
    }

    /// <summary>Creates a handler; <paramref name="control"/> runs overrides.</summary>
    public TimerMacroHandler(IMacroReferenceCatalog catalog, IShowTimerService timers, IShowTimerControl? control)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _timers = timers ?? throw new ArgumentNullException(nameof(timers));
        _control = control;
    }

    /// <inheritdoc />
    public Type ActionType => typeof(TimerAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action)
    {
        var timer = action as TimerAction;
        MacroValidationResult id = MacroHandlerSupport.CheckId(timer?.TimerId, "timerId");
        if (!id.IsValid)
            return id;

        if (!Enum.IsDefined(timer!.Verb))
            return MacroHandlerSupport.Invalid("verb", "Unknown timer action.");

        return timer.Override is { } over ? ValidateOverride(timer.Verb, over) : MacroValidationResult.Valid;
    }

    private static MacroValidationResult ValidateOverride(MacroTimerVerb verb, MacroTimerOverride over)
    {
        if (verb is MacroTimerVerb.Start or MacroTimerVerb.Stop)
            return MacroHandlerSupport.Invalid("override", "New timer settings apply only to Reset or Reset and Start.");

        if (over.Kind is { } kind && !ShowTimerOverrideRules.IsKnownKind(kind))
            return MacroHandlerSupport.Invalid("override/kind", $"Unknown timer type '{kind}'.");

        return over.DurationSeconds < 0
            ? MacroHandlerSupport.Invalid("override/durationSeconds", "The timer duration must not be negative.")
            : ValidateTarget(over);
    }

    // Strict: the macro rule needs kind countdownToTime for a target time, even where the control would accept a target time with no kind.
    private static MacroValidationResult ValidateTarget(MacroTimerOverride over) =>
        ShowTimerOverrideRules.TargetProblem(over.Kind, over.TargetTime, strict: true) is { } problem
            ? MacroHandlerSupport.Invalid("override/targetTime", problem)
            : MacroValidationResult.Valid;

    /// <inheritdoc />
    public Task<MacroStepResult> ExecuteAsync(MacroAction action, MacroRunContext context, IMacroRunScope scope) =>
        RunAsync((TimerAction)action, context);

    private async Task<MacroStepResult> RunAsync(TimerAction timer, MacroRunContext context)
    {
        if (Precheck(timer, context) is { } refused)
            return refused;

        try
        {
            return timer.Override is null ? ApplyStored(timer, context) : await ApplyOverrideAsync(timer, context).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
        {
            return MacroHandlerSupport.Cancelled(timer, context);
        }
        catch (Exception exception)
        {
            return MacroHandlerSupport.Failed(timer, context, MacroStepError.DispatchFailed, exception.Message);
        }
    }

    private MacroStepResult? Precheck(TimerAction timer, MacroRunContext context)
    {
        if (context.CancellationToken.IsCancellationRequested)
            return MacroHandlerSupport.Cancelled(timer, context);

        MacroValidationResult shape = ValidateShape(timer);
        if (!shape.IsValid)
            return MacroHandlerSupport.Failed(timer, context, MacroStepError.InvalidParameter, shape.Message ?? "invalid parameter");

        if (timer.Override is not null && _control is null)
            return MacroHandlerSupport.Failed(timer, context, MacroStepError.InvalidParameter, "timer override is not available");

        return _catalog.TimerExists(timer.TimerId) ? null : MacroHandlerSupport.Unknown(timer, context, "timer", timer.TimerId);
    }

    private MacroStepResult ApplyStored(TimerAction timer, MacroRunContext context)
    {
        switch (timer.Verb)
        {
            case MacroTimerVerb.Start:
                _timers.StartTimer(timer.TimerId);
                break;
            case MacroTimerVerb.Stop:
                _timers.StopTimer(timer.TimerId);
                break;
            case MacroTimerVerb.Reset:
                _timers.ResetTimer(timer.TimerId);
                break;
            default:
                _timers.ResetTimer(timer.TimerId);
                _timers.StartTimer(timer.TimerId);
                break;
        }

        return MacroHandlerSupport.Succeeded(timer, context);
    }

    private async Task<MacroStepResult> ApplyOverrideAsync(TimerAction timer, MacroRunContext context)
    {
        MacroTimerOverride over = timer.Override!;
        var request = new ShowTimerControlRequest(
            timer.TimerId,
            timer.Verb == MacroTimerVerb.Reset ? ShowTimerVerb.Reset : ShowTimerVerb.ResetAndStart,
            context.Source,
            context.CorrelationId,
            new ShowTimerOverride(over.Kind, over.DurationSeconds, over.TargetTime, over.AllowOverrun));
        ShowTimerControlResult result = await _control!.ApplyAsync(request, context.CancellationToken).ConfigureAwait(false);
        return result.Error switch
        {
            ShowTimerControlError.None => MacroHandlerSupport.Succeeded(timer, context),
            ShowTimerControlError.UnknownTimer => MacroHandlerSupport.Unknown(timer, context, "timer", timer.TimerId),
            ShowTimerControlError.InvalidOverride => MacroHandlerSupport.Failed(timer, context, MacroStepError.InvalidParameter, result.Detail ?? "invalid override"),
            _ => MacroHandlerSupport.Failed(timer, context, MacroStepError.DispatchFailed, result.Detail ?? "timer dispatch failed"),
        };
    }
}
