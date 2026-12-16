using ChurchPresenter.Backend.Commands;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>
/// Handles <see cref="ClearAllAction"/>: one clear-all command. It cancels no run and no deferred effect (I163).
/// </summary>
public sealed class ClearAllMacroHandler : IMacroCommandHandler
{
    /// <inheritdoc />
    public Type ActionType => typeof(ClearAllAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action) => MacroValidationResult.Valid;

    /// <inheritdoc />
    public MacroStepResult Build(MacroAction action, MacroRunContext context, out LiveCommand? command)
    {
        command = LiveCommandExecutor.ClearAll(context.Source) with { CorrelationId = context.CorrelationId };
        return MacroHandlerSupport.Succeeded(action, context);
    }
}
