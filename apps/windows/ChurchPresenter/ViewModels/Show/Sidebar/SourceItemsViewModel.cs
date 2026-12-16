using System.Collections.ObjectModel;

using ChurchPresenter.Backend.Content;
using ChurchPresenter.Features.Show.Sidebar;
using ChurchPresenter.Models.Show.Sidebar;
using ChurchPresenter.Services.Media;
using ChurchPresenter.Services.Show.Take;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

/// <summary>A submenu entry with a check mark, for Arrangement, Destination, and Resize.</summary>
public sealed record SidebarChoice(string Id, string Label, bool IsChecked);

/// <summary>A folder heading and the playlists under it, for the Add to submenu (LIB-070). A null title means the root.</summary>
public sealed record SidebarTargetGroup(string? Title, IReadOnlyList<SidebarTarget> Targets);

/// <summary>
/// Items pane host state (LIB-062 to LIB-073): rows, selection, filter, header text, empty state, and the commands for
/// the create menu and the row context menus. Catalog changes go through <see cref="ISidebarCatalogCommands"/> or
/// <see cref="IPresentationItemActionService"/> only (I4); taking a row live goes through
/// <see cref="IPlaylistItemActivationService"/> only (I1). This file holds state; commands live in the other partial files.
/// </summary>
public sealed partial class SourceItemsViewModel : ObservableObject
{
    private readonly ISidebarCatalogCommands _commands;
    private readonly IPlaylistItemActivationService _activation;
    private readonly IPlaylistLiveRowCursor _liveRows;
    private readonly ISidebarDialogService _dialogs;
    private readonly ISidebarPresentationHost _host;
    private readonly IPresentationItemActionService _presentationActions;
    private readonly ISidebarPresentationClipboardService _presentationClipboard;
    private readonly IPresentationProjectService _projects;
    private readonly IShowControlsService _showControls;
    private readonly ICatalogService _catalog;
    private readonly IContentDirectoryService _content;
    private readonly IMediaLibraryService _mediaLibrary;
    private readonly SidebarCommandRunner _runner;
    private readonly SidebarDragSession _drag;
    private readonly SidebarSelectionModel _selection = new();
    private IReadOnlyList<SourceItemRowViewModel> _selectedRows = Array.Empty<SourceItemRowViewModel>();
    private SidebarItemsSnapshot _snapshot = SidebarItemsSnapshot.Empty(null);
    private IReadOnlyList<SidebarActionGroup> _actionGroups = Array.Empty<SidebarActionGroup>();
    private CancellationTokenSource? _filterDebounce;
    private bool _suppressFilterEvent;
    private int _sourceFailureCount;
    private readonly HashSet<string> _sessionMissingIds = new(StringComparer.OrdinalIgnoreCase);

    public SourceItemsViewModel(
        ISidebarCatalogCommands commands,
        IPlaylistItemActivationService activation,
        IPlaylistLiveRowCursor liveRows,
        ISidebarDialogService dialogs,
        ISidebarPresentationHost host,
        IPresentationItemActionService presentationActions,
        ISidebarPresentationClipboardService presentationClipboard,
        IPresentationProjectService projects,
        IShowControlsService showControls,
        ICatalogService catalog,
        IContentDirectoryService content,
        IMediaLibraryService mediaLibrary,
        SidebarCommandRunner runner,
        SidebarDragSession drag)
    {
        _commands = ConstructorGuard.Required(commands);
        _activation = ConstructorGuard.Required(activation);
        _liveRows = ConstructorGuard.Required(liveRows);
        _dialogs = ConstructorGuard.Required(dialogs);
        _host = ConstructorGuard.Required(host);
        _presentationActions = ConstructorGuard.Required(presentationActions);
        _presentationClipboard = ConstructorGuard.Required(presentationClipboard);
        _projects = ConstructorGuard.Required(projects);
        _showControls = ConstructorGuard.Required(showControls);
        _catalog = ConstructorGuard.Required(catalog);
        _content = ConstructorGuard.Required(content);
        _mediaLibrary = ConstructorGuard.Required(mediaLibrary);
        _runner = ConstructorGuard.Required(runner);
        _drag = ConstructorGuard.Required(drag);
    }

    public ObservableCollection<SourceItemRowViewModel> Rows { get; } = new();

    /// <summary>Playlists for the Add to submenu, grouped by folder (LIB-070).</summary>
    public IReadOnlyList<SidebarTargetGroup> PlaylistTargetGroups { get; private set; } = Array.Empty<SidebarTargetGroup>();

    /// <summary>Libraries for the Move to submenu (LIB-070).</summary>
    public ObservableCollection<SidebarTarget> LibraryTargets { get; } = new();

    /// <summary>Actions on the single selected cue or header, for the Remove Action submenu (LIB-070).</summary>
    public ObservableCollection<SidebarTarget> SelectedRowActions { get; } = new();

    /// <summary>Add Action groups built from the Show controls (LIB-009a). Refreshed before a menu opens.</summary>
    public IReadOnlyList<SidebarActionGroup> ActionGroups => _actionGroups;

    /// <summary>Called when exactly one presentation row becomes selected (LIB-067). Set by <see cref="ShowSidebarViewModel"/>.</summary>
    public Action<SourceItemRowViewModel>? PresentationRowSelected { get; set; }

    /// <summary>Called after a host flow (create, import) so the root selects what it made.</summary>
    public Action<SidebarHostResult>? HostResultApplied { get; set; }

    /// <summary>Called to jump to a library presentation (Show in Library, LIB-071).</summary>
    public Action<string, string>? ShowInLibraryRequested { get; set; }

    /// <summary>Called after presentations were deleted so the deck can close them.</summary>
    public Action<IReadOnlyList<string>>? PresentationsDeleted { get; set; }

    /// <summary>Called on Enter for a presentation row: moves focus to the deck (LIB-068).</summary>
    public Action? FocusDeckRequested { get; set; }

    /// <summary>Called when the filter text settles (debounced). Set by <see cref="ShowSidebarViewModel"/>.</summary>
    public Action? FilterChanged { get; set; }

    /// <summary>The view should select these rows and scroll the first into view.</summary>
    public event EventHandler<IReadOnlyList<string>>? SelectionRequested;

    /// <summary>The view should put focus on this row after a rename ends.</summary>
    public event EventHandler<SourceItemRowViewModel>? RenameEnded;

    /// <summary>Source kind of the active source, or null when none is active. Decides the create menu (LIB-063).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLibrarySource), nameof(IsPlaylistSource), nameof(CanAddItems))]
    public partial SidebarSourceKind? SourceKind { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFilterActive))]
    public partial string FilterText { get; set; } = string.Empty;

    /// <summary><c>{n} ITEMS</c>, <c>{n} ITEMS • {m} MINUTES</c>, or <c>{shown} OF {n} ITEMS</c> (LIB-062, LIB-072).</summary>
    [ObservableProperty]
    public partial string HeaderText { get; set; } = "0 ITEMS";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEmptyState), nameof(EmptyStateText), nameof(ShowLibraryEmptyActions), nameof(ShowPlaylistEmptyActions))]
    public partial SidebarEmptyState EmptyState { get; set; } = SidebarEmptyState.NoSource;

    /// <summary>The id of the active source, for the live marker and drops.</summary>
    public SidebarSourceRef? Source => _snapshot.Source;

    public bool IsLibrarySource => SourceKind == SidebarSourceKind.Library;

    public bool IsPlaylistSource => SourceKind == SidebarSourceKind.Playlist;

    public bool IsFilterActive => !string.IsNullOrWhiteSpace(FilterText);

    /// <summary>True when the active source is a library or playlist, so the create menu has items (LIB-063).</summary>
    public bool CanAddItems => IsLibrarySource || IsPlaylistSource;

    public bool HasEmptyState => EmptyState != SidebarEmptyState.None;

    public bool ShowLibraryEmptyActions => EmptyState == SidebarEmptyState.EmptyLibrary;

    public bool ShowPlaylistEmptyActions => EmptyState == SidebarEmptyState.EmptyPlaylist;

    public IReadOnlyList<SourceItemRowViewModel> SelectedRows => _selectedRows;

    /// <summary>Reorder is off while a filter is active (LIB-072).</summary>
    public bool CanReorder => CanAddItems && !IsFilterActive;

    /// <summary>Hint text for the empty state (LIB-058, LIB-073).</summary>
    public string EmptyStateText => EmptyState switch
    {
        SidebarEmptyState.NoSource => "Select a library or playlist",
        SidebarEmptyState.SelectPlaylist => "Select a playlist",
        SidebarEmptyState.EmptyLibrary => "No presentations",
        SidebarEmptyState.EmptyPlaylist => "Drag presentations here",
        SidebarEmptyState.NoFilterMatch => "No items match",
        _ => string.Empty,
    };

    partial void OnFilterTextChanged(string value)
    {
        if (_suppressFilterEvent)
            return;

        _ = DebounceFilterAsync();
    }

    /// <summary>Clears the filter without raising a refresh, for a source change (LIB-072).</summary>
    public void ClearFilterSilently()
    {
        _suppressFilterEvent = true;
        FilterText = string.Empty;
        _suppressFilterEvent = false;
    }

    private async Task DebounceFilterAsync()
    {
        _filterDebounce?.Cancel();
        var cts = _filterDebounce = new CancellationTokenSource();
        try
        {
            await Task.Delay(180, cts.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        FilterChanged?.Invoke();
    }

    /// <summary>
    /// Updates <see cref="Rows"/> in place from a snapshot, matching rows by <c>RowId</c> so selection, scroll, and an
    /// unaffected rename survive (LIB-075). Also sets <see cref="HeaderText"/> and <see cref="EmptyState"/>.
    /// </summary>
    public void ApplySnapshot(SidebarItemsSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _snapshot = snapshot;
        SourceKind = snapshot.Source?.Kind;

        SidebarListSync.Sync(
            Rows,
            snapshot.Rows,
            row => row.RowId,
            vm => vm.RowId,
            (row, index) => CreateRow(row, index),
            UpdateRow,
            Rows.Move);

        _selection.SetOrder(Rows.Select(r => r.RowId).ToList());
        HeaderText = SidebarHeaderText.Format(snapshot, IsFilterActive);
        EmptyState = ComputeEmptyState(snapshot);
        OnPropertyChanged(nameof(Source));
        OnPropertyChanged(nameof(CanReorder));
    }

    /// <summary>Sets the Add to and Move to targets from the outline and catalog (LIB-070).</summary>
    public void SetTargets(IReadOnlyList<SidebarPlaylistChoice> playlists, IReadOnlyList<SidebarTarget> libraries)
    {
        PlaylistTargetGroups = playlists
            .GroupBy(p => p.FolderPath)
            .OrderBy(g => g.Key is null ? 0 : 1)
            .Select(g => new SidebarTargetGroup(g.Key, g.Select(p => new SidebarTarget(p.Id, p.Name)).ToList()))
            .ToList();
        OnPropertyChanged(nameof(PlaylistTargetGroups));

        SidebarListSync.Sync(LibraryTargets, libraries, t => t.Id, t => t.Id, (t, _) => t, (old, t, index) => ReplaceIfRenamed(LibraryTargets, old, t, index), LibraryTargets.Move);
    }

    /// <summary>
    /// The target records are immutable, so a rename replaces the entry. Without it a menu would show the old name after
    /// a rename (Move to, New Playlist from Template).
    /// </summary>
    internal static void ReplaceIfRenamed(System.Collections.ObjectModel.ObservableCollection<SidebarTarget> list, SidebarTarget current, SidebarTarget wanted, int index)
    {
        if (!string.Equals(current.Name, wanted.Name, StringComparison.Ordinal))
            list[index] = wanted;
    }
    /// <summary>Sets the live marker on rows that show the live presentation (LIB-074, AUTH-060).</summary>
    public void ApplyLive(string? normalizedLivePath, Func<string, string> normalize, string colorHex)
    {
        foreach (var row in Rows)
        {
            var live = normalizedLivePath != null
                && row.Kind == PlaylistItemKind.PresentationReference
                && row.PresentationPath is { } path
                && string.Equals(normalize(path), normalizedLivePath, StringComparison.OrdinalIgnoreCase);
            row.IsLive = live;
            row.LiveColorHex = live ? colorHex : null;
        }
    }

    /// <summary>The view reports its selection. Exactly one presentation row loads the deck and takes nothing live (LIB-067, I1).</summary>
    public void SetSelectedRows(IReadOnlyList<SourceItemRowViewModel> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var changed = !rows.Select(r => r.RowId).SequenceEqual(_selectedRows.Select(r => r.RowId));
        foreach (var row in Rows)
            row.IsSelected = rows.Contains(row);

        _selection.ReplaceWith(rows.Select(r => r.RowId));
        _selectedRows = rows;
        OnPropertyChanged(nameof(SelectedRows));
        RefreshSelectedRowActions();
        NotifyRowCommandStates();
        if (rows is [{ Kind: PlaylistItemKind.MediaReference }])
            _ = RefreshMediaBinAsync();

        if (changed && rows.Count == 1 && rows[0].Kind == PlaylistItemKind.PresentationReference)
            PresentationRowSelected?.Invoke(rows[0]);
    }

    /// <summary>Selects rows by id from code, for example after a create. The view applies it and reports back.</summary>
    public void RequestSelect(IReadOnlyList<string> rowIds) => SelectionRequested?.Invoke(this, rowIds);

    /// <summary>Row id for a presentation path in the active library, or null.</summary>
    public string? FindRowIdByPath(string presentationPath) => Rows.FirstOrDefault(r =>
        r.PresentationPath != null && string.Equals(_content.ResolvePresentationPath(r.PresentationPath), _content.ResolvePresentationPath(presentationPath), StringComparison.OrdinalIgnoreCase))?.RowId;

    [RelayCommand]
    private void SelectAll()
    {
        _selection.SelectAll();
        RequestSelect(_selection.SelectedIds);
    }

    [RelayCommand]
    private void ClearSelection()
    {
        _selection.Clear();
        RequestSelect(Array.Empty<string>());
    }

    /// <summary>Enter, double click, or deck card click: takes the row live through the activation service (I1).</summary>
    [RelayCommand]
    private async Task ActivateAsync()
    {
        if (_selectedRows.Count != 1 || Source is not { Kind: SidebarSourceKind.Playlist } source)
        {
            if (_selectedRows is [{ Kind: PlaylistItemKind.PresentationReference }])
                FocusDeckRequested?.Invoke();

            return;
        }

        var row = _selectedRows[0];
        if (row.Kind == PlaylistItemKind.PresentationReference)
        {
            FocusDeckRequested?.Invoke();
            return;
        }

        if (row.Kind == PlaylistItemKind.Placeholder)
            return;

        SidebarCommandResult? taken = null;
        var failuresBefore = _sourceFailureCount;
        await _runner.RunAsync(async () =>
            {
                var result = await _activation.ActivateAsync(source.Id, row.RowId, default).ConfigureAwait(true);
                taken = result;
                return result;
            }, $"Could not take \"{row.Label}\"").ConfigureAwait(true);
        ApplyActivationResult(source.Id, row, taken, failuresBefore);
    }

    // A good take records the playlist's live row, so a macro Next or Previous step moves from it (C816), and clears the failure mark.
    private void ApplyActivationResult(string playlistId, SourceItemRowViewModel row, SidebarCommandResult? taken, int failuresBefore)
    {
        if (taken is { Success: true })
            _liveRows.RecordLiveRow(playlistId, row.RowId);

        if (taken is { Success: false, Error: SidebarCommandError.SourceMissing or SidebarCommandError.DispatchFailed })
            SetSessionMissing(row, true);
        else if (taken is { Success: true } && failuresBefore == _sourceFailureCount)
            SetSessionMissing(row, false); // A failure that arrived while the take ran keeps its mark.
    }

    /// <summary>
    /// Marks a row as failed for the rest of the session, or clears the mark after a good take (LIB-009b).
    /// The mark is host state only; the catalog row is not changed.
    /// </summary>
    private void SetSessionMissing(SourceItemRowViewModel row, bool failed)
    {
        if (failed)
            _sessionMissingIds.Add(row.RowId);
        else
            _sessionMissingIds.Remove(row.RowId);

        row.IsSessionMissing = failed;
    }

    /// <summary>
    /// The media pipeline could not open or play <paramref name="source"/> (a stream URL or a file path). Marks every row that
    /// uses it and tells the operator. Safe to call from any thread of the UI queue.
    /// </summary>
    public void ReportSourceFailed(string? source, string message)
    {
        _sourceFailureCount++;
        var hits = string.IsNullOrWhiteSpace(source)
            ? new List<SourceItemRowViewModel>()
            : Rows.Where(r => r.Kind is PlaylistItemKind.VideoStream or PlaylistItemKind.AudioStream or PlaylistItemKind.MediaReference
                && FindRef(r) is { } item
                && (string.Equals(item.Url, source, StringComparison.OrdinalIgnoreCase) || string.Equals(item.Path, source, StringComparison.OrdinalIgnoreCase))).ToList();
        foreach (var row in hits)
            SetSessionMissing(row, true);

        var label = hits.Count > 0 ? $"\"{hits[0].Label}\"" : "A media source";
        _runner.Notifier.Error($"{label} could not be opened or played. {message}");
    }

    /// <summary>Tells the operator that a menu or other UI step failed, so a failure is never silent.</summary>
    public void ReportUiFailure(string attempted, Exception ex) => _runner.Notifier.Error($"{attempted}. {ex.Message}");
    /// <summary>Loads the Add Action groups and the current actions of the selected row before a menu opens.</summary>
    public async Task PrepareMenuAsync()
    {
        RefreshSelectedRowActions();
        if (_selectedRows.Any(r => r.Kind is PlaylistItemKind.Cue or PlaylistItemKind.Header))
        {
            try
            {
                _actionGroups = SidebarActionCatalog.Build(await _showControls.LoadAsync().ConfigureAwait(true));
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException)
            {
                _actionGroups = SidebarActionCatalog.Build(new ShowControlsSnapshot());
            }

            OnPropertyChanged(nameof(ActionGroups));
        }
    }

    private SourceItemRowViewModel CreateRow(SidebarItemRow row, int index)
    {
        var vm = new SourceItemRowViewModel(row, index) { IsSessionMissing = _sessionMissingIds.Contains(row.RowId) };
        vm.CommitRenameCommand = new AsyncRelayCommand(() => CommitRenameAsync(vm));
        vm.CancelRenameCommand = new RelayCommand(() => CancelRename(vm));
        return vm;
    }

    private void UpdateRow(SourceItemRowViewModel vm, SidebarItemRow row, int index)
    {
        // A rename in progress keeps the typed text. The label catches up after the commit.
        if (!vm.IsRenaming)
            vm.Row = row;
        else if (!Equals(vm.Row, row))
            vm.Row = row with { Label = vm.Row.Label };

        vm.Index = index;
    }

    private SidebarEmptyState ComputeEmptyState(SidebarItemsSnapshot snapshot)
    {
        if (snapshot.Source == null)
            return SidebarEmptyState.NoSource;

        if (snapshot.Source.Kind == SidebarSourceKind.Folder)
            return SidebarEmptyState.SelectPlaylist;

        if (snapshot.Rows.Count > 0)
            return SidebarEmptyState.None;

        if (IsFilterActive)
            return SidebarEmptyState.NoFilterMatch;

        return snapshot.Source.Kind == SidebarSourceKind.Library ? SidebarEmptyState.EmptyLibrary : SidebarEmptyState.EmptyPlaylist;
    }

    private string? CurrentPlaylistId => Source is { Kind: SidebarSourceKind.Playlist } s ? s.Id : null;

    private string? CurrentLibraryId => Source is { Kind: SidebarSourceKind.Library } s ? s.Id : null;

    /// <summary>Insert position for a new row: after the last selected row, else null for the end (LIB-063).</summary>
    private int? InsertAfterSelection() => _selectedRows.Count == 0 ? null : _selectedRows.Max(r => r.Index) + 1;

    private void NotifyRowCommandStates()
    {
        DeleteSelectedCommand.NotifyCanExecuteChanged();
        DuplicateSelectedCommand.NotifyCanExecuteChanged();
        PasteAfterSelectionCommand.NotifyCanExecuteChanged();
    }
}
