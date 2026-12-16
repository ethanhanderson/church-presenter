using ChurchPresenter.Backend.Commands;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>Handles <see cref="SetStageLayoutAction"/>: assigns a stage layout to a stage screen (I161).</summary>
public sealed class SetStageLayoutMacroHandler(IMacroReferenceCatalog catalog) : IMacroCommandHandler
{
    private readonly IMacroReferenceCatalog _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));

    /// <inheritdoc />
    public Type ActionType => typeof(SetStageLayoutAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action)
    {
        var layout = action as SetStageLayoutAction;
        MacroValidationResult screen = MacroHandlerSupport.CheckId(layout?.ScreenId, "screenId");
        if (!screen.IsValid)
            return screen;

        MacroValidationResult id = MacroHandlerSupport.CheckId(layout?.LayoutId, "layoutId");
        if (!id.IsValid)
            return id;

        return Enum.IsDefined(layout!.Delivery) ? MacroValidationResult.Valid : MacroHandlerSupport.Invalid("delivery", "Unknown stage layout delivery mode.");
    }

    /// <inheritdoc />
    public MacroStepResult Build(MacroAction action, MacroRunContext context, out LiveCommand? command)
    {
        command = null;
        var layout = (SetStageLayoutAction)action;
        if (!_catalog.StageScreenExists(layout.ScreenId))
            return MacroHandlerSupport.Unknown(action, context, "stage screen", layout.ScreenId);

        if (!_catalog.StageLayoutExists(layout.ScreenId, layout.LayoutId))
            return MacroHandlerSupport.Unknown(action, context, "stage layout", layout.LayoutId);

        command = LiveCommandExecutor.SetStageLayout(layout.ScreenId, layout.LayoutId, layout.Delivery, context.Source)
            with { CorrelationId = context.CorrelationId };
        return MacroHandlerSupport.Succeeded(action, context);
    }
}
