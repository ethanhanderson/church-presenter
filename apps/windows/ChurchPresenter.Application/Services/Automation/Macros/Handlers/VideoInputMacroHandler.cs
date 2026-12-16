using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Commands;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>
/// Handles <see cref="VideoInputAction"/>: takes a live input to a layer through <see cref="ICueDispatcher.DispatchLiveInputCueAsync"/>. A null layer is the
/// built-in live-video layer. The layer must accept live video; the dispatcher rejects one that does not and moves nothing (I153).
/// Gap: C105 (the dispatch carries the source but no correlation id).
/// </summary>
public sealed class VideoInputMacroHandler(IMacroReferenceCatalog catalog, ICueDispatcher dispatcher) : IMacroEffectHandler
{
    private readonly IMacroReferenceCatalog _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    private readonly ICueDispatcher _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

    /// <inheritdoc />
    public Type ActionType => typeof(VideoInputAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action)
    {
        var input = action as VideoInputAction;
        MacroValidationResult id = MacroHandlerSupport.CheckId(input?.InputId, "inputId");
        return id.IsValid ? MacroHandlerSupport.CheckOptionalId(input!.LayerId, "layerId") : id;
    }

    /// <inheritdoc />
    public Task<MacroStepResult> ExecuteAsync(MacroAction action, MacroRunContext context, IMacroRunScope scope) =>
        MacroHandlerSupport.GuardAsync(this, action, context, () => RunAsync((VideoInputAction)action, context));

    private async Task<MacroStepResult> RunAsync(VideoInputAction input, MacroRunContext context)
    {
        if (!_catalog.LiveInputExists(input.InputId))
            return MacroHandlerSupport.Unknown(input, context, "live input", input.InputId);

        MacroStepResult? failure = MacroHandlerSupport.ResolveLayer(_catalog, input.LayerId ?? BuiltInLayerIds.LiveVideo, input, context, out LayerId layer);
        if (failure is not null)
            return failure;

        DispatchReceipt receipt = await _dispatcher.DispatchLiveInputCueAsync(input.InputId, layer, context.Source, context.CancellationToken).ConfigureAwait(false);
        return MacroHandlerSupport.FromReceipt(input, context, receipt);
    }
}
