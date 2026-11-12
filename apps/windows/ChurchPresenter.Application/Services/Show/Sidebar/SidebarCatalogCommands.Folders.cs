namespace ChurchPresenter.Services.Show.Sidebar;

public sealed partial class SidebarCatalogCommands
{
    private const string DefaultFolderName = "New Folder";

    /// <inheritdoc />
    public Task<SidebarCommandResult> CreateFolderAsync(string? parentFolderId, string? name, CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var parent = ResolveParentFolder(parentFolderId, out var parentFound);
            if (!parentFound)
                return Fail(SidebarCommandError.NotFound);

            var resolved = SidebarNaming.Resolve(name, DefaultFolderName, SiblingFolderNames(parent?.Id, null), allowDefault: true)!;
            var folder = new PlaylistFolderDto
            {
                Id = NewId(Catalog.Folders.Select(f => f.Id)),
                Name = resolved,
                ParentFolderId = parent?.Id,
            };
            Catalog.Folders.Add(folder);
            return SidebarCommandResult.Ok(folder.Id);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> RenameFolderAsync(string folderId, string newName, CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var folder = FindFolder(folderId);
            if (folder == null)
                return Fail(SidebarCommandError.NotFound);

            var siblings = SiblingFolderNames(SidebarFolderTree.Resolve(Catalog).ParentOf(folder.Id), folder);
            var resolved = SidebarNaming.Resolve(newName, string.Empty, siblings, allowDefault: false);
            if (resolved == null)
                return Fail(SidebarCommandError.NameEmpty);

            folder.Name = resolved;
            return SidebarCommandResult.Ok(folder.Id);
        }, cancellationToken);

    /// <inheritdoc />
    /// <remarks>Deletes only catalog records. No presentation file is touched (LIB-061, LIB-CON-003).</remarks>
    public Task<SidebarCommandResult> DeleteFolderAsync(string folderId, CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var folder = FindFolder(folderId);
            if (folder == null)
                return Fail(SidebarCommandError.NotFound);

            var doomed = SidebarFolderTree.Resolve(Catalog).Subtree(folder.Id).Select(static f => f.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Catalog.Playlists.RemoveAll(p => p.FolderId != null && doomed.Contains(p.FolderId));
            Catalog.Folders.RemoveAll(f => doomed.Contains(f.Id));
            return SidebarCommandResult.Ok(folder.Id);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> DuplicateFolderAsync(string folderId, CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var source = FindFolder(folderId);
            if (source == null)
                return Fail(SidebarCommandError.NotFound);

            var tree = SidebarFolderTree.Resolve(Catalog);
            var subtree = tree.Subtree(source.Id);
            var idMap = AllocateFolderIds(subtree);

            var copies = subtree.Select(f => CopyFolder(f, source, idMap, tree)).ToList();
            var rootCopy = copies[0];
            rootCopy.Name = SidebarNaming.Copy(source.Name, SiblingFolderNames(tree.ParentOf(source.Id), null), "Folder");

            var sourceIndex = Catalog.Folders.FindIndex(f => ReferenceEquals(f, source));
            Catalog.Folders.Insert(sourceIndex + 1, rootCopy);
            Catalog.Folders.AddRange(copies.Skip(1));
            Catalog.Playlists.AddRange(CopyPlaylistsOf(idMap));
            return SidebarCommandResult.Ok(rootCopy.Id);
        }, cancellationToken);

    /// <inheritdoc />
    public Task<SidebarCommandResult> MoveFolderAsync(
        string folderId,
        string? newParentFolderId,
        int index,
        CancellationToken cancellationToken) =>
        RunAsync(() =>
        {
            var folder = FindFolder(folderId);
            var parent = ResolveParentFolder(newParentFolderId, out var parentFound);
            if (folder == null || !parentFound)
                return Fail(SidebarCommandError.NotFound);

            var tree = SidebarFolderTree.Resolve(Catalog);
            if (parent != null && tree.IsSelfOrDescendant(parent.Id, folder.Id))
                return Fail(SidebarCommandError.CycleDetected);

            var group = tree.ChildrenOf(parent?.Id).ToList();
            folder.ParentFolderId = parent?.Id;
            SidebarListMove.PlaceInGroup(Catalog.Folders, folder, group, index);
            return SidebarCommandResult.Ok(folder.Id);
        }, cancellationToken);

    /// <summary>Resolves a parent folder id. Null or blank means the root. An unknown id sets <paramref name="found"/> false.</summary>
    private PlaylistFolderDto? ResolveParentFolder(string? parentFolderId, out bool found)
    {
        if (string.IsNullOrWhiteSpace(parentFolderId))
        {
            found = true;
            return null;
        }

        var parent = FindFolder(parentFolderId);
        found = parent != null;
        return parent;
    }

    private IEnumerable<string> SiblingFolderNames(string? parentId, PlaylistFolderDto? exclude) =>
        SidebarFolderTree.Resolve(Catalog).ChildrenOf(parentId)
            .Where(f => !ReferenceEquals(f, exclude))
            .Select(static f => f.Name);

    private Dictionary<string, string> AllocateFolderIds(List<PlaylistFolderDto> subtree)
    {
        var taken = Catalog.Folders.Select(f => f.Id).ToList();
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in subtree)
        {
            var id = NewId(taken);
            taken.Add(id);
            map[folder.Id] = id;
        }

        return map;
    }

    private static PlaylistFolderDto CopyFolder(
        PlaylistFolderDto folder,
        PlaylistFolderDto subtreeRoot,
        Dictionary<string, string> idMap,
        SidebarFolderTree tree)
    {
        var parent = tree.ParentOf(folder.Id);
        var parentId = ReferenceEquals(folder, subtreeRoot) || parent == null ? parent : idMap[parent];
        return new PlaylistFolderDto { Id = idMap[folder.Id], Name = folder.Name, ParentFolderId = parentId };
    }

    private IEnumerable<PlaylistDto> CopyPlaylistsOf(Dictionary<string, string> idMap)
    {
        var ids = Catalog.Playlists.Select(p => p.Id).ToList();
        var copies = new List<PlaylistDto>();
        foreach (var playlist in Catalog.Playlists.Where(p => p.FolderId != null && idMap.ContainsKey(p.FolderId)).ToList())
        {
            var copy = CopyPlaylist(playlist, NewId(ids.Concat(copies.Select(c => c.Id))), playlist.Name, idMap[playlist.FolderId!], playlist.IsTemplate);
            copies.Add(copy);
        }

        return copies;
    }
}
