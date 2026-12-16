using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Services.Show.Controls;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>Handles <see cref="SetLookAction"/>: the Look command from <see cref="IShowControlCommandBuilder"/> (live only, I161).</summary>
public sealed class SetLookMacroHandler(IMacroReferenceCatalog catalog, IShowControlCommandBuilder builder) : IMacroCommandHandler
{
    private readonly IMacroReferenceCatalog _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    private readonly IShowControlCommandBuilder _builder = builder ?? throw new ArgumentNullException(nameof(builder));

    /// <inheritdoc />
    public Type ActionType => typeof(SetLookAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action) =>
        MacroHandlerSupport.CheckId((action as SetLookAction)?.LookId, "lookId");

    /// <inheritdoc />
    public MacroStepResult Build(MacroAction action, MacroRunContext context, out LiveCommand? command)
    {
        string id = ((SetLookAction)action).LookId;
        command = _catalog.LookExists(id) ? _builder.BuildLook(id, context.Source) : null;
        if (command is null)
            return MacroHandlerSupport.Unknown(action, context, "look", id);

        command = command with { CorrelationId = context.CorrelationId };
        return MacroHandlerSupport.Succeeded(action, context);
    }
}
