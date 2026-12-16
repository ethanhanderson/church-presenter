namespace ChurchPresenter.Backend.Content;

/// <summary>
/// Supported playlist item categories.
/// Target: Presentation, Media, Header, Placeholder, Cue, VideoStream, AudioStream (LIB-009); no external-plan kind. See I54. Gap: C315.
/// </summary>
public enum PlaylistItemKind
{
    PresentationReference,
    MediaReference,
    Header,
    Placeholder,
    ExternalPlanReference,
    Cue,
    VideoStream,
    AudioStream,
}
