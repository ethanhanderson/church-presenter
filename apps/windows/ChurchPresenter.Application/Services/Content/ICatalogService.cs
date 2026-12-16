namespace ChurchPresenter.Services.Content;

/// <summary>
/// Libraries and playlists persisted as JSON beside the document content root.
/// This is the catalog repository over the daily store (the app's database): <c>Libraries/Index.json</c>,
/// <c>Libraries/{Name}/Library.json</c>, <c>Playlists/Index.json</c> (with playlist folders), <c>Playlists/{Name}/Playlist.json</c>.
/// Folder names are human titles; ids live only in JSON (I56). Only this service writes those files (through the registries).
/// </summary>
public interface ICatalogService
{
    /// <summary>
    /// Gets the in-memory catalog model. Library order = <c>Libraries/Index.json</c> entry order; playlist order =
    /// <c>Playlists/Index.json</c> entry order; item order = the manifest <c>items</c> order.
    /// Callers mutate it and then call <see cref="SaveAsync"/>; until then the disk is unchanged.
    /// </summary>
    CatalogDto Catalog { get; }

    /// <summary>
    /// Loads catalog files from disk, creating defaults when empty.
    /// Ensures (Default, Startup): creates the content-root layout; migrates legacy <c>.cpres</c> archives under
    /// <c>Presentations/</c> to folders and remaps catalog paths; drops library rows whose presentation is not on disk
    /// (LIB-006) but keeps every playlist occurrence, missing or not (I7); adds an auto library for unassigned presentations;
    /// writes the normalized catalog back; publishes one <c>CatalogRefreshed</c>. A second Startup call in one process is a no-op.
    /// Ensures (Default, Startup): moves a <c>.cpres</c> file, or a folder that opens as a presentation, from outside
    /// <c>Presentations/</c> into it; moves no other folder, so <c>Configurations/</c> stays in place. See I68.
    /// Ensures (ExternalSync): reads and normalizes in memory only; writes no file and publishes nothing (no watcher loop).
    /// Ensures: replaces <see cref="Catalog"/> with a new object; a write by <see cref="SaveAsync"/> of any instance over the same
    /// root is visible to the next load. See I67.
    /// </summary>
    /// <returns>A task that completes when loading finishes.</returns>
    Task LoadAsync(ContentMaintenanceTrigger trigger = ContentMaintenanceTrigger.Default);

    /// <summary>
    /// Persists the current catalog to disk.
    /// Ensures, in this order: (1) one manifest per library and per playlist with a non-empty id (duplicate ids coalesce;
    /// a renamed record renames its folder; a new name that collides gets <c>_2</c>, <c>_3</c>); (2) manifests of records
    /// no longer in <see cref="Catalog"/> are deleted with their folders; (3) <c>Libraries/Index.json</c> and
    /// <c>Playlists/Index.json</c> are rewritten in catalog order, with playlist folders; (4) one <c>CatalogRefreshed</c> is
    /// published after the last write. Ids and item ids never change (I6, I56). The next <see cref="LoadAsync"/> by a
    /// fresh instance returns the same libraries, playlists, folders, and item order (I67).
    /// Ensures (target): a failed manifest write fails the save and the caller sees the error; each file write is atomic.
    /// Gap: C304, C336.
    /// </summary>
    /// <returns>A task that completes when saving finishes.</returns>
    Task SaveAsync();
}
