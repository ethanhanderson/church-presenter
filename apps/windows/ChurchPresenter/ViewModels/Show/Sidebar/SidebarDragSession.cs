using ChurchPresenter.Backend.Content;
using ChurchPresenter.Models.Show.Sidebar;
using ChurchPresenter.Services.Show.Sidebar;

namespace ChurchPresenter.ViewModels;

/// <summary>One dragged items-pane row: the id the commands use and the presentation path when it has one.</summary>
public sealed record SidebarDraggedRow(string RowId, string? PresentationPath, PlaylistItemKind Kind);

/// <summary>
/// In-app drag state shared by the outline and the items pane. The built-in drag data of WinUI carries only
/// text and files, so rows and nodes travel here instead. Cleared when the drag ends. A drag never takes anything live (I1).
/// </summary>
public sealed class SidebarDragSession
{
    public SidebarDragPayload? Payload { get; private set; }

    public IReadOnlyList<SidebarDraggedRow> Rows { get; private set; } = Array.Empty<SidebarDraggedRow>();

    public bool IsActive => Payload != null;

    public void BeginRows(SidebarSourceRef source, IReadOnlyList<SidebarDraggedRow> rows)
    {
        Rows = rows;
        Payload = new SidebarDragPayload(SidebarDragKind.ItemRows, source, rows.Select(r => r.Kind).ToList());
    }

    public void BeginNode(SidebarOutlineNodeKind kind, string id)
    {
        Rows = Array.Empty<SidebarDraggedRow>();
        Payload = new SidebarDragPayload(SidebarDragKind.OutlineNode, null, null, kind, id);
    }

    public void End()
    {
        Payload = null;
        Rows = Array.Empty<SidebarDraggedRow>();
    }

    /// <summary>Classifies files dragged in from Explorer. Only <c>.cpres</c> imports as a presentation today.</summary>
    public static SidebarDragPayload ForFiles(IReadOnlyList<string> paths) => new(
        SidebarDragKind.ExternalFiles,
        HasPresentationFiles: paths.Any(p => p.EndsWith(".cpres", StringComparison.OrdinalIgnoreCase)),
        HasMediaFiles: paths.Any(SidebarMediaExtensions.IsMedia));
}
