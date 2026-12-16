namespace ChurchPresenter.Services.Content;

/// <summary>
/// Reads and writes the structured library registry stored as
/// <c>Libraries/Index.json</c> + <c>Libraries/{FolderName}/Library.json</c> under the content root.
/// The folder name is the sanitized library name (<c>_2</c>, <c>_3</c> on collision), recorded in the index entry
/// <c>folderName</c>; the id lives only in JSON (I56). <see cref="ICatalogService"/> is the only production caller.
/// </summary>
public interface ILibraryRegistryService
{
    /// <summary>Loads the libraries index without loading per-library manifests. Ensures: a missing or invalid file returns an empty index; reads only.</summary>
    Task<DomainIndex> LoadIndexAsync(CancellationToken cancellationToken = default);

    /// <summary>Saves the libraries index. Ensures: the file holds exactly <paramref name="index"/>, entries in the given order. Gap: C304.</summary>
    Task SaveIndexAsync(DomainIndex index, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads all library manifests, deriving metadata from the index when manifests are missing.
    /// Ensures: one manifest per index entry with a non-empty id, in index order; an entry without a manifest file yields a
    /// manifest built from the entry (no presentations); reads only.
    /// </summary>
    Task<IReadOnlyList<LibraryManifest>> LoadAllAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads a single library manifest by id; returns <c>null</c> when not found.
    /// Ensures: a blank manifest name reads as the id; <c>presentations</c> is never null; reads only.
    /// </summary>
    Task<LibraryManifest?> LoadAsync(string libraryId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves a library manifest and updates the index entry.
    /// Requires: non-empty <c>library.Id</c>.
    /// Ensures: sets <c>UpdatedAt</c> to now; when the name maps to another folder, the old folder is moved (keeps its files);
    /// writes <c>Library.json</c>, then updates the index entry in place (a new id is appended at the end); other entries and
    /// manifests do not change; the next <see cref="LoadAsync"/> returns the saved manifest (I67). Gap: C304.
    /// </summary>
    Task SaveAsync(LibraryManifest library, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a library manifest and its folder, and removes the entry from the index.
    /// Ensures: presentation folders under <c>Presentations/</c> and files under <c>Media/</c> are not touched (I52); a locked
    /// folder is logged and the index entry is still removed; an unknown id changes nothing but the index rewrite.
    /// </summary>
    Task DeleteAsync(string libraryId, CancellationToken cancellationToken = default);

    /// <summary>Returns <c>true</c> when at least an index file exists in the Libraries root.</summary>
    bool RegistryExists();
}
