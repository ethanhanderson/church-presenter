namespace ChurchPresenter.Services.Content;

/// <summary>
/// Maps between catalog folder ids and the portable <c>folderPath</c> (names from the root) used by
/// <c>.cpplaylist</c> packages (schema section 4.3). Folder ids are never exported.
/// </summary>
internal static class PlaylistPackageFolders
{
    private const int MaxDepth = 64;

    /// <summary>Returns the folder names from the root down to <paramref name="folderId"/>, or null for the root.</summary>
    public static List<string>? BuildFolderPath(CatalogDto catalog, string? folderId)
    {
        if (string.IsNullOrWhiteSpace(folderId))
            return null;

        var names = new List<string>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var current = folderId;
        while (!string.IsNullOrWhiteSpace(current) && names.Count < MaxDepth && visited.Add(current))
        {
            var folder = catalog.Folders.FirstOrDefault(f => string.Equals(f.Id, current, StringComparison.OrdinalIgnoreCase));
            if (folder == null)
                break;

            names.Insert(0, folder.Name);
            current = folder.ParentFolderId;
        }

        return names.Count == 0 ? null : names;
    }

    /// <summary>
    /// Finds or creates the folder chain named by <paramref name="folderPath"/> and returns the last folder id.
    /// Existing folders match by name, ignoring case, under the same parent. Returns null for the root.
    /// </summary>
    public static string? EnsureFolderPath(CatalogDto catalog, IReadOnlyList<string>? folderPath)
    {
        string? parentId = null;
        foreach (var rawName in folderPath ?? [])
        {
            var name = rawName?.Trim();
            if (string.IsNullOrEmpty(name))
                continue;

            var existing = catalog.Folders.FirstOrDefault(f =>
                string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)
                && string.Equals(f.ParentFolderId ?? string.Empty, parentId ?? string.Empty, StringComparison.OrdinalIgnoreCase));
            if (existing == null)
            {
                existing = new PlaylistFolderDto { Id = Guid.NewGuid().ToString(), Name = name, ParentFolderId = parentId };
                catalog.Folders.Add(existing);
            }

            parentId = existing.Id;
        }

        return parentId;
    }
}
