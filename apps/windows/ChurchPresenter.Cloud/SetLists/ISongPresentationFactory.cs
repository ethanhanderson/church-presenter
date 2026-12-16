namespace ChurchPresenter.Cloud.SetLists;

/// <summary>Creates a presentation from song lyrics. Not registered in DI. Gap: C714.</summary>
public interface ISongPresentationFactory
{
    /// <summary>Creates one presentation in the library.</summary>
    /// <remarks>
    /// Requires: <paramref name="libraryId"/> names an existing library.
    /// Ensures: returns the new presentation id; the folder name is unique and sanitized; the arrangement of the song is kept.
    /// </remarks>
    Task<string> CreateFromLyricsAsync(ExternalSetSong song, string libraryId, CancellationToken cancellationToken = default);
}
