namespace ChurchPresenter.Backend.Media;

/// <summary>
/// Timecode marker on a video or audio bin/layer cue (MED-036). Never on images or slide-element media (I99).
/// Gap: C513 (cues do not store markers yet).
/// ActionIds are native action ids that fire when playback crosses the marker.
/// PerformActionsOnJump: a transport jump to this marker also fires its actions (MED-037).
/// </summary>
public sealed record PlaybackMarker(
    string MarkerId,
    TimeSpan Time,
    string? Name,
    string? Color,
    string? Icon,
    IReadOnlyList<string> ActionIds,
    bool PerformActionsOnJump);

/// <summary>Which markers fire for one position change (MED-037).</summary>
public static class PlaybackMarkerCrossing
{
    /// <summary>
    /// Requires: <paramref name="markers"/> belong to one video or audio cue.
    /// Ensures: forward play returns markers with previous &lt; Time &lt;= current, in time order.
    /// Ensures: a backward seek returns none; a jump returns the jump target only when <see cref="PlaybackMarker.PerformActionsOnJump"/>.
    /// Ensures: pure; never blocks.
    /// </summary>
    public static IReadOnlyList<PlaybackMarker> Crossed(
        IReadOnlyList<PlaybackMarker> markers,
        TimeSpan previous,
        TimeSpan current,
        bool isJump) =>
        throw new NotImplementedException("Skeleton stub: playback marker crossing (MED-037).");
}
