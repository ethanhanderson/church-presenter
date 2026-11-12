using ChurchPresenter.Backend.Content;

namespace ChurchPresenter.Models.Show.Sidebar;

/// <summary>Kind of source the items pane can show.</summary>
public enum SidebarSourceKind
{
    Library,
    Playlist,
    Folder,
}

/// <summary>Identifies the active source in the outline (LIB-058).</summary>
public sealed record SidebarSourceRef(SidebarSourceKind Kind, string Id);

/// <summary>Kind of outline node. Section labels are template-level and are not nodes (LIB-054).</summary>
public enum SidebarOutlineNodeKind
{
    Library,
    Folder,
    Playlist,
}

/// <summary>
/// One outline node. <see cref="Id"/> is the library, folder, or playlist id and stays stable across
/// refreshes so view models can diff by id (LIB-075). Only folders have children.
/// </summary>
public sealed record SidebarOutlineNode(
    SidebarOutlineNodeKind Kind,
    string Id,
    string Name,
    IReadOnlyList<SidebarOutlineNode> Children);

/// <summary>Immutable outline: libraries in catalog order, then the playlist tree (folders and playlists).</summary>
public sealed record SidebarOutlineSnapshot(
    IReadOnlyList<SidebarOutlineNode> Libraries,
    IReadOnlyList<SidebarOutlineNode> PlaylistRoots)
{
    public static SidebarOutlineSnapshot Empty { get; } =
        new(Array.Empty<SidebarOutlineNode>(), Array.Empty<SidebarOutlineNode>());
}

/// <summary>
/// One items-pane row. <see cref="RowId"/> is the playlist item id, or the presentation path for a library row.
/// <see cref="HeaderColor"/> is a <c>#RRGGBB</c> string, never a brush (REQ-WIN-018).
/// </summary>
public sealed record SidebarItemRow(
    string RowId,
    PlaylistItemKind Kind,
    string Label,
    string? TrailingText,
    TimeSpan? Duration,
    string? PresentationPath,
    string? OwningLibraryId,
    string? OwningLibraryName,
    bool IsHidden,
    bool IsMissing,
    string? HeaderColor);

/// <summary>
/// Rows for one source. <see cref="ItemCount"/> excludes hidden and header rows (LIB-062);
/// <see cref="ShownCount"/> is the count after the filter (LIB-072).
/// </summary>
public sealed record SidebarItemsSnapshot(
    SidebarSourceRef? Source,
    IReadOnlyList<SidebarItemRow> Rows,
    int ItemCount,
    int TotalMinutes,
    int ShownCount)
{
    public static SidebarItemsSnapshot Empty(SidebarSourceRef? source) =>
        new(source, Array.Empty<SidebarItemRow>(), 0, 0, 0);
}
