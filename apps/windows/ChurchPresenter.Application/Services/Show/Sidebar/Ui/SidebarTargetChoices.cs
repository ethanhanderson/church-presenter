using ChurchPresenter.Models.Show.Sidebar;

namespace ChurchPresenter.Services.Show.Sidebar;

/// <summary>A playlist in the Add to submenu. <see cref="FolderPath"/> is null for a root playlist, else <c>Folder / Sub folder</c>.</summary>
public sealed record SidebarPlaylistChoice(string? FolderPath, string Id, string Name);

/// <summary>Builds submenu target lists from the outline (LIB-070). Pure.</summary>
public static class SidebarTargetChoices
{
    /// <summary>Root playlists first, then each folder's playlists in tree order.</summary>
    public static IReadOnlyList<SidebarPlaylistChoice> Playlists(SidebarOutlineSnapshot outline)
    {
        ArgumentNullException.ThrowIfNull(outline);
        var result = new List<SidebarPlaylistChoice>();
        Collect(outline.PlaylistRoots.Where(n => n.Kind == SidebarOutlineNodeKind.Playlist), null, result);
        foreach (var folder in outline.PlaylistRoots.Where(n => n.Kind == SidebarOutlineNodeKind.Folder))
            CollectFolder(folder, null, result);

        return result;
    }

    private static void CollectFolder(SidebarOutlineNode folder, string? parentPath, List<SidebarPlaylistChoice> result)
    {
        var path = parentPath == null ? folder.Name : $"{parentPath} / {folder.Name}";
        Collect(folder.Children.Where(n => n.Kind == SidebarOutlineNodeKind.Playlist), path, result);
        foreach (var child in folder.Children.Where(n => n.Kind == SidebarOutlineNodeKind.Folder))
            CollectFolder(child, path, result);
    }

    private static void Collect(IEnumerable<SidebarOutlineNode> playlists, string? path, List<SidebarPlaylistChoice> result) =>
        result.AddRange(playlists.Select(p => new SidebarPlaylistChoice(path, p.Id, p.Name)));
}
