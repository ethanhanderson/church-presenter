using ChurchPresenter.Backend.Commands;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>Handles <see cref="ClearGroupAction"/>: one clear command for a configured clear group (I158, I161).</summary>
public sealed class ClearGroupMacroHandler(IMacroReferenceCatalog catalog) : IMacroCommandHandler
{
    private readonly IMacroReferenceCatalog _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));

    /// <inheritdoc />
    public Type ActionType => typeof(ClearGroupAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action) =>
        MacroHandlerSupport.CheckId((action as ClearGroupAction)?.ClearGroupId, "clearGroupId");

    /// <inheritdoc />
    public MacroStepResult Build(MacroAction action, MacroRunContext context, out LiveCommand? command)
    {
        string id = ((ClearGroupAction)action).ClearGroupId;
        if (!_catalog.ClearGroupExists(id))
        {
            command = null;
            return MacroHandlerSupport.Unknown(action, context, "clear group", id);
        }

        command = LiveCommandExecutor.ClearGroup(id, context.Source) with { CorrelationId = context.CorrelationId };
        return MacroHandlerSupport.Succeeded(action, context);
    }
}
