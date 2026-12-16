namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>Why a sidebar catalog command did not succeed.</summary>
public enum SidebarCommandError
{
    None,
    NotFound,
    NameEmpty,
    InvalidTarget,
    InvalidUrl,
    CycleDetected,

    /// <summary>A header color is not <c>#RRGGBB</c>. Added after the skeleton was frozen; it is the only new member.</summary>
    InvalidColor,

    /// <summary>The media file for a row cannot be found, so nothing was dispatched. Added after the skeleton was frozen.</summary>
    SourceMissing,

    /// <summary>The cue dispatcher refused the command. Added after the skeleton was frozen.</summary>
    DispatchFailed,
}

/// <summary>Outcome of a sidebar catalog command. <see cref="AffectedIds"/> lists ids the UI should select or refresh.</summary>
public sealed record SidebarCommandResult(
    bool Success,
    SidebarCommandError Error,
    IReadOnlyList<string> AffectedIds,
    string? Message = null)
{
    public static SidebarCommandResult Ok(params string[] affectedIds) =>
        new(true, SidebarCommandError.None, affectedIds);

    public static SidebarCommandResult Fail(SidebarCommandError error) =>
        new(false, error, Array.Empty<string>());

    /// <summary>A failure with a reason from the layer that rejected the command. The notice bar shows it in place of the generic text (I153).</summary>
    public static SidebarCommandResult Fail(SidebarCommandError error, string? message) =>
        new(false, error, Array.Empty<string>(), message);
}

/// <summary>
/// Every catalog mutation the Show sidebar makes (LIB-077, invariant I4).
/// Each command saves through <see cref="ICatalogService"/> and publishes on the content change bus.
/// A failed command changes nothing and returns the reason; it does not throw for bad user input.
/// Presentation-document operations stay in <see cref="IPresentationItemActionService"/>.
/// </summary>
public interface ISidebarCatalogCommands
{
    // Libraries

    /// <summary>Creates a library. A null or empty name gets a unique default (LIB-056). Affected: the new id.</summary>
    Task<SidebarCommandResult> CreateLibraryAsync(string? name, CancellationToken cancellationToken);

    /// <summary>Renames a library. Fails with <see cref="SidebarCommandError.NameEmpty"/> for a blank name.</summary>
    Task<SidebarCommandResult> RenameLibraryAsync(string libraryId, string newName, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a library and every presentation it owns, including the files and the playlist occurrences that
    /// point at them (LIB-005, LIB-019). It is destructive; callers confirm first.
    /// </summary>
    Task<SidebarCommandResult> DeleteLibraryAsync(string libraryId, CancellationToken cancellationToken);

    /// <summary>Moves a library to <paramref name="newIndex"/> among libraries (LIB-060).</summary>
    Task<SidebarCommandResult> ReorderLibraryAsync(string libraryId, int newIndex, CancellationToken cancellationToken);

    /// <summary>Moves a presentation to <paramref name="newIndex"/> inside a library and persists library order (LIB-069).</summary>
    Task<SidebarCommandResult> ReorderLibraryPresentationAsync(string libraryId, string presentationPath, int newIndex, CancellationToken cancellationToken);

    // Playlist folders

    /// <summary>Creates a folder under <paramref name="parentFolderId"/>, or at the root when null (LIB-056).</summary>
    Task<SidebarCommandResult> CreateFolderAsync(string? parentFolderId, string? name, CancellationToken cancellationToken);

    /// <summary>Renames a folder.</summary>
    Task<SidebarCommandResult> RenameFolderAsync(string folderId, string newName, CancellationToken cancellationToken);

    /// <summary>Deletes a folder with every playlist and folder inside it. Library presentations remain (LIB-061).</summary>
    Task<SidebarCommandResult> DeleteFolderAsync(string folderId, CancellationToken cancellationToken);

    /// <summary>Duplicates a folder subtree with new ids (LIB-061, LIB-038). Affected: the new root folder id.</summary>
    Task<SidebarCommandResult> DuplicateFolderAsync(string folderId, CancellationToken cancellationToken);

    /// <summary>
    /// Moves a folder under <paramref name="newParentFolderId"/> (null for the root) at <paramref name="index"/>.
    /// Fails with <see cref="SidebarCommandError.CycleDetected"/> for a move into itself or a descendant (LIB-060, I5).
    /// </summary>
    Task<SidebarCommandResult> MoveFolderAsync(string folderId, string? newParentFolderId, int index, CancellationToken cancellationToken);

    // Playlists

    /// <summary>Creates a playlist in a folder, or at the root when <paramref name="folderId"/> is null (LIB-056).</summary>
    Task<SidebarCommandResult> CreatePlaylistAsync(string? folderId, string? name, CancellationToken cancellationToken);

    /// <summary>Renames a playlist.</summary>
    Task<SidebarCommandResult> RenamePlaylistAsync(string playlistId, string newName, CancellationToken cancellationToken);

    /// <summary>Deletes a playlist record. Presentations stay (LIB-CON-003).</summary>
    Task<SidebarCommandResult> DeletePlaylistAsync(string playlistId, CancellationToken cancellationToken);

    /// <summary>Duplicates a playlist with new playlist and item ids (LIB-038).</summary>
    Task<SidebarCommandResult> DuplicatePlaylistAsync(string playlistId, CancellationToken cancellationToken);

    /// <summary>Moves a playlist into a folder (null for the root) at <paramref name="index"/> (LIB-060).</summary>
    Task<SidebarCommandResult> MovePlaylistAsync(string playlistId, string? folderId, int index, CancellationToken cancellationToken);

    /// <summary>Saves a copy of a playlist as a template (LIB-059).</summary>
    Task<SidebarCommandResult> SavePlaylistAsTemplateAsync(string playlistId, string templateName, CancellationToken cancellationToken);

    /// <summary>Creates a playlist from a template in a folder or at the root (LIB-056).</summary>
    Task<SidebarCommandResult> CreatePlaylistFromTemplateAsync(string templateId, string? folderId, string? name, CancellationToken cancellationToken);

    // Playlist items. A null insertIndex appends (LIB-063).

    /// <summary>Adds a header row.</summary>
    Task<SidebarCommandResult> AddHeaderAsync(string playlistId, string label, int? insertIndex, CancellationToken cancellationToken);

    /// <summary>Adds a placeholder row.</summary>
    Task<SidebarCommandResult> AddPlaceholderAsync(string playlistId, string label, int? insertIndex, CancellationToken cancellationToken);

    /// <summary>Adds a cue row with no actions.</summary>
    Task<SidebarCommandResult> AddCueAsync(string playlistId, string label, int? insertIndex, CancellationToken cancellationToken);

    /// <summary>Adds a media row for a Media Bin cue id or a media file path.</summary>
    Task<SidebarCommandResult> AddMediaAsync(string playlistId, string mediaCueIdOrPath, string? label, int? insertIndex, CancellationToken cancellationToken);

    /// <summary>Adds a video stream row. Fails with <see cref="SidebarCommandError.InvalidUrl"/> for a scheme outside LIB-009b.</summary>
    Task<SidebarCommandResult> AddVideoStreamAsync(string playlistId, string label, string url, int? insertIndex, CancellationToken cancellationToken);

    /// <summary>Adds an audio stream row. Same URL rule as <see cref="AddVideoStreamAsync"/>.</summary>
    Task<SidebarCommandResult> AddAudioStreamAsync(string playlistId, string label, string url, int? insertIndex, CancellationToken cancellationToken);

    /// <summary>Renames a header, placeholder, cue, media, or stream row. Item ids do not change (I6).</summary>
    Task<SidebarCommandResult> RenameItemAsync(string playlistId, string itemId, string newLabel, CancellationToken cancellationToken);

    /// <summary>Sets the hidden flag on many rows (LIB-066).</summary>
    Task<SidebarCommandResult> SetItemsHiddenAsync(string playlistId, IReadOnlyList<string> itemIds, bool hidden, CancellationToken cancellationToken);

    /// <summary>Sets a header color as <c>#RRGGBB</c>, or clears it when null (LIB-065).</summary>
    Task<SidebarCommandResult> SetHeaderColorAsync(string playlistId, string itemId, string? colorHex, CancellationToken cancellationToken);

    /// <summary>Removes occurrences from a playlist (LIB-019).</summary>
    Task<SidebarCommandResult> RemoveItemsAsync(string playlistId, IReadOnlyList<string> itemIds, CancellationToken cancellationToken);

    /// <summary>Moves rows so the first lands at <paramref name="insertIndex"/>. Relative order of the moved rows is kept (LIB-069).</summary>
    Task<SidebarCommandResult> MoveItemsAsync(string playlistId, IReadOnlyList<string> itemIds, int insertIndex, CancellationToken cancellationToken);

    /// <summary>Duplicates rows after the last selected row with new item ids. Affected: the new ids.</summary>
    Task<SidebarCommandResult> DuplicateItemsAsync(string playlistId, IReadOnlyList<string> itemIds, CancellationToken cancellationToken);

    /// <summary>Appends an action to a cue or header row (LIB-009a). Uses the same record as slide actions.</summary>
    Task<SidebarCommandResult> AddItemActionAsync(string playlistId, string itemId, SlideActionDefinition action, CancellationToken cancellationToken);

    /// <summary>Removes one action from a cue or header row by action id.</summary>
    Task<SidebarCommandResult> RemoveItemActionAsync(string playlistId, string itemId, string actionId, CancellationToken cancellationToken);

    /// <summary>Changes the URL of a stream row. Same URL rule as <see cref="AddVideoStreamAsync"/>.</summary>
    Task<SidebarCommandResult> SetStreamUrlAsync(string playlistId, string itemId, string url, CancellationToken cancellationToken);

    /// <summary>Links a placeholder to a library presentation (LIB-047).</summary>
    Task<SidebarCommandResult> LinkPlaceholderAsync(string playlistId, string itemId, string presentationPath, CancellationToken cancellationToken);
    /// <summary>
    /// Points a media row or a presentation occurrence at a new source (LIB-070 Relink). The item id, label, hidden flag,
    /// and overrides stay as they are. Fails with <see cref="SidebarCommandError.InvalidTarget"/> for other row kinds and
    /// with <see cref="SidebarCommandError.SourceMissing"/> when <paramref name="newSourcePath"/> does not exist.
    /// </summary>
    Task<SidebarCommandResult> RelinkItemAsync(string playlistId, string itemId, string newSourcePath, CancellationToken cancellationToken);
}
