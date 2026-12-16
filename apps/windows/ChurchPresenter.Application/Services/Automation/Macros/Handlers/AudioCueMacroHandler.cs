using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Models.Media;

namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>
/// Handles <see cref="AudioCueAction"/>: resolves the cue through <see cref="IMacroMediaSource"/> when the step runs (I161), dispatches it to the audio lane, then
/// releases the audio layer clear override after a successful dispatch (with no token and ignoring its receipt, since the audio is already live), as the operator Audio Bin trigger does. Gap: C105 (a media dispatch carries the source but no correlation id; the release carries neither).
/// </summary>
public sealed class AudioCueMacroHandler(IMacroMediaSource media, ICueDispatcher dispatcher) : IMacroEffectHandler
{
    private readonly IMacroMediaSource _media = media ?? throw new ArgumentNullException(nameof(media));
    private readonly ICueDispatcher _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));

    /// <inheritdoc />
    public Type ActionType => typeof(AudioCueAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action) =>
        MacroHandlerSupport.CheckId((action as AudioCueAction)?.AudioCueId, "audioCueId");

    /// <inheritdoc />
    public Task<MacroStepResult> ExecuteAsync(MacroAction action, MacroRunContext context, IMacroRunScope scope) =>
        MacroHandlerSupport.GuardAsync(this, action, context, () => RunAsync((AudioCueAction)action, context));

    private async Task<MacroStepResult> RunAsync(AudioCueAction audio, MacroRunContext context)
    {
        CancellationToken token = context.CancellationToken;
        PreparedMediaCue? cue = await _media.ResolveAudioCueAsync(audio.AudioCueId, audio.FadeIn, token).ConfigureAwait(false);
        if (cue is null)
            return MacroHandlerSupport.Unknown(audio, context, "audio cue", audio.AudioCueId);

        var lane = new LayerId(BuiltInLayerIds.Audio);
        DispatchReceipt receipt = await _dispatcher.DispatchMediaCueAsync(cue, lane, context.Source, token).ConfigureAwait(false);
        MacroStepResult result = MacroHandlerSupport.FromReceipt(audio, context, receipt);
        if (result.Outcome == MacroStepOutcome.Succeeded)
            await ReleaseAsync(lane).ConfigureAwait(false);

        return result;
    }

    private async Task ReleaseAsync(LayerId lane)
    {
        try
        {
            await _dispatcher.ReleaseClearedLayersAsync([lane], CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Trace.TraceWarning($"Macro audio cue release failed: {exception.Message}");
        }
    }
}
