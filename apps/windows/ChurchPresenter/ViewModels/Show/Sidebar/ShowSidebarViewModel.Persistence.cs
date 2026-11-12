using ChurchPresenter.Models.Show.Sidebar;

namespace ChurchPresenter.ViewModels;

// Machine-local sidebar preferences and the last selection, stored in the workspace file (LIB-055, LIB-057).
public sealed partial class ShowSidebarViewModel
{
    private const string LibraryLiteral = "library";
    private const string PlaylistLiteral = "playlist";
    private const string FolderLiteral = "folder";

    /// <summary>
    /// Loads the saved layout, expansion, source, and row once, then refreshes both panes. The page calls it after the
    /// workspace and catalog loaded. Later calls only refresh.
    /// </summary>
    public void RestoreFromWorkspace()
    {
        if (_restored)
        {
            RefreshFromCatalog();
            return;
        }

        _restored = true;
        var w = _workspace.Workspace;
        IsPaneOpen = w.ShowSidebarPaneOpen ?? true;
        PaneLength = WorkspaceDto.NormalizeStoredShowSidebarPaneLength(w.ShowSidebarPaneLength);
        ItemsPaneHeight = WorkspaceDto.NormalizeStoredShowSidebarItemsHeight(w.ShowSidebarItemsHeight);
        Outline.SetExpandedFolderIds(w.ShowSidebarExpandedFolderIds);
        RefreshFromCatalog();
        Outline.ApplyExpansionFromSet();

        if (StoredSource(w) is { } source && SourceExists(Outline.Snapshot, source))
        {
            SelectSource(source);
            RestoreRow(w.ShowSidebarRowId);
        }
    }

    /// <summary>
    /// Keeps the items pane selection in step with the deck's presentation (startup, Search, Editor round trip).
    /// It selects the first row of the active source that shows <paramref name="presentationPath"/>, without opening the
    /// deck again and without taking anything live. A row that already shows the path stays selected.
    /// </summary>
    public void SyncRowToDeckPresentation(string? presentationPath)
    {
        if (string.IsNullOrWhiteSpace(presentationPath) || ActiveSource is null)
            return;

        if (Items.SelectedRows.Any(r => r.PresentationPath is { } p && PathsEqual(p, presentationPath)))
            return;

        if (Items.FindRowIdByPath(presentationPath) is not { } rowId)
            return;

        _suppressOpen = true;
        try
        {
            Items.RequestSelect(new[] { rowId });
        }
        finally
        {
            _suppressOpen = false;
        }
    }

    private bool PathsEqual(string a, string b) =>
        string.Equals(SafeNormalize(a), SafeNormalize(b), StringComparison.OrdinalIgnoreCase);
    private static SidebarSourceRef? StoredSource(WorkspaceDto w)
    {
        if (!string.IsNullOrWhiteSpace(w.ShowSidebarSourceId))
        {
            var kind = w.ShowSidebarSourceKind switch
            {
                LibraryLiteral => SidebarSourceKind.Library,
                PlaylistLiteral => SidebarSourceKind.Playlist,
                FolderLiteral => SidebarSourceKind.Folder,
                _ => (SidebarSourceKind?)null,
            };
            return kind is { } k ? new SidebarSourceRef(k, w.ShowSidebarSourceId) : null;
        }

        // Older workspace files only know the deck selection.
        if (!string.IsNullOrWhiteSpace(w.SelectedPlaylistId))
            return new SidebarSourceRef(SidebarSourceKind.Playlist, w.SelectedPlaylistId);

        return string.IsNullOrWhiteSpace(w.SelectedLibraryId) ? null : new SidebarSourceRef(SidebarSourceKind.Library, w.SelectedLibraryId);
    }

    // The deck already restored its own presentation, so selecting the row must not open it a second time.
    private void RestoreRow(string? rowId)
    {
        if (string.IsNullOrWhiteSpace(rowId) || Items.Rows.All(r => r.RowId != rowId))
            return;

        _suppressOpen = true;
        try
        {
            Items.RequestSelect(new[] { rowId });
        }
        finally
        {
            _suppressOpen = false;
        }
    }

    private void SchedulePersist()
    {
        if (!_restored)
            return;

        _ = PersistAsync();
    }

    private async Task PersistAsync()
    {
        _saveDebounce?.Cancel();
        var cts = _saveDebounce = new CancellationTokenSource();
        try
        {
            await Task.Delay(400, cts.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        var source = ActiveSource;
        var row = Items.SelectedRows.Count == 1 ? Items.SelectedRows[0].RowId : null;
        _workspace.Update(w =>
        {
            w.ShowSidebarPaneOpen = IsPaneOpen;
            w.ShowSidebarPaneLength = PaneLength;
            w.ShowSidebarItemsHeight = ItemsPaneHeight;
            w.ShowSidebarExpandedFolderIds = Outline.ExpandedFolderIds.ToList();
            w.ShowSidebarSourceKind = source?.Kind switch
            {
                SidebarSourceKind.Library => LibraryLiteral,
                SidebarSourceKind.Playlist => PlaylistLiteral,
                SidebarSourceKind.Folder => FolderLiteral,
                _ => null,
            };
            w.ShowSidebarSourceId = source?.Id;
            w.ShowSidebarRowId = row;
        });
        try
        {
            await _workspace.SaveAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notifier.Error($"Could not save the sidebar layout. {ex.Message}");
        }
    }
}
