using System.ComponentModel;

using ChurchPresenter.Adapters.Media.Pipeline;
using ChurchPresenter.Backend.Content;
using ChurchPresenter.Services.Pipeline;
using ChurchPresenter.Features.Show.Sidebar;
using ChurchPresenter.Features.Show.Sources;
using ChurchPresenter.Models.Show.Sidebar;

using CommunityToolkit.Mvvm.ComponentModel;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// Root of the Show sidebar: owns both panes, the active source, the live marker, and the persisted UI preferences
/// (LIB-057, LIB-058, LIB-074). Holds host state only (REQ-WIN-017, LIB-077). The catalog is read through
/// <see cref="ICatalogService"/> and projected by <see cref="SidebarProjection"/>; it is never changed here (I4).
/// </summary>
public sealed partial class ShowSidebarViewModel : ObservableObject
{
    private const string OrangeLive = "#F7630C";
    private const string GreenLive = "#16A34A";

    private readonly ICatalogService _catalog;
    private readonly IWorkspaceService _workspace;
    private readonly ILiveSessionQueryService _live;
    private readonly IOutputTargetService _outputs;
    private readonly IContentDirectoryService _content;
    private readonly SidebarPathExistenceCache _pathCache;
    private bool _restored;
    private bool _suppressOpen;
    private CancellationTokenSource? _saveDebounce;

    public ShowSidebarViewModel(
        ICatalogService catalog,
        IWorkspaceService workspace,
        ILiveSessionQueryService live,
        IOutputTargetService outputs,
        IContentDirectoryService content,
        SourceOutlineViewModel outline,
        SourceItemsViewModel items,
        SidebarCommandRunner runner,
        SidebarNotifier notifier)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
        _live = live ?? throw new ArgumentNullException(nameof(live));
        _outputs = outputs ?? throw new ArgumentNullException(nameof(outputs));
        _content = content ?? throw new ArgumentNullException(nameof(content));
        Outline = outline ?? throw new ArgumentNullException(nameof(outline));
        Items = items ?? throw new ArgumentNullException(nameof(items));
        Notifier = notifier ?? throw new ArgumentNullException(nameof(notifier));

        _pathCache = new SidebarPathExistenceCache(ProbePath);
        _pathCache.Changed += (_, _) => RunOnUiThread(RefreshItems);
        runner.Refresh = RefreshFromCatalog;
        Outline.SourceRequested = SelectSource;
        Outline.HostResultApplied = ApplyHostResult;
        Outline.ExpansionChanged += (_, _) => SchedulePersist();
        Items.PresentationRowSelected = OnPresentationRowSelected;
        Items.HostResultApplied = ApplyHostResult;
        Items.ShowInLibraryRequested = ShowInLibrary;
        Items.FilterChanged = RefreshItems;
        Items.PropertyChanged += Items_PropertyChanged;
        _live.Changed += (_, _) => RunOnUiThread(UpdateLive);
        // The media slot raises this when a stream or file cannot open or play (LIB-009b).
        WinUiMediaSlotAdapter.SourceFailed += (source, message) => RunOnUiThread(() => Items.ReportSourceFailed(source, message));
        _outputs.Changed += (_, _) => RunOnUiThread(UpdateLive);
    }

    public SourceOutlineViewModel Outline { get; }

    public SourceItemsViewModel Items { get; }

    public SidebarNotifier Notifier { get; }

    /// <summary>
    /// Callback that loads a presentation into the deck. <c>ShowPage</c> sets it to the existing deck path
    /// (<c>ShowDeckView.NavigateForSourceSelection</c>, which ends in <c>ShowViewModel.CommitSourceSelectionAsync</c>).
    /// </summary>
    public Action<ShowSourceNavigationSelection>? OpenPresentation { get; set; }

    /// <summary>The source shown in the items pane, or null (LIB-058).</summary>
    [ObservableProperty]
    public partial SidebarSourceRef? ActiveSource { get; set; }

    /// <summary>Last selected library. Keeps a secondary marker while a playlist is active (LIB-018, LIB-058).</summary>
    [ObservableProperty]
    public partial string? LastLibraryId { get; set; }

    /// <summary>Last selected playlist. Keeps a secondary marker while a library is active (LIB-018, LIB-058).</summary>
    [ObservableProperty]
    public partial string? LastPlaylistId { get; set; }

    /// <summary>Machine-local open flag of the navigation pane (LIB-057). The view mirrors the NavigationView toggle into it.</summary>
    [ObservableProperty]
    public partial bool IsPaneOpen { get; set; } = true;

    /// <summary>Machine-local open pane length in device-independent pixels (LIB-057).</summary>
    [ObservableProperty]
    public partial double PaneLength { get; set; } = WorkspaceDto.ShowSidebarPaneDefaultLengthDpi;

    /// <summary>Machine-local height of the items pane in the pane footer, in device-independent pixels (LIB-057).</summary>
    [ObservableProperty]
    public partial double ItemsPaneHeight { get; set; } = WorkspaceDto.ShowSidebarItemsDefaultHeightDpi;

    partial void OnIsPaneOpenChanged(bool value) => SchedulePersist();

    partial void OnPaneLengthChanged(double value) => SchedulePersist();

    partial void OnItemsPaneHeightChanged(double value) => SchedulePersist();

    /// <summary>
    /// Rebuilds both panes from the current catalog and updates them in place (LIB-075).
    /// Safe to call at load: with an empty catalog it leaves the panes empty.
    /// </summary>
    public void RefreshFromCatalog()
    {
        var catalog = _catalog.Catalog;
        var outline = SidebarProjection.BuildOutline(catalog);
        Outline.ApplySnapshot(outline);
        SyncTemplates(catalog);
        if (ActiveSource is { } active && !SourceExists(outline, active))
            ActiveSource = null;

        RefreshItems();
        Items.SetTargets(
            SidebarTargetChoices.Playlists(outline),
            catalog.Libraries.Select(l => new SidebarTarget(l.Id, l.Name)).ToList());
        Outline.ApplyMarkers(ActiveSource, LastLibraryId, LastPlaylistId);
        UpdateLive();
    }

    /// <summary>Forgets cached file checks after an external change on disk (LIB-075).</summary>
    public void InvalidateFileChecks() => _pathCache.Invalidate();

    /// <summary>
    /// Makes <paramref name="source"/> active, updates the last-used ids, and loads its rows (LIB-058).
    /// Takes nothing live and does not change the deck (I1).
    /// </summary>
    public void SelectSource(SidebarSourceRef source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var changed = ActiveSource == null || ActiveSource.Kind != source.Kind
            || !string.Equals(ActiveSource.Id, source.Id, StringComparison.OrdinalIgnoreCase);
        ActiveSource = source;
        if (source.Kind == SidebarSourceKind.Library)
            LastLibraryId = source.Id;
        else if (source.Kind == SidebarSourceKind.Playlist)
            LastPlaylistId = source.Id;

        if (changed)
            Items.ClearFilterSilently();

        RefreshItems();
        Outline.ApplyMarkers(ActiveSource, LastLibraryId, LastPlaylistId);
        UpdateLive();
        SchedulePersist();
    }

    private void RefreshItems()
    {
        var snapshot = ActiveSource is { } source
            ? SidebarProjection.BuildItems(_catalog.Catalog, source, Items.FilterText, _pathCache.Exists)
            : SidebarItemsSnapshot.Empty(null);
        Items.ApplySnapshot(snapshot);
        Items.ApplyLive(NormalizedLivePath(), Normalize, LiveColor);
    }

    private void OnPresentationRowSelected(SourceItemRowViewModel row)
    {
        if (_suppressOpen || row.PresentationPath is not { } path || ActiveSource is not { } source)
            return;

        // A missing source stays selected and shows its warning. Nothing opens in the deck, and nothing is removed (LIB-062a).
        if (row.IsMissing)
        {
            Notifier.Show($"The presentation \"{row.Label}\" cannot be found. Right-click the row and choose Relink, or Delete to remove it.", SidebarNoticeSeverity.Warning);
            return;
        }

        var tag = source.Kind == SidebarSourceKind.Library
            ? ShowSourceNavigationTag.ForPresentation(path, source.Id, null, -1)
            : ShowSourceNavigationTag.ForPresentation(path, null, source.Id, Items.PlaylistIndexOf(row));
        OpenPresentation?.Invoke(ShowSourceNavigationSelection.Single(tag));
    }

    // Selects what a host flow made: its library or playlist, then the new presentation row.
    private void ApplyHostResult(SidebarHostResult result)
    {
        RefreshFromCatalog();
        if (!string.IsNullOrWhiteSpace(result.Message))
            Notifier.Show(result.Message, SidebarNoticeSeverity.Success);

        if (result.PlaylistId != null && result.LibraryId == null)
            SelectSource(new SidebarSourceRef(SidebarSourceKind.Playlist, result.PlaylistId));
        else if (result.LibraryId != null)
            SelectSource(new SidebarSourceRef(SidebarSourceKind.Library, result.LibraryId));

        if (result.PresentationPath != null && Items.FindRowIdByPath(result.PresentationPath) is { } rowId)
            Items.RequestSelect(new[] { rowId });
    }

    private void ShowInLibrary(string libraryId, string presentationPath)
    {
        SelectSource(new SidebarSourceRef(SidebarSourceKind.Library, libraryId));
        if (Items.FindRowIdByPath(presentationPath) is { } rowId)
            Items.RequestSelect(new[] { rowId });
    }

    private void SyncTemplates(CatalogDto catalog)
    {
        var templates = catalog.Playlists.Where(p => p.IsTemplate).Select(p => new SidebarTarget(p.Id, p.Name)).ToList();
        SidebarListSync.Sync(Outline.Templates, templates, t => t.Id, t => t.Id, (t, _) => t, (old, t, index) => SourceItemsViewModel.ReplaceIfRenamed(Outline.Templates, old, t, index), Outline.Templates.Move);
    }

    private static bool SourceExists(SidebarOutlineSnapshot outline, SidebarSourceRef source) => source.Kind switch
    {
        SidebarSourceKind.Library => outline.Libraries.Any(l => Same(l.Id, source.Id)),
        _ => ContainsNode(outline.PlaylistRoots, source),
    };

    private static bool ContainsNode(IReadOnlyList<SidebarOutlineNode> nodes, SidebarSourceRef source) =>
        nodes.Any(n => Same(n.Id, source.Id) && (n.Kind == SidebarOutlineNodeKind.Folder) == (source.Kind == SidebarSourceKind.Folder)
            || ContainsNode(n.Children, source));

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private bool ProbePath(string path)
    {
        var resolved = _content.ResolvePresentationPath(path);
        return File.Exists(resolved) || Directory.Exists(resolved);
    }

    private string Normalize(string path) => _content.ResolvePresentationPath(path);

    private string? NormalizedLivePath() =>
        string.IsNullOrWhiteSpace(_live.Current.LivePresentationPath) ? null : SafeNormalize(_live.Current.LivePresentationPath);

    private string SafeNormalize(string path)
    {
        try
        {
            return Normalize(path);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return path;
        }
    }

    // Orange while audience output is off, green while it is on (AUTH-060). Driven by the live query, not by selection.
    private string LiveColor => _outputs.AudienceEnabled ? GreenLive : OrangeLive;

    private void UpdateLive()
    {
        var owners = SidebarLiveMarker.Resolve(_catalog.Catalog, _live.Current.LivePresentationPath, Normalize);
        Outline.ApplyLive(owners, LiveColor);
        Items.ApplyLive(NormalizedLivePath(), Normalize, LiveColor);
    }

    private void Items_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SourceItemsViewModel.SelectedRows))
            SchedulePersist();
    }

    private static void RunOnUiThread(Action action)
    {
        var dispatcher = App.MainWindow?.DispatcherQueue ?? Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        if (dispatcher == null || dispatcher.HasThreadAccess)
            action();
        else
            dispatcher.TryEnqueue(() => action());
    }
}
