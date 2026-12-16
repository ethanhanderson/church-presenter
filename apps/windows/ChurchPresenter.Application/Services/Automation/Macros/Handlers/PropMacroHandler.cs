using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Services.Show.Controls;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>
/// Handles <see cref="PropAction"/>: an effect handler. A show or hide dispatches the prop command, then the pending
/// <c>prop:{PropId}</c> auto-clear is replaced or cancelled through <see cref="IMacroDeferredEffects"/> (I163).
/// The scheduled hide keeps the source and correlation id of the run that scheduled it and outlives the run.
/// </summary>
public sealed class PropMacroHandler(
    IMacroReferenceCatalog catalog,
    IShowControlCommandBuilder builder,
    ICueDispatcher dispatcher,
    IMacroDeferredEffects deferred) : IMacroEffectHandler
{
    private readonly IMacroReferenceCatalog _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    private readonly IShowControlCommandBuilder _builder = builder ?? throw new ArgumentNullException(nameof(builder));
    private readonly ICueDispatcher _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    private readonly IMacroDeferredEffects _deferred = deferred ?? throw new ArgumentNullException(nameof(deferred));

    /// <inheritdoc />
    public Type ActionType => typeof(PropAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action)
    {
        var prop = action as PropAction;
        MacroValidationResult id = MacroHandlerSupport.CheckId(prop?.PropId, "propId");
        if (!id.IsValid)
            return id;

        return prop!.AutoClearAfter is { } delay && delay < TimeSpan.Zero
            ? MacroHandlerSupport.Invalid("autoClearAfter", "The auto-clear time must not be negative.")
            : MacroValidationResult.Valid;
    }

    /// <inheritdoc />
    public async Task<MacroStepResult> ExecuteAsync(MacroAction action, MacroRunContext context, IMacroRunScope scope)
    {
        var prop = (PropAction)action;
        if (context.CancellationToken.IsCancellationRequested)
            return MacroHandlerSupport.Cancelled(action, context);

        MacroValidationResult shape = ValidateShape(action);
        if (!shape.IsValid)
            return MacroHandlerSupport.Failed(action, context, MacroStepError.InvalidParameter, shape.Message ?? "invalid parameter");

        LiveCommand? command = _catalog.PropExists(prop.PropId) ? _builder.BuildProp(prop.PropId, prop.Show, context.Source) : null;
        if (command is null)
            return MacroHandlerSupport.Unknown(action, context, "prop", prop.PropId);

        string key = $"prop:{prop.PropId}";
        try
        {
            DispatchReceipt receipt = await _dispatcher.DispatchAsync(command with { CorrelationId = context.CorrelationId }, context.CancellationToken).ConfigureAwait(false);
            MacroStepResult result = MacroHandlerSupport.FromReceipt(action, context, receipt);
            if (result.Outcome == MacroStepOutcome.Succeeded)
            {
                // Only a dispatch that worked replaces the pending hide; a failed one keeps the old hide.
                _deferred.Cancel(key);
                ScheduleHide(prop, key, context);
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            return MacroHandlerSupport.Cancelled(action, context);
        }
        catch (Exception exception)
        {
            return MacroHandlerSupport.Failed(action, context, MacroStepError.DispatchFailed, exception.Message);
        }
    }

    private void ScheduleHide(PropAction prop, string key, MacroRunContext context)
    {
        if (!prop.Show || prop.AutoClearAfter is not { } delay || delay <= TimeSpan.Zero)
            return;

        LiveCommandSource source = context.Source;
        string correlationId = context.CorrelationId;
        _deferred.Schedule(key, delay, token => HideAsync(prop.PropId, source, correlationId, token));
    }

    private async Task HideAsync(string propId, LiveCommandSource source, string correlationId, CancellationToken token)
    {
        LiveCommand? hide = _builder.BuildProp(propId, false, source);
        if (hide is null)
        {
            System.Diagnostics.Trace.TraceWarning($"Macro prop auto-clear: prop '{propId}' no longer exists; nothing hidden.");
            return;
        }

        DispatchReceipt? receipt = await _dispatcher.DispatchAsync(hide with { CorrelationId = correlationId }, token).ConfigureAwait(false);
        if (receipt is not { Succeeded: true })
            System.Diagnostics.Trace.TraceWarning($"Macro prop auto-clear for '{propId}' failed: {receipt?.Error ?? "no receipt"}");
    }
}
