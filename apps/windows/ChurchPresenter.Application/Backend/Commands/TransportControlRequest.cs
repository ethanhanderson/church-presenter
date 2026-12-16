using ChurchPresenter.Services.Media;

namespace ChurchPresenter.Backend.Commands;

/// <summary>
/// Media transport verb carried by a target <c>LiveCommandKind.TransportControl</c> command (skeleton stub, REQ-RT-013).
/// </summary>
public enum TransportVerb
{
    /// <summary>Start or resume playback.</summary>
    Play,

    /// <summary>Pause playback without unbinding the player.</summary>
    Pause,

    /// <summary>Move the playhead to <see cref="TransportControlRequest.Position"/>.</summary>
    Seek,

    /// <summary>Move to the start and play.</summary>
    Restart,

    /// <summary>Move to a playback marker and run its actions.</summary>
    JumpToMarker,
}

/// <summary>
/// Transport request on one transport lane (Presentation/Media Files, Audio Files, Announcements).
/// Requires: <see cref="Position"/> is set for <see cref="TransportVerb.Seek"/>; <see cref="MarkerId"/> is set for
/// <see cref="TransportVerb.JumpToMarker"/>.
/// Ensures (target): the executor acts only on players of <see cref="Lane"/>; it never changes the Look,
/// clears a layer, retargets, or changes selection. See CAVEATS C102.
/// </summary>
/// <param name="Lane">Transport lane the operator selected.</param>
/// <param name="Verb">Transport action.</param>
/// <param name="Position">Target position for a seek.</param>
/// <param name="MarkerId">Stable marker id for a marker jump.</param>
public sealed record TransportControlRequest(
    MediaPlaybackTarget Lane,
    TransportVerb Verb,
    TimeSpan? Position = null,
    string? MarkerId = null);
