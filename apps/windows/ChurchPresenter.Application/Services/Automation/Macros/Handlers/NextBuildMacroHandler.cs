using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>
/// Handles <see cref="NextBuildAction"/>: one next-build command for the layer (a null layer is the built-in slide layer). The layer role comes from
/// <see cref="IMacroReferenceCatalog.LayerRole"/> (I161, I162). Gap: C811 (the role lookup is a stub).
/// </summary>
public sealed class NextBuildMacroHandler(IMacroReferenceCatalog catalog) : IMacroCommandHandler
{
    private readonly IMacroReferenceCatalog _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));

    /// <inheritdoc />
    public Type ActionType => typeof(NextBuildAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action) =>
        MacroHandlerSupport.CheckOptionalId((action as NextBuildAction)?.LayerId, "layerId");

    /// <inheritdoc />
    public MacroStepResult Build(MacroAction action, MacroRunContext context, out LiveCommand? command)
    {
        command = null;
        var next = (NextBuildAction)action;
        string id = next.LayerId ?? BuiltInLayerIds.Slide;
        MacroStepResult? failure = MacroHandlerSupport.ResolveLayer(_catalog, id, action, context, out LayerId layer);
        if (failure is not null)
            return failure;

        if (_catalog.LayerRole(id) is not { } role)
            return MacroHandlerSupport.Unknown(action, context, "layer", id);

        command = LiveCommandExecutor.NextBuild(layer, role, next.Delta, context.Source) with { CorrelationId = context.CorrelationId };
        return MacroHandlerSupport.Succeeded(action, context);
    }
}
