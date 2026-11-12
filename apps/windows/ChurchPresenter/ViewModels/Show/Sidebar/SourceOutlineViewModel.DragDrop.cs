using ChurchPresenter.Models.Show.Sidebar;

namespace ChurchPresenter.ViewModels;

// Outline drag and drop (LIB-060). The view finds the target row and position; the rules and commands live here.
public sealed partial class SourceOutlineViewModel
{
    /// <summary>Starts a drag of a library, folder, or playlist node.</summary>
    public bool BeginNodeDrag(OutlineNodeViewModel node)
    {
        var kind = node.Kind switch
        {
            OutlineNodeKind.Library => SidebarOutlineNodeKind.Library,
            OutlineNodeKind.Folder => SidebarOutlineNodeKind.Folder,
            OutlineNodeKind.Playlist => SidebarOutlineNodeKind.Playlist,
            _ => (SidebarOutlineNodeKind?)null,
        };
        if (kind is not { } nodeKind || node.IsRenaming)
            return false;

        _drag.BeginNode(nodeKind, node.Id);
        return true;
    }

    public bool IsNodeDrag => _drag.Payload?.Kind == SidebarDragKind.OutlineNode;

    public void EndDrag() => _drag.End();

    /// <summary>Checks a drop for the cursor caption. <paramref name="files"/> is set for a drag from Explorer.</summary>
    public SidebarDropDecision EvaluateDrop(SidebarDropTarget target, bool ctrl, IReadOnlyList<string>? files = null)
    {
        var payload = files != null ? SidebarDragSession.ForFiles(files) : _drag.Payload;
        if (payload == null)
            return SidebarDropDecision.NotAllowed;

        var active = ActiveNode?.ToSourceRef() is { } source
            ? source
            : null;
        return SidebarDropRules.Evaluate(payload, target, _snapshot, active, ctrl, filterActive: false);
    }

    /// <summary>Runs an in-app drop (rows or a node).</summary>
    public async Task DropAsync(SidebarDropTarget target, bool ctrl)
    {
        var payload = _drag.Payload;
        var decision = EvaluateDrop(target, ctrl);
        var rows = _drag.Rows;
        _drag.End();
        if (payload == null || !decision.IsAllowed)
            return;

        if (payload.Kind == SidebarDragKind.ItemRows)
            await DropRowsAsync(payload, rows, target, decision).ConfigureAwait(true);
        else
            await DropNodeAsync(payload, target).ConfigureAwait(true);
    }

    /// <summary>Runs a drop of files from Explorer onto a library or playlist (LIB-050).</summary>
    public async Task DropFilesAsync(IReadOnlyList<string> paths, SidebarDropTarget target)
    {
        var decision = EvaluateDrop(target, false, paths);
        if (!decision.IsAllowed)
            return;

        var presentations = paths.Where(p => p.EndsWith(".cpres", StringComparison.OrdinalIgnoreCase)).ToList();
        var libraryId = target.Area == SidebarDropArea.OutlineLibrary ? target.Id : _catalog.Catalog.Libraries.FirstOrDefault()?.Id;
        var playlistId = target.Area == SidebarDropArea.OutlinePlaylist ? target.Id : null;
        if (libraryId == null)
        {
            _runner.Notifier.Error("Create a library first, then drop presentations into it.");
            return;
        }

        await RunHostFlowAsync(() => _host.ImportPresentationsAsync(presentations, libraryId, playlistId, default), "Could not import the dropped files").ConfigureAwait(true);
    }

    private async Task DropRowsAsync(
        SidebarDragPayload payload,
        IReadOnlyList<SidebarDraggedRow> rows,
        SidebarDropTarget target,
        SidebarDropDecision decision)
    {
        var source = payload.Source!;
        var paths = rows.Select(r => r.PresentationPath).Where(p => !string.IsNullOrWhiteSpace(p)).Cast<string>().ToList();
        await _runner.GuardAndRefreshAsync(async () =>
        {
            foreach (var path in paths)
                await ApplyRowDropAsync(source, path, target, decision).ConfigureAwait(true);

            _runner.Notifier.Show($"{decision.Caption}: {paths.Count} presentation(s).", SidebarNoticeSeverity.Success);
        }, "Could not drop the presentations").ConfigureAwait(true);
    }

    private Task ApplyRowDropAsync(SidebarSourceRef source, string path, SidebarDropTarget target, SidebarDropDecision decision)
    {
        if (target.Area == SidebarDropArea.OutlinePlaylist)
            return _presentationActions.AddPresentationToPlaylistAsync(target.Id!, path);

        if (decision.Operation == SidebarDropOperation.Move)
            return _presentationActions.MovePresentationToLibraryAsync(source.Id, target.Id!, path);

        return _presentationActions.AddPresentationToLibraryAsync(target.Id!, path);
    }

    private async Task DropNodeAsync(SidebarDragPayload payload, SidebarDropTarget target)
    {
        var id = payload.NodeId!;
        var kind = payload.NodeKind!.Value;
        if (kind == SidebarOutlineNodeKind.Library)
        {
            var index = SidebarOutlineQueries.LibraryInsertIndex(_snapshot, target.Id!, target.Position);
            await _runner.RunAsync(() => _commands.ReorderLibraryAsync(id, index, default), "Could not move the library").ConfigureAwait(true);
            return;
        }

        if (SidebarOutlineQueries.ResolveMove(_snapshot, kind, target) is not { } move)
            return;

        await _runner.RunAsync(
            () => kind == SidebarOutlineNodeKind.Folder
                ? _commands.MoveFolderAsync(id, move.ParentFolderId, move.Index, default)
                : _commands.MovePlaylistAsync(id, move.ParentFolderId, move.Index, default),
            "Could not move the item").ConfigureAwait(true);
    }
}
