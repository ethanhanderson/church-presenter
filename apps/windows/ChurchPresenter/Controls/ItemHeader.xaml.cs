using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Controls;

/// <summary>One group in the play order, or the button that adds one.</summary>
/// <param name="Start">The place of its first slide in the show.</param>
/// <param name="At">Its place in the arrangement; -1 for an item that has none.</param>
public sealed class PlayPart(string name, Color color, int start, int count, int at) : Observable
{
    public string Name { get; } = name;
    public Color Color { get; } = color;
    public int Start { get; } = start;
    public int Count { get; } = count;
    public int At { get; } = at;
    public bool IsAdd => Count == 0;
    public bool IsLive { get; set => Set(ref field, value); }
    public string LiveText(bool live) => live ? "On screen now" : "";
}

/// <summary>What a menu of the header is for. The Show page fills it, because its other menus have the same commands.</summary>
public enum HeaderMenu { Item, Layer, TextSize, Arrangement, Version }

/// <summary>
/// The header of one service item over its slides. It says what is not usual about the item, how long it has until the next slide, and
/// the order in which it plays. Ensures: it follows the item and the live state while it is loaded.
/// </summary>
public sealed partial class ItemHeader : UserControl
{
    public static readonly DependencyProperty GroupProperty = DependencyProperty.Register(nameof(Group), typeof(object), typeof(ItemHeader), new PropertyMetadata(null, (d, _) => ((ItemHeader)d).Follow()));

    /// <summary>The <see cref="RunGroup"/>. XAML would need a public setter for each property of its cards if this property had that type.</summary>
    public object? Group { get => GetValue(GroupProperty); set => SetValue(GroupProperty, value); }
    internal ServiceItem? Item => (Group as RunGroup)?.Item;

    /// <summary>A menu opens: fill it with the commands of this kind. The element is where a picker of the menu can open.</summary>
    public event Action<ItemHeader, HeaderMenu, MenuFlyout, FrameworkElement>? MenuOpening;

    /// <summary>The operator chose a group in the play order: bring the slide at this place of the show into view.</summary>
    public event Action<int>? PlaceChosen;

    static readonly LiveState Live = LiveState.Current;
    /// <summary>The presentations whose play order is open. It stays so for the other services of the session.</summary>
    static readonly HashSet<Guid> Opened = [];

    ServiceItem? _item;
    List<PlayPart> _parts = [];

    public ItemHeader()
    {
        InitializeComponent();
        TransitionIcon.Glyph = Pages.Edit.Glyphs.Transition;
        Loaded += (_, _) => Follow();
        Unloaded += (_, _) => Follow();
    }

    /// <summary>The list uses one header for one item after the other, and its events can come in the other order, so only its state now counts.</summary>
    void Follow()
    {
        var item = IsLoaded ? Item : null;
        if (item != _item)
        {
            if (_item is not null) _item.PropertyChanged -= OnItemChanged;
            if (item is not null) item.PropertyChanged += OnItemChanged;
            if ((_item is null) != (item is null))
            {
                Live.OutputChanged -= ShowLive;
                Live.Ticked -= ShowTiming;
                if (item is not null) { Live.OutputChanged += ShowLive; Live.Ticked += ShowTiming; }
            }
            _item = item;
        }
        if (Item is not null) ShowFacts();
    }

    void OnItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => ShowFacts();

    void ShowFacts()
    {
        if (Group is not RunGroup group) return;
        var item = group.Item;
        TitleRun.Text = item.Title;
        SummaryRun.Text = group.Summary;
        void Fact(Button button, TextBlock text, string value, string name)
        {
            button.Visibility = Ui.Has(value);
            text.Text = value;
            AutomationProperties.SetName(button, $"{name}: {value}");
        }
        Fact(LayerFact, LayerText, item.OtherLayer?.Name ?? "", "Layer");
        LayerIcon.Glyph = item.PlaceGlyph;
        Fact(ThemeFact, ThemeText, item.HasWords && item.Theme.Length > 0 ? ThemeCatalog.TextOf(item.Theme) : "", "Theme");
        Fact(SizeFact, SizeText, item.HasWords && Math.Abs(item.TextScale - 1) > 0.005 ? $"{item.TextScale * 100:0}%" : "", "Text size");
        Fact(TransitionFact, TransitionText, item.Transition?.Text ?? "", "Transition");
        VersionText.Text = SongVersions.LabelOf(item);
        VersionButton.Visibility = Ui.Has(VersionText.Text);
        AutomationProperties.SetName(VersionButton, $"Version: {VersionText.Text}, {item.Title}");
        ArrangementButton.Visibility = Ui.Vis(item.IsSong);
        ArrangementButton.Content = item.Arrangement;
        AutomationProperties.SetName(ArrangementButton, $"Arrangement: {item.Arrangement}, {item.Title}");
        AutomationProperties.SetName(MoreButton, $"More options, {item.Title}");
        AutomationProperties.SetName(OrderToggle, $"Play order, {item.Title}");
        ShowTiming();
        ShowOrder();
    }

    void ShowLive()
    {
        ShowTiming();
        foreach (var part in _parts) part.IsLive = Enumerable.Range(part.Start, part.Count).Any(Live.IsLiveAt);
    }

    void ShowTiming()
    {
        if (Item is not { } item) return;
        int all = item.HasWords ? LiveState.SecondsOf(item) : 0;
        TimingFact.Visibility = Ui.Vis(all > 0);
        var left = all > 0 ? Live.SecondsLeft(item) : null;
        bool held = left is not null && Live.IsHeld(item);
        HoldButton.Visibility = Ui.Vis(left is not null);
        if (all == 0) return;
        TimingText.Text = left is { } n ? held ? $"Paused at {n} s" : $"Next in {n} s" : TimeText(all);
        LoopIcon.Visibility = Ui.Vis(item.Loops);
        var tip = $"The slides go on by themselves: {TimeText(all)} in all{(item.Loops ? ", then again" : "")}";
        if (AutomationProperties.GetName(TimingFact) != tip)
        {
            AutomationProperties.SetName(TimingFact, tip);
            ToolTipService.SetToolTip(TimingFact, tip);
        }
        if (left is null) return;
        HoldIcon.Glyph = held ? "\uE768" : "\uE769";
        var hold = held ? "Go on" : "Pause";
        if (AutomationProperties.GetName(HoldButton) == hold) return;
        AutomationProperties.SetName(HoldButton, hold);
        ToolTipService.SetToolTip(HoldButton, hold);
    }

    /// <summary>"0:40", or "1:02:00" from an hour on.</summary>
    internal static string TimeText(int seconds) => TimeSpan.FromSeconds(seconds) is { TotalHours: >= 1 } t ? $"{(int)t.TotalHours}:{t:mm\\:ss}" : $"{seconds / 60}:{seconds % 60:00}";

    // ---- Play order ----

    void ShowOrder()
    {
        if (Item is not { } item) return;
        var parts = item.HasWords ? Parts(item) : [];
        bool can = parts.Count > 1, open = can && Opened.Contains(item.Id);
        OrderToggle.Visibility = Ui.Vis(can);
        OrderToggle.IsChecked = open;
        Order.Visibility = Ui.Vis(open);
        if (!open) { _parts = []; Order.ItemsSource = null; return; }
        // An edit of the title or the theme must not take the focus from a chip.
        if (Order.ItemsSource is not null && _parts.Select(Key).SequenceEqual(parts.Select(Key))) { ShowLive(); return; }
        _parts = parts;
        ShowLive();
        Order.ItemsSource = item.IsSong ? parts.Append(new PlayPart("Add a group", default, 0, 0, parts.Count)).ToList() : parts;

        static (string, Color, int, int) Key(PlayPart p) => (p.Name, p.Color, p.Start, p.Count);
    }

    /// <summary>The groups as the show plays them. A song leaves out a group of its arrangement that has no slides, so its place there is counted apart.</summary>
    static List<PlayPart> Parts(ServiceItem item)
    {
        var order = item.IsSong ? SongEdit.PlayingArrangement(item).Order.ToList() : [];
        var parts = new List<PlayPart>();
        int start = Live.Slides.FindIndex(s => s.Item == item), at = -1;
        for (int i = start; i >= 0 && i < Live.Slides.Count && Live.Slides[i].Item == item;)
        {
            var first = Live.Slides[i];
            int end = i + 1;
            while (end < Live.Slides.Count && Live.Slides[end].Item == item && !Live.StartsGroup(end)) end++;
            if (item.IsSong) at = order.IndexOf(first.Group, at + 1);
            parts.Add(new(first.Group, first.GroupColor, i, end - i, at));
            i = end;
        }
        return parts;
    }

    void OnOrderToggle(object sender, RoutedEventArgs e)
    {
        if (Item is not { } item) return;
        if (!Opened.Remove(item.Id)) Opened.Add(item.Id);
        ShowOrder();
    }

    void OnPart(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: PlayPart part } button || Item is not { } item) return;
        if (!part.IsAdd) { PlaceChosen?.Invoke(part.Start); return; }
        var menu = new MenuFlyout();
        foreach (var group in SongEdit.Groups(item)) menu.Items.Add(BinMenu.Command(group, "", true, () => EditOrder(item, "Add group", order => order.Add(group))));
        menu.ShowAt(button);
    }

    /// <summary>The order of a song changes here, in the arrangement that the service plays.</summary>
    void OnPartMenu(UIElement sender, ContextRequestedEventArgs e)
    {
        if (sender is not Button { DataContext: PlayPart part } button || Item is not { } item) return;
        e.Handled = true;
        if (part.IsAdd) return;
        var menu = new MenuFlyout();
        menu.Items.Add(BinMenu.Command("Show", "\uE768", true, () => Live.TakeSlide(part.Start)));
        if (item.IsSong && part.At >= 0)
        {
            int at = part.At, last = SongEdit.PlayingArrangement(item).Order.Count - 1;
            void Move(int to) => EditOrder(item, "Move group", order => { var g = order[at]; order.RemoveAt(at); order.Insert(to, g); });
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(BinMenu.Command("Move earlier", "\uE72B", at > 0, () => Move(at - 1)));
            menu.Items.Add(BinMenu.Command("Move later", "\uE72A", at < last, () => Move(at + 1)));
            menu.Items.Add(BinMenu.Command("Play again after this", "\uE8C8", true, () => EditOrder(item, "Add group", order => order.Insert(at + 1, order[at]))));
            menu.Items.Add(BinMenu.Command("Remove from the order", "\uE74D", last > 0, () => EditOrder(item, "Remove group", order => order.RemoveAt(at))));
        }
        if (e.TryGetPosition(button, out Point point)) menu.ShowAt(button, new FlyoutShowOptions { Position = point }); else menu.ShowAt(button);
    }

    static void EditOrder(ServiceItem item, string name, Action<List<string>> change)
    {
        var arrangement = SongEdit.PlayingArrangement(item);
        var before = arrangement.Order.ToList();
        var after = before.ToList();
        change(after);
        void Set(List<string> order)
        {
            arrangement.Order.Clear();
            foreach (var group in order) arrangement.Order.Add(group);
            Pages.Edit.EditSession.SlidesEdited(item);
        }
        UndoStack.Edit.Do(name, () => Set(after), () => Set(before));
    }

    // ---- Commands ----

    void OnMenuOpening(object? sender, object e)
    {
        if (sender is not MenuFlyout menu) return;
        var (kind, at) = menu == LayerMenu ? (HeaderMenu.Layer, (FrameworkElement)LayerFact) : menu == SizeMenu ? (HeaderMenu.TextSize, SizeFact)
            : menu == ArrangementMenu ? (HeaderMenu.Arrangement, ArrangementButton) : menu == VersionMenu ? (HeaderMenu.Version, VersionButton) : (HeaderMenu.Item, MoreButton);
        menu.Items.Clear();
        MenuOpening?.Invoke(this, kind, menu, at);
    }

    void OnTheme(object sender, RoutedEventArgs e) { if (Item is { } item) ThemePicker.Open(ThemeFact, item, FlyoutPlacementMode.Bottom); }
    void OnTransition(object sender, RoutedEventArgs e) { if (Item is { } item) TransitionPicker.Open(TransitionFact, TransitionPlace.Of(item), side: FlyoutPlacementMode.Bottom); }
    void OnTiming(object sender, RoutedEventArgs e) { if (Item is { } item) TimingPicker.Open(TimingFact, item); }
    void OnHold(object sender, RoutedEventArgs e) { if (Item is { } item) Live.Hold(item, !Live.IsHeld(item)); }
}

/// <summary>
/// The row of a header: the title, the facts and the commands. The facts are beside the commands while the title has room, and go to a
/// row of their own in a narrow window. Requires: exactly three children.
/// </summary>
public sealed partial class HeaderRow : Panel
{
    const double Gap = 12, RowGap = 2;
    bool _below;

    protected override Size MeasureOverride(Size available)
    {
        var endless = new Size(double.PositiveInfinity, double.PositiveInfinity);
        foreach (var c in Children) c.Measure(endless);
        var (title, facts, commands) = (Children[0], Children[1], Children[2]);
        double width = double.IsInfinity(available.Width) ? title.DesiredSize.Width + facts.DesiredSize.Width + commands.DesiredSize.Width + 2 * Gap : available.Width;
        _below = facts.DesiredSize.Width > 0 && title.DesiredSize.Width + facts.DesiredSize.Width + commands.DesiredSize.Width + 2 * Gap > width;
        title.Measure(new(Math.Max(0, width - commands.DesiredSize.Width - Gap - (_below ? 0 : facts.DesiredSize.Width)), double.PositiveInfinity));
        double top = Math.Max(title.DesiredSize.Height, commands.DesiredSize.Height);
        return new(width, _below ? top + RowGap + facts.DesiredSize.Height : Math.Max(top, facts.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (title, facts, commands) = (Children[0], Children[1], Children[2]);
        double top = _below ? final.Height - RowGap - facts.DesiredSize.Height : final.Height, right = final.Width - commands.DesiredSize.Width;
        commands.Arrange(new(Math.Max(0, right), 0, commands.DesiredSize.Width, top));
        // The icon of the first fact lines up with the title.
        facts.Arrange(_below ? new(-8, top + RowGap, facts.DesiredSize.Width, facts.DesiredSize.Height) : new(Math.Max(0, right - facts.DesiredSize.Width), 0, facts.DesiredSize.Width, top));
        title.Arrange(new(0, 0, title.DesiredSize.Width, top));
        return final;
    }
}
