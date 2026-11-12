using ChurchPresenter.Backend.Content;
using ChurchPresenter.Models.Show.Sidebar;
using ChurchPresenter.Services.Show.Sidebar;

namespace ChurchPresenter.ViewModels;

// Items pane drag and drop (LIB-060, LIB-069, LIB-047, LIB-050). A drag never takes anything live (I1).
public sealed partial class SourceItemsViewModel
{
    /// <summary>Starts dragging the given rows. A row in rename does not drag.</summary>
    public bool BeginRowDrag(IReadOnlyList<SourceItemRowViewModel> rows)
    {
        if (Source is not { Kind: SidebarSourceKind.Library or SidebarSourceKind.Playlist } source
            || rows.Count == 0 || rows.Any(r => r.IsRenaming))
            return false;

        _drag.BeginRows(source, rows.Select(r => new SidebarDraggedRow(r.RowId, r.PresentationPath, r.Kind)).ToList());
        return true;
    }

    public void EndDrag() => _drag.End();

    public void ReportDropFailure(Exception ex) => _runner.Notifier.Error($"Could not complete the drop. {ex.Message}");

    /// <summary>Checks a drop on the list or on one row, for the caption and the insertion line.</summary>
    public SidebarDropDecision EvaluateDrop(SidebarDropTarget target, IReadOnlyList<string>? files = null)
    {
        var payload = files != null ? SidebarDragSession.ForFiles(files) : _drag.Payload;
        if (payload == null)
            return SidebarDropDecision.NotAllowed;

        return SidebarDropRules.Evaluate(payload, target, SidebarOutlineSnapshot.Empty, Source, false, IsFilterActive);
    }

    /// <summary>Drop on the list at an insertion position: reorder rows, or add dropped files (LIB-069).</summary>
    public async Task DropOnListAsync(int insertIndex, IReadOnlyList<string>? files)
    {
        var target = new SidebarDropTarget(SidebarDropArea.ItemsList);
        var decision = EvaluateDrop(target, files);
        var dragged = _drag.Rows;
        _drag.End();
        if (!decision.IsAllowed)
            return;

        if (files != null)
            await DropFilesAsync(files, insertIndex).ConfigureAwait(true);
        else
            await ReorderAsync(dragged, insertIndex).ConfigureAwait(true);
    }

    /// <summary>Drop of a presentation row on a placeholder row (LIB-047).</summary>
    public async Task DropOnPlaceholderAsync(SourceItemRowViewModel placeholder)
    {
        var target = new SidebarDropTarget(SidebarDropArea.ItemsPlaceholderRow, placeholder.RowId, placeholder.Label);
        var decision = EvaluateDrop(target);
        var dragged = _drag.Rows;
        _drag.End();
        if (!decision.IsAllowed || CurrentPlaylistId is not { } playlistId || dragged.FirstOrDefault()?.PresentationPath is not { } path)
            return;

        await LinkPlaceholderAsync(playlistId, placeholder.RowId, path).ConfigureAwait(true);
    }

    private async Task ReorderAsync(IReadOnlyList<SidebarDraggedRow> dragged, int insertIndex)
    {
        var order = Rows.Select(r => r.RowId).ToList();
        var moved = dragged.Select(d => d.RowId).ToList();
        if (SidebarInsertMath.IsNoOpMove(order, moved, insertIndex))
            return;

        if (CurrentPlaylistId is { } playlistId)
        {
            await _runner.RunAsync(() => _commands.MoveItemsAsync(playlistId, moved, insertIndex, default), "Could not move the rows").ConfigureAwait(true);
            return;
        }

        if (CurrentLibraryId is not { } libraryId)
            return;

        var pathById = Rows.Where(r => r.PresentationPath != null).ToDictionary(r => r.RowId, r => r.PresentationPath!);
        foreach (var (id, index) in SidebarInsertMath.PlanSequentialMoves(order, moved, insertIndex))
        {
            if (!pathById.TryGetValue(id, out var path))
                continue;

            var result = await _runner.RunAsync(() => _commands.ReorderLibraryPresentationAsync(libraryId, path, index, default), "Could not move the presentation").ConfigureAwait(true);
            if (result == null)
                break;
        }
    }

    private async Task DropFilesAsync(IReadOnlyList<string> files, int insertIndex)
    {
        var presentations = files.Where(f => f.EndsWith(".cpres", StringComparison.OrdinalIgnoreCase)).ToList();
        var media = files.Where(SidebarMediaExtensions.IsMedia).ToList();
        if (CurrentPlaylistId is { } playlistId && media.Count > 0)
            await AddMediaFilesAsync(playlistId, media, insertIndex).ConfigureAwait(true);

        if (presentations.Count == 0)
            return;

        var libraryId = CurrentLibraryId ?? _catalog.Catalog.Libraries.FirstOrDefault()?.Id;
        if (libraryId == null)
        {
            _runner.Notifier.Error("Create a library first, then drop presentations into it.");
            return;
        }

        await _runner.GuardAndRefreshAsync(async () =>
        {
            var result = await _host.ImportPresentationsAsync(presentations, libraryId, CurrentPlaylistId, default).ConfigureAwait(true);
            if (result != null)
                HostResultApplied?.Invoke(result);
        }, "Could not import the dropped files").ConfigureAwait(true);
    }
}
