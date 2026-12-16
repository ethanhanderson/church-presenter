using System.Collections.ObjectModel;


using CommunityToolkit.Mvvm.ComponentModel;

namespace ChurchPresenter.ViewModels;
/// <summary>
/// One presentation block in the Show browse stack: header plus slide thumbnails (ProPresenter-style).
/// Carries deck view-mode and scale signals so DataTemplates can bind without knowing the page ViewModel.
/// Arrangement strip and header actions use per-section state; <see cref="IsActive"/> only reflects
/// slide/workspace selection for highlighting. Section-group chips use <see cref="ArrangementGroupChips"/>.
/// </summary>
public sealed partial class ShowPresentationDeckSection : ObservableObject
{
    public ShowPresentationDeckSection(string title, string? presentationPath)
    {
        Title = title;
        PresentationPath = presentationPath ?? string.Empty;
    }

    /// <summary>Display title (typically manifest title or section name).</summary>
    public string Title { get; }

    /// <summary>True when this row is a lyric/section group header (not an ungrouped slide run).</summary>
    public bool ShowSlideGroupHeader => !string.IsNullOrWhiteSpace(Title);

    /// <summary>Resolved path used to open the document and match the active deck. May be empty for section groups.</summary>
    public string PresentationPath { get; }

    public BulkObservableCollection<ShowSlideDeckItem> SlideRows { get; } = new();
    public ObservableCollection<ShowPresentationDeckSection> GroupedSlideSections { get; } = new();

    // ── Active-presentation controls ─────────────────────────────────────────

    /// <summary>True when this section represents the currently open presentation.</summary>
    [ObservableProperty]
    public partial bool IsActive { get; set; }

    /// <summary>Name of the active arrangement (e.g. Master); set when <see cref="IsActive"/>.</summary>
    [ObservableProperty]
    public partial string ActiveArrangementName { get; set; } = string.Empty;

    /// <summary>Colored section-group chips for this section’s active arrangement (browse-stack bar).</summary>
    public ObservableCollection<SectionGroupChipDisplay> ArrangementGroupChips { get; } = new();

    /// <summary>Named arrangements for this presentation (browse-stack arrangement picker).</summary>
    public ObservableCollection<NamedArrangement> Arrangements { get; } = new();

    /// <summary>Two-way target for the browse-stack arrangement ComboBox for this presentation only.</summary>
    [ObservableProperty]
    public partial NamedArrangement? ArrangementPickerSelectedItem { get; set; }

    /// <summary>When true, the full-width section-group strip card is visible below the header (browse stack, active row).</summary>
    [ObservableProperty]
    public partial bool ArrangementSectionExpanded { get; set; }

    /// <summary>Auto-advance interval in seconds (0 = disabled). Propagated from the active presentation.</summary>
    [ObservableProperty]
    public partial int AutoAdvanceSeconds { get; set; }

    partial void OnAutoAdvanceSecondsChanged(int value) =>
        OnPropertyChanged(nameof(IsAutoAdvanceEnabled));

    /// <summary>True when auto-advance is enabled for this section's presentation.</summary>
    public bool IsAutoAdvanceEnabled => AutoAdvanceSeconds > 0;

    /// <summary>True when this presentation has a saved default slide transition (not relying on implicit defaults).</summary>
    [ObservableProperty]
    public partial bool HasDefaultSlideTransition { get; set; }

    /// <summary>Name of the layer this presentation goes to when it is not the default slide layer. Empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDestinationLabel))]
    [NotifyPropertyChangedFor(nameof(HasDestinationWarning))]
    public partial string DestinationLabel { get; set; } = string.Empty;

    /// <summary>True when the stored destination layer cannot receive a slide (deleted, off, or wrong kind). The chip then shows a warning.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDestinationLabel))]
    [NotifyPropertyChangedFor(nameof(HasDestinationWarning))]
    public partial bool DestinationIsWarning { get; set; }

    /// <summary>Why the destination is unavailable, in plain words. Tooltip of the warning chip. Empty when there is no warning.</summary>
    [ObservableProperty]
    public partial string DestinationReason { get; set; } = string.Empty;

    /// <summary>True when the normal (not warning) <see cref="DestinationLabel"/> chip is shown in the deck header.</summary>
    public bool HasDestinationLabel => DestinationLabel.Length > 0 && !DestinationIsWarning;

    /// <summary>True when the warning chip is shown in the deck header.</summary>
    public bool HasDestinationWarning => DestinationLabel.Length > 0 && DestinationIsWarning;

    /// <summary>Duration estimate (e.g. "4:10") next to the clock icon when auto-advance is on.</summary>
    [ObservableProperty]
    public partial string PresentationDurationLabel { get; set; } = string.Empty;

    // ── View-mode signals propagated from ShowViewModel ──────────────────────

    [ObservableProperty]
    public partial bool ShowThumbnailView { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowTextView { get; set; }

    [ObservableProperty]
    public partial bool ShowListView { get; set; }

    [ObservableProperty]
    public partial bool ShowLyricGroupHeaders { get; set; }

    public bool ShowStandardThumbnailView => ShowThumbnailView && !ShowLyricGroupHeaders;
    public bool ShowStandardTextView => ShowTextView && !ShowLyricGroupHeaders;
    public bool ShowStandardListView => ShowListView && !ShowLyricGroupHeaders;
    public bool ShowGroupedThumbnailView => ShowThumbnailView && ShowLyricGroupHeaders;
    public bool ShowGroupedTextView => ShowTextView && ShowLyricGroupHeaders;
    public bool ShowGroupedListView => ShowListView && ShowLyricGroupHeaders;

    partial void OnShowThumbnailViewChanged(bool value) => NotifyDeckLayoutVisibilityChanged();
    partial void OnShowTextViewChanged(bool value) => NotifyDeckLayoutVisibilityChanged();
    partial void OnShowListViewChanged(bool value) => NotifyDeckLayoutVisibilityChanged();
    partial void OnShowLyricGroupHeadersChanged(bool value) => NotifyDeckLayoutVisibilityChanged();

    /// <summary>Minimum item width in px for the thumbnail/text grid, driven by DeckScaleStep.</summary>
    [ObservableProperty]
    public partial double DeckMinItemWidth { get; set; } = 220;

    /// <summary>Height of each list-view row (thumbnail height), driven by DeckScaleStep.</summary>
    [ObservableProperty]
    public partial double DeckListItemHeight { get; set; } = 70;

    private void NotifyDeckLayoutVisibilityChanged()
    {
        OnPropertyChanged(nameof(ShowStandardThumbnailView));
        OnPropertyChanged(nameof(ShowStandardTextView));
        OnPropertyChanged(nameof(ShowStandardListView));
        OnPropertyChanged(nameof(ShowGroupedThumbnailView));
        OnPropertyChanged(nameof(ShowGroupedTextView));
        OnPropertyChanged(nameof(ShowGroupedListView));
    }
}