using System.Text.Json;
using System.Text.Json.Serialization;

using ChurchPresenter.Core.Cpres;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.Services.Content;

public sealed partial class CatalogService
{
    // ── Persistence ──────────────────────────────────────────────────────────

    private async Task PersistToRegistriesAsync(CatalogDto catalog)
    {
        var maintenance = new MaintenanceRunState(ContentMaintenanceTrigger.Default);

        var libraries = CoalesceLibraries(catalog.Libraries, maintenance)
            .Where(static l => !string.IsNullOrWhiteSpace(l.Id))
            .ToList();
        var playlists = CoalescePlaylists(catalog.Playlists, maintenance)
            .Where(static p => !string.IsNullOrWhiteSpace(p.Id))
            .ToList();

        // Save library manifests
        foreach (var library in libraries)
        {
            var manifest = new LibraryManifest
            {
                Id = library.Id,
                Name = library.Name,
                Description = library.Description,
                CreatedAt = library.CreatedAt ?? DateTimeOffset.UtcNow.ToString("O"),
                UpdatedAt = library.UpdatedAt,
                DefaultFolder = library.DefaultFolder,
                Presentations = library.Presentations.Select(ClonePresentationRef).ToList(),
            };
            try
            {
                await _libraryRegistry.SaveAsync(manifest).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not save library manifest for '{LibraryId}'.", library.Id);
            }
        }

        // Save playlist manifests
        foreach (var playlist in playlists)
        {
            var manifest = new PlaylistManifest
            {
                Id = playlist.Id,
                Name = playlist.Name,
                Description = playlist.Description,
                CreatedAt = playlist.CreatedAt ?? DateTimeOffset.UtcNow.ToString("O"),
                UpdatedAt = playlist.UpdatedAt,
                Items = playlist.Items.Select(ClonePresentationRef).ToList(),
                IsTemplate = playlist.IsTemplate,
                FolderId = playlist.FolderId,
                ExternalSet = playlist.ExternalSet == null ? null : CloneExternalSet(playlist.ExternalSet),
                Sync = playlist.Sync == null ? null : CloneSyncMetadata(playlist.Sync),
            };
            try
            {
                await _playlistRegistry.SaveAsync(manifest).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not save playlist manifest for '{PlaylistId}'.", playlist.Id);
            }
        }

        // Remove manifests for entries that were removed from the catalog
        await PruneDeletedLibraryManifestsAsync(libraries).ConfigureAwait(false);
        await PruneDeletedPlaylistManifestsAsync(playlists).ConfigureAwait(false);

        await SaveLibraryIndexOrderAsync(libraries).ConfigureAwait(false);
        await SavePlaylistIndexOrderAsync(playlists, catalog.Folders).ConfigureAwait(false);
    }

    private async Task SaveLibraryIndexOrderAsync(IReadOnlyList<LibraryDto> libraries)
    {
        var currentIndex = await _libraryRegistry.LoadIndexAsync().ConfigureAwait(false);
        var index = new DomainIndex
        {
            Entries = libraries.Select(library =>
            {
                var existing = currentIndex.Entries.FirstOrDefault(entry =>
                    string.Equals(entry.Id, library.Id, StringComparison.OrdinalIgnoreCase));
                return new DomainIndexEntry
                {
                    Id = library.Id,
                    Name = library.Name,
                    Description = library.Description,
                    CreatedAt = library.CreatedAt ?? existing?.CreatedAt ?? DateTimeOffset.UtcNow.ToString("O"),
                    UpdatedAt = library.UpdatedAt,
                    FolderName = existing?.FolderName,
                };
            }).ToList(),
        };

        await _libraryRegistry.SaveIndexAsync(index).ConfigureAwait(false);
    }

    private async Task SavePlaylistIndexOrderAsync(IReadOnlyList<PlaylistDto> playlists, IReadOnlyList<PlaylistFolderDto>? folders)
    {
        var currentIndex = await _playlistRegistry.LoadIndexAsync().ConfigureAwait(false);
        var index = new DomainIndex
        {
            // Null (not an empty list) when there are no folders, so old roots keep their file shape.
            Folders = folders is { Count: > 0 }
                ? folders.Where(static f => !string.IsNullOrWhiteSpace(f.Id)).Select(ClonePlaylistFolder).ToList()
                : null,
            Entries = playlists.Select(playlist =>
            {
                var existing = currentIndex.Entries.FirstOrDefault(entry =>
                    string.Equals(entry.Id, playlist.Id, StringComparison.OrdinalIgnoreCase));
                return new DomainIndexEntry
                {
                    Id = playlist.Id,
                    Name = playlist.Name,
                    Description = playlist.Description,
                    CreatedAt = playlist.CreatedAt ?? existing?.CreatedAt ?? DateTimeOffset.UtcNow.ToString("O"),
                    UpdatedAt = playlist.UpdatedAt,
                    FolderName = existing?.FolderName,
                };
            }).ToList(),
        };

        await _playlistRegistry.SaveIndexAsync(index).ConfigureAwait(false);
    }

    private async Task PruneDeletedLibraryManifestsAsync(IEnumerable<LibraryDto> activeLibraries)
    {
        var activeIds = activeLibraries.Select(l => l.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var index = await _libraryRegistry.LoadIndexAsync().ConfigureAwait(false);
        var toRemove = index.Entries
            .Where(e => !activeIds.Contains(e.Id))
            .Select(e => e.Id)
            .ToList();

        foreach (var id in toRemove)
        {
            try { await _libraryRegistry.DeleteAsync(id).ConfigureAwait(false); }
            catch (Exception ex) { _logger.LogWarning(ex, "Could not prune deleted library '{LibraryId}'.", id); }
        }
    }

    private async Task PruneDeletedPlaylistManifestsAsync(IEnumerable<PlaylistDto> activePlaylists)
    {
        var activeIds = activePlaylists.Select(p => p.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var index = await _playlistRegistry.LoadIndexAsync().ConfigureAwait(false);
        var toRemove = index.Entries
            .Where(e => !activeIds.Contains(e.Id))
            .Select(e => e.Id)
            .ToList();

        foreach (var id in toRemove)
        {
            try { await _playlistRegistry.DeleteAsync(id).ConfigureAwait(false); }
            catch (Exception ex) { _logger.LogWarning(ex, "Could not prune deleted playlist '{PlaylistId}'.", id); }
        }
    }

    // ── Presentation discovery and normalization ──────────────────────────────

    private Dictionary<string, PresentationRefDto> DiscoverPresentations()
    {
        var presentationsRoot = _paths.GetPresentationsRootDirectory();
        if (!Directory.Exists(presentationsRoot))
            return new Dictionary<string, PresentationRefDto>(StringComparer.OrdinalIgnoreCase);

        var discovered = new Dictionary<string, PresentationRefDto>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in EnumeratePresentationFoldersSafe(presentationsRoot))
            TryAddDiscoveredPresentation(discovered, folder);

        foreach (var file in EnumerateFilesSafe(presentationsRoot, "*.cpres", SearchOption.AllDirectories))
        {
            var siblingFolder = Path.Combine(Path.GetDirectoryName(file)!, Path.GetFileNameWithoutExtension(file));
            if (CpresStoragePaths.IsFolderDocument(siblingFolder))
                continue;

            TryAddDiscoveredPresentation(discovered, file);
        }

        return discovered;
    }

    private async Task<Dictionary<string, string>> MigrateArchivePresentationsToFoldersAsync(MaintenanceRunState maintenance)
    {
        var migrationMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var presentationsRoot = _paths.GetPresentationsRootDirectory();
        foreach (var archivePath in EnumerateFilesSafe(presentationsRoot, "*.cpres", SearchOption.AllDirectories).ToList())
        {
            var folderPath = Path.Combine(Path.GetDirectoryName(archivePath)!, Path.GetFileNameWithoutExtension(archivePath));
            if (CpresStoragePaths.IsFolderDocument(folderPath))
                continue;

            folderPath = ContentNaming.EnsureUniqueDirectoryPath(folderPath);
            try
            {
                _cpres.UnpackToFolder(archivePath, folderPath);
                _cpres.Open(folderPath);

                var oldRelative = _paths.ToContentRelativePath(archivePath);
                var newRelative = _paths.ToContentRelativePath(folderPath);
                migrationMap[NormalizePath(oldRelative)] = newRelative;
                File.Delete(archivePath);

                maintenance.Record(
                    "info",
                    "presentation-archive-migrated",
                    $"Migrated presentation archive to folder: {Path.GetFileName(folderPath)}.",
                    folderPath,
                    countsAsRepair: true);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not migrate presentation archive at {Path}.", archivePath);
                maintenance.Record(
                    "warning",
                    "presentation-archive-migration-failed",
                    $"Could not migrate presentation archive: {Path.GetFileName(archivePath)}.",
                    archivePath);
            }
        }

        await Task.CompletedTask.ConfigureAwait(false);
        return migrationMap;
    }

    private void ApplyPresentationPathMigration(
        List<LibraryDto> libraries,
        List<PlaylistDto> playlists,
        IReadOnlyDictionary<string, string> migrationMap)
    {
        if (migrationMap.Count == 0)
            return;

        foreach (var library in libraries)
            library.Presentations = RemapPresentationRefs(library.Presentations, migrationMap);

        foreach (var playlist in playlists)
            playlist.Items = RemapPresentationRefs(playlist.Items, migrationMap);
    }

    private static List<PresentationRefDto> RemapPresentationRefs(
        IEnumerable<PresentationRefDto> refs,
        IReadOnlyDictionary<string, string> migrationMap)
    {
        var remapped = new List<PresentationRefDto>();
        foreach (var presentation in refs ?? [])
        {
            if (presentation.IsCatalogOnly)
            {
                remapped.Add(presentation.Clone());
                continue;
            }

            var clone = presentation.Clone();
            var key = NormalizePath(clone.Path);
            if (migrationMap.TryGetValue(key, out var migratedPath))
                clone.Path = migratedPath;

            remapped.Add(clone);
        }

        return remapped;
    }

    private void TryAddDiscoveredPresentation(Dictionary<string, PresentationRefDto> discovered, string storagePath)
    {
        try
        {
            var parsed = _cpres.Open(storagePath);
            var manifest = JsonSerializer.Deserialize<PresentationManifestDto>(parsed.ManifestJson, JsonOptions)
                ?? new PresentationManifestDto();

            var relativePath = _paths.ToContentRelativePath(storagePath);
            var key = NormalizePath(relativePath);
            discovered[key] = new PresentationRefDto
            {
                Path = relativePath,
                Title = string.IsNullOrWhiteSpace(manifest.Title)
                    ? PresentationStorageUtilities.GetDisplayName(storagePath)
                    : manifest.Title,
                UpdatedAt = string.IsNullOrWhiteSpace(manifest.UpdatedAt)
                    ? PresentationStorageUtilities.GetLastWriteTimeUtc(storagePath).ToString("O")
                    : manifest.UpdatedAt,
                Kind = PlaylistCatalogItemKinds.Presentation,
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Skipping unreadable presentation at {Path}.", storagePath);
        }
    }

    private IEnumerable<string> EnumeratePresentationFoldersSafe(string presentationsRoot)
    {
        try
        {
            return Directory
                .EnumerateDirectories(presentationsRoot, "*", SearchOption.AllDirectories)
                .Where(CpresStoragePaths.IsFolderDocument)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not enumerate presentation folders under {Path}.", presentationsRoot);
            return [];
        }
    }

    private void NormalizeLibraries(
        List<LibraryDto> libraries,
        IReadOnlyDictionary<string, PresentationRefDto> discoveredPresentations)
    {
        foreach (var library in libraries)
            library.Presentations = NormalizePresentationRefs(library.Presentations, discoveredPresentations, preserveOrder: true, allowDuplicates: false, keepMissing: false);
    }

    private void NormalizePlaylists(
        List<PlaylistDto> playlists,
        IReadOnlyDictionary<string, PresentationRefDto> discoveredPresentations)
    {
        foreach (var playlist in playlists)
            playlist.Items = NormalizePresentationRefs(playlist.Items, discoveredPresentations, preserveOrder: true, allowDuplicates: true, keepMissing: true);
    }

    /// <summary>
    /// Returns the normalized row, or null when the row is dropped. <paramref name="keepMissing"/> is true for
    /// playlists: a playlist occurrence is operator data and is never pruned by load, repair, or save (I7, LIB-062a).
    /// Library lists are derived from disk discovery, so a library row without a file is dropped.
    /// </summary>
    private PresentationRefDto? NormalizeOnePresentationRef(
        PresentationRefDto presentation,
        IReadOnlyDictionary<string, PresentationRefDto> discoveredPresentations,
        bool allowDuplicates,
        bool keepMissing,
        HashSet<string> seen)
    {
        if (presentation.IsCatalogOnly)
            return presentation.Clone();

        var key = string.IsNullOrWhiteSpace(presentation.Path)
            ? null
            : NormalizePath(GetCanonicalStoredPresentationPath(presentation.Path));
        if (key is null || !discoveredPresentations.TryGetValue(key, out var discovered))
            return keepMissing ? presentation.Clone() : null;
        if (!allowDuplicates && !seen.Add(key))
            return null;

        var merged = presentation.Clone();
        merged.Path = discovered.Path;
        merged.Title = string.IsNullOrWhiteSpace(merged.Title) ? discovered.Title : merged.Title;
        merged.UpdatedAt = string.IsNullOrWhiteSpace(discovered.UpdatedAt) ? merged.UpdatedAt : discovered.UpdatedAt;
        return merged;
    }

    private List<PresentationRefDto> NormalizePresentationRefs(
        IEnumerable<PresentationRefDto>? refs,
        IReadOnlyDictionary<string, PresentationRefDto> discoveredPresentations,
        bool preserveOrder,
        bool allowDuplicates,
        bool keepMissing)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var normalized = new List<PresentationRefDto>();
        foreach (var presentation in refs ?? [])
        {
            var row = NormalizeOnePresentationRef(presentation, discoveredPresentations, allowDuplicates, keepMissing, seen);
            if (row is not null)
                normalized.Add(row);
        }

        if (!preserveOrder)
        {
            normalized = normalized
                .OrderBy(static p => p.Title, StringComparer.OrdinalIgnoreCase)
                .ThenBy(static p => p.Path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        return normalized;
    }

    // ── Content layout repair ─────────────────────────────────────────────────

    private async Task RepairContentLayoutAsync(MaintenanceRunState maintenance)
    {
        var contentRoot = _paths.GetDocumentsDataDirectory();
        var presentationsRoot = Path.GetFullPath(_paths.GetPresentationsRootDirectory());

        foreach (var file in EnumerateFilesSafe(contentRoot, "*.cpres", SearchOption.AllDirectories))
        {
            // In-place archives under Presentations/ are migrated to folders on the next step.
            if (IsUnderDirectory(file, presentationsRoot))
                continue;

            RelocateOrphanPresentationStorage(file, presentationsRoot, maintenance, moveFile: true);
        }

        foreach (var folder in EnumeratePresentationFoldersSafe(contentRoot)
                     .Where(folder => !IsUnderDirectory(folder, presentationsRoot))
                     .Where(IsReadablePresentationFolder))
            RelocateOrphanPresentationStorage(folder, presentationsRoot, maintenance, moveFile: false);

        await Task.CompletedTask.ConfigureAwait(false);
    }

    /// <summary>
    /// Ensures: true only when <paramref name="folder"/> opens as a presentation (<c>manifest.json</c> with
    /// <c>formatVersion</c> and <c>presentationId</c>, <c>slides.json</c>, <c>arrangement.json</c>).
    /// A file named <c>manifest.json</c> is not enough: <c>Configurations/Manifest.json</c> has the same name on a
    /// case-insensitive file system, and a move of that folder loses the shared config. See I68.
    /// </summary>
    private bool IsReadablePresentationFolder(string folder) => ReadManifestOrNull(folder) is not null;

    private void RelocateOrphanPresentationStorage(
        string fullPath,
        string presentationsRoot,
        MaintenanceRunState maintenance,
        bool moveFile)
    {
        try
        {
            var destinationPath = GetManagedPresentationPath(fullPath, moveFile);
            if (string.Equals(fullPath, destinationPath, StringComparison.OrdinalIgnoreCase))
                return;

            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            if (moveFile)
                File.Move(fullPath, destinationPath);
            else
                Directory.Move(fullPath, destinationPath);

            _logger.LogInformation("Moved orphan presentation from {SourcePath} to {DestinationPath}.", fullPath, destinationPath);
            maintenance.Record(
                "info",
                "orphan-bundle-moved",
                $"Moved orphan presentation into the managed presentations area: {Path.GetFileName(destinationPath)}.",
                destinationPath,
                countsAsRepair: true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not relocate orphan presentation at {Path}.", fullPath);
            maintenance.Record(
                "warning",
                "orphan-bundle-move-failed",
                $"Could not relocate orphan presentation: {Path.GetFileName(fullPath)}.",
                fullPath);
        }
    }

    private string GetManagedPresentationPath(string file, bool moveFile)
    {
        var manifest = ReadManifestOrNull(file);
        var presentationId = manifest?.PresentationId;
        if (string.IsNullOrWhiteSpace(presentationId))
            presentationId = Path.GetFileNameWithoutExtension(file);

        var title = string.IsNullOrWhiteSpace(manifest?.Title)
            ? Path.GetFileNameWithoutExtension(file)
            : manifest!.Title!;

        var folderDestination = LooksLikeSongBundle(file)
            ? _paths.GetSongPresentationPath(title)
            : _paths.GeneratePresentationPath(title);

        if (moveFile && CpresStoragePaths.IsArchivePath(file))
            return ContentNaming.EnsureUniqueFilePath($"{folderDestination}.cpres", file);

        return ContentNaming.EnsureUniqueDirectoryPath(folderDestination, file);
    }

    private PresentationManifestDto? ReadManifestOrNull(string file)
    {
        try
        {
            var parsed = _cpres.Open(file);
            return JsonSerializer.Deserialize<PresentationManifestDto>(parsed.ManifestJson, JsonOptions);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not read manifest for orphan bundle {Path}; falling back to file name.", file);
            return null;
        }
    }

    private bool LooksLikeSongBundle(string file)
    {
        var relative = NormalizePath(_paths.ToContentRelativePath(file));
        return relative.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Any(static segment => string.Equals(segment, "songs", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsUnderDirectory(string path, string directory)
    {
        var fullPath = Path.GetFullPath(path);
        var fullDirectory = Path.GetFullPath(directory);
        if (!fullDirectory.EndsWith(Path.DirectorySeparatorChar))
            fullDirectory += Path.DirectorySeparatorChar;

        return fullPath.StartsWith(fullDirectory, StringComparison.OrdinalIgnoreCase);
    }

}