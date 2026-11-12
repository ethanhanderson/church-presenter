using ChurchPresenter.Models.Show.Sidebar;

namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>A resolved drop on the outline: the arguments for <c>MoveFolderAsync</c> or <c>MovePlaylistAsync</c>.</summary>
public sealed record SidebarOutlineMove(string? ParentFolderId, int Index);

/// <summary>Read-only questions about an outline snapshot, used by drag and drop and by delete confirms.</summary>
public static class SidebarOutlineQueries
{
    /// <summary>True when <paramref name="candidateId"/> is <paramref name="folderId"/> or lies inside it (I5).</summary>
    public static bool IsSelfOrDescendant(SidebarOutlineSnapshot outline, string folderId, string? candidateId)
    {
        if (candidateId is null)
            return false;

        if (string.Equals(folderId, candidateId, StringComparison.OrdinalIgnoreCase))
            return true;

        var folder = Find(outline.PlaylistRoots, folderId);
        return folder != null && Find(folder.Children, candidateId) != null;
    }

    /// <summary>Counts playlists inside a folder subtree, for the delete confirm (LIB-061).</summary>
    public static int CountPlaylistsInside(SidebarOutlineSnapshot outline, string folderId)
    {
        var folder = Find(outline.PlaylistRoots, folderId);
        return folder == null ? 0 : CountPlaylists(folder.Children);
    }

    /// <summary>Position of a library among libraries, or -1.</summary>
    public static int LibraryIndex(SidebarOutlineSnapshot outline, string libraryId) =>
        IndexOf(outline.Libraries, libraryId);

    /// <summary>Insertion index among libraries for a drop Before or After a library row (LIB-060).</summary>
    public static int LibraryInsertIndex(SidebarOutlineSnapshot outline, string targetLibraryId, SidebarDropPosition position)
    {
        var index = LibraryIndex(outline, targetLibraryId);
        if (index < 0)
            return outline.Libraries.Count;

        return position == SidebarDropPosition.Before ? index : index + 1;
    }

    /// <summary>
    /// Resolves a drop of a folder or playlist into the parent and index the move commands take.
    /// The index counts only siblings of the dragged kind, in the original list, and folders sort before playlists (LIB-060).
    /// </summary>
    /// <returns>Null when the target is not on the playlist tree.</returns>
    public static SidebarOutlineMove? ResolveMove(
        SidebarOutlineSnapshot outline,
        SidebarOutlineNodeKind draggedKind,
        SidebarDropTarget target)
    {
        if (target.Area == SidebarDropArea.OutlineBlank)
            return new SidebarOutlineMove(null, SiblingCount(outline.PlaylistRoots, draggedKind));

        if (target.Id is null || target.Area is not (SidebarDropArea.OutlineFolder or SidebarDropArea.OutlinePlaylist))
            return null;

        if (target.Area == SidebarDropArea.OutlineFolder && target.Position == SidebarDropPosition.Into)
        {
            var folder = Find(outline.PlaylistRoots, target.Id);
            return folder == null ? null : new SidebarOutlineMove(folder.Id, SiblingCount(folder.Children, draggedKind));
        }

        var (parentId, siblings) = ParentOf(outline.PlaylistRoots, null, target.Id);
        if (siblings == null)
            return null;

        return new SidebarOutlineMove(parentId, IndexNextTo(siblings, draggedKind, target));
    }

    private static int IndexNextTo(IReadOnlyList<SidebarOutlineNode> siblings, SidebarOutlineNodeKind draggedKind, SidebarDropTarget target)
    {
        var targetIndex = IndexOf(siblings, target.Id!);
        var targetNode = siblings[targetIndex];
        var kinds = siblings.Where(s => IsFolder(s) == (draggedKind == SidebarOutlineNodeKind.Folder)).ToList();
        if (IsFolder(targetNode) != (draggedKind == SidebarOutlineNodeKind.Folder))
        {
            // Folders sort first: a playlist next to a folder goes to the front, a folder next to a playlist to the end.
            return draggedKind == SidebarOutlineNodeKind.Folder ? kinds.Count : 0;
        }

        var same = kinds.FindIndex(s => string.Equals(s.Id, target.Id, StringComparison.OrdinalIgnoreCase));
        return target.Position == SidebarDropPosition.Before ? same : same + 1;
    }

    private static bool IsFolder(SidebarOutlineNode node) => node.Kind == SidebarOutlineNodeKind.Folder;

    private static int SiblingCount(IReadOnlyList<SidebarOutlineNode> nodes, SidebarOutlineNodeKind kind) =>
        nodes.Count(n => n.Kind == kind);

    private static int CountPlaylists(IReadOnlyList<SidebarOutlineNode> nodes) =>
        nodes.Sum(n => n.Kind == SidebarOutlineNodeKind.Playlist ? 1 : CountPlaylists(n.Children));

    private static int IndexOf(IReadOnlyList<SidebarOutlineNode> nodes, string id)
    {
        for (var i = 0; i < nodes.Count; i++)
        {
            if (string.Equals(nodes[i].Id, id, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    private static SidebarOutlineNode? Find(IReadOnlyList<SidebarOutlineNode> nodes, string id)
    {
        foreach (var node in nodes)
        {
            if (string.Equals(node.Id, id, StringComparison.OrdinalIgnoreCase))
                return node;

            var inner = Find(node.Children, id);
            if (inner != null)
                return inner;
        }

        return null;
    }

    private static (string? ParentId, IReadOnlyList<SidebarOutlineNode>? Siblings) ParentOf(
        IReadOnlyList<SidebarOutlineNode> nodes,
        string? parentId,
        string id)
    {
        if (IndexOf(nodes, id) >= 0)
            return (parentId, nodes);

        foreach (var node in nodes.Where(IsFolder))
        {
            var found = ParentOf(node.Children, node.Id, id);
            if (found.Siblings != null)
                return found;
        }

        return (null, null);
    }
}
