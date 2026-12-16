using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Media;

namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>A prepared Media Bin item cue and the destination layer stored on the item.</summary>
/// <param name="Cue">The prepared cue the pipeline takes.</param>
/// <param name="DestinationLayerId">The item's stored destination layer (<c>MediaLibraryItem.DestinationLayerId</c>), or null for the default layer.</param>
public sealed record MacroMediaItemCue(PreparedMediaCue Cue, string? DestinationLayerId);

/// <summary>
/// The read-only port that turns a stored audio cue id, Media Bin item id, or live input id into what the pipeline takes.
/// The <c>audioCue</c>, <c>mediaItem</c>, and <c>videoInput</c> effect handlers call it when the step runs (I161), then dispatch the
/// result through <c>ICueDispatcher</c> with the run's source and correlation id. It never dispatches and never writes (I167).
/// Implemented outside this folder by <c>Services/Automation/MacroMediaSource.cs</c> (in DI).
/// </summary>
/// <remarks>Ensures for every member: reads the current media library or input catalog (no cache); an unknown, empty, or white-space id
/// returns null; ids compare case-insensitively; honours the token; never throws except <c>OperationCanceledException</c>.</remarks>
public interface IMacroMediaSource
{
    /// <summary>
    /// Prepares an Audio Bin cue (a media library item) for the audio lane, as the operator's Audio Bin trigger does.
    /// Ensures: the cue targets the audio lane, unmuted, autoplay; with <paramref name="fadeIn"/> a fade transition of
    /// <see cref="AudioFadeInSeconds"/>, else a cut. Null when the item is not found or cannot be prepared.
    /// </summary>
    Task<PreparedMediaCue?> ResolveAudioCueAsync(string audioCueId, bool fadeIn, CancellationToken cancellationToken);

    /// <summary>Prepares a Media Bin item with its stored cue defaults, and returns the stored destination with it. Null when not found or not prepared.</summary>
    Task<MacroMediaItemCue?> ResolveMediaItemAsync(string mediaItemId, CancellationToken cancellationToken);

    /// <summary>
    /// Prepares a live video input through the live-video cue path (<c>CueKind.LiveVideo</c>, the same payload as
    /// <c>CuePreparationCoordinator</c> builds). Null when <c>ILiveInputCatalog.Resolve</c> knows no such input.
    /// </summary>
    Task<RenderPayloadDescriptor?> ResolveLiveInputAsync(string inputId, CancellationToken cancellationToken);

    /// <summary>The fade-in length of an audio cue action with <c>FadeIn</c> (the operator Audio Bin default).</summary>
    public const double AudioFadeInSeconds = 0.5;
}
