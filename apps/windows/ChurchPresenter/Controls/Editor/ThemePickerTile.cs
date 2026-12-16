using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls.Editor;

/// <summary>What a tile of the theme picker stands for.</summary>
public enum ThemePickerTileKind
{
    /// <summary>"Presentation default": no theme replaces the presentation's own. Picks an empty id.</summary>
    Default,

    /// <summary>A collection: the themes whose <c>ThemeTemplate.Folder</c> is this name. Opens it.</summary>
    Folder,

    /// <summary>A theme. Opens its slides; pointing across it shows each slide in turn.</summary>
    Theme,

    /// <summary>One slide of a theme. Picks its id.</summary>
    Slide,
}

/// <summary>One small preview inside a collection tile: the first slide of one theme of the collection.</summary>
public sealed partial class ThemePickerMini : ObservableObject
{
    public required ThemeTemplate Theme { get; init; }

    [ObservableProperty]
    public partial ImageSource? Thumbnail { get; set; }
}

/// <summary>One dot of a theme tile's slide indicator; the dot of the slide in view is filled with the accent colour.</summary>
public sealed partial class ThemePickerPip : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActiveVisibility))]
    public partial bool IsActive { get; set; }

    public Visibility ActiveVisibility => IsActive ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>One tile of the theme picker grid: a preview (or an icon), a title, and a detail line.</summary>
public sealed partial class ThemePickerTile : ObservableObject
{
    public required ThemePickerTileKind Kind { get; init; }

    public required string Title { get; init; }

    /// <summary>Second line, such as "4 slides"; empty when none.</summary>
    public string Detail { get; init; } = string.Empty;

    /// <summary>Id this tile picks: the slide id, a stored key, or empty for Default. Empty for Folder and Theme.</summary>
    public string ChoiceId { get; init; } = string.Empty;

    /// <summary>Collection name of a Folder tile.</summary>
    public string Folder { get; init; } = string.Empty;

    /// <summary>Theme of a Theme or Slide tile; the source of the preview.</summary>
    public ThemeTemplate? Theme { get; init; }

    /// <summary>Slide of a Slide tile; for a Theme tile the preview starts on the theme's first slide.</summary>
    public ThemeTemplateSlide? Slide { get; init; }

    /// <summary>True for the tile of the current choice; the picker makes it the grid's selected item.</summary>
    public bool IsCurrent { get; init; }

    /// <summary>Up to four theme previews of a Folder tile, drawn as a 2 × 2 grid.</summary>
    public ObservableCollection<ThemePickerMini> Minis { get; } = [];

    /// <summary>Slide indicator of a Theme tile: one dot per slide; filled on the first hover.</summary>
    public ObservableCollection<ThemePickerPip> Pips { get; } = [];

    /// <summary>Preview shown now; null until it is ready or for tiles without one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewVisibility), nameof(IconVisibility))]
    public partial ImageSource? Thumbnail { get; set; }

    /// <summary>Index of the slide a Theme tile shows; it follows the pointer across the tile.</summary>
    [ObservableProperty]
    public partial int ScrubIndex { get; set; }

    /// <summary>True while the pointer is over a Theme tile with more than one slide; shows the slide pips.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PipsVisibility))]
    public partial bool IsScrubbing { get; set; }

    /// <summary>Slides of a Theme tile.</summary>
    public int SlideCount => Theme?.Slides.Count ?? 0;

    /// <summary>Icon shown when there is no preview: a cross for Default, or a slide outline while the preview renders.</summary>
    public string Glyph => Kind == ThemePickerTileKind.Default ? "" : "";

    /// <summary>True when the tile opens a level instead of picking.</summary>
    public bool Opens => Kind is ThemePickerTileKind.Folder or ThemePickerTileKind.Theme;

    public Visibility PreviewVisibility => Kind != ThemePickerTileKind.Folder && Thumbnail is not null ? Visibility.Visible : Visibility.Collapsed;

    public Visibility IconVisibility => Kind != ThemePickerTileKind.Folder && Thumbnail is null ? Visibility.Visible : Visibility.Collapsed;

    public Visibility MinisVisibility => Kind == ThemePickerTileKind.Folder ? Visibility.Visible : Visibility.Collapsed;

    public Visibility PipsVisibility => IsScrubbing ? Visibility.Visible : Visibility.Collapsed;

    public Visibility OpensVisibility => Opens ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>UI Automation name, such as "Lyrics, 4 slides".</summary>
    public string AutomationName => Detail.Length == 0 ? Title : $"{Title}, {Detail}";

    /// <summary>The theme slide the preview shows first, or null when the tile has no single preview.</summary>
    public ThemeTemplateSlide? PreviewSlide => Slide ?? Theme?.Slides.FirstOrDefault();

    // The pip of the slide in view is filled; the picker swaps the preview image.
    partial void OnScrubIndexChanged(int value)
    {
        for (int index = 0; index < Pips.Count; index++)
            Pips[index].IsActive = index == value;
    }
}
