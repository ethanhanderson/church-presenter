namespace ChurchPresenter.Services.Media;

/// <summary>
/// Operator transport target shown by the media controls card (MED-020). Target name: <c>TransportLane</c> (C502).
/// Controls and snapshots for one lane never read or change another lane's players, Looks, or clears (I102).
/// </summary>
public enum MediaPlaybackTarget
{
    MediaFiles,
    AudioFiles,
    Announcements,
}
