
using Microsoft.Extensions.Logging;

namespace ChurchPresenter.Services.Content;

/// <inheritdoc />
public sealed class LocalCollectionService(
    IContentDirectoryService paths,
    ICatalogService catalog,
    IPresentationDocumentService presentations,
    IPresentationProjectService projects,
    ILogger<LocalCollectionService> logger) : ILocalCollectionService
{
    private readonly IContentDirectoryService _paths = paths ?? throw new ArgumentNullException(nameof(paths));
    private readonly ICatalogService _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    private readonly IPresentationDocumentService _presentations = presentations ?? throw new ArgumentNullException(nameof(presentations));
    private readonly IPresentationProjectService _projects = projects ?? throw new ArgumentNullException(nameof(projects));
    private readonly ILogger<LocalCollectionService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    /// <inheritdoc />
    public async Task<ImportedPresentationResult> CreatePresentationAsync(
        string title,
        string? libraryId,
        string? playlistId,
        string? newLibraryName,
        string? newPlaylistName,
        string? aspectRatio = null,
        SlideSizeDto? slideSize = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        await _catalog.LoadAsync().ConfigureAwait(false);

        var now = DateTime.UtcNow.ToString("O");
        var presentationId = Guid.NewGuid().ToString("N");
        var normalizedTitle = title.Trim();
        var normalizedAspectRatio = string.IsNullOrWhiteSpace(aspectRatio) ? "16:9" : aspectRatio.Trim();
        var normalizedSlideSize = PresentationModelUtilities.GetBaseSlideSize(normalizedAspectRatio, slideSize);
        var slide = PresentationModelUtilities.CreateSlide("blank", slideSize: normalizedSlideSize);
        var project = new PresentationProject
        {
            Manifest = new PresentationManifest
            {
                FormatVersion = "1.0.0",
                PresentationId = presentationId,
                Title = normalizedTitle,
                CreatedAt = now,
                UpdatedAt = now,
                AspectRatio = normalizedAspectRatio,
                OutputScaleMode = PresentationModelUtilities.DefaultOutputScaleMode,
                SlideSize = normalizedSlideSize,
                Media = new List<MediaEntry>(),
                Fonts = new List<FontEntry>(),
            },
            Slides = new List<PresentationSlide> { slide },
            Arrangement = PresentationModelUtilities.CreateArrangement([slide]),
        };

        var absolutePath = ContentNaming.EnsureUniqueDirectoryPath(_paths.GeneratePresentationPath(normalizedTitle));
        _projects.Save(project, absolutePath);

        var presentationRef = CreatePresentationRef(
            _paths.ToContentRelativePath(absolutePath),
            normalizedTitle,
            now);

        var (targetLibrary, targetPlaylist) = await AddPresentationToSourcesAsync(
            presentationRef,
            libraryId,
            playlistId,
            newLibraryName,
            newPlaylistName,
            cancellationToken).ConfigureAwait(false);

        await _catalog.SaveAsync().ConfigureAwait(false);
        await _catalog.LoadAsync().ConfigureAwait(false);

        _logger.LogInformation(
            "Created presentation {Title} in library {LibraryId}{PlaylistSuffix}.",
            presentationRef.Title,
            targetLibrary.Id,
            targetPlaylist == null ? string.Empty : $" and playlist {targetPlaylist.Id}");

        return new ImportedPresentationResult
        {
            LocalPath = presentationRef.Path,
            LibraryId = targetLibrary.Id,
            PlaylistId = targetPlaylist?.Id,
            Title = presentationRef.Title,
        };
    }

    /// <inheritdoc />
    public async Task<ImportedPresentationResult> ImportPresentationAsync(
        string sourcePath,
        string? libraryId,
        string? playlistId,
        string? newLibraryName,
        string? newPlaylistName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        await _catalog.LoadAsync().ConfigureAwait(false);

        var imported = CopyIntoLocalCollection(sourcePath);
        var presentationRef = CreatePresentationRef(imported);

        var (targetLibrary, targetPlaylist) = await AddPresentationToSourcesAsync(
            presentationRef,
            libraryId,
            playlistId,
            newLibraryName,
            newPlaylistName,
            cancellationToken).ConfigureAwait(false);

        await _catalog.SaveAsync().ConfigureAwait(false);
        await _catalog.LoadAsync().ConfigureAwait(false);

        _logger.LogInformation(
            "Imported presentation {Title} into library {LibraryId}{PlaylistSuffix}.",
            presentationRef.Title,
            targetLibrary.Id,
            targetPlaylist == null ? string.Empty : $" and playlist {targetPlaylist.Id}");

        return new ImportedPresentationResult
        {
            LocalPath = presentationRef.Path,
            LibraryId = targetLibrary.Id,
            PlaylistId = targetPlaylist?.Id,
            Title = presentationRef.Title,
        };
    }

    /// <inheritdoc />
    public async Task<ImportedLibraryResult> ImportLibraryAsync(
        string sourceFolderPath,
        string? libraryName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceFolderPath);
        if (!Directory.Exists(sourceFolderPath))
            throw new DirectoryNotFoundException($"Could not find import folder '{sourceFolderPath}'.");

        var filePaths = Directory.EnumerateFiles(sourceFolderPath, "*.cpres", SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var folderPaths = Directory.EnumerateDirectories(sourceFolderPath, "*", SearchOption.AllDirectories)
            .Where(PresentationStorageUtilities.Exists)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var importPaths = filePaths.Concat(folderPaths).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (importPaths.Count == 0)
            throw new InvalidOperationException("The selected folder does not contain any presentations.");

        var targetLibrary = await EnsureLibraryAsync(
            string.IsNullOrWhiteSpace(libraryName) ? Path.GetFileName(sourceFolderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) : libraryName,
            cancellationToken).ConfigureAwait(false);

        var importedPaths = new List<string>();
        foreach (var filePath in importPaths)
        {
            var imported = await ImportPresentationAsync(
                filePath,
                targetLibrary.Id,
                playlistId: null,
                newLibraryName: null,
                newPlaylistName: null,
                cancellationToken).ConfigureAwait(false);
            importedPaths.Add(imported.LocalPath);
        }

        return new ImportedLibraryResult
        {
            LibraryId = targetLibrary.Id,
            ImportedPresentationPaths = importedPaths,
        };
    }

    private async Task<LibraryDto> EnsureLibraryAsync(string name, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        await _catalog.LoadAsync().ConfigureAwait(false);

        var existing = _catalog.Catalog.Libraries.FirstOrDefault(l =>
            string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
            return existing;

        var now = DateTime.UtcNow.ToString("O");
        var library = new LibraryDto
        {
            Id = CreateUniqueId(_catalog.Catalog.Libraries.Select(l => l.Id)),
            Name = name.Trim(),
            CreatedAt = now,
            UpdatedAt = now,
            Presentations = new List<PresentationRefDto>(),
        };

        _catalog.Catalog.Libraries.Add(library);
        await _catalog.SaveAsync().ConfigureAwait(false);
        await _catalog.LoadAsync().ConfigureAwait(false);
        return _catalog.Catalog.Libraries.First(l => string.Equals(l.Id, library.Id, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<PlaylistDto> EnsurePlaylistAsync(string name, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        await _catalog.LoadAsync().ConfigureAwait(false);

        var existing = _catalog.Catalog.Playlists.FirstOrDefault(p =>
            string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
            return existing;

        var now = DateTime.UtcNow.ToString("O");
        var playlist = new PlaylistDto
        {
            Id = CreateUniqueId(_catalog.Catalog.Playlists.Select(p => p.Id)),
            Name = name.Trim(),
            CreatedAt = now,
            UpdatedAt = now,
            Items = new List<PresentationRefDto>(),
        };

        _catalog.Catalog.Playlists.Add(playlist);
        await _catalog.SaveAsync().ConfigureAwait(false);
        await _catalog.LoadAsync().ConfigureAwait(false);
        return _catalog.Catalog.Playlists.First(p => string.Equals(p.Id, playlist.Id, StringComparison.OrdinalIgnoreCase));
    }

    private ImportedPresentationDocument CopyIntoLocalCollection(string sourcePath)
    {
        var fullSourcePath = Path.GetFullPath(sourcePath);
        var presentation = _presentations.Open(fullSourcePath);
        var localPath = ResolveLocalImportPath(fullSourcePath, presentation);

        if (!PathsEqual(fullSourcePath, localPath))
        {
            if (ChurchPresenter.Core.Cpres.CpresStoragePaths.IsArchivePath(fullSourcePath))
                _projects.Save(presentation.Project ?? _projects.Open(fullSourcePath), localPath);
            else if (Directory.Exists(fullSourcePath))
            {
                Directory.CreateDirectory(localPath);
                PresentationStorageUtilities.CopyFolder(fullSourcePath, localPath);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);
                File.Copy(fullSourcePath, localPath, overwrite: true);
            }
        }

        return new ImportedPresentationDocument
        {
            LocalAbsolutePath = localPath,
            RelativePath = _paths.ToContentRelativePath(localPath),
            Title = string.IsNullOrWhiteSpace(presentation.Manifest.Title)
                ? PresentationStorageUtilities.GetDisplayName(localPath)
                : presentation.Manifest.Title,
            UpdatedAt = string.IsNullOrWhiteSpace(presentation.Manifest.UpdatedAt)
                ? PresentationStorageUtilities.GetLastWriteTimeUtc(localPath).ToString("O")
                : presentation.Manifest.UpdatedAt,
        };
    }

    private string ResolveLocalImportPath(string sourcePath, PresentationDocument presentation)
    {
        var contentRoot = Path.GetFullPath(_paths.GetDocumentsDataDirectory());
        if (sourcePath.StartsWith(contentRoot, StringComparison.OrdinalIgnoreCase))
            return sourcePath;

        return ContentNaming.EnsureUniqueDirectoryPath(_paths.GeneratePresentationPath(presentation.Manifest.Title));
    }

    private async Task<LibraryDto> ResolveLibraryAsync(string? libraryId, string? newLibraryName, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(newLibraryName))
            return await EnsureLibraryAsync(newLibraryName, cancellationToken).ConfigureAwait(false);

        var existing = _catalog.Catalog.Libraries.FirstOrDefault(l => string.Equals(l.Id, libraryId, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
            return existing;

        return await EnsureLibraryAsync("Library", cancellationToken).ConfigureAwait(false);
    }

    private async Task<PlaylistDto> ResolvePlaylistAsync(string? playlistId, string? newPlaylistName, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(newPlaylistName))
            return await EnsurePlaylistAsync(newPlaylistName, cancellationToken).ConfigureAwait(false);

        var existing = _catalog.Catalog.Playlists.FirstOrDefault(p => string.Equals(p.Id, playlistId, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
            return existing;

        return await EnsurePlaylistAsync("Playlist", cancellationToken).ConfigureAwait(false);
    }

    private static PresentationRefDto CreatePresentationRef(ImportedPresentationDocument imported) =>
        CreatePresentationRef(imported.RelativePath, imported.Title, imported.UpdatedAt);

    private static PresentationRefDto CreatePresentationRef(string path, string title, string updatedAt) =>
        PresentationRefDto.CreatePresentationOccurrence(path, title, updatedAt);

    private async Task<(LibraryDto Library, PlaylistDto? Playlist)> AddPresentationToSourcesAsync(
        PresentationRefDto presentationRef,
        string? libraryId,
        string? playlistId,
        string? newLibraryName,
        string? newPlaylistName,
        CancellationToken cancellationToken)
    {
        var targetLibrary = await ResolveLibraryAsync(libraryId, newLibraryName, cancellationToken).ConfigureAwait(false);

        PlaylistDto? targetPlaylist = null;
        if (!string.IsNullOrWhiteSpace(playlistId) || !string.IsNullOrWhiteSpace(newPlaylistName))
            targetPlaylist = await ResolvePlaylistAsync(playlistId, newPlaylistName, cancellationToken).ConfigureAwait(false);

        targetLibrary = _catalog.Catalog.Libraries.First(l => string.Equals(l.Id, targetLibrary.Id, StringComparison.OrdinalIgnoreCase));
        UpsertPresentation(targetLibrary.Presentations, presentationRef);
        targetLibrary.UpdatedAt = DateTime.UtcNow.ToString("O");

        if (targetPlaylist != null)
        {
            targetPlaylist = _catalog.Catalog.Playlists.First(p => string.Equals(p.Id, targetPlaylist.Id, StringComparison.OrdinalIgnoreCase));
            targetPlaylist.Items.Add(presentationRef.Clone(newItemId: true));
            targetPlaylist.UpdatedAt = DateTime.UtcNow.ToString("O");
        }

        return (targetLibrary, targetPlaylist);
    }

    private static void UpsertPresentation(List<PresentationRefDto> collection, PresentationRefDto presentation)
    {
        var existing = collection.FindIndex(p => PathsEqual(p.Path, presentation.Path));
        if (existing >= 0)
            collection[existing] = presentation;
        else
            collection.Add(presentation);
    }

    private static bool PathsEqual(string left, string right) =>
        string.Equals(NormalizePath(left), NormalizePath(right), StringComparison.OrdinalIgnoreCase);

    private static string NormalizePath(string path) =>
        path.Replace('\\', '/');

    private static string CreateUniqueId(IEnumerable<string> existingIds)
    {
        var normalizedExisting = existingIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var next = Guid.NewGuid().ToString();
        while (normalizedExisting.Contains(next))
            next = Guid.NewGuid().ToString();

        return next;
    }

    private sealed class ImportedPresentationDocument
    {
        public required string LocalAbsolutePath { get; init; }

        public required string RelativePath { get; init; }

        public required string Title { get; init; }

        public required string UpdatedAt { get; init; }
    }
}
