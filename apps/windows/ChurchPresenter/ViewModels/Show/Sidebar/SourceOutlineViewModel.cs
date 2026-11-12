using System.Collections.ObjectModel;
using System.ComponentModel;

using ChurchPresenter.Features.Show.Sidebar;
using ChurchPresenter.Models.Show.Sidebar;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// Outline pane host state (LIB-054 to LIB-061): the node tree, markers, and the commands for the
/// create menu and the node context menus. Catalog changes go through <see cref="ISidebarCatalogCommands"/> only (I4).
/// This file holds the tree state and the snapshot diff; commands live in the other partial files.
/// </summary>
public sealed partial class SourceOutlineViewModel : ObservableObject
{
    private const string LibrarySectionId = "library";
    private const string PlaylistSectionId = "playlist";

    private readonly ISidebarCatalogCommands _commands;
    private readonly ISidebarDialogService _dialogs;
    private readonly ISidebarPresentationHost _host;
    private readonly IPresentationItemActionService _presentationActions;
    private readonly SidebarCommandRunner _runner;
    private readonly SidebarDragSession _drag;
    private readonly ICatalogService _catalog;
    private readonly IContentDirectoryService _content;
    private readonly HashSet<string> _expandedFolderIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string?> _parentOf = new(StringComparer.OrdinalIgnoreCase);
    private SidebarOutlineSnapshot _snapshot = SidebarOutlineSnapshot.Empty;

    public SourceOutlineViewModel(
        ISidebarCatalogCommands commands,
        ISidebarDialogService dialogs,
        ISidebarPresentationHost host,
        IPresentationItemActionService presentationActions,
        SidebarCommandRunner runner,
        SidebarDragSession drag,
        ICatalogService catalog,
        IContentDirectoryService content)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _content = content ?? throw new ArgumentNullException(nameof(content));
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _presentationActions = presentationActions ?? throw new ArgumentNullException(nameof(presentationActions));
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _drag = drag ?? throw new ArgumentNullException(nameof(drag));
    }

    /// <summary>
    /// Flat roots: the LIBRARY label, the libraries, the PLAYLIST label, then the playlist roots with nested folders.
    /// </summary>
    public ObservableCollection<OutlineNodeViewModel> RootNodes { get; } = new();

    /// <summary>Playlist templates for the New Playlist from Template submenu (LIB-056).</summary>
    public ObservableCollection<SidebarTarget> Templates { get; } = new();

    /// <summary>Called when the operator picks a source (single click, LIB-058). Set by <see cref="ShowSidebarViewModel"/>.</summary>
    public Action<SidebarSourceRef>? SourceRequested { get; set; }

    /// <summary>Called after a host flow (create, import) so the root selects what it made. Set by <see cref="ShowSidebarViewModel"/>.</summary>
    public Action<SidebarHostResult>? HostResultApplied { get; set; }

    /// <summary>Raised when a folder opens or closes, so the root can save the machine-local preference (LIB-055).</summary>
    public event EventHandler? ExpansionChanged;

    /// <summary>Raised after a rename ends, so the view can put focus back on the row.</summary>
    public event EventHandler<OutlineNodeViewModel>? RenameEnded;

    /// <summary>Raised after the markers were applied, even when the active node did not change. The view re-selects the node in the tree.</summary>
    public event EventHandler? MarkersApplied;

    /// <summary>True when there are no libraries and no playlists, so the pane shows a hint (LIB-073).</summary>
    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    /// <summary>The node of the active source. The view selects it in the tree.</summary>
    [ObservableProperty]
    public partial OutlineNodeViewModel? ActiveNode { get; set; }

    public IReadOnlyCollection<string> ExpandedFolderIds => _expandedFolderIds;

    public SidebarOutlineSnapshot Snapshot => _snapshot;

    /// <summary>Loads the saved expansion before the first snapshot arrives.</summary>
    public void SetExpandedFolderIds(IEnumerable<string> ids)
    {
        _expandedFolderIds.Clear();
        foreach (var id in ids)
            _expandedFolderIds.Add(id);
    }

    /// <summary>Opens the folders that were open when the app last ran. Needed when the saved set loads after the first snapshot.</summary>
    public void ApplyExpansionFromSet()
    {
        foreach (var folder in Flatten().Where(n => n.Kind == OutlineNodeKind.Folder).ToList())
            folder.IsExpanded = _expandedFolderIds.Contains(folder.Id);
    }

    /// <summary>Finds a node anywhere in the tree.</summary>
    public OutlineNodeViewModel? FindNode(OutlineNodeKind kind, string id) => Flatten().FirstOrDefault(n =>
        n.Kind == kind && string.Equals(n.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Id of the folder that holds a playlist or folder, or null for the root.</summary>
    public string? ParentFolderOf(OutlineNodeViewModel node) =>
        _parentOf.TryGetValue(node.Key, out var parent) ? parent : null;

    /// <summary>
    /// Updates <see cref="RootNodes"/> in place from a snapshot, matching nodes by kind and id so selection,
    /// scroll, expansion, and an unaffected rename survive (LIB-075).
    /// </summary>
    public void ApplySnapshot(SidebarOutlineSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _snapshot = snapshot;

        var specs = new List<NodeSpec> { new(OutlineNodeKind.SectionLabel, LibrarySectionId, "Libraries", Array.Empty<SidebarOutlineNode>()) };
        specs.AddRange(snapshot.Libraries.Select(ToSpec));
        specs.Add(new(OutlineNodeKind.SectionLabel, PlaylistSectionId, "Playlists", Array.Empty<SidebarOutlineNode>()));
        specs.AddRange(snapshot.PlaylistRoots.Select(ToSpec));

        SyncNodes(RootNodes, specs);
        _parentOf.Clear();
        MapParents(snapshot.PlaylistRoots, null);
        IsEmpty = snapshot.Libraries.Count == 0 && snapshot.PlaylistRoots.Count == 0;
    }

    /// <summary>Sets the active node and the secondary markers from the active source (LIB-058).</summary>
    public void ApplyMarkers(SidebarSourceRef? active, string? lastLibraryId, string? lastPlaylistId)
    {
        OutlineNodeViewModel? activeNode = null;
        foreach (var node in Flatten().Where(n => n.IsSelectable))
        {
            var isActive = active != null && node.ToSourceRef() is { } source
                && source.Kind == active.Kind && string.Equals(source.Id, active.Id, StringComparison.OrdinalIgnoreCase);
            node.IsActive = isActive;
            if (isActive)
                activeNode = node;

            node.IsSecondaryMarked = !isActive && IsSecondary(node, active, lastLibraryId, lastPlaylistId);
        }

        ActiveNode = activeNode;
        MarkersApplied?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Sets the live indicator on the owners of the live presentation (LIB-074, AUTH-060).</summary>
    public void ApplyLive(SidebarLiveOwners owners, string colorHex)
    {
        foreach (var node in Flatten())
        {
            var live = node.Kind switch
            {
                OutlineNodeKind.Library => owners.LibraryIds.Contains(node.Id),
                OutlineNodeKind.Playlist => owners.PlaylistIds.Contains(node.Id),
                _ => false,
            };
            node.IsLive = live;
            node.LiveColorHex = live ? colorHex : null;
        }
    }

    public IEnumerable<OutlineNodeViewModel> Flatten() => Flatten(RootNodes);

    private static IEnumerable<OutlineNodeViewModel> Flatten(IEnumerable<OutlineNodeViewModel> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Flatten(node.Children))
                yield return child;
        }
    }

    private static bool IsSecondary(OutlineNodeViewModel node, SidebarSourceRef? active, string? lastLibraryId, string? lastPlaylistId)
    {
        if (active == null)
            return false;

        if (active.Kind == SidebarSourceKind.Library)
            return node.Kind == OutlineNodeKind.Playlist && string.Equals(node.Id, lastPlaylistId, StringComparison.OrdinalIgnoreCase);

        return node.Kind == OutlineNodeKind.Library && string.Equals(node.Id, lastLibraryId, StringComparison.OrdinalIgnoreCase);
    }

    private static NodeSpec ToSpec(SidebarOutlineNode node) => new(
        node.Kind switch
        {
            SidebarOutlineNodeKind.Library => OutlineNodeKind.Library,
            SidebarOutlineNodeKind.Folder => OutlineNodeKind.Folder,
            _ => OutlineNodeKind.Playlist,
        },
        node.Id,
        node.Name,
        node.Children);

    private void SyncNodes(ObservableCollection<OutlineNodeViewModel> target, IReadOnlyList<NodeSpec> specs) =>
        SidebarListSync.Sync(
            target,
            specs,
            spec => spec.Key,
            node => node.Key,
            (spec, _) => CreateNode(spec),
            (node, spec, _) => UpdateNode(node, spec),
            target.Move);

    private OutlineNodeViewModel CreateNode(NodeSpec spec)
    {
        var node = new OutlineNodeViewModel(spec.Kind, spec.Id, spec.Name);
        node.CommitRenameCommand = new AsyncRelayCommand(() => CommitRenameAsync(node));
        node.CancelRenameCommand = new RelayCommand(() => CancelRename(node));
        if (spec.Kind == OutlineNodeKind.Folder)
        {
            node.IsExpanded = _expandedFolderIds.Contains(spec.Id);
            node.PropertyChanged += Node_PropertyChanged;
            SyncNodes(node.Children, spec.Children.Select(ToSpec).ToList());
        }

        return node;
    }

    private void UpdateNode(OutlineNodeViewModel node, NodeSpec spec)
    {
        // A rename in progress keeps the typed text; the stored name catches up after the commit.
        if (!node.IsRenaming)
            node.Name = spec.Name;

        if (spec.Kind == OutlineNodeKind.Folder)
            SyncNodes(node.Children, spec.Children.Select(ToSpec).ToList());
    }

    private void Node_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(OutlineNodeViewModel.IsExpanded) || sender is not OutlineNodeViewModel node)
            return;

        var changed = node.IsExpanded ? _expandedFolderIds.Add(node.Id) : _expandedFolderIds.Remove(node.Id);
        if (changed)
            ExpansionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void MapParents(IReadOnlyList<SidebarOutlineNode> nodes, string? parentId)
    {
        foreach (var node in nodes)
        {
            var kind = node.Kind == SidebarOutlineNodeKind.Folder ? OutlineNodeKind.Folder : OutlineNodeKind.Playlist;
            _parentOf[OutlineNodeViewModel.MakeKey(kind, node.Id)] = parentId;
            MapParents(node.Children, node.Id);
        }
    }

    private sealed record NodeSpec(OutlineNodeKind Kind, string Id, string Name, IReadOnlyList<SidebarOutlineNode> Children)
    {
        public string Key => OutlineNodeViewModel.MakeKey(Kind, Id);
    }
}
