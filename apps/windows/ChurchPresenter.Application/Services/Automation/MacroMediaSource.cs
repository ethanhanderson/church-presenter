using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Media;

namespace ChurchPresenter.Services.Automation;

/// <summary>
/// <see cref="IMacroMediaSource"/> over the media library, cue preparation, and the cue preparation coordinator (live inputs).
/// Lives outside <c>Services/Automation/Macros/</c> because it reads the media library (I167). In DI (<c>Hosting/MacroServiceRegistration.cs</c>).
/// Ensures: <see cref="ResolveAudioCueAsync"/> finds the item and shapes the audio lane cue through <see cref="MediaBinCues"/>, the same helpers
/// <c>ShowControlsService.TriggerAudioCueAsync</c> uses, so a macro audio cue and an operator Audio Bin trigger play alike.
/// Ensures: <see cref="ResolveMediaItemAsync"/> prepares the item with <see cref="ICuePreparationService.PrepareMediaCue"/>, as the Media panel does.
/// Ensures: <see cref="ResolveLiveInputAsync"/> asks the coordinator for the same <c>CueKind.LiveVideo</c> request that
/// <c>ICueDispatcher.DispatchLiveInputCueAsync</c> sends.
/// </summary>
public sealed class MacroMediaSource(
    IMediaLibraryService mediaLibrary,
    ICuePreparationService cuePreparation,
    ICuePreparationCoordinator preparationCoordinator) : IMacroMediaSource
{
    private readonly IMediaLibraryService _mediaLibrary = mediaLibrary ?? throw new ArgumentNullException(nameof(mediaLibrary));
    private readonly ICuePreparationService _cuePreparation = cuePreparation ?? throw new ArgumentNullException(nameof(cuePreparation));
    private readonly ICuePreparationCoordinator _preparationCoordinator = preparationCoordinator ?? throw new ArgumentNullException(nameof(preparationCoordinator));

    /// <inheritdoc />
    public async Task<PreparedMediaCue?> ResolveAudioCueAsync(string audioCueId, bool fadeIn, CancellationToken cancellationToken)
    {
        MediaLibraryItem? item = await MediaBinCues.FindItemAsync(_mediaLibrary, audioCueId, cancellationToken).ConfigureAwait(false);
        if (item == null)
            return null;

        double fadeSeconds = fadeIn ? IMacroMediaSource.AudioFadeInSeconds : 0;
        return _cuePreparation.PrepareMediaCue(MediaBinCues.ForAudioLane(item, fadeSeconds));
    }

    /// <inheritdoc />
    public async Task<MacroMediaItemCue?> ResolveMediaItemAsync(string mediaItemId, CancellationToken cancellationToken)
    {
        MediaLibraryItem? item = await MediaBinCues.FindItemAsync(_mediaLibrary, mediaItemId, cancellationToken).ConfigureAwait(false);
        if (item == null)
            return null;

        PreparedMediaCue? cue = _cuePreparation.PrepareMediaCue(item);
        return cue == null ? null : new MacroMediaItemCue(cue, item.DestinationLayerId);
    }

    /// <inheritdoc />
    public async Task<RenderPayloadDescriptor?> ResolveLiveInputAsync(string inputId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(inputId))
            return null;

        PreparedCueRecord? record = await _preparationCoordinator.PrepareAsync(
            new CueRequest
            {
                CueKind = CueKind.LiveVideo,
                Layer = OutputLayerKind.LiveVideo,
                ContentRef = new ContentRef { Kind = ContentRefKind.MediaAsset, Id = inputId },
            },
            cancellationToken).ConfigureAwait(false);
        return record?.Payload;
    }
}
