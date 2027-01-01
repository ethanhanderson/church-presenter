using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using System.Collections.ObjectModel;
using Windows.System;
using Windows.UI;

namespace ChurchPresenter.Pages;

public sealed class SlideItem : Observable
{
    public Slide Slide { get; init; } = null!;
    int? _number;
    /// <summary>The number on the card. The Show page counts the slides as they play; the editors use the slide's own number.</summary>
    public int Number { get => _number ?? Slide.Number; init => _number = value; }
    public string NumberText => Number.ToString();
    bool? _start;
    /// <summary>True for the first slide of a group. On the Show page, that is each time the arrangement plays the group.</summary>
    public bool IsGroupStart { get => _start ?? Slide.IsGroupStart; init => _start = value; }
    public string Name => IsLive ? $"{PlainName}, on screen" : PlainName;
    string PlainName => IsCue ? $"{Slide.Item.Title}, cue: {ActionsTip}" : Slide.IsMedia ? $"{Slide.Item.Title}, {Slide.Group}" : $"{Slide.Item.Title}, slide {Number}, {Slide.Group}{(LabelText.Length > 0 ? $", {LabelText}" : "")}{(Slide.KeyText.Length > 0 ? $", hot key {Slide.KeyText}" : "")}{(Slide.IsEnabled ? "" : ", disabled")}: {Slide.Text.Replace('\n', ' ')}";
    /// <summary>The slide's label, with the color that the library gives it. A label of this slide only has a neutral color.</summary>
    public string LabelText => Slide.SlideLabel;
    public Visibility LabelVisibility => LabelText.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Brush LabelBrush => new SolidColorBrush(Readable(LabelCatalog.Find(LabelText)?.Color ?? GroupPalette.Slate));
    public string RowText => Slide.IsMedia ? $"{Slide.Item.Title} · {Slide.Media?.Length}" : Slide.Text;
    public Visibility MediaVisibility => Slide.IsMedia ? Visibility.Visible : Visibility.Collapsed;
    public Visibility SwatchVisibility => Slide.Item.IsMissing ? Visibility.Collapsed : Visibility.Visible;
    public Visibility TextVisibility => Slide.IsMedia ? Visibility.Collapsed : Visibility.Visible;
    /// <summary>The group name, on the first slide of each group only; media shows its kind (or "file missing") instead.</summary>
    public string GroupCaption => Slide.IsMedia || IsGroupStart ? Slide.Group : "";
    /// <summary>
    /// The card's label row caption. A media item's card names its file at the right instead, since the header already
    /// says what it is; a missing file keeps its caption beside the warning.
    /// </summary>
    public string CardCaption => Slide.IsMedia && !Slide.Item.IsMissing ? "" : GroupCaption;
    /// <summary>The file name at the right of the label row; hidden for a missing file, whose caption says so.</summary>
    public string CardFileName => Slide.Item.IsMissing ? "" : MediaFileName;
    public Visibility GroupCaptionVisibility => GroupCaption.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>Table: the line above the words, with the group and the label.</summary>
    public Visibility HeadVisibility => GroupCaption.Length + LabelText.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility NotesVisibility => Slide.Notes.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>
    /// The group color as a card background, darkened until white text on it meets the 4.5:1 contrast ratio.
    /// Bright colors such as amber would otherwise make the number unreadable.
    /// </summary>
    public Color CardColor => Readable(Slide.GroupColor);
    /// <summary>A deeper shade of the card color, for the larger part of a Table row, so long text sits on a calm surface.</summary>
    public Brush CardBrush => new SolidColorBrush(CardColor);
    public Visibility MissingVisibility => Slide.Item.HasMissingFile ? Visibility.Visible : Visibility.Collapsed;
    public Color CardShadeColor => Shade(CardColor);

    /// <summary>The deep shade of a card color that Table rows use under white text.</summary>
    public static Color Shade(Color c) => Color.FromArgb(255, (byte)(c.R * 0.42), (byte)(c.G * 0.42), (byte)(c.B * 0.42));

    /// <summary>A group color darkened until white text on it meets the 4.5:1 contrast ratio. Editors use it to match the Show page.</summary>
    public static Color Readable(Color c)
    {
        var r = c;
        for (double f = 1; Contrast(r) < 4.5 && f > 0.2; f -= 0.04)
            r = Color.FromArgb(255, (byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));
        return r;
    }

    static double Contrast(Color c) => 1.05 / (Luminance(c) + 0.05);

    static double Luminance(Color c)
    {
        static double L(byte v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
    }
    /// <summary>The action icon in the thumbnail's top-left corner, as ProPresenter marks a slide that fires media.</summary>
    public Visibility ActionVisibility => Slide.Media is null ? Visibility.Collapsed : Visibility.Visible;
    public string ActionGlyph => Slide.Media?.Glyph ?? "";
    /// <summary>
    /// A second badge, next to the media badge, for the slide's other actions: the first action's glyph, and a count
    /// when there are more. Its tooltip lists them all. Collapsed when the slide has none.
    /// </summary>
    public Visibility ActionsVisibility => Slide.Actions.Count > 0 && !IsCue ? Visibility.Visible : Visibility.Collapsed;
    public string ActionsGlyph => Slide.Actions.Count > 0 ? Slide.Actions.Steps[0].Glyph : "";
    /// <summary>"+2" when the slide has three actions; empty for one.</summary>
    public string ActionsMore => Slide.Actions.Count > 1 ? $"+{Slide.Actions.Count - 1}" : "";
    public Visibility ActionsMoreVisibility => Slide.Actions.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    public string ActionsTip => SlideActions.Describe(Slide.Actions);
    /// <summary>The actions of a cue for its card: five lines at most, and the last one counts what is left out.</summary>
    public IReadOnlyList<CueLine> CueLines
    {
        get
        {
            if (Slide.Item.IsToDo) return new[] { new CueLine(ServiceItem.ToDoGlyph, "To do") };
            var steps = Slide.Actions.Steps;
            var lines = steps.Take(steps.Count > 5 ? 4 : 5).Select(s => new CueLine(s.Glyph, SlideActions.TextOf(s))).ToList();
            if (steps.Count > 5) lines.Add(new("\uE712", $"{steps.Count - 4} more"));
            return lines;
        }
    }
    bool IsCue => Slide.Item.Kind == ItemKind.Cue;
    /// <summary>A badge for a transition of the slide's own, so the operator knows that this slide comes in another way.</summary>
    public Visibility TransitionVisibility => Slide.Transition is null ? Visibility.Collapsed : Visibility.Visible;
    /// <summary>The slide's own time, when it is not that of its presentation: "8 s", or "Waits" for one that stops a timed presentation.</summary>
    public string OwnTime => Slide.Seconds is not { } own || own == Slide.Item.Seconds || !Slide.Item.HasWords ? "" : own > 0 ? $"{own} s" : "Waits";
    public Visibility OwnTimeVisibility => OwnTime.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>A disabled slide is faint and has a badge: Next and Previous pass it, and a click still shows it.</summary>
    public Visibility DisabledVisibility => Slide.IsEnabled ? Visibility.Collapsed : Visibility.Visible;
    public double PictureOpacity => Slide.IsEnabled ? 1 : 0.35;
    public string TransitionTip => Slide.Transition is { } own ? $"Transition: {own.Text}" : "";
    /// <summary>Raises what an edit of the slide can change on its card, but for the group and the number: those come with new cards.</summary>
    public void RefreshActions()
    {
        Raise(nameof(ActionsVisibility)); Raise(nameof(ActionsGlyph)); Raise(nameof(ActionsMore));
        Raise(nameof(ActionsMoreVisibility)); Raise(nameof(ActionsTip)); Raise(nameof(TransitionVisibility)); Raise(nameof(TransitionTip));
        Raise(nameof(BuildsText)); Raise(nameof(BuildsTip)); Raise(nameof(DisabledVisibility)); Raise(nameof(PictureOpacity)); Raise(nameof(OwnTime)); Raise(nameof(OwnTimeVisibility)); Raise(nameof(Name));
        Raise(nameof(LabelText)); Raise(nameof(LabelVisibility)); Raise(nameof(LabelBrush)); Raise(nameof(HeadVisibility)); Raise(nameof(TableText));
        Raise(nameof(ActionVisibility)); Raise(nameof(ActionGlyph)); Raise(nameof(ActionLengthVisibility)); Raise(nameof(ActionLength));
        Raise(nameof(CardFileName)); Raise(nameof(ActionLineVisibility)); Raise(nameof(ActionLine));
    }
    /// <summary>The media length, bottom-left in the thumbnail. Images have none; a missing file shows no length.</summary>
    public Visibility ActionLengthVisibility => Slide.Media is { Length.Length: > 0 } && !Slide.Item.IsMissing ? Visibility.Visible : Visibility.Collapsed;
    public string ActionLength => Slide.Media?.Length ?? "";
    /// <summary>Reads everything again: after the bin changed, the length and whether the file is missing; after an edit, the number, the color and the label.</summary>
    public void Refresh() => Raise("");
    /// <summary>The media file name, at the right of the label row, as ProPresenter's footer shows it.</summary>
    public string MediaFileName => Slide.Media?.Name ?? "";
    /// <summary>A large icon in place of the picture, for a media item whose file is missing.</summary>
    public Visibility MissingMediaVisibility => Slide.IsMedia && Slide.Item.IsMissing ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>Table: one line under the words for a slide's media action. Media items show the length as their text instead.</summary>
    public Visibility ActionLineVisibility => Slide.Media is not null && !Slide.IsMedia ? Visibility.Visible : Visibility.Collapsed;
    public string ActionLine => Slide.Media is { } m ? string.Join(" · ", new[] { m.KindName, m.Name, m.Length }.Where(x => x.Length > 0)) : "";
    /// <summary>Table text: the words, or for media its length (the header already names it).</summary>
    public string TableText => Slide.Item.IsToDo ? "To do" : IsCue ? ActionsTip : Slide.IsMedia ? (Slide.Item.IsMissing ? "File missing" : Slide.Media?.Length ?? "") : Slide.Text;
    bool _live;
    public bool IsLive { get => _live; set { if (Set(ref _live, value)) { Raise(nameof(LiveVisibility)); Raise(nameof(Name)); } } }
    public Visibility LiveVisibility => IsLive ? Visibility.Visible : Visibility.Collapsed;
    int? _step;
    /// <summary>The clicks that the live slide had for its builds; null when it is not live.</summary>
    public int? Step { get => _step; set { if (Set(ref _step, value)) { Raise(nameof(BuildsText)); Raise(nameof(BuildsTip)); } } }
    int Clicks => SlideBuilds.Of(Slide).Steps;
    /// <summary>"3" for a slide that needs three clicks until all of it is there, and "1 of 3" when it is live.</summary>
    public string BuildsText => Clicks is > 0 and var all ? Step is { } on ? $"{on} of {all}" : $"{all}" : "";
    public string BuildsTip => Clicks is > 0 and var all ? Step is { } on ? on < all ? $"Build {on} of {all}. Next shows the next one" : $"All {all} builds ran. Next goes on" : all == 1 ? "1 build: Next runs it before the next slide" : $"{all} builds: Next runs them before the next slide" : "";
    bool _place;
    /// <summary>Taken last but not live now. A quiet frame shows where the arrow keys go on.</summary>
    public bool IsPlace { get => _place; set { if (Set(ref _place, value)) Raise(nameof(PlaceVisibility)); } }
    public Visibility PlaceVisibility => IsPlace ? Visibility.Visible : Visibility.Collapsed;
    bool _selected;
    /// <summary>Picked with Ctrl or Shift click, to move or act on. Separate from live: selecting never sends a slide.</summary>
    public bool IsSelected { get => _selected; set { if (Set(ref _selected, value)) Raise(nameof(SelectionVisibility)); } }
    public Visibility SelectionVisibility => IsSelected ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>The group key, shown on the first card of each group so the operator can see which key jumps there.</summary>
    public void RaiseKey() => Raise(nameof(GroupKey));
    public string GroupKey => IsGroupStart && Slide.Item.GroupKeys().TryGetValue(Slide.Group, out var k) ? k.ToString() : "";
}

/// <summary>
/// The thumbnail view option, as in ProPresenter: a color drawn behind transparent slides in thumbnails only.
/// Off, those thumbnails show a checkerboard. The screens never change.
/// </summary>
public static class ThumbView
{
    /// <summary>Slides by Group: each run of a song's group starts a new row under its name. Show page only.</summary>
    public static bool ByGroup { get; set; }
    public static bool UseColor { get; set; }
    public static Color Color { get; set; } = Colors.Black;
    /// <summary>Raised when the option changes, so every thumbnail on every page redraws.</summary>
    public static event Action? Changed;
    public static void RaiseChanged() => Changed?.Invoke();
}

/// <summary>A named color for the thumbnail background swatches.</summary>
public sealed record Swatch(string Name, Color Color);

/// <summary>
/// One section of the run list, under one header: a whole service item, or with Slides by Group on, one run of a
/// song's group. The item header shows on an item's first section only; a group section adds its own heading, and a
/// later section names its item too, so a stuck heading still says which song it belongs to.
/// </summary>
public sealed class RunGroup : List<SlideItem>
{
    public RunGroup(ServiceItem item, ServiceSection? opens, IEnumerable<SlideItem> slides, bool firstOfItem = true, bool groupHeading = false) : base(slides)
    {
        Section = opens;
        Item = item;
        IsFirstOfItem = firstOfItem;
        SectionVisibility = opens is not null && firstOfItem ? Visibility.Visible : Visibility.Collapsed;
        GroupHeadingVisibility = groupHeading ? Visibility.Visible : Visibility.Collapsed;
    }
    public ServiceItem Item { get; }
    /// <summary>A screen reader takes the name of a group from here.</summary>
    public override string ToString() => Item.Title;
    /// <summary>The header that this item is the first one of, or null.</summary>
    public ServiceSection? Section { get; }
    public bool IsFirstOfItem { get; }
    public Visibility SectionVisibility { get; }
    public Visibility ItemHeaderVisibility => IsFirstOfItem ? Visibility.Visible : Visibility.Collapsed;
    /// <summary>A later section sits close under the one before it: one song, several rows.</summary>
    public Thickness HeaderPadding => IsFirstOfItem ? new Thickness(2, 12, 0, 14) : new Thickness(2, 0, 0, 12);
    public Visibility GroupHeadingVisibility { get; }
    public string GroupName => this[0].Slide.Group;
    public Brush GroupBrush => this[0].CardBrush;
    public string GroupContext => IsFirstOfItem ? "" : Item.Title;
    /// <summary>What the item is, for the header. The layer of announcements has its own button there.</summary>
    public string Summary => Item.Kind switch
    {
        ItemKind.Song => $"Song · {(SongVersions.LabelOf(Item).Length == 0 && Library.Find(Item.Id)?.Folder is { Length: > 0 } folder ? $"{folder} · " : "")}{LiveState.SlidesText(SongEdit.Playing(Item).Count)}",
        ItemKind.Scripture => $"Scripture · {Item.Detail}",
        ItemKind.Media => Item.IsMissing ? "Media · file not found in the content folder" : $"Media · {this[0].Slide.Group}",
        ItemKind.Cue when Item.IsToDo => "To do · nothing to show yet",
        ItemKind.Cue => $"Cue · {(this[0].Slide.Actions.Count == 1 ? "1 action" : $"{this[0].Slide.Actions.Count} actions")}{(Item.HasMissingFile ? " · a file is missing" : "")}",
        _ => $"Presentation · {LiveState.SlidesText(Item.Slides.Count)}",
    };
}

/// <summary>One line of the "Add to this service" list: a presentation of the library, or an item of the media bin.</summary>
public sealed record AddChoice(string Glyph, string Title, string KindName, string Detail, object Target)
{
    public string Line => Detail.Length > 0 ? $"{KindName} · {Detail}" : KindName;
    public override string ToString() => $"{Title}, {KindName}";
}

/// <summary>One row of the preview's screen dropdown: the screen and, when it shows nothing, why.</summary>
public sealed record ScreenChoice(Screen Screen, string State)
{
    /// <summary>The name screen readers and the dropdown's automation read.</summary>
    public override string ToString() => State.Length > 0 ? $"{Screen.Name}, {State.ToLowerInvariant()}" : Screen.Name;
}

public sealed partial class ShowPage : Page
{
    readonly LiveState _live = LiveState.Current;
    readonly List<SlideItem> _slides = [];
    List<RunGroup> _groups = [];
    double _minCard = 216;
    bool _syncingOutline;
    int _shownLive = -1;
    /// <summary>True while a rebuild refreshes: the live slide did not move, so the outline keeps the row the operator picked.</summary>
    bool _keepOutline;
    ScrollViewer? _runScroll;

    public ShowPage()
    {
        InitializeComponent();
        SetupThumbOptions();
        InitSources();

        KeyDown += OnPageKeyDown;
        PreviewKeyDown += OnPagePreviewKeyDown;
        RunList.PreviewKeyDown += OnRunListPreviewKeyDown;
        RunList.GettingFocus += OnRunListGettingFocus;
        ServiceList.KeyDown += OnServiceListKeyDown;
        RunList.KeyDown += OnRunListKeyDown;
        // A button that turns itself off, such as Clear all, would give the focus to the next control. That can be a list or a slider, and it would take the arrows.
        LosingFocus += (_, e) => { if (e.OldFocusedElement is ButtonBase { IsEnabled: false } && FocusTarget() is { } card) e.TrySetNewFocusedElement(card); };
        RunList.AddHandler(PointerPressedEvent, new PointerEventHandler(OnRunListPointerPressed), true);
        // Page shortcuts would otherwise show as a "Ctrl+B" tooltip over anything on the page; each control's tooltip names its own key.
        KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        var keys = new CommandKeys(this, () =>
        [
            KeyAction.For("SlideNext", () => Step(1)),
            KeyAction.For("SlidePrevious", () => Step(-1)),
            KeyAction.For("SlideWords", EditWords),
            KeyAction.For("SlideLive", () => ScrollToLive(force: true)),
            KeyAction.For("ServiceChoose", () => PlanFlyout.ShowAt(PlanButton)),
            KeyAction.For("ViewMedia", () => SetMediaPane(MediaToggle.IsChecked != true)),
            KeyAction.For("ViewSidebar", ToggleSidebar),
            KeyAction.For("BinBack", () => OnBinBack(this, new())),
            KeyAction.For("BinForward", () => OnBinForward(this, new())),
        ]);
        RunList.Loaded += (_, _) =>
        {
            _runScroll = Ui.FindChild<ScrollViewer>(RunList);
            if (_runScroll is not null) _runScroll.ViewChanged += (_, _) => UpdateStickyFade();
            SizeCards();
        };

        Loaded += (_, _) =>
        {
            _live.OutputChanged += Refresh;
            _live.ServiceChanged += Rebuild;
            _live.PropertyChanged += OnLivePropertyChanged;
            _live.Layers.CollectionChanged += OnLayersChanged;
            _live.ClearGroupsChanged += OnClearGroupsChanged;
            UndoStack.Edit.Changed += RefreshCardActions;
            MediaBin.Changed += OnBinsChanged;
            Library.Changed += OnBinsChanged;
            Library.Changed += ShowGroupKeys;
            MediaImport.Changed += ShowImport;
            AppLibrary.StatusChanged += OnLibraryStatus;
            Shortcuts.Changed += ShowKeyTips;
            keys.Attach();
            _window = XamlRoot.Content;
            _window.KeyDown += OnWindowKeyDown;
            ShowKeyTips();
            ShowImport();
            OnBinsChanged(); // The bins can change while another page is open.
            Rebuild();
            // The cards get their size when the list has its template.
            if (_lastPlace is { } place) DispatcherQueue.Post(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => GoTo(place));
        };
        Unloaded += (_, _) =>
        {
            _live.OutputChanged -= Refresh;
            _live.ServiceChanged -= Rebuild;
            _live.PropertyChanged -= OnLivePropertyChanged;
            _live.Layers.CollectionChanged -= OnLayersChanged;
            _live.ClearGroupsChanged -= OnClearGroupsChanged;
            UndoStack.Edit.Changed -= RefreshCardActions;
            MediaBin.Changed -= OnBinsChanged;
            Library.Changed -= OnBinsChanged;
            Library.Changed -= ShowGroupKeys;
            MediaImport.Changed -= ShowImport;
            AppLibrary.StatusChanged -= OnLibraryStatus;
            Shortcuts.Changed -= ShowKeyTips;
            keys.Detach();
            if (_window is not null) _window.KeyDown -= OnWindowKeyDown;
            _window = null;
        };
    }

    string _groupKeys = "";
    /// <summary>The cards show the new key when a group of the library got one.</summary>
    void ShowGroupKeys()
    {
        var now = string.Join('|', Data.GroupCatalog.All.Select(g => $"{g.Name}={g.Shortcut}"));
        if (_groupKeys == now) return;
        _groupKeys = now;
        foreach (var s in _slides) s.RaiseKey();
    }

    void ShowKeyTips()
    {
        ToolTipService.SetToolTip(MediaToggle, Shortcuts.Tip("Media pane", "ViewMedia"));
        ToolTipService.SetToolTip(PlanButton, Shortcuts.Tip("Choose a service", "ServiceChoose"));
        ToolTipService.SetToolTip(BinBack, Shortcuts.Tip("Back", "BinBack"));
        ToolTipService.SetToolTip(BinForward, Shortcuts.Tip("Forward", "BinForward"));
        ToolTipService.SetToolTip(ClearAllButton, $"{Shortcuts.Tip("Clear all layers", "ClearAll")}. Locked layers stay.");
    }

    void OnLivePropertyChanged(object? s, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LiveState.Scenario)) Rebuild();
    }

    /// <summary>Rebuilds the outline and the run list after a scenario load or a change to the running order.</summary>
    void Rebuild()
    {
        // A change to the running order keeps the row the operator picked, and so does a visit to another page, which makes
        // this page anew. A new scenario has none of the old rows, so SelectedItem gives the live item.
        // It is read here, because the list selects its first row by itself when it gets the new rows.
        var selected = ServiceList.SelectedItem is ServiceItem row && _live.Items.Contains(row) ? row : _live.SelectedItem;
        var several = ServiceList.SelectedItems.OfType<ServiceItem>().Where(_live.Items.Contains).ToList();
        var place = PlaceNow();
        // A rebuild makes new cards. Those that show the same as before stay selected.
        var were = CardKeys();
        var picked = were.Where((_, i) => _selection.Contains(_slides[i])).ToHashSet();
        int anchor = _anchor is null ? -1 : _slides.IndexOf(_anchor);
        int focused = XamlRoot is { } root && FocusManager.GetFocusedElement(root) is GridViewItem { Content: SlideItem on } ? _slides.IndexOf(on) : -1;
        _slides.Clear();
        _groups = [];
        _selection.Clear();
        ServiceEmpty.Visibility = Ui.Vis(!_live.Items.Any());
        ServiceSection? section = null;
        foreach (var item in _live.Items)
        {
            // The cards follow the live list, so a card's index is the index of the slide it takes.
            var cards = new List<SlideItem>();
            for (int i = _slides.Count; i < _live.Slides.Count && _live.Slides[i].Item == item; i++)
                cards.Add(new SlideItem { Slide = _live.Slides[i], Number = cards.Count + 1, IsGroupStart = _live.StartsGroup(i) });
            _slides.AddRange(cards);
            var its = _live.SectionOf(item);
            var opens = its != section ? its : null;
            // Slides by Group splits songs only: other items label each slide on its own (a verse, a point),
            // so a split would give every slide its own row.
            if (ThumbView.ByGroup && item.IsSong)
            {
                int start = 0;
                for (int i = 1; i <= cards.Count; i++)
                {
                    if (i < cards.Count && !cards[i].IsGroupStart) continue;
                    _groups.Add(new RunGroup(item, opens, cards.GetRange(start, i - start), firstOfItem: start == 0, groupHeading: true));
                    start = i;
                }
            }
            else _groups.Add(new RunGroup(item, opens, cards));
            section = its;
        }
        var keys = CardKeys();
        for (int i = 0; i < keys.Count && picked.Count > 0; i++) if (picked.Contains(keys[i])) Select(_slides[i], true);
        _anchor = anchor >= 0 && keys.IndexOf(were[anchor]) is >= 0 and var again ? _slides[again] : null;
        _syncingOutline = true;
        ServiceSource.Source = null;
        ServiceSource.Source = _live.Service;
        RunSource.Source = _groups;
        ShowProps();
        UpdatePlanButton();
        ServiceList.SelectedItem = selected;
        if (several.Count > 1) foreach (var i in several.Where(i => i != selected)) ServiceList.SelectedItems.Add(i);
        _syncingOutline = false;
        _shownLive = -1;
        BuildClearBar();
        _keepOutline = true;
        Refresh();
        _keepOutline = false;
        _shownPlan = Plans.All.FirstOrDefault(p => p.IsCurrent);
        if (place is not null) GoTo(place);
        if (focused >= 0) KeepFocus(focused);
    }

    /// <summary>
    /// New cards drop the focus, for example after an undo, and it would go to a button that the next Space presses. So it goes to the
    /// card in the same place. The list does not scroll for it: when that card is not in view, the first one in view gets the focus.
    /// </summary>
    void KeepFocus(int index) => DispatcherQueue.Post(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
    {
        RunList.UpdateLayout(); // Until then, the old card still has the focus.
        if (InEditor() || FocusManager.GetFocusedElement(XamlRoot) is GridViewItem { Content: SlideItem on } && _slides.Contains(on)) return;
        int at = Math.Min(index, _slides.Count - 1);
        var card = InView(at) ? _slides[at] : CardBoxes().FirstOrDefault().Card;
        ((card is null ? null : RunList.ContainerFromItem(card) as Control) ?? RunList).Focus(FocusState.Programmatic);
    });

    /// <summary>
    /// Where the operator looks in the run list: the cards from the first one in view to the end, then the ones before it, and where the
    /// first one is. A new list starts at the top, and the next card of these that it still has shows the place again.
    /// </summary>
    sealed record ListPlace(ServicePlan? Plan, List<(ServiceItem Item, Guid Slide, int Nth)> Cards, double Top);
    ServicePlan? _shownPlan;
    /// <summary>The place at the last visit: each visit makes this page anew.</summary>
    static ListPlace? _lastPlace;

    /// <summary>The next page starts at the top, because another library is open.</summary>
    internal static void ForgetPlace() => _lastPlace = null;

    protected override void OnNavigatingFrom(Microsoft.UI.Xaml.Navigation.NavigatingCancelEventArgs e)
    {
        _lastPlace = PlaceNow();
        base.OnNavigatingFrom(e);
    }

    /// <summary>The cards by what they show. An arrangement can play a slide more than once, so each has its turn.</summary>
    List<(ServiceItem Item, Guid Slide, int Nth)> CardKeys()
    {
        var turns = new Dictionary<(ServiceItem, Guid), int>();
        return [.. _slides.Select(s =>
        {
            var key = (s.Slide.Item, s.Slide.Id);
            turns[key] = turns.GetValueOrDefault(key) + 1;
            return (s.Slide.Item, s.Slide.Id, turns[key]);
        })];
    }

    ListPlace? PlaceNow()
    {
        if (_runScroll is null || _runScroll.VerticalOffset < 0.5 || RunList.ItemsPanelRoot is not Panel panel) return null;
        double edge = Math.Max(RunList.Padding.Top, StuckHeaderEdge());
        var first = panel.Children.OfType<GridViewItem>().Where(c => c.Visibility == Visibility.Visible && c.ActualHeight > 0)
            .Select(c => (Top: TopOf(c), c.ActualHeight, At: RunList.ItemFromContainer(c) is SlideItem s ? _slides.IndexOf(s) : -1))
            .Where(x => x.At >= 0 && x.Top + x.ActualHeight > edge + 0.5).OrderBy(x => x.Top).ThenBy(x => x.At).ToList();
        if (first.Count == 0) return null;
        var keys = CardKeys();
        return new(_shownPlan, [.. keys.Skip(first[0].At), .. keys.Take(first[0].At).Reverse()], first[0].Top);
    }

    void GoTo(ListPlace place)
    {
        if (_runScroll is null || place.Plan != _shownPlan) return;
        var now = CardKeys();
        int n = place.Cards.FindIndex(now.Contains);
        if (n < 0) return;
        var card = _slides[now.IndexOf(place.Cards[n])];
        RunList.ScrollIntoView(card, ScrollIntoViewAlignment.Leading);
        RunList.UpdateLayout();
        if (n > 0) ScrollBelowHeader(card, force: true);
        else if (RunList.ContainerFromItem(card) is GridViewItem c) _runScroll.ChangeView(null, Math.Max(0, _runScroll.VerticalOffset + TopOf(c) - place.Top), null, disableAnimation: true);
    }

    void Refresh()
    {
        for (int i = 0; i < _slides.Count; i++) (_slides[i].IsLive, _slides[i].IsPlace, _slides[i].Step) = (_live.IsLiveAt(i), _live.IsPlaceAt(i), _live.BuildsAt(i)?.Step);
        Preview.Screen = _live.PreviewScreen;
        UpdateClearBar();
        UpdateScreens();
        UpdateStagePanel();
        RefreshSources();
        if (_shownLive != _live.TakenIndex)
        {
            // A macro, a timer or the remote can also take a slide. The list goes along when the operator had the old place in view, and
            // stays when the operator looks at something else.
            bool follows = InView(_shownLive);
            _shownLive = _live.TakenIndex;
            if (follows) KeepLiveInView();
            // The selected row is the active item: it moves with the live slide, and a click picks another item to look at. A slide that
            // comes by itself does not take that away.
            // Someone who has several rows selected with the focus on them is about to move or remove them.
            bool busy = ServiceList.SelectedItems.Count > 1 && Within(FocusManager.GetFocusedElement(XamlRoot) as DependencyObject, ServiceList);
            if (!_keepOutline && !_live.CameByClock && !busy)
            {
                _syncingOutline = true;
                ServiceList.SelectedItem = _live.TakenItem;
                _syncingOutline = false;
            }
        }
    }

    // ---- Slide actions ----

    /// <summary>An undo or redo on the Edit page can change any slide's actions, so every card redraws its badges.</summary>
    void RefreshCardActions()
    {
        foreach (var s in _slides) s.RefreshActions();
    }

    // ---- Run list ----

    /// <summary>
    /// A plain click takes the slide live and clears any selection. Ctrl click adds or removes one slide from the selection,
    /// and Shift click selects the run from the last picked slide; neither changes what is live.
    /// </summary>
    void OnSlideClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is SlideItem item) Click(item);
    }

    void Click(SlideItem item)
    {
        // Either source is enough: a Ctrl or Shift click must never take a slide live.
        bool ctrl = IsKeyDown(VirtualKey.Control) || _pressMods.HasFlag(Windows.System.VirtualKeyModifiers.Control);
        bool shift = IsKeyDown(VirtualKey.Shift) || _pressMods.HasFlag(Windows.System.VirtualKeyModifiers.Shift);
        _pressMods = Windows.System.VirtualKeyModifiers.None;
        if (shift && _anchor is not null && _slides.Contains(_anchor))
        {
            if (!ctrl) ClearSelection();
            int a = _slides.IndexOf(_anchor), b = _slides.IndexOf(item);
            for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++) Select(_slides[i], true);
        }
        else if (ctrl || shift)
        {
            Select(item, !item.IsSelected);
            _anchor = item;
        }
        else
        {
            ClearSelection();
            _anchor = item;
            if (!Controls.Ui.IsTwice(item)) _live.TakeSlide(_slides.IndexOf(item));
            return;
        }
        // The keys of the slides, such as Delete, are for the selection now, also when the focus was somewhere else.
        (RunList.ContainerFromItem(item) as Control)?.Focus(FocusState.Programmatic);
    }

    readonly HashSet<SlideItem> _selection = [];
    SlideItem? _anchor;

    void Select(SlideItem item, bool on)
    {
        item.IsSelected = on;
        if (on) _selection.Add(item); else _selection.Remove(item);
    }

    void ClearSelection()
    {
        foreach (var s in _selection) s.IsSelected = false;
        _selection.Clear();
    }

    static bool IsKeyDown(VirtualKey key) => Ui.KeyHeld(key);

    /// <summary>The modifiers of the last press on the run list, as the pointer reported them. ItemClick carries none.</summary>
    Windows.System.VirtualKeyModifiers _pressMods;

    void OnRunListPointerPressed(object sender, PointerRoutedEventArgs e) => _pressMods = e.KeyModifiers;

    // ---- Slide keys ----
    // Arrows, Space and Enter trigger slides from the run list, the service outline, the show bar, or when nothing has
    // focus. The cue lists (media, audio, props, playlist, macros) keep their arrows to move their own selection, so an
    // arrow there never fires a video. Left and Right also work from a button. PageUp and PageDown, which presentation remotes send, and the group keys work
    // from anywhere on the page except a text or value editor.

    static bool HasModifier() => IsKeyDown(VirtualKey.Control) || IsKeyDown(VirtualKey.Menu) || IsKeyDown(VirtualKey.Shift);

    bool InEditor() => FocusManager.GetFocusedElement(XamlRoot) is TextBox or PasswordBox or RichEditBox or ComboBox or Slider or AutoSuggestBox or NumberBox;

    /// <summary>Moves through the builds of the live slide and then through the whole service: past an item's last slide comes the next item's first. Returns false at either end.</summary>
    bool Step(int by)
    {
        if (!_live.Go(by)) return false;
        if (_live.TakenIndex is >= 0 and var at && at < _slides.Count) _anchor = _slides[at];
        KeepLiveInView();
        return true;
    }

    static int? Direction(VirtualKey key) => key switch
    {
        VirtualKey.Right or VirtualKey.Down or VirtualKey.Space or VirtualKey.PageDown => 1,
        VirtualKey.Left or VirtualKey.Up or VirtualKey.PageUp => -1,
        _ => null,
    };

    /// <summary>The run list's arrows trigger slides instead of moving focus; focus then follows the live card, unseen.</summary>
    void OnRunListPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        // The list has its own Ctrl+A and lets no later handler see it.
        if (e.Key == VirtualKey.A && OnlyCtrl) { e.Handled = true; SelectPresentation(e.OriginalSource as DependencyObject); return; }
        if (HasModifier() || Direction(e.Key) is not { } by) return;
        e.Handled = true;
        // A key that stays down takes one slide. The room must not see the whole song go by.
        if (!e.KeyStatus.WasKeyDown && Step(by)) FocusLiveCard();
    }

    /// <summary>Delete takes the selected items, or the one with the focus, out of the service, as in every other list. Ctrl+Z puts it back.</summary>
    void OnServiceListKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Delete || HasModifier() || e.OriginalSource is not ListViewItem row || ServiceList.ItemFromContainer(row) is not ServiceItem item) return;
        e.Handled = true;
        if (!e.KeyStatus.WasKeyDown) RemoveRows(Chosen(item)); // A held key must not empty the service.
    }

    /// <summary>Tab into the run list lands on the live card, so the keys start from what is on screen.</summary>
    void OnRunListGettingFocus(UIElement sender, GettingFocusEventArgs e)
    {
        if (e.InputDevice != FocusInputDeviceKind.Keyboard || Within(e.OldFocusedElement, RunList)) return;
        int i = _live.TakenIndex;
        if (i >= 0 && i < _slides.Count && RunList.ContainerFromItem(_slides[i]) is Control live && !ReferenceEquals(live, e.NewFocusedElement))
            e.TrySetNewFocusedElement(live);
    }

    DependencyObject? FocusTarget() => _slides.Count == 0 ? null : RunList.ContainerFromIndex(Math.Max(0, _live.TakenIndex)) ?? RunList;

    bool InView(int index) => index >= 0 && index < _slides.Count && _runScroll is not null && RunList.ContainerFromItem(_slides[index]) is GridViewItem c
        && TopOf(c) + c.ActualHeight > RunList.Padding.Top && TopOf(c) < _runScroll.ViewportHeight;

    void FocusLiveCard()
    {
        int i = _live.TakenIndex;
        if (i < 0 || i >= _slides.Count) return;
        RunList.ScrollIntoView(_slides[i]);
        DispatcherQueue.Post(() => (RunList.ContainerFromItem(_slides[i]) as Control)?.Focus(FocusState.Programmatic));
    }

    /// <summary>The keys of slides and groups, before any list or scroll viewer can use them. A key that stays down counts once.</summary>
    void OnPagePreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (HasModifier() || InEditor() || CommandKeys.IsPaused) return;
        if (KeyChar(e.Key) is { } c && JumpTo(c, take: !e.KeyStatus.WasKeyDown)) e.Handled = true;
    }

    /// <summary>
    /// Arrows and Space when the run list, the outline or the show bar has focus, or nothing does. Left and Right also when a button has it,
    /// here or in the title bar: a button has no use for them, and a click on "Audience" must not take the arrows from the operator.
    /// </summary>
    void OnPageKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (InEditor()) return;
        if (e.Key == VirtualKey.Escape && _selection.Count > 0) { ClearSelection(); e.Handled = true; return; }
        if (HasModifier() || Direction(e.Key) is not { } by || !SlideKeysApply(e.OriginalSource as DependencyObject) && !(e.OriginalSource is ButtonBase and not RadioButton or NavigationViewItem && e.Key is VirtualKey.Left or VirtualKey.Right)) return;
        // Up and Down belong to the outline: they pick the item to look at, as in any list.
        if (Within(e.OriginalSource as DependencyObject, ServiceList) && e.Key is VirtualKey.Up or VirtualKey.Down) return;
        if (!e.KeyStatus.WasKeyDown) Step(by);
        e.Handled = true;
    }

    /// <summary>The content of the window while the page shows. The title bar is there, outside this page.</summary>
    UIElement? _window;
    void OnWindowKeyDown(object sender, KeyRoutedEventArgs e) { if (!e.Handled && !Within(e.OriginalSource as DependencyObject, this)) OnPageKeyDown(sender, e); }

    bool SlideKeysApply(DependencyObject? source) =>
        source is null || ReferenceEquals(source, this) || Within(source, RunList) || Within(source, ServiceList) || Within(source, ShowBar);

    static bool Within(DependencyObject? d, DependencyObject root)
    {
        for (; d is not null; d = VisualTreeHelper.GetParent(d)) if (ReferenceEquals(d, root)) return true;
        return false;
    }

    static char? KeyChar(VirtualKey key) => key switch
    {
        >= VirtualKey.A and <= VirtualKey.Z => (char)('A' + (key - VirtualKey.A)),
        >= VirtualKey.Number0 and <= VirtualKey.Number9 => (char)('0' + (key - VirtualKey.Number0)),
        >= VirtualKey.NumberPad0 and <= VirtualKey.NumberPad9 => (char)('0' + (key - VirtualKey.NumberPad0)),
        _ => null,
    };

    /// <summary>
    /// Takes the slide or the group with this key, in the live item. With nothing live, it uses the item picked in the outline.
    /// <see cref="Shortcuts.SlideFor"/> has the order of the keys. Returns true when the key goes somewhere, also when take is false.
    /// </summary>
    bool JumpTo(char key, bool take)
    {
        if ((_live.TakenItem ?? ServiceList.SelectedItem as ServiceItem) is not { } item || Shortcuts.SlideFor(_live, item, key) is not { } target) return false;
        if (!take) return true;
        _anchor = _slides[target];
        _live.TakeSlide(target);
        KeepLiveInView();
        if (Within(FocusManager.GetFocusedElement(XamlRoot) as DependencyObject, RunList)) FocusLiveCard();
        return true;
    }

    /// <summary>The full library, for what the quick search in "+" does not show: folders, themes, props, stage layouts and details.</summary>
    async void OnOpenLibrary(object sender, RoutedEventArgs e)
    {
        AddFlyout.Hide();
        await Controls.LibraryDialog.ShowAsync(XamlRoot, Controls.LibraryHost.Show);
    }

    async void OnOpenServicesLibrary(object sender, RoutedEventArgs e)
    {
        PlanFlyout.Hide();
        await Controls.LibraryDialog.ShowAsync(XamlRoot, Controls.LibraryHost.Show, services: true);
    }

    /// <summary>Cards fill the width: as many columns as fit the minimum card width, no gap at the right edge.</summary>
    void OnRunListSizeChanged(object sender, SizeChangedEventArgs e) => SizeCards();

    void SizeCards()
    {
        if (RunList.ItemsPanelRoot is not ItemsWrapGrid grid) return;
        double avail = RunList.ActualWidth - RunList.Padding.Left - RunList.Padding.Right;
        if (avail <= 0) return;
        int cols = Math.Max(1, (int)(avail / (_minCard + 12)));
        grid.ItemWidth = Math.Floor(avail / cols);
    }

    void OnSizeChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        _minCard = e.NewValue;
        SizeCards();
    }

    /// <summary>
    /// Grid and Easy view wrap cards and use the size slider; Table stacks one row per slide.
    /// Each view brings its own item template, panel and container style.
    /// </summary>
    static readonly Swatch[] ThumbSwatchList =
    [
        new("Black", Colors.Black), new("Dark gray", Color.FromArgb(255, 0x40, 0x40, 0x40)), new("Gray", Color.FromArgb(255, 0x80, 0x80, 0x80)),
        new("White", Colors.White), new("Key green", Color.FromArgb(255, 0x00, 0xb1, 0x40)), new("Key blue", Color.FromArgb(255, 0x00, 0x47, 0xbb)),
    ];

    void SetupThumbOptions()
    {
        ThumbSwatches.ItemsSource = ThumbSwatchList;
        ThumbColorCheck.IsChecked = ThumbView.UseColor;
        ByGroupCheck.IsChecked = ThumbView.ByGroup;
        ThumbColorPicker.Color = ThumbView.Color;
        ThumbColorWell.Background = new SolidColorBrush(ThumbView.Color);
    }

    void OnByGroupToggled(object sender, RoutedEventArgs e)
    {
        bool on = ByGroupCheck.IsChecked == true;
        if (on == ThumbView.ByGroup) return;
        ThumbView.ByGroup = on;
        Rebuild();
        DispatcherQueue.Post(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => { SizeCards(); ScrollToLive(true); });
    }

    void OnThumbColorToggled(object sender, RoutedEventArgs e)
    {
        ThumbView.UseColor = ThumbColorCheck.IsChecked == true;
        RefreshThumbs();
    }

    void OnThumbSwatchClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is Swatch s) ThumbColorPicker.Color = s.Color; // OnThumbPickerChanged applies it.
    }

    /// <summary>Picking a color turns the option on, as choosing a color in ProPresenter's well implies using it.</summary>
    void OnThumbPickerChanged(ColorPicker sender, ColorChangedEventArgs args)
    {
        ThumbView.Color = args.NewColor;
        ThumbColorWell.Background = new SolidColorBrush(args.NewColor);
        if (ThumbColorCheck.IsChecked != true && IsLoaded) ThumbColorCheck.IsChecked = true; else RefreshThumbs();
    }

    static void RefreshThumbs() => ThumbView.RaiseChanged();

    void OnViewModeChanged(object? sender, EventArgs e)
    {
        if (RunList is null || SizePanel is null) return;
        int mode = ViewMode.SelectedIndex;
        bool table = mode == 2;
        RunList.ItemTemplate = (DataTemplate)Resources[mode switch { 1 => "RunEasyTemplate", 2 => "RunTableTemplate", _ => "RunGridTemplate" }];
        RunList.ItemContainerStyle = (Style)Resources[table ? "RunRowItemStyle" : "RunCardItemStyle"];
        RunList.ItemsPanel = (ItemsPanelTemplate)Resources[table ? "RunStackPanel" : "RunWrapPanel"];
        ShowSizes();
        // A new panel rebuilds the containers; size the cards and keep the live slide in view once it has laid out.
        DispatcherQueue.Post(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => { SizeCards(); ScrollToLive(true); });
    }

    bool _sidebarOn = true;
    void ToggleSidebar()
    {
        _sidebarOn = !_sidebarOn;
        SidebarColumn.Width = new GridLength(_sidebarOn ? 264 : 0);
        Sidebar.Visibility = _sidebarOn ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnShowBarSizeChanged(object sender, SizeChangedEventArgs e) => FitBars(e.NewSize.Width);

    /// <summary>
    /// A bar that is not wide enough drops the labels of the transitions first, then the names of their effects, then the size slider,
    /// and in the smallest window the word on the media button and the media transition (the open media pane has it too).
    /// The media bar is as wide as the show bar, so it follows the same rule and the two bars space alike.
    /// </summary>
    void FitBars(double width)
    {
        bool two = BinRow.Height.Value == 0, noLabel = width < 1240, noName = width < (two ? 1000 : 800);
        foreach (var t in new[] { SlideTransition, ShowMediaTransition, BinMediaTransition }) (t.Compact, t.HidesName) = (noLabel, noName);
        _sizeFits = width >= (two ? 860 : 700);
        MediaToggleText.Visibility = Ui.Vis(width >= (two ? 760 : 560));
        ShowMediaTransition.Visibility = ShowMediaSeparator.Visibility = Ui.Vis(two && width >= 700);
        BinFilter.Width = width < 560 ? 120 : 220;
        ShowSizes();
    }

    bool _sizeFits = true;

    /// <summary>A size slider shows when its bar has room, and not over a table, which has one size.</summary>
    void ShowSizes()
    {
        SizePanel.Visibility = _sizeFits && ViewMode.SelectedIndex != 2 ? Visibility.Visible : Visibility.Collapsed;
        BinSizePanel.Visibility = _sizeFits && BinViewMode.SelectedIndex != 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---- Media pane ----
    GridLength _binHeight = new(300);

    /// <summary>When the pane opened, in milliseconds of the system clock.</summary>
    long _paneOpened;

    void OnMediaToggle(object sender, RoutedEventArgs e) => SetMediaPane(MediaToggle.IsChecked == true);

    /// <summary>
    /// Opens or closes the media pane under the show. The media transition follows it, as in ProPresenter:
    /// in the show bar while the pane is closed, in the media bar while it is open.
    /// </summary>
    void SetMediaPane(bool open)
    {
        if (!open && BinRow.Height.Value > 0) _binHeight = BinRow.Height;
        MediaToggle.IsChecked = open;
        if (open) _paneOpened = Environment.TickCount64;
        BinRow.Height = open ? _binHeight : new GridLength(0);
        MediaPane.Visibility = BinSplitter.Visibility = SplitLine.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        FitBars(ShowBar.ActualWidth);
    }

    bool _splitHover, _splitDrag;

    void OnSplitterEnter(object sender, PointerRoutedEventArgs e) { _splitHover = true; LightSplitLine(); }
    void OnSplitterExit(object sender, PointerRoutedEventArgs e) { _splitHover = false; LightSplitLine(); }
    void OnSplitterDown(object sender, PointerRoutedEventArgs e) { _splitDrag = true; LightSplitLine(); }
    void OnSplitterUp(object sender, PointerRoutedEventArgs e) { _splitDrag = false; LightSplitLine(); }

    /// <summary>Shows the accent line while the pointer is on the handle or dragging it. Both lines keep their theme brushes.</summary>
    void LightSplitLine() =>
        SplitLineActive.Visibility = (_splitHover || _splitDrag) && MediaPane.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;

    void OnSourcesToggle(object sender, RoutedEventArgs e)
    {
        bool on = SourcesToggle.IsChecked == true;
        SourcesColumn.Width = new GridLength(on ? 264 : 0);
        BinFolders.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---- Service picker ----
    void UpdatePlanButton()
    {
        if (!AppLibrary.IsReading) AppLibrary.ReadCurrentPlan(); // The count is the one of now, not of the last save.
        var p = Plans.Current;
        PlanWeekday.Text = p.IsTemplate ? "" : p.Date.ToString("MMM").ToUpperInvariant();
        PlanDay.Text = p.DayText;
        PlanName.Text = p.Name;
        // The date tile shows the date, so the second line gives the item count only.
        PlanDetail.Text = p.RowText;
        AutomationProperties.SetName(PlanButton, $"Service: {p.Name}, {p.Detail}. Choose a service");
    }

    void OnPlanFlyoutOpening(object? sender, object e)
    {
        PlanSearch.Text = "";
        PlanTabs.SelectedItem = PlanTabs.Items[0];
        FillPlans();
    }

    void OnPlanFlyoutOpened(object? sender, object e) => PlanSearch.Focus(FocusState.Programmatic);
    void OnPlanSearch(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) => FillPlans();
    void OnPlanTabChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) => FillPlans();

    void FillPlans()
    {
        if (PlanList is null) return;
        var q = PlanSearch.Text.Trim();
        PlanTabs.Visibility = q.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        var groups = Plans.Query(PlanTabs.Items.IndexOf(PlanTabs.SelectedItem), q);
        PlanSource.Source = groups;
        PlanEmpty.Visibility = groups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnPlanClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not ServicePlan p) return;
        PlanFlyout.Hide();
        // A template is not a service: a click on it starts one.
        if (p.IsTemplate) { NewPlan(p); return; }
        OpenPlan(p);
    }

    /// <summary>
    /// Opens a service. The focus goes to its slides, so the next key of the operator takes one. The picker gives the focus back to its
    /// button when it is closed, and there Space would open the picker again.
    /// </summary>
    void OpenPlan(ServicePlan p)
    {
        _live.OpenPlan(p);
        UpdatePlanButton();
        DispatcherQueue.Post(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => RunList.Focus(FocusState.Programmatic));
    }

    void OnGoToLive(object sender, RoutedEventArgs e) => ScrollToLive(force: true);

    /// <summary>
    /// After a slide key takes a slide, the run list follows it, also into the next item. Other takes do not move the list:
    /// a clicked slide is already in view, and a macro, timer or remote leaves the operator where they were looking.
    /// </summary>
    void KeepLiveInView() => DispatcherQueue.Post(() => ScrollToLive(force: false));

    /// <summary>Brings the live slide into view. Without force it scrolls only when the card is out of view.</summary>
    void ScrollToLive(bool force)
    {
        if (_live.TakenIndex < 0 || _live.TakenIndex >= _slides.Count) return;
        var item = _slides[_live.TakenIndex];
        if (RunList.ContainerFromItem(item) is null)
        {
            RunList.ScrollIntoView(item, ScrollIntoViewAlignment.Leading);
            RunList.UpdateLayout();
        }
        ScrollBelowHeader(item, force);
    }

    /// <summary>
    /// Puts the fade strip under the header that is stuck at the top, and shows it only while a slide is cut by that
    /// header's bottom edge. With no cut, as at the top of the list or between items, the strip stays hidden.
    /// It works from the slide rows, not the header elements: a panel can move its stuck header on screen without a
    /// layout change, and it parks spare header elements at arbitrary positions.
    /// </summary>
    void UpdateStickyFade()
    {
        double edge = StuckHeaderEdge();
        bool cut = edge > 0 && RunList.ItemsPanelRoot is Panel panel && panel.Children.OfType<GridViewItem>().Any(c =>
        {
            var top = TopOf(c);
            return top < edge - 0.5 && top + c.ActualHeight > edge + 0.5;
        });
        StickyFade.Visibility = cut ? Visibility.Visible : Visibility.Collapsed;
        if (cut) StickyFade.Margin = new Thickness(0, edge, 14, 0);
    }

    double TopOf(FrameworkElement e) => e.TransformToVisual(_runScroll).TransformPoint(new Windows.Foundation.Point(0, 0)).Y;

    /// <summary>The bottom edge of the stuck header in list coordinates, or -1 when no header is stuck.</summary>
    double StuckHeaderEdge()
    {
        if (_runScroll is null || _runScroll.VerticalOffset < 0.5 || RunList.ItemsPanelRoot is not Panel panel) return -1;
        double pad = RunList.Padding.Top;
        // The first slide still in view belongs to the group whose header is stuck, if any is.
        var first = panel.Children.OfType<GridViewItem>().Where(c => c.Visibility == Visibility.Visible && c.ActualHeight > 0)
            .Select(c => (c, top: TopOf(c))).Where(x => x.top + x.c.ActualHeight > pad).OrderBy(x => x.top).FirstOrDefault().c;
        if (first is null || RunList.ItemFromContainer(first) is not SlideItem slide) return -1;
        var group = _groups.FirstOrDefault(g => g.Contains(slide));
        if (group is null || RunList.GroupHeaderContainerFromItemContainer(first) is not FrameworkElement header) return -1;
        double h = header.ActualHeight;
        // That group's header still sits in its own place below the top: nothing is stuck yet.
        if (RunList.ContainerFromItem(group[0]) is GridViewItem head && TopOf(head) - h > pad + 0.5) return -1;
        // The stuck header rides up with the end of its group, where the next header pushes it.
        double shown = pad;
        if (RunList.ContainerFromItem(group[^1]) is GridViewItem last)
        {
            double groupPad = (RunList.ItemsPanelRoot as ItemsWrapGrid)?.GroupPadding.Bottom ?? (RunList.ItemsPanelRoot as ItemsStackPanel)?.GroupPadding.Bottom ?? 0;
            shown = Math.Min(pad, TopOf(last) + last.ActualHeight + last.Margin.Bottom + groupPad - h);
        }
        return shown + h;
    }

    /// <summary>A click in the outline scrolls the run list so that item's header is at the top.</summary>
    void OnServiceSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Search adds a passage to this item, so the live state knows which item is selected.
        if (ServiceList.SelectedItem is ServiceItem selected) _live.SelectedItem = selected;
        if (ServiceList.SelectedItems.Count > 1) return; // To pick more rows is not to look at one of them.
        if (ServiceList.SelectedItem is not ServiceItem item) return;
        if (_syncingOutline) DispatcherQueue.Post(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, ShowOutlineRow);
        else ScrollToItem(item);
    }

    /// <summary>The outline follows the live item, which can be out of view in a long service. The item after it shows too, for the operator to see what comes.</summary>
    void ShowOutlineRow()
    {
        if (ServiceList.SelectedItem is not ServiceItem item || _live.Items.ToList() is not { } all || all.IndexOf(item) is not (>= 0 and var at)) return;
        if (at + 1 < all.Count) ServiceList.ScrollIntoView(all[at + 1]);
        ServiceList.ScrollIntoView(item);
    }

    /// <summary>A click on the row that is selected changes no selection, but the operator can have scrolled away from the item.</summary>
    void OnServiceItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is ServiceItem item && item == ServiceList.SelectedItem) ScrollToItem(item);
    }

    /// <summary>Brings a slide of the show under its header, for the play order. Nothing goes live.</summary>
    void ScrollToPlace(int index)
    {
        if (index < 0 || index >= _slides.Count) return;
        RunList.ScrollIntoView(_slides[index], ScrollIntoViewAlignment.Leading);
        RunList.UpdateLayout();
        ScrollBelowHeader(_slides[index], force: true);
    }

    /// <summary>The soft edge follows a header that opened its play order.</summary>
    void OnItemHeaderSize(object sender, SizeChangedEventArgs e) => DispatcherQueue.Post(UpdateStickyFade);

    void ScrollToItem(ServiceItem item)
    {
        var group = _groups.FirstOrDefault(g => g.Item == item);
        if (group is null || group.Count == 0 || _runScroll is null) return;
        RunList.ScrollIntoView(group[0], ScrollIntoViewAlignment.Leading);
        RunList.UpdateLayout();
        _syncingOutline = true;
        ScrollBelowHeader(group[0], force: true);
        _syncingOutline = false;
    }

    /// <summary>
    /// Scrolls so the slide sits just under its group's header. A stuck header covers the top of the list below the
    /// list's top padding, so the slide's top goes to that padding plus the header height, whether the header is stuck
    /// or not. That is the edge StuckHeaderEdge reports, so the slide is not cut and the soft edge stays hidden.
    /// Without force, it scrolls only when the slide is covered or below the view.
    /// </summary>
    void ScrollBelowHeader(object slide, bool force)
    {
        if (_runScroll is null || RunList.ContainerFromItem(slide) is not GridViewItem c) return;
        double headerH = RunList.GroupHeaderContainerFromItemContainer(c) is FrameworkElement h ? h.ActualHeight : 0;
        double edge = RunList.Padding.Top + headerH;
        var top = TopOf(c);
        double target;
        if (force || top < edge) target = _runScroll.VerticalOffset + top - edge;
        else if (top + c.ActualHeight > _runScroll.ViewportHeight) target = _runScroll.VerticalOffset + top + c.ActualHeight - _runScroll.ViewportHeight;
        else return;
        _runScroll.ChangeView(null, Math.Max(0, target), null, disableAnimation: true);
    }

    // ---- Add from the library ----
    void OnAddFlyoutOpening(object? sender, object e)
    {
        AddSearch.Text = "";
        ShowAddResults("");
        var item = _addAfter ?? _live.SelectedItem;
        var its = item is null ? null : _live.SectionOf(item);
        var under = _addUnder ?? its;
        _addPlaces = [.. _live.Service.Select(s => new AddPlace(s, null))];
        if (its is not null) _addPlaces.InsertRange(0, new[] { new AddPlace(its, item), new AddPlace(its, item, Replaces: true) });
        AddUnder.ItemsSource = _addPlaces.Select(p => p.Replaces ? $"In place of {p.After!.Title}" : p.After is { } a ? $"After {a.Title}" : $"Last under {p.Section.Name}").ToList();
        // The one who picks something to do, and then "+", has that something now.
        AddUnder.SelectedIndex = its is not null && (_replaces || _addAfter is null && _addUnder is null && item!.IsToDo) ? 1 : _addAfter is not null ? 0 : under is null ? _addPlaces.Count - 1 : _addPlaces.FindIndex(p => p.After is null && p.Section == under);
        AddUnder.Visibility = Ui.Vis(_addPlaces.Count > 1);
        (_addUnder, _addAfter, _replaces) = (null, null, false);
    }

    /// <summary>Where a new item goes: right after an item, in place of it, or at the end of a header.</summary>
    sealed record AddPlace(ServiceSection Section, ServiceItem? After, bool Replaces = false)
    {
        /// <summary>Null for the end of the header, also when the item is gone by now.</summary>
        public int? Index => After is not null && Section.IndexOf(After) is >= 0 and var at ? at + 1 : null;
    }

    List<AddPlace> _addPlaces = [];
    /// <summary>The header or the item that a menu opened "Add" for.</summary>
    ServiceSection? _addUnder;
    ServiceItem? _addAfter;
    /// <summary>The menu of that item said "Replace with".</summary>
    bool _replaces;
    AddPlace? Place => _addPlaces.ElementAtOrDefault(AddUnder.SelectedIndex);

    /// <summary>Shows a new item, and takes the one out that it replaces. One that went after another becomes the selected one, so the next goes after it in its turn.</summary>
    void ShowAdded(ServiceItem item, AddPlace? place)
    {
        if (place is { Replaces: true, After: { } old }) _live.Replace(old, item);
        DispatcherQueue.Post(() =>
        {
            if (place?.After is not null && ServiceList.SelectedItem != item) ServiceList.SelectedItem = item; // This scrolls to it too.
            else ScrollToItem(item);
        });
    }

    async void OnAddNew(object sender, RoutedEventArgs e)
    {
        var place = Place;
        AddFlyout.Hide();
        if (await Edit.NewPresentation.ShowAsync(XamlRoot) is not { } made) return;
        var item = Edit.DocumentChooser.AddToService(made, "New presentation", place?.Section, place?.Index);
        ShowAdded(item, place);
        EditPage.Open(item);
    }

    /// <summary>Keeps a place for something that comes later: only a name is needed.</summary>
    void OnAddToDo(object sender, RoutedEventArgs e)
    {
        var place = Place;
        AddFlyout.Hide();
        Ask.Name(AddButton, "What is still to do", "", "Add", name =>
        {
            var item = LiveState.ToDoItem(name);
            _live.AddItem(item, place?.Section, place?.Index);
            ShowAdded(item, place);
        });
    }

    async void OnAddFromText(object sender, RoutedEventArgs e)
    {
        var place = Place;
        AddFlyout.Hide();
        if (await Edit.NewFromText.ShowAsync(XamlRoot) is { } made) ShowAdded(Edit.DocumentChooser.AddToService(made.Item, "New from text", place?.Section, place?.Index, folder: made.Folder), place);
    }

    async void OnAddPowerPoint(object sender, RoutedEventArgs e)
    {
        var place = Place;
        AddFlyout.Hide();
        if (await Ask.PowerPointAsync(this) is { } file && await Edit.NewFromPowerPoint.ShowAsync(XamlRoot, file, place?.Section, place?.Index) is { } item) ShowAdded(item, place);
    }

    /// <summary>The library and the media bin in one list: a video or an image can be an item of the service too.</summary>
    void ShowAddResults(string q)
    {
        bool Fits(string title, string kind) => q.Length == 0 || title.Contains(q, StringComparison.OrdinalIgnoreCase) || kind.Contains(q, StringComparison.OrdinalIgnoreCase);
        // One line for each song, with the version that comes. The header of the song in the service changes it with one click.
        AddResults.ItemsSource = LibrarySearch.FindSongs(q).Select(h => new AddChoice(h.Entry.Glyph, h.Entry.Title, h.Entry.KindName,
                string.Join(" · ", new[] { VersionOf(h.Entry), h.Line.Length > 0 ? $"“{h.Line}”" : h.Entry.Kind == ItemKind.Cue ? "" : h.Entry.SlidesText }.Where(t => t.Length > 0)), h.Entry))
            .Concat(MediaBin.Items.Where(i => !i.IsAudio && Fits(i.Name, "Media")).Select(i => new AddChoice(i.KindGlyph, i.Name, "Media", i.Line, i))).ToList();
    }

    static string VersionOf(LibraryEntry e) => SongVersions.Of(e).Count is > 1 and var n ? $"{SongVersions.Label(e)} (1 of {n} versions)" : e.Folder;

    void OnAddSearch(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        ShowAddResults(sender.Text.Trim());
    }

    async void OnAddScripture(object sender, RoutedEventArgs e)
    {
        var place = Place;
        AddFlyout.Hide();
        if (await Controls.ScriptureDialog.AddAsync(XamlRoot, _live.ServiceName, place?.Section, place?.Index) is { } item) ShowAdded(item, place);
    }

    async void OnFirstFromText(object sender, RoutedEventArgs e)
    {
        if (await Edit.NewFromText.ShowAsync(XamlRoot) is { } made) Edit.DocumentChooser.AddToService(made.Item, "New from text", folder: made.Folder);
    }

    async void OnFirstScripture(object sender, RoutedEventArgs e) => await Controls.ScriptureDialog.AddAsync(XamlRoot, _live.ServiceName, null);

    async void OnAddCue(object sender, RoutedEventArgs e)
    {
        var place = Place;
        AddFlyout.Hide();
        if (await CueDialog.AddAsync(XamlRoot, place?.Section, place?.Index) is { } item) ShowAdded(item, place);
    }

    async void OnAddHeader(object sender, RoutedEventArgs e)
    {
        var under = Place?.Section;
        AddFlyout.Hide();
        await HeaderDialog.AddAsync(XamlRoot, under);
    }

    /// <summary>The words can come at once: the first key goes to the search.</summary>
    void OnAddFlyoutOpened(object? sender, object e) => AddSearch.Focus(FocusState.Programmatic);

    /// <summary>Enter adds the first result. With no words there is no first choice of the user.</summary>
    void OnAddSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (sender.Text.Trim().Length > 0 && AddResults.Items.FirstOrDefault() is AddChoice first) AddChosen(first);
    }

    void OnAddResult(object sender, ItemClickEventArgs e) { if (e.ClickedItem is AddChoice choice) AddChosen(choice); }

    void AddChosen(AddChoice choice)
    {
        if (!AddFlyout.IsOpen) return; // The second click of a double click.
        var place = Place;
        AddFlyout.Hide();
        ShowAdded(choice.Target is BinItem media ? _live.AddMedia(media, place?.Section, place?.Index) : _live.AddToService((LibraryEntry)choice.Target, place?.Section, place?.Index), place);
    }

    // ---- Preview ----
    void OnConfigureScreens(object sender, RoutedEventArgs e) => MainWindow.Current?.OpenSettings(typeof(ScreensSettingsPage));

    static Window? _popOut;

    /// <summary>The preview in a small window that stays on top. It shows the screen that is chosen under the preview, with its sound.</summary>
    void OnPopOut(object sender, RoutedEventArgs e)
    {
        // One is enough: the next click brings it to the front.
        if (_popOut is { } open) { open.Activate(); return; }
        var w = _popOut = new Window { Title = "Program preview", ExtendsContentIntoTitleBar = true };
        w.Closed += (_, _) => _popOut = null;
        var view = new Controls.OutputView { Screen = _live.PreviewScreen, IsMain = true };
        void Follow() { if (view.Screen != _live.PreviewScreen) view.Screen = _live.PreviewScreen; }
        _live.OutputChanged += Follow;
        w.Closed += (_, _) => _live.OutputChanged -= Follow;
        // The meters are beside the picture, and under the close button of the window.
        var meters = new Controls.RoomMeter { Margin = new(8, 36, 8, 8) };
        Grid.SetColumn(meters, 1);
        w.Content = new Grid
        {
            RequestedTheme = ElementTheme.Dark,
            Style = (Style)Application.Current.Resources["SmallWindowStyle"],
            ColumnDefinitions = { new(), new() { Width = GridLength.Auto } },
            Children = { view, meters },
        };
        w.AppWindow.SetPresenter(Microsoft.UI.Windowing.AppWindowPresenterKind.CompactOverlay);
        w.AppWindow.Resize(new Windows.Graphics.SizeInt32(704, 360));
        w.Activate();
    }

    // ---- Clear panel ----
    /// <summary>One layer's place on the panel: the toggle, its sibling number, and its status marks.</summary>
    sealed record LayerSlot(Layer Layer, Grid Root, ToggleButton Button, TextBlock Sibling, InfoBadge Status, FontIcon Hidden);
    readonly List<LayerSlot> _slots = [];
    const double SlotSize = 36;

    /// <summary>One slot per layer, in stack order. Rebuilt only when the stack itself changes, so buttons never move mid-show.</summary>
    void BuildClearBar()
    {
        LayerFlow.Children.Clear();
        _slots.Clear();
        foreach (var layer in _live.Layers)
        {
            var slot = MakeSlot(layer);
            _slots.Add(slot);
            LayerFlow.Children.Add(slot.Root);
        }
        BuildGroupButtons();
        if (ClearPanel.ContextFlyout is null)
        {
            ClearPanel.ContextFlyout = PanelMenu();
            ClearMoreButton.Flyout = PanelMenu();
            DimOnHover(ClearAllButton, () => _live.WouldClear(_ => true));
        }
        UpdateClearBar();
    }

    void OnLayersChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => DispatcherQueue.Post(BuildClearBar);
    void OnClearGroupsChanged() => DispatcherQueue.Post(() => { BuildGroupButtons(); UpdateClearBar(); });

    /// <summary>Clear all stays first; one button per clear group follows it, in the order the operator set.</summary>
    void BuildGroupButtons()
    {
        while (GroupFlow.Children.Count > 1) GroupFlow.Children.RemoveAt(1);
        foreach (var g in _live.ClearGroups)
        {
            // A small eraser in the corner marks a group as a clear action, so it never reads as a layer with the same icon.
            var face = new Grid
            {
                Children =
                {
                    new FontIcon { Glyph = g.Glyph, FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                    new FontIcon { Glyph = "\uE75C", FontSize = 9, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 3, 3) },
                },
            };
            var b = new Button { Width = SlotSize, Height = SlotSize, Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, Content = face, Tag = g };
            AutomationProperties.SetAutomationId(b, $"Group_{g.Name}");
            b.Click += (_, _) => _live.ClearGroupLayers(g);
            DimOnHover(b, () => _live.WouldClear(l => g.Keys.Contains(l.Key)));
            var menu = new MenuFlyout();
            menu.Items.Add(MenuCommand($"Edit \u201c{g.Name}\u201d\u2026", "\uE70F", true, () => ShowGroupEditor(g)));
            menu.Items.Add(MenuCommand("Remove group", "\uE74D", true, () => _live.RemoveClearGroup(g)));
            menu.Opening += (_, _) => UndoMenu.Fill(menu, "cleargroups");
            b.ContextFlyout = menu;
            GroupFlow.Children.Add(b);
        }
    }

    void OnUndoClear(object sender, RoutedEventArgs e) => _live.Undo();

    /// <summary>The set-up commands of the panel, for its More button and a right-click, so a show runner does not press one by mistake.</summary>
    MenuFlyout PanelMenu()
    {
        var menu = new MenuFlyout();
        menu.Items.Add(MenuCommand("Edit clear groups\u2026", "\uE70F", true, () => ShowGroupEditor(null)));
        menu.Items.Add(MenuCommand("New clear group", "\uE710", true, () =>
        {
            ShowGroupEditor(_live.AddClearGroup());
        }));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuCommand("Edit layers\u2026", "\uE81E", true, () => LayersFlyout.ShowAt(ClearPanel)));
        menu.Items.Add(MenuCommand("Output history\u2026", "\uE81C", true, () => HistoryFlyout.ShowAt(ClearPanel)));
        menu.Items.Add(MenuCommand("Recent messages\u2026", "\uE8BD", true, () => NotesFlyout.ShowAt(ClearPanel)));
        return menu;
    }

    void ShowGroupEditor(ClearGroup? focus) =>
        new Flyout { Content = new ClearGroupsEditor { FocusGroup = focus, OnlyFocus = focus is not null, Width = 380 }, Placement = FlyoutPlacementMode.LeftEdgeAlignedTop }.ShowAt(ClearPanel);

    LayerSlot MakeSlot(Layer layer)
    {
        // Small marks inside the button take its foreground, so they read on the checked fill: hidden bottom left, number bottom right.
        var hidden = new FontIcon { Glyph = "\uED1A", FontSize = 10, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(3, 0, 0, 3), Visibility = Visibility.Collapsed };
        var sibling = new TextBlock { FontSize = 10, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 3, 1) };
        var b = new ToggleButton
        {
            // The row gives the width, so the buttons end where the preview above them ends.
            MinWidth = SlotSize, Height = SlotSize, HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
            // Inside the content, the number takes the button's own foreground, so it reads on the checked accent fill too.
            Content = new Grid { Children = { new FontIcon { Glyph = layer.Glyph, FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, sibling, hidden } },
        };
        AutomationProperties.SetAutomationId(b, $"Clear_{layer.Key}");
        if (layer.CanLock) b.ContextFlyout = LayerMenu(layer);
        b.Click += (_, _) => { LayerAction(layer); b.IsChecked = layer.IsOn; };
        // A single layer's button clears it even when locked, so it dims the layer whenever it is on.
        DimOnHover(b, () => layer.IsOn ? new[] { layer.Key } : []);
        // Badges sit on the corners, over the button edge, as WinUI places an InfoBadge on a control.
        // One corner badge: neutral for a lock, accent for a held cue, which asks for the operator's action. It reaches only
        // into the gap after the button, so neighbours never collide.
        var status = new InfoBadge { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -6, -4, 0), IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        var root = new Grid { Children = { b, status } };
        return new LayerSlot(layer, root, b, sibling, status, hidden);
    }

    /// <summary>
    /// While the pointer is on a clear button, or keyboard focus is, the preview fades exactly what a click would clear,
    /// so the operator sees the result before committing. Pointer focus (after a click) does not dim.
    /// </summary>
    void DimOnHover(Control b, Func<IEnumerable<string>> keys)
    {
        b.PointerEntered += (_, _) => _live.Dim(b, keys());
        b.PointerExited += (_, _) => _live.Undim(b);
        b.GotFocus += (_, _) => { if (b.FocusState == FocusState.Keyboard) _live.Dim(b, keys()); };
        b.LostFocus += (_, _) => _live.Undim(b);
    }

    /// <summary>A click clears a layer on air; on an empty layer whose lock held a cue, it plays that cue.</summary>
    void LayerAction(Layer layer)
    {
        if (layer.IsOn) _live.Clear(layer.Key);
        else if (layer.Held is not null) _live.PlayHeld(layer.Key);
    }

    /// <summary>"Caption 2" style number for layers that share an icon, counted top of the stack first; "" for a lone icon.</summary>
    string SiblingNumber(Layer layer)
    {
        var same = _live.Layers.Where(l => l.Glyph == layer.Glyph).ToList();
        return same.Count > 1 ? (same.IndexOf(layer) + 1).ToString() : "";
    }

    /// <summary>Right-click menu of a layer: lock it, and play or drop the cue its lock held back.</summary>
    MenuFlyout LayerMenu(Layer layer)
    {
        var menu = new MenuFlyout();
        var lockItem = new ToggleMenuFlyoutItem { Text = $"Lock {layer.Name}", Icon = new FontIcon { Glyph = "\uE72E" } };
        lockItem.Click += (_, _) => _live.SetLocked(layer.Key, lockItem.IsChecked);
        var play = new MenuFlyoutItem { Icon = new FontIcon { Glyph = "\uE768" } };
        play.Click += (_, _) => _live.PlayHeld(layer.Key);
        var drop = new MenuFlyoutItem { Text = "Discard the held cue", Icon = new FontIcon { Glyph = "\uE711" } };
        drop.Click += (_, _) => _live.DropHeld(layer.Key);
        menu.Items.Add(lockItem);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(play);
        menu.Items.Add(drop);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuCommand("Edit clear groups\u2026", "\uE70F", true, () => ShowGroupEditor(null)));
        menu.Opening += (_, _) =>
        {
            lockItem.IsChecked = layer.IsLocked;
            bool held = layer.Held is not null;
            play.Text = held ? $"Play held: {layer.Held!.Title}" : "Nothing held";
            play.IsEnabled = drop.IsEnabled = held;
        };
        return menu;
    }

    // ---- Output history ----
    void OnNotesOpening(object? sender, object e)
    {
        var notes = _live.RecentNotes;
        NotesList.ItemsSource = notes;
        NoNotes.Visibility = Ui.Vis(notes.Count == 0);
    }

    void OnHistoryOpening(object? sender, object e)
    {
        HistoryList.ItemsSource = _live.History;
        HistoryList.SelectedIndex = _live.History.Count > 1 ? 1 : 0;
        HistoryPreview.Screen = _live.PreviewScreen;
    }

    void OnHistorySelected(object sender, SelectionChangedEventArgs e)
    {
        var entry = HistoryList.SelectedItem as HistoryEntry;
        HistoryPreview.Snapshot = entry?.After;
        HistoryRestore.IsEnabled = entry is not null && HistoryList.SelectedIndex > 0;
        HistoryUndoMacro.Visibility = entry?.IsMacro == true ? Visibility.Visible : Visibility.Collapsed;
        var changes = entry is null ? [] : entry.After.ChangesFrom(_live.Snapshot(), _live.Layers);
        HistoryChanges.Text = entry is null ? "" : HistoryList.SelectedIndex == 0 ? "This is what the screens show now." : changes.Count == 0 ? "Same as now." : "Going back changes:\n" + string.Join("\n", changes);
    }

    void OnHistoryRestore(object sender, RoutedEventArgs e)
    {
        if (HistoryList.SelectedItem is not HistoryEntry entry) return;
        _live.Restore(entry);
        HistoryFlyout.Hide();
        _live.Announce($"Back to {entry.TimeText}");
    }

    void OnHistoryUndoMacro(object sender, RoutedEventArgs e)
    {
        if (HistoryList.SelectedItem is not HistoryEntry entry) return;
        _live.UndoMacro(entry);
        HistoryFlyout.Hide();
        _live.Announce($"Undid {entry.Summary}");
    }

    void UpdateClearBar()
    {
        var res = Application.Current.Resources;
        foreach (var t in _slots)
        {
            var l = t.Layer;
            t.Button.IsChecked = l.IsOn;
            // Most services have nothing for the stage only, so its button comes with the first item that has. It is the last one, so no other button moves.
            if (l.Kind == LayerKind.Stage) t.Root.Visibility = Ui.Vis(l.IsOn || l.IsLocked || _live.Items.Any(i => i.OtherLayer == l));
            t.Sibling.Text = SiblingNumber(l);
            bool hidden = l.IsOn && _live.PreviewScreen.Hides.Contains(l.Key);
            // One status corner: a held cue (the operator can act on it) outranks a plain lock, since a held cue implies one.
            if (l.Held is not null) { t.Status.Style = (Style)res["AttentionIconInfoBadgeStyle"]; t.Status.IconSource = new FontIconSource { Glyph = "\uE768" }; }
            else if (l.IsLocked) { t.Status.Style = (Style)res["InformationalIconInfoBadgeStyle"]; t.Status.IconSource = new FontIconSource { Glyph = "\uE72E" }; }
            t.Status.Visibility = l.Held is not null || l.IsLocked ? Visibility.Visible : Visibility.Collapsed;
            t.Hidden.Visibility = hidden ? Visibility.Visible : Visibility.Collapsed;
            var n = t.Sibling.Text;
            var tip = l.ToolTip.Replace(l.Name, n.Length > 0 && !l.Name.EndsWith(n) ? $"{l.Name} ({n})" : l.Name)
                + (hidden ? $"\nHidden on {_live.PreviewScreen.Name} by its look" : "")
                + (!l.IsOn && l.Held is not null ? "\nClick to play the held cue" : "");
            ToolTipService.SetToolTip(t.Button, tip);
            AutomationProperties.SetName(t.Button, tip.Replace('\n', ' '));
        }
        ClearAllButton.IsEnabled = _live.Layers.Any(l => l.IsOn && !l.IsLocked) || _live.Macros.Any(m => m.IsRunning);
        // A group button works only when it would clear something; its tooltip names what it clears.
        foreach (var b in GroupFlow.Children.OfType<Button>())
        {
            if (b.Tag is not ClearGroup g) continue;
            var members = _live.Layers.Where(l => g.Keys.Contains(l.Key)).ToList();
            var clears = members.Where(l => l.IsOn && !l.IsLocked).ToList();
            b.IsEnabled = clears.Count > 0;
            var tip = $"Clear {g.Name}\n{(members.Count == 0 ? "No layers yet. Edit it in its menu." : string.Join(", ", members.Select(l => l.Name)))}";
            ToolTipService.SetToolTip(b, tip);
            AutomationProperties.SetName(b, $"Clear {g.Name}: {(clears.Count == 0 ? "nothing live" : string.Join(", ", clears.Select(l => l.Name)))}");
        }
        int live = _live.Layers.Count(l => l.IsOn);
        AutomationProperties.SetName(ClearAllButton, live > 0 ? $"Clear all, {live} {(live == 1 ? "layer" : "layers")} live" : "Clear all, nothing live");
        UndoClearButton.IsEnabled = _live.CanUndo;
    }

    void OnClearAll(object sender, RoutedEventArgs e) => _live.ClearAll();

    static MenuFlyoutItem MenuCommand(string text, string? glyph, bool enabled, Action act)
    {
        var item = new MenuFlyoutItem { Text = text, IsEnabled = enabled };
        if (glyph is not null) item.Icon = new FontIcon { Glyph = glyph };
        item.Click += (_, _) => act();
        return item;
    }

    // ---- Screen in the preview ----
    bool _syncingScreens;

    /// <summary>Keeps the dropdown's rows and pick in step with the screens, their on and off state, and the preview.</summary>
    void UpdateScreens()
    {
        var choices = _live.Screens.Select(s => new ScreenChoice(s, _live.OffReason(s) is null ? "" : "Off")).ToList();
        _syncingScreens = true;
        if (ScreenBox.ItemsSource is not List<ScreenChoice> shown || !shown.SequenceEqual(choices)) ScreenBox.ItemsSource = choices;
        ScreenBox.SelectedItem = ((List<ScreenChoice>)ScreenBox.ItemsSource).FirstOrDefault(c => c.Screen == _live.PreviewScreen);
        _syncingScreens = false;
    }

    void OnScreenPicked(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncingScreens && ScreenBox.SelectedItem is ScreenChoice c) _live.PreviewScreen = c.Screen;
    }

    // ---- Show controls ----
    void OnScTabChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (PanelMacros is null || ScScroll is null) return;
        var tag = (string)sender.SelectedItem.Tag;
        ScName.Text = (string)ToolTipService.GetToolTip(sender.SelectedItem);
        PanelAudio.Visibility = Vis(tag == "audio");
        PanelMessages.Visibility = Vis(tag == "messages");
        PanelTimers.Visibility = Vis(tag == "timers");
        PropsPane.Visibility = Vis(tag == "props");
        PanelStage.Visibility = Vis(tag == "stage");
        PanelMacros.Visibility = Vis(tag == "macros");
        ScScroll.Visibility = Vis(tag is not ("props" or "macros"));
    }

    // ---- Stage panel ----
    string? _stageKeys;

    /// <summary>One layout picker per stage screen, and a warning while the Stage group is off.</summary>
    void UpdateStagePanel()
    {
        StageOffBar.IsOpen = !_live.StageOn;
        UpdateStageMessage();
        var screens = _live.ScreensIn(ScreenGroup.Stage).ToList();
        var keys = string.Join(",", screens.Select(x => x.Key + x.IsEnabled + x.Look));
        if (keys == _stageKeys) return;
        _stageKeys = keys;
        StageScreensPanel.Children.Clear();
        foreach (var sc in screens) StageScreensPanel.Children.Add(StagePicker(sc));
    }

    /// <summary>
    /// A screen's picker: its current layout as a thumbnail, the screen name and the layout name. The menu lists the
    /// layouts (one click changes the screen) and opens the layout editor.
    /// </summary>
    DropDownButton StagePicker(Screen sc)
    {
        var res = Application.Current.Resources;
        var thumb = new Border
        {
            Width = 80, Height = 45, CornerRadius = (CornerRadius)res["ThumbCornerRadius"],
            Child = new Controls.ItemImage { Item = StageLayout.All.FirstOrDefault(l => l.Name == sc.Look) },
        };
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = sc.Name, Style = (Style)res["BodyStrongTextBlockStyle"], TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock { Text = sc.IsEnabled ? sc.Look : "Off", Style = (Style)res["SecondaryCaptionTextStyle"], TextTrimming = TextTrimming.CharacterEllipsis });
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(thumb);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);

        var menu = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedLeft };
        foreach (var l in StageLayout.All)
        {
            var item = new RadioMenuFlyoutItem { Text = l.Name, GroupName = "Stage" + sc.Key, IsChecked = l.Name == sc.Look };
            item.Click += (_, _) => { _live.UseLook(sc, l.Name); UpdateStagePanel(); };
            menu.Items.Add(item);
        }
        menu.Items.Add(new MenuFlyoutSeparator());
        var edit = new MenuFlyoutItem { Text = "Edit layouts…", Icon = new FontIcon { Glyph = "\uE70F" } };
        edit.Click += (_, _) =>
        {
            EditPage.OpenLayout(sc.Look);
        };
        menu.Items.Add(edit);

        var button = new DropDownButton
        {
            Content = row, Flyout = menu, IsEnabled = sc.IsEnabled, Padding = new Thickness(6, 6, 10, 6),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetName(button, $"{sc.Name}: {(sc.IsEnabled ? sc.Look : "off")}");
        AutomationProperties.SetAutomationId(button, "StagePick_" + sc.Key);
        return button;
    }

    void OnStageOn(object sender, RoutedEventArgs e) => _live.SetGroupPower(ScreenGroup.Stage, true);

    string? _shownStageMessage;

    /// <summary>
    /// Follows the engine's stage message. A macro or an undo can put up a new message, so the box takes it, but not
    /// while the operator types: a draft is never overwritten. Hide empties the stage, not the box.
    /// </summary>
    void UpdateStageMessage()
    {
        var current = _live.StageMessage;
        if (current != _shownStageMessage)
        {
            if (current.Length > 0 && (StageMessageBox.FocusState == FocusState.Unfocused || _shownStageMessage is null)) StageMessageBox.Text = current;
            _shownStageMessage = current;
        }
        PaintStageButtons();
    }

    void OnStageTyping(object sender, TextChangedEventArgs e) => PaintStageButtons();

    /// <summary>Show when nothing is up, Update when the box differs from what is up, Hide when they match.</summary>
    void PaintStageButtons()
    {
        var current = _live.StageMessage;
        var draft = StageMessageBox.Text.Trim();
        var label = current.Length == 0 ? "Show" : draft != current && draft.Length > 0 ? "Update" : "Hide";
        StageShowButton.Content = label;
        StageShowButton.Style = (Style)Application.Current.Resources[label == "Hide" ? "DefaultButtonStyle" : "AccentButtonStyle"];
        StageShowButton.IsEnabled = label == "Hide" || draft.Length > 0;
        AutomationProperties.SetName(StageShowButton, $"{label} the stage message");
        StageClearButton.IsEnabled = current.Length > 0 || draft.Length > 0;
    }

    void OnStageShow(object sender, RoutedEventArgs e)
    {
        if (Controls.Ui.IsTwice(StageShowButton)) return;
        bool hide = (string)StageShowButton.Content == "Hide";
        _live.SetStageMessage(hide ? "" : StageMessageBox.Text);
        PaintStageButtons();
    }

    void OnStageClear(object sender, RoutedEventArgs e)
    {
        _live.SetStageMessage("");
        StageMessageBox.Text = "";
        PaintStageButtons();
    }

    static Visibility Vis(bool b) => b ? Visibility.Visible : Visibility.Collapsed;
}


static class UiExt
{
    public static T WithTip<T>(this T e, string tip) where T : UIElement
    {
        ToolTipService.SetToolTip(e, tip);
        AutomationProperties.SetName(e, tip);
        return e;
    }
}

static class Tabs
{
    /// <summary>Shows the panel at the selected item's index and hides the others.</summary>
    public static void Wire(SelectorBar bar, params UIElement[] panels)
    {
        void Apply()
        {
            int i = bar.SelectedItem is null ? 0 : bar.Items.IndexOf(bar.SelectedItem);
            for (int k = 0; k < panels.Length; k++) panels[k].Visibility = k == i ? Visibility.Visible : Visibility.Collapsed;
        }
        bar.SelectionChanged += (_, _) => Apply();
        Apply();
    }
}
