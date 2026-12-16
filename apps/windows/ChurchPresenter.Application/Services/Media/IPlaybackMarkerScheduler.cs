using ChurchPresenter.Backend.Media;

namespace ChurchPresenter.Services.Media;

/// <summary>
/// Fires playback-marker actions for the live video/audio cue of one transport lane (MED-036, MED-037).
/// Not registered in DI yet.
/// </summary>
public interface IPlaybackMarkerScheduler
{
    /// <summary>
    /// Ensures: markers from <see cref="PlaybackMarkerCrossing.Crossed"/> submit their actions to the shared live command bus
    /// with source kind <c>PlaybackMarker</c> (request C514); never runs actions inline.
    /// Ensures: returns without waiting for the bus; tick handling never blocks the executor (M §6).
    /// Ensures: ignores slide-element media (I99) and lanes other than <paramref name="lane"/> (I102).
    /// </summary>
    void OnPositionChanged(MediaPlaybackTarget lane, string cueId, TimeSpan previous, TimeSpan current, bool isJump);
}
