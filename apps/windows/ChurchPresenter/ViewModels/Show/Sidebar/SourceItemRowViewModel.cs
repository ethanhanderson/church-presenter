using ChurchPresenter.Backend.Content;
using ChurchPresenter.Models.Show.Sidebar;

using CommunityToolkit.Mvvm.ComponentModel;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// Host state for one items-pane row: selection, rename-in-progress, live marker (LIB-077).
/// Wraps an immutable <see cref="SidebarItemRow"/>; a refresh replaces <see cref="Row"/> in place for the same
/// <see cref="RowId"/> instead of rebuilding the view model (LIB-075).
/// </summary>
public sealed partial class SourceItemRowViewModel : ObservableObject
{
    public SourceItemRowViewModel(SidebarItemRow row, int index)
    {
        Row = row ?? throw new ArgumentNullException(nameof(row));
        Index = index;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(Label),
        nameof(TrailingText),
        nameof(DurationText),
        nameof(IsHidden),
        nameof(RowOpacity),
        nameof(IsMissing),
        nameof(HeaderColor),
        nameof(ToolTipText),
        nameof(AutomationName))]
    public partial SidebarItemRow Row { get; set; }

    /// <summary>Position in the source list. A playlist presentation row needs it to find its occurrence.</summary>
    [ObservableProperty]
    public partial int Index { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotRenaming))]
    public partial bool IsRenaming { get; set; }

    public bool IsNotRenaming => !IsRenaming;

    /// <summary>Set by the items view model so the rename box in the row template can commit or cancel (LIB-068).</summary>
    public System.Windows.Input.ICommand? CommitRenameCommand { get; set; }

    public System.Windows.Input.ICommand? CancelRenameCommand { get; set; }

    /// <summary>Text of the rename box while <see cref="IsRenaming"/> (LIB-063, LIB-068).</summary>
    [ObservableProperty]
    public partial string RenameText { get; set; } = string.Empty;

    /// <summary>Live indicator color: orange while audience output is off, green while on (AUTH-060). Null when not live.</summary>
    [ObservableProperty]
    public partial string? LiveColorHex { get; set; }

    /// <summary>Tooltip: the full label, or the missing-source warning (LIB-064). The same rule for every row.</summary>
    public string ToolTipText => IsSessionMissing ? $"Could not open the source: {Label}" : IsMissing ? $"Source not found: {Label}" : Label;

    /// <summary>Owns the live Slide-layer presentation. Driven by the live session query, never by selection (LIB-074).</summary>
    [ObservableProperty]
    public partial bool IsLive { get; set; }

    public string RowId => Row.RowId;

    public PlaylistItemKind Kind => Row.Kind;

    public string Label => Row.Label;

    public string? TrailingText => Row.TrailingText;

    /// <summary>Duration as <c>hh:mm:ss</c> when known, otherwise empty (LIB-064).</summary>
    public string DurationText => Row.Duration is { } duration ? duration.ToString(@"hh\:mm\:ss") : string.Empty;

    public string? PresentationPath => Row.PresentationPath;

    /// <summary>Library that holds this presentation, or null when it is in none (LIB-071).</summary>
    public string? OwningLibraryId => Row.OwningLibraryId;

    public bool IsHidden => Row.IsHidden;

    public bool IsMissing => Row.IsMissing || IsSessionMissing;

    /// <summary>Set for the rest of the session when taking the row failed (LIB-009b). The warning chrome of a missing source shows.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMissing), nameof(ToolTipText))]
    public partial bool IsSessionMissing { get; set; }

    /// <summary>Hidden rows render at reduced opacity (LIB-064).</summary>
    public double RowOpacity => IsHidden ? 0.55 : 1.0;

    /// <summary><c>#RRGGBB</c> or null. The XAML converts it to a brush.</summary>
    public string? HeaderColor => Row.HeaderColor;

    /// <summary>Automation name in the form <c>{kind}: {label}</c> (LIB-076).</summary>
    public string AutomationName => $"{Kind}: {Label}";

    /// <summary>The list item automation peer reads this, so the row name is the LIB-076 form without a style binding.</summary>
    public override string ToString() => AutomationName;
}
