using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Layers;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>Handles <see cref="ClearLayersAction"/>: one clear command for the named layers (I161, I162).</summary>
public sealed class ClearLayersMacroHandler(IMacroReferenceCatalog catalog) : IMacroCommandHandler
{
    private readonly IMacroReferenceCatalog _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));

    /// <inheritdoc />
    public Type ActionType => typeof(ClearLayersAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action)
    {
        IReadOnlyList<string>? ids = (action as ClearLayersAction)?.LayerIds;
        if (ids is null || ids.Count == 0)
            return MacroHandlerSupport.Invalid("layerIds", "Choose at least one layer.");

        for (int index = 0; index < ids.Count; index++)
        {
            if (string.IsNullOrWhiteSpace(ids[index]))
                return MacroHandlerSupport.Invalid($"layerIds[{index}]", "One layer choice is empty. Choose a layer or remove it.");
        }

        return MacroValidationResult.Valid;
    }

    /// <inheritdoc />
    public MacroStepResult Build(MacroAction action, MacroRunContext context, out LiveCommand? command)
    {
        command = null;
        var clear = (ClearLayersAction)action;
        List<LayerId> layers = [];
        foreach (string id in clear.LayerIds)
        {
            if (!_catalog.LayerExists(id) || !LayerId.TryNormalize(id, out LayerId layer))
                return MacroHandlerSupport.Unknown(action, context, "layer", id);

            if (!_catalog.LayerEnabled(id))
                return MacroHandlerSupport.Failed(action, context, MacroStepError.DisabledReference, $"layer '{id}' is disabled");

            if (!layers.Contains(layer))
                layers.Add(layer);
        }

        command = LiveCommandExecutor.ClearLayers(layers, context.Source) with { CorrelationId = context.CorrelationId };
        return MacroHandlerSupport.Succeeded(action, context);
    }
}
