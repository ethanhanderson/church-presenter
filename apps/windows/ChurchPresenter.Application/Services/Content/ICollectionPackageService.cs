namespace ChurchPresenter.Services.Content;

/// <summary>
/// Exports and imports portable library and playlist collection packages (<c>.cplibrary</c>, <c>.cpplaylist</c>).
/// Archive layout: <c>manifest.json</c>, <c>library.json</c> or <c>playlist.json</c>, one embedded <c>.cpres</c> per distinct
/// presentation (built by <c>CpresBundleExporter</c>, I59). Packages never hold MachineState, credentials, or monitor ids (I55).
/// Target interface shape (content §4.4): one <c>PreviewImportAsync</c> and one <c>ImportAsync(options)</c> for both types. Gap: C326.
/// </summary>
public interface ICollectionPackageService
{
    /// <summary>Exports a library with default options (media, fonts, themes included).</summary>
    Task ExportLibraryAsync(string libraryId, string destinationPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Exports a library and its referenced presentations into a portable package archive.
    /// Requires: the library id exists; every presentation row resolves on disk (else throws <see cref="FileNotFoundException"/>
    /// before the archive is complete).
    /// Ensures: one archive entry per distinct resolved source path; every row kept in order with a package-relative path;
    /// <c>includeMedia</c>/<c>includeFonts</c>/<c>includeEmbeddedThemes</c> recorded in the manifest; the catalog is unchanged.
    /// Ensures (target): atomic write (temp then replace, I63); entries under lowercase <c>presentations/</c>; library rows carry
    /// no <c>kind</c>; a missing presentation can be skipped with a diagnostic when the operator confirms; dedupe also by content
    /// hash. Gap: C302, C312, C313, C322, C323.
    /// </summary>
    Task ExportLibraryAsync(string libraryId, string destinationPath, CollectionPackageExportOptions options, CancellationToken cancellationToken = default);

    /// <summary>Exports a playlist with default options.</summary>
    Task ExportPlaylistAsync(string playlistId, string destinationPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Exports a playlist and its referenced presentations into a portable package archive.
    /// Ensures: item order, duplicate occurrences, overrides, headers, placeholders, cues, and stream rows are kept; catalog-only
    /// rows embed no <c>.cpres</c>; stream URLs lose user-info (I55); <c>folderPath</c> holds folder names from the root.
    /// Ensures (target): atomic write; <c>externalSet</c> and vendor <c>sync</c> are omitted; placement id is written as <c>id</c>.
    /// Gap: C302, C312, C313, C317.
    /// </summary>
    Task ExportPlaylistAsync(string playlistId, string destinationPath, CollectionPackageExportOptions options, CancellationToken cancellationToken = default);

    /// <summary>
    /// Previews a library package import without writing local files.
    /// Ensures: writes nothing; one change per embedded presentation (add, unchanged, conflict) and one copy requirement per
    /// bundle; <c>PackageStamp</c> and the signature let import detect a stale preview. Gap: C319.
    /// </summary>
    Task<CollectionPackagePreview> PreviewLibraryImportAsync(string packagePath, CancellationToken cancellationToken = default);

    /// <summary>Previews a playlist package import without writing local files. Same guarantees as <see cref="PreviewLibraryImportAsync"/>.</summary>
    Task<CollectionPackagePreview> PreviewPlaylistImportAsync(string packagePath, CancellationToken cancellationToken = default);

    /// <summary>Imports a library package with default options (no destructive replace).</summary>
    Task<ImportedLibraryPackageResult> ImportLibraryAsync(string packagePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Imports a portable library package into the local content collection after preview confirmation.
    /// Requires: the preview is still current (else throws before any write).
    /// Ensures: throws before any write when the preview has destructive changes and <c>AllowDestructiveReplace</c> is not true
    /// (I58); presentations unpack under <c>Presentations/{Title}/</c> as folders (<c>_2</c> on collision); one library is added
    /// and the catalog is saved; one <c>PackageImportCompleted</c> is published after the save.
    /// Ensures (target): the new library id never equals the package id (I61); unknown item kinds fail closed before any write
    /// (I54); entry names pass the zip-slip guard (I64). Gap: C311, C314, C321.
    /// </summary>
    Task<ImportedLibraryPackageResult> ImportLibraryAsync(string packagePath, CollectionPackageImportOptions options, CancellationToken cancellationToken = default);

    /// <summary>Imports a playlist package with default options (no destructive replace).</summary>
    Task<ImportedPlaylistPackageResult> ImportPlaylistAsync(string packagePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Imports a portable playlist package into the local content collection after preview confirmation.
    /// Ensures: same gates as <see cref="ImportLibraryAsync(string, CollectionPackageImportOptions, CancellationToken)"/>; a bad stream
    /// scheme throws before any write; every row gets a new item id; missing folders from <c>folderPath</c> are created by name;
    /// no library membership is added (AC-009).
    /// Ensures (target): the new playlist id never equals the package id (I61). Gap: C311.
    /// </summary>
    Task<ImportedPlaylistPackageResult> ImportPlaylistAsync(string packagePath, CollectionPackageImportOptions options, CancellationToken cancellationToken = default);
}

/// <summary>
/// Result for a library package import.
/// </summary>
public sealed class ImportedLibraryPackageResult
{
    public required string LibraryId { get; init; }

    public required IReadOnlyList<string> ImportedPresentationPaths { get; init; }
}

/// <summary>
/// Result for a playlist package import.
/// </summary>
public sealed class ImportedPlaylistPackageResult
{
    public required string PlaylistId { get; init; }

    public required IReadOnlyList<string> ImportedPresentationPaths { get; init; }
}
