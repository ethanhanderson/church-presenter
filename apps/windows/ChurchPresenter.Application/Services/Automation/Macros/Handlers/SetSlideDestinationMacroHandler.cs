using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Services.Show.Take;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>
/// Handles <see cref="SetSlideDestinationAction"/>: checks the layer through <see cref="IMacroReferenceCatalog"/>, then sets the live override in
/// <see cref="ISlideDestinationOverride"/>. No LiveCommand exists for it; nothing is written to a document or configuration (I167, I169).
/// </summary>
public sealed class SetSlideDestinationMacroHandler(IMacroReferenceCatalog catalog, ISlideDestinationOverride destination) : IMacroEffectHandler
{
    private readonly IMacroReferenceCatalog _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    private readonly ISlideDestinationOverride _destination = destination ?? throw new ArgumentNullException(nameof(destination));

    /// <inheritdoc />
    public Type ActionType => typeof(SetSlideDestinationAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action) =>
        MacroHandlerSupport.CheckId((action as SetSlideDestinationAction)?.LayerId, "layerId");

    /// <inheritdoc />
    public Task<MacroStepResult> ExecuteAsync(MacroAction action, MacroRunContext context, IMacroRunScope scope) =>
        MacroHandlerSupport.GuardAsync(this, action, context, () => Task.FromResult(Set(action, context)));

    private MacroStepResult Set(MacroAction action, MacroRunContext context)
    {
        MacroStepResult? failure = MacroHandlerSupport.ResolveLayer(_catalog, ((SetSlideDestinationAction)action).LayerId, action, context, out LayerId layer);
        if (failure is not null)
            return failure;

        _destination.Set(layer);
        return MacroHandlerSupport.Succeeded(action, context);
    }
}
