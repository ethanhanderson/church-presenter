using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Commands;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>
/// Handles <see cref="ReleaseClearAction"/>: releases the clear override of the named layers through <see cref="ICueDispatcher.ReleaseClearedLayersAsync"/>.
/// No LiveCommand kind exists for a release, so this is an effect handler. Gap: C105 (the release takes no source or correlation id).
/// </summary>
public sealed class ReleaseClearMacroHandler(IMacroReferenceCatalog catalog, ICueDispatcher dispatcher) : IMacroEffectHandler
{
    private readonly IMacroReferenceCatalog _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    private readonly ICueDispatcher _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

    /// <inheritdoc />
    public Type ActionType => typeof(ReleaseClearAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action) =>
        MacroHandlerSupport.CheckIdList((action as ReleaseClearAction)?.LayerIds, "layerIds");

    /// <inheritdoc />
    public Task<MacroStepResult> ExecuteAsync(MacroAction action, MacroRunContext context, IMacroRunScope scope) =>
        MacroHandlerSupport.GuardAsync(this, action, context, () => RunAsync(action, context));

    private async Task<MacroStepResult> RunAsync(MacroAction action, MacroRunContext context)
    {
        List<LayerId> layers = [];
        foreach (string id in ((ReleaseClearAction)action).LayerIds)
        {
            MacroStepResult? failure = MacroHandlerSupport.ResolveLayer(_catalog, id, action, context, out LayerId layer);
            if (failure is not null)
                return failure;

            if (!layers.Contains(layer))
                layers.Add(layer);
        }

        DispatchReceipt receipt = await _dispatcher.ReleaseClearedLayersAsync(layers, context.CancellationToken).ConfigureAwait(false);
        return MacroHandlerSupport.FromReceipt(action, context, receipt);
    }
}
