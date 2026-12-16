using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Services.Show.Controls;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>
/// Handles <see cref="StageMessageAction"/>: the stage message command from <see cref="IShowControlCommandBuilder"/>.
/// It references no configuration.
/// Ensures (Phase 2): a shown text is expanded with <see cref="IMacroVariableStore.Expand"/> when the step runs, before the build.
/// Built (C805): unknown names stay as the literal <c>{name}</c>.
/// </summary>
public sealed class StageMessageMacroHandler(IShowControlCommandBuilder builder, IMacroVariableStore variables) : IMacroCommandHandler
{
    private readonly IShowControlCommandBuilder _builder = builder ?? throw new ArgumentNullException(nameof(builder));
    private readonly IMacroVariableStore _variables = variables ?? throw new ArgumentNullException(nameof(variables));

    /// <inheritdoc />
    public Type ActionType => typeof(StageMessageAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action) => MacroValidationResult.Valid;

    /// <inheritdoc />
    public MacroStepResult Build(MacroAction action, MacroRunContext context, out LiveCommand? command)
    {
        var message = (StageMessageAction)action;
        command = _builder.BuildStageMessage(message.Text is null ? null : _variables.Expand(message.Text), message.Show, context.Source) with { CorrelationId = context.CorrelationId };
        return MacroHandlerSupport.Succeeded(action, context);
    }
}
