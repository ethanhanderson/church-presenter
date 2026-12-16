using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Commands;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>
/// Handles <see cref="MediaItemAction"/>: resolves the item through <see cref="IMacroMediaSource"/> when the step runs (I161) and dispatches it. The layer is the action's layer,
/// else the item's stored destination, else the default media layer (null; I153). An explicit or stored layer is checked through <see cref="IMacroReferenceCatalog"/> (UnknownReference, DisabledReference); a layer the dispatcher rejects gives a failed receipt and moves nothing. Gap: C105 (no correlation id on the dispatch).
/// </summary>
public sealed class MediaItemMacroHandler(IMacroReferenceCatalog catalog, IMacroMediaSource media, ICueDispatcher dispatcher) : IMacroEffectHandler
{
    private readonly IMacroReferenceCatalog _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    private readonly IMacroMediaSource _media = media ?? throw new ArgumentNullException(nameof(media));
    private readonly ICueDispatcher _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

    /// <inheritdoc />
    public Type ActionType => typeof(MediaItemAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action)
    {
        var item = action as MediaItemAction;
        MacroValidationResult id = MacroHandlerSupport.CheckId(item?.MediaItemId, "mediaItemId");
        return id.IsValid ? MacroHandlerSupport.CheckOptionalId(item!.LayerId, "layerId") : id;
    }

    /// <inheritdoc />
    public Task<MacroStepResult> ExecuteAsync(MacroAction action, MacroRunContext context, IMacroRunScope scope) =>
        MacroHandlerSupport.GuardAsync(this, action, context, () => RunAsync((MediaItemAction)action, context));

    private async Task<MacroStepResult> RunAsync(MediaItemAction item, MacroRunContext context)
    {
        CancellationToken token = context.CancellationToken;
        MacroMediaItemCue? resolved = await _media.ResolveMediaItemAsync(item.MediaItemId, token).ConfigureAwait(false);
        if (resolved is null)
            return MacroHandlerSupport.Unknown(item, context, "media item", item.MediaItemId);

        string? layerText = item.LayerId ?? resolved.DestinationLayerId;
        LayerId? layer = null;
        if (layerText is not null)
        {
            MacroStepResult? failure = MacroHandlerSupport.ResolveLayer(_catalog, layerText, item, context, out LayerId parsed);
            if (failure is not null)
                return failure;

            layer = parsed;
        }

        DispatchReceipt receipt = await _dispatcher.DispatchMediaCueAsync(resolved.Cue, layer, context.Source, token).ConfigureAwait(false);
        return MacroHandlerSupport.FromReceipt(item, context, receipt);
    }
}
