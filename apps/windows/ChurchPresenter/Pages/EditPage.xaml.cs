using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.Collections.ObjectModel;
using System.Text;

namespace ChurchPresenter.Pages;

public sealed class GroupItem
{
    public string Name { get; init; } = "";
    public Brush Fill { get; init; } = null!;
    public int Slides { get; init; }
    public string SlidesText => Slides == 1 ? "1 slide" : $"{Slides} slides";

    /// <summary>A list control needs a separate object for each repeat; one object listed twice stops UI Automation.</summary>
    public GroupItem Copy() => new() { Name = Name, Fill = Fill, Slides = Slides };
}

public sealed class ThemeSlide
{
    public string Name { get; init; } = "";
    public string Sample { get; init; } = "";
    public double BoxW { get; init; }
    public double BoxH { get; init; }
    public VerticalAlignment BoxV { get; init; }
    public Brush Backdrop => ThumbView.TransparentBackdrop();
}

public sealed class RegionItem
{
    public StageRegion Region { get; init; } = null!;
    public string Label => Region.Label;
    public Brush Fill => new SolidColorBrush(StageLayout.RegionAccent(Region.Kind));
    public string SizeText => $"{Region.W:0}×{Region.H:0}";
}

public sealed partial class EditPage : Page
{
    /// <summary>Set before navigating here to open a document tab: 0 song, 1 theme, 2 stage layout.</summary>
    public static int PendingTab { get; set; } = -1;
    public static string? PendingLayout { get; set; }

    readonly List<GroupItem> _groups;
    readonly ObservableCollection<GroupItem> _order = [];

    public EditPage()
    {
        InitializeComponent();
        var slides = LiveState.Current.EditSlides;
        SlideList.ItemsSource = slides.Select(s => new SlideItem { Slide = s }).ToList();
        SlideList.SelectedIndex = 2;
        
        SlideList.SelectionChanged += OnSlideSelected;
        OnSlideSelected(SlideList, null);

        Tabs.Wire(ModeTabs, ModeSlides, ModeReflow, ModeArrange);
        Tabs.Wire(InspectorTabs, InsSlide, InsText, InsShape, InsBuild);

        _groups = slides.GroupBy(s => s.Group)
            .Select(g => new GroupItem { Name = g.Key, Fill = new SolidColorBrush(g.First().GroupColor), Slides = g.Count() })
            .ToList();
        ReflowGroups.ItemsSource = _groups;
        GroupPool.ItemsSource = _groups;
        ReflowText.Text = ReflowOf(slides);
        ArrangeOrder.ItemsSource = _order;
        _order.CollectionChanged += (_, _) => UpdateSummary();
        LoadArrangement(0);

        ThemeSlides.ItemsSource = new List<ThemeSlide>
        {
            new() { Name = "Lyrics lower third", Sample = "Lyrics text goes here", BoxW = 280, BoxH = 48, BoxV = VerticalAlignment.Bottom },
            new() { Name = "Lyrics full", Sample = "Lyrics text goes here\non up to four lines", BoxW = 300, BoxH = 150, BoxV = VerticalAlignment.Center },
            new() { Name = "Scripture", Sample = "John 3:16 — For God so loved the world", BoxW = 280, BoxH = 70, BoxV = VerticalAlignment.Bottom },
            new() { Name = "Sermon title", Sample = "Grace Upon Grace", BoxW = 220, BoxH = 60, BoxV = VerticalAlignment.Center },
            new() { Name = "Announcement", Sample = "Title and two lines of detail", BoxW = 260, BoxH = 110, BoxV = VerticalAlignment.Top },
        };
        ThemeSlides.SelectedIndex = 0;

        StageLayouts.ItemsSource = StageLayout.All;
        StageLayouts.SelectedIndex = 0;

        Loaded += (_, _) =>
        {
            if (PendingTab >= 0)
            {
                int tab = PendingTab;
                PendingTab = -1;
                // The TabView applies IsSelected from XAML after Loaded, so select on the next tick.
                DispatcherQueue.TryEnqueue(() => { ((TabViewItem)DocTabs.TabItems[tab]).IsSelected = true; OnDocTabChanged(DocTabs, null!); });
            }
            if (PendingLayout is { } name) { StageLayouts.SelectedItem = StageLayout.All.FirstOrDefault(l => l.Name == name); PendingLayout = null; }
        };
    }

    void OnDocTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (StageDoc is null) return;
        int i = DocTabs.SelectedIndex;
        SongDoc.Visibility = i == 0 ? Visibility.Visible : Visibility.Collapsed;
        ThemeDoc.Visibility = i == 1 ? Visibility.Visible : Visibility.Collapsed;
        StageDoc.Visibility = i == 2 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---- Reflow ----
    static string ReflowOf(IEnumerable<Slide> slides)
    {
        var sb = new StringBuilder();
        string? group = null;
        foreach (var s in slides)
        {
            if (s.Group != group)
            {
                if (group is not null) sb.AppendLine();
                sb.AppendLine($"[{s.Group}]");
                group = s.Group;
            }
            else sb.AppendLine();
            sb.AppendLine(s.Text.Replace("\n", "\r\n"));
        }
        return sb.ToString().TrimEnd();
    }

    // ---- Arrange ----
    static readonly string[][] Arrangements =
    [
        ["Verse 1", "Chorus", "Verse 2", "Chorus", "Bridge", "Chorus", "Chorus"],
        ["Verse 1", "Chorus", "Bridge", "Chorus"],
        ["Verse 1", "Verse 2", "Chorus", "Bridge", "Chorus"],
    ];

    void LoadArrangement(int index)
    {
        _order.Clear();
        foreach (var name in Arrangements[index])
            if (_groups.FirstOrDefault(g => g.Name == name) is { } g) _order.Add(g.Copy());
    }

    void OnArrangementChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_groups is not null && ArrangementBox.SelectedIndex >= 0) LoadArrangement(ArrangementBox.SelectedIndex);
    }

    void OnAddGroup(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is GroupItem g) _order.Add(g.Copy());
    }

    void UpdateSummary()
    {
        int slides = _order.Sum(g => g.Slides);
        var repeats = _order.GroupBy(g => g.Name).Where(g => g.Count() > 1).Select(g => $"{g.Key} ×{g.Count()}");
        var r = string.Join(", ", repeats);
        ArrangeSummary.Title = $"{_order.Count} groups · {slides} slides";
        ArrangeSummary.Message = r.Length > 0 ? $"Repeats: {r}." : "No group repeats.";
        var slides2 = LiveState.Current.EditSlides;
        ArrangeSlides.ItemsSource = _order.SelectMany(g => slides2.Where(s => s.Group == g.Name)).Select(s => new SlideItem { Slide = s }).ToList();
    }

    // ---- Theme ----
    /// <summary>The slide being edited shows the accent selection on its card; the canvas shows its words.</summary>
    void OnSlideSelected(object sender, SelectionChangedEventArgs? e)
    {
        if (SlideList.ItemsSource is not IEnumerable<SlideItem> items) return;
        foreach (var it in items) it.IsSelected = ReferenceEquals(it, SlideList.SelectedItem);
        if (SlideList.SelectedItem is SlideItem i) CanvasText.Text = i.Slide.Text;
    }

    void OnThemeSlideChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeSlides.SelectedItem is not ThemeSlide t) return;
        ThemeBox.Width = t.BoxW * 6;
        ThemeBox.Height = t.BoxH * 6;
        ThemeBox.VerticalAlignment = t.BoxV;
        ThemeBox.Margin = new Thickness(0, 96, 0, 96);
        ThemeSample.Text = t.Sample;
    }

    // ---- Stage layout ----
    void OnStageLayoutChanged(object sender, SelectionChangedEventArgs e)
    {
        if (StageLayouts.SelectedItem is not StageLayout l) return;
        StageCanvas.Layout = l;
        ((TabViewItem)DocTabs.TabItems[2]).Header = $"Stage: {l.Name} layout";
        StageUsedBy.Text = l.UsedBy.Length > 0 ? $"Used by the {l.UsedBy} screen" : "Not used by any screen";
        StageElements.ItemsSource = l.Regions.Select(r => new RegionItem { Region = r }).ToList();
        StageElements.SelectedIndex = 0;
    }

    void OnStageElementChanged(object sender, SelectionChangedEventArgs e)
    {
        if (StageElements.SelectedItem is not RegionItem r) return;
        StageCanvas.SelectedIndex = StageElements.SelectedIndex;
        StageElementName.Text = r.Label;
        RegX.Value = r.Region.X; RegY.Value = r.Region.Y; RegW.Value = r.Region.W; RegH.Value = r.Region.H;
    }
}
