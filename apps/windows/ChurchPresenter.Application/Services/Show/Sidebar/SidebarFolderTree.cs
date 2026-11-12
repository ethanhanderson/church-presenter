namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>
/// Resolved view of the playlist folder list (LIB-055). Unknown parents read as the root and cycles in bad
/// data are broken, so every walk ends and no folder is its own ancestor (I5).
/// </summary>
internal sealed class SidebarFolderTree
{
    private readonly List<PlaylistFolderDto> _folders;
    private readonly Dictionary<string, string?> _parentById;

    private SidebarFolderTree(List<PlaylistFolderDto> folders, Dictionary<string, string?> parentById)
    {
        _folders = folders;
        _parentById = parentById;
    }

    public static SidebarFolderTree Resolve(CatalogDto catalog)
    {
        var folders = new List<PlaylistFolderDto>();
        var parents = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in catalog.Folders)
        {
            if (string.IsNullOrWhiteSpace(folder.Id) || parents.ContainsKey(folder.Id))
                continue;

            folders.Add(folder);
            parents[folder.Id] = string.IsNullOrWhiteSpace(folder.ParentFolderId) ? null : folder.ParentFolderId;
        }

        foreach (var id in parents.Keys.ToList())
        {
            if (parents[id] is { } parent && !parents.ContainsKey(parent))
                parents[id] = null;
        }

        // Catalog order decides which member of a cycle becomes the root, so the result is stable.
        foreach (var folder in folders)
        {
            if (WalkReachesSelf(folder.Id, parents))
                parents[folder.Id] = null;
        }

        return new SidebarFolderTree(folders, parents);
    }

    /// <summary>Folders directly under <paramref name="parentId"/> (null for the root), in catalog order.</summary>
    public IEnumerable<PlaylistFolderDto> ChildrenOf(string? parentId) =>
        _folders.Where(f => SameId(_parentById[f.Id], parentId));

    /// <summary>The resolved parent folder id of a folder, or null for the root.</summary>
    public string? ParentOf(string folderId) =>
        _parentById.TryGetValue(folderId, out var parent) && parent != null ? Canonical(parent) : null;

    /// <summary>The folder a playlist shows under, or null for the root.</summary>
    public string? EffectiveFolderOf(PlaylistDto playlist) =>
        !string.IsNullOrWhiteSpace(playlist.FolderId) && _parentById.ContainsKey(playlist.FolderId)
            ? Canonical(playlist.FolderId)
            : null;

    /// <summary>True when <paramref name="folderId"/> equals <paramref name="ancestorId"/> or lies below it.</summary>
    public bool IsSelfOrDescendant(string folderId, string ancestorId)
    {
        var current = Canonical(folderId);
        for (var steps = 0; current != null && steps <= _folders.Count; steps++)
        {
            if (SameId(current, ancestorId))
                return true;

            current = _parentById.TryGetValue(current, out var parent) ? parent : null;
        }

        return false;
    }

    /// <summary>The folder with its whole subtree, parents before children.</summary>
    public List<PlaylistFolderDto> Subtree(string folderId)
    {
        var result = new List<PlaylistFolderDto>();
        var root = _folders.FirstOrDefault(f => SameId(f.Id, folderId));
        if (root == null)
            return result;

        var queue = new Queue<PlaylistFolderDto>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            var folder = queue.Dequeue();
            result.Add(folder);
            foreach (var child in ChildrenOf(folder.Id))
                queue.Enqueue(child);
        }

        return result;
    }

    private string? Canonical(string id) =>
        _folders.FirstOrDefault(f => SameId(f.Id, id))?.Id;

    private static bool WalkReachesSelf(string start, Dictionary<string, string?> parents)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var current = parents[start];
        while (current != null && visited.Add(current))
        {
            if (string.Equals(current, start, StringComparison.OrdinalIgnoreCase))
                return true;

            current = parents[current];
        }

        return false;
    }

    private static bool SameId(string? left, string? right) =>
        string.Equals(left ?? string.Empty, right ?? string.Empty, StringComparison.OrdinalIgnoreCase);
}
