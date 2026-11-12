using System.Collections.ObjectModel;

using ChurchPresenter.Models.Show.Sidebar;

using CommunityToolkit.Mvvm.ComponentModel;

namespace ChurchPresenter.ViewModels;

/// <summary>Kind of node in the outline tree. Section labels are fixed and not selectable (LIB-054).</summary>
public enum OutlineNodeKind
{
    SectionLabel,
    Library,
    Folder,
    Playlist,
}

/// <summary>
/// Host state for one outline row: expansion, active marker, rename-in-progress, live marker (LIB-077).
/// The node identity (<see cref="Kind"/> and <see cref="Id"/>) never changes, so a refresh updates it in place (LIB-075).
/// </summary>
public sealed partial class OutlineNodeViewModel : ObservableObject
{
    public OutlineNodeViewModel(OutlineNodeKind kind, string id, string name)
    {
        Kind = kind;
        Id = id ?? throw new ArgumentNullException(nameof(id));
        Name = name ?? throw new ArgumentNullException(nameof(name));
    }

    public OutlineNodeKind Kind { get; }

    /// <summary>Library, folder, or playlist id. A section label uses a fixed id.</summary>
    public string Id { get; }

    public ObservableCollection<OutlineNodeViewModel> Children { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AutomationName))]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    /// <summary>True for the source shown in the items pane. The NavigationView draws the selection indicator itself (LIB-058).</summary>
    [ObservableProperty]
    public partial bool IsActive { get; set; }

    /// <summary>Non-accent marker for the last library or playlist while the other kind is active (LIB-018, LIB-058).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBadge))]
    public partial bool IsSecondaryMarked { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotRenaming))]
    public partial bool IsRenaming { get; set; }

    /// <summary>Text of the rename box while <see cref="IsRenaming"/>. The default name is selected when it starts (LIB-056).</summary>
    [ObservableProperty]
    public partial string RenameText { get; set; } = string.Empty;

    /// <summary>
    /// Color of the live indicator: orange while audience output is off, green while it is on (AUTH-060).
    /// Null when this node does not own the live presentation.
    /// </summary>
    [ObservableProperty]
    public partial string? LiveColorHex { get; set; }

    public bool IsNotRenaming => !IsRenaming;

    /// <summary>Set by the outline view model so the rename box in the node template can commit or cancel (LIB-059).</summary>
    public System.Windows.Input.ICommand? CommitRenameCommand { get; set; }

    public System.Windows.Input.ICommand? CancelRenameCommand { get; set; }

    /// <summary>Owns the live Slide-layer presentation. Driven by the live session query, never by selection (LIB-074).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBadge))]
    public partial bool IsLive { get; set; }

    /// <summary>Where a drag in progress would drop relative to this node. Null when this node is not the drop target (LIB-060).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDropBefore), nameof(ShowDropAfter), nameof(ShowDropInto))]
    public partial SidebarDropPosition? DropIndicator { get; set; }

    public bool ShowDropBefore => DropIndicator == SidebarDropPosition.Before;

    public bool ShowDropAfter => DropIndicator == SidebarDropPosition.After;

    public bool ShowDropInto => DropIndicator == SidebarDropPosition.Into;

    /// <summary>True when the item shows its InfoBadge dot: the live marker, or the secondary marker (LIB-058, LIB-074).</summary>
    public bool HasBadge => IsLive || IsSecondaryMarked;

    public bool IsSelectable => Kind != OutlineNodeKind.SectionLabel;

    /// <summary>Key that is unique across kinds, because a library and a playlist can share an id text.</summary>
    public string Key => MakeKey(Kind, Id);

    public static string MakeKey(OutlineNodeKind kind, string id) => $"{kind}:{id}";

    /// <summary>Automation name in the form <c>{kind}: {label}</c> (LIB-076).</summary>
    public string AutomationName => $"{Kind}: {Name}";

    /// <summary>Maps the node kind to its source kind. A section label has none.</summary>
    public SidebarSourceRef? ToSourceRef() => Kind switch
    {
        OutlineNodeKind.Library => new SidebarSourceRef(SidebarSourceKind.Library, Id),
        OutlineNodeKind.Folder => new SidebarSourceRef(SidebarSourceKind.Folder, Id),
        OutlineNodeKind.Playlist => new SidebarSourceRef(SidebarSourceKind.Playlist, Id),
        _ => null,
    };
}
