
namespace ChurchPresenter.Services.Content;

/// <summary>
/// Manages the local documents-backed collection of libraries, playlists, and presentation files.
/// </summary>
public interface ILocalCollectionService
{
    /// <summary>
    /// Creates a blank presentation in the local collection and assigns it to a library/playlist.
    /// </summary>
    Task<ImportedPresentationResult> CreatePresentationAsync(
        string title,
        string? libraryId,
        string? playlistId,
        string? newLibraryName,
        string? newPlaylistName,
        string? aspectRatio = null,
        SlideSizeDto? slideSize = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Imports a single presentation into the local collection, assigns it to a library/playlist, and returns the local entry.
    /// </summary>
    Task<ImportedPresentationResult> ImportPresentationAsync(
        string sourcePath,
        string? libraryId,
        string? playlistId,
        string? newLibraryName,
        string? newPlaylistName,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Imports all presentation bundles from a folder into a new or existing local library.
    /// </summary>
    Task<ImportedLibraryResult> ImportLibraryAsync(
        string sourceFolderPath,
        string? libraryName,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Result for a presentation imported into the local collection.
/// </summary>
public sealed class ImportedPresentationResult
{
    public required string LocalPath { get; init; }

    public required string LibraryId { get; init; }

    public string? PlaylistId { get; init; }

    public required string Title { get; init; }
}

/// <summary>
/// Result for a library import operation.
/// </summary>
public sealed class ImportedLibraryResult
{
    public required string LibraryId { get; init; }

    public required IReadOnlyList<string> ImportedPresentationPaths { get; init; }
}