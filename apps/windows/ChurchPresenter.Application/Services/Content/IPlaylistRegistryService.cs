namespace ChurchPresenter.Services.Content;

/// <summary>
/// Reads and writes the structured playlist registry stored as
/// <c>Playlists/Index.json</c> (entries and playlist folders) + <c>Playlists/{FolderName}/Playlist.json</c> under the content root.
/// The folder name is the sanitized playlist name (<c>_2</c>, <c>_3</c> on collision); the id lives only in JSON (I56).
/// <see cref="ICatalogService"/> is the only production caller.
/// </summary>
public interface IPlaylistRegistryService
{
    /// <summary>Loads the playlists index without loading per-playlist manifests. Ensures: a missing or invalid file returns an empty index; reads only.</summary>
    Task<DomainIndex> LoadIndexAsync(CancellationToken cancellationToken = default);

    /// <summary>Saves the playlists index. Ensures: the file holds exactly <paramref name="index"/> (entries and folders) in order. Gap: C304.</summary>
    Task SaveIndexAsync(DomainIndex index, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads all playlist manifests, deriving metadata from the index when manifests are missing.
    /// Ensures: one manifest per index entry with a non-empty id, in index order; reads only.
    /// </summary>
    Task<IReadOnlyList<PlaylistManifest>> LoadAllAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads a single playlist manifest by id; returns <c>null</c> when not found.
    /// Ensures: items keep file order, duplicates included (I6); reads only.
    /// </summary>
    Task<PlaylistManifest?> LoadAsync(string playlistId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves a playlist manifest and updates the index entry.
    /// Requires: non-empty <c>playlist.Id</c>.
    /// Ensures: item order, item ids, and missing occurrences are written as given (I6, I7); a rename moves the folder; the
    /// index entry is updated in place or appended; other playlists do not change; the next <see cref="LoadAsync"/> returns the
    /// saved items in order (I67). Gap: C304.
    /// </summary>
    Task SaveAsync(PlaylistManifest playlist, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a playlist manifest and its folder, and removes the entry from the index.
    /// Ensures: referenced presentations and media files are not touched (LIB-019, I52).
    /// </summary>
    Task DeleteAsync(string playlistId, CancellationToken cancellationToken = default);

    /// <summary>Returns <c>true</c> when at least an index file exists in the Playlists root.</summary>
    bool RegistryExists();
}
