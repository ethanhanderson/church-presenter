using ChurchPresenter.Data;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System.Collections.ObjectModel;
using Windows.System;

namespace ChurchPresenter.Pages.Edit;

/// <summary>One group in an arrangement's order, drawn as a chip. A group can play more than once, so the place is part of its name.</summary>
public sealed class ChipItem
{
    public string Name { get; init; } = "";
    public int Index { get; init; }
    public Brush Fill { get; init; } = null!;
    /// <summary>True when the song no longer has this group, for example after a reflow renamed it.</summary>
    public bool Missing { get; init; }
    public Visibility MissingVisibility => Missing ? Visibility.Visible : Visibility.Collapsed;
    public string Label => Missing ? $"{Name}, position {Index + 1}, not in the song" : $"{Name}, position {Index + 1}";
    public string RemoveName => $"Remove {Name}, position {Index + 1}";
    public string Tip => Missing ? "This group is not in the song, so it plays nothing" : Name;
    // A list row reads ToString() for UI Automation; the label is the useful name.
    public override string ToString() => Label;
}

/// <summary>
/// The Reflow editor. Left: one card per slide, grouped under its group label in slide order, each with its words in a text box,
/// as ProPresenter's Reflow lists them. Right: a compact arrangement strip (which arrangement, whether the show plays it, and its
/// group order as chips) over the slides that arrangement plays.
/// Requires: the Edit page calls Activated each time it shows this editor.
/// </summary>
public sealed partial class ReflowEditor : UserControl, IEditorView
{
    const int MaxChars = 40, MaxLines = 4;

    readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _timer;
    readonly ObservableCollection<ChipItem> _chips = [];
    ServiceItem? _item;
    /// <summary>The slide boxes in slide order; box i edits slide i.</summary>
    readonly List<TextBox> _boxes = [];
    /// <summary>The group of each box's run, or null when the box continues the run above it.</summary>
    readonly List<string?> _runStarts = [];
    /// <summary>The cards in the grid, rebuilt from the selected arrangement.</summary>
    List<SlideItem> _cards = [];
    /// <summary>The last slide box that had focus, so the header's "Insert slide break" knows where the caret is.</summary>
    TextBox? _lastBox;
    /// <summary>The slide whose words have focus; its cards in the grid are marked.</summary>
    Slide? _focusedSlide;
    double _fontSize = 16;
    /// <summary>True while this editor changes the slides itself, so the boxes keep focus and caret.</summary>
    bool _applying;
    /// <summary>True while code sets controls, so their events do nothing.</summary>
    bool _syncing;
    bool _attached;
    SongArrangement? _wantSelect;
    int _wantChip = -1;

    public ReflowEditor()
    {
        InitializeComponent();
        Switch.Current = PresentationView.Reflow;
        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(400);
        _timer.IsRepeating = false;
        _timer.Tick += (_, _) => { _timer.Stop(); ApplyTyped(); };
        ArrOrder.ItemsSource = _chips;
        Loaded += (_, _) => Activated();
        Unloaded += (_, _) => Detach();
    }

    public void Activated()
    {
        // Each editor has its own switch; it keeps the last choice while hidden, so set it again.
        Switch.Current = PresentationView.Reflow;
        Attach();
        LoadItem();
    }

    // ===== Hooks =====

    void Attach()
    {
        if (_attached) return;
        _attached = true;
        EditSession.CurrentItemChanged += OnSessionItemChanged;
        UndoStack.Edit.Changed += OnHistoryChanged;
    }

    void Detach()
    {
        FlushPending();
        _timer.Stop();
        if (!_attached) return;
        _attached = false;
        EditSession.CurrentItemChanged -= OnSessionItemChanged;
        UndoStack.Edit.Changed -= OnHistoryChanged;
        HookItem(null);
    }

    void HookItem(ServiceItem? next)
    {
        if (_item is { } old)
        {
            old.SlidesChanged -= OnSlidesChanged;
            old.PropertyChanged -= OnItemPropertyChanged;
        }
        _item = next;
        if (next is null) return;
        next.SlidesChanged += OnSlidesChanged;
        next.PropertyChanged += OnItemPropertyChanged;
    }

    void OnSessionItemChanged()
    {
        if (!ReferenceEquals(_item, EditSession.CurrentItem)) LoadItem();
    }

    void OnHistoryChanged()
    {
        RefreshHistory();
        RefreshArrangements();
    }

    void OnItemPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ServiceItem.Arrangement)) RefreshUse();
    }

    /// <summary>Slides changed. The order strip and cards always rebuild; the text reloads only when this editor did not cause the change.</summary>
    void OnSlidesChanged()
    {
        RefreshIssues();
        RefreshOrder();
        if (!_applying && !_timer.IsRunning) SyncBoxes();
    }

    // ===== Loading =====

    void LoadItem()
    {
        FlushPending();
        var item = EditSession.CurrentItem;
        HookItem(item);
        SongEdit.EnsureArrangements(item);
        ArrStrip.Visibility = item.IsSong ? Visibility.Visible : Visibility.Collapsed;
        ArrangementBox.ItemsSource = item.Arrangements;
        _focusedSlide = null;
        RebuildBoxes(focus: -1);
        RefreshIssues();
        RefreshHistory();
        _wantSelect = null;
        RefreshArrangements();
    }

    // ===== Slide cards (left) =====

    /// <summary>True when the boxes already stand for the item's slides: one box per slide and the same group runs.</summary>
    bool BoxesMatch()
    {
        if (_item is null || _boxes.Count != _item.Slides.Count) return false;
        for (int i = 0; i < _boxes.Count; i++)
            if (_runStarts[i] != RunStart(_item, i)) return false;
        return true;
    }

    static string? RunStart(ServiceItem item, int i) => i == 0 || item.Slides[i - 1].Group != item.Slides[i].Group ? item.Slides[i].Group : null;

    /// <summary>Puts changed words into the boxes in place, so focus and caret stay; rebuilds when slides or groups changed.</summary>
    void SyncBoxes()
    {
        if (_item is null) return;
        if (!BoxesMatch()) { RebuildBoxes(focus: FocusedIndex()); return; }
        _syncing = true;
        for (int i = 0; i < _boxes.Count; i++)
        {
            var text = _item.Slides[i].Text;
            if (Normalize(_boxes[i].Text) != text) _boxes[i].Text = text;
        }
        _syncing = false;
    }

    int FocusedIndex() => _boxes.FindIndex(b => b.FocusState != FocusState.Unfocused);

    static Style S(string key) => (Style)Application.Current.Resources[key];

    /// <summary>
    /// Builds one section per run of a group: a bar in the group color, the group name and a card for each slide.
    /// Ensures: _boxes[i] edits _item.Slides[i]; the box at focus (if any) gets focus with the caret at caretAt.
    /// </summary>
    void RebuildBoxes(int focus, int caretAt = 0)
    {
        _boxes.Clear();
        _runStarts.Clear();
        SlideBoxes.Children.Clear();
        _lastBox = null;
        if (_item is not { } item) return;
        StackPanel? run = null;
        for (int i = 0; i < item.Slides.Count; i++)
        {
            var slide = item.Slides[i];
            var start = RunStart(item, i);
            if (start is not null || run is null)
            {
                // The heading that the Show page's "Slides by group" view uses: a dot in the card color, then the name.
                run = new StackPanel { Style = S("ReflowGroupStyle") };
                var heading = new StackPanel { Style = S("ReflowGroupHeadingStyle") };
                heading.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse { Style = S("ReflowGroupDotStyle"), Fill = new SolidColorBrush(SlideItem.Readable(slide.GroupColor)) });
                heading.Children.Add(new TextBlock { Text = slide.Group, Style = S("ReflowGroupLabelStyle") });
                run.Children.Add(heading);
                AutomationProperties.SetName(run, slide.Group);
                SlideBoxes.Children.Add(run);
            }
            run.Children.Add(MakeCard(i, slide));
            _runStarts.Add(start ?? (i == 0 ? slide.Group : null));
        }
        if (focus >= 0 && focus < _boxes.Count)
        {
            var box = _boxes[focus];
            DispatcherQueue.TryEnqueue(() =>
            {
                box.Focus(FocusState.Programmatic);
                box.SelectionStart = Math.Clamp(caretAt, 0, box.Text.Length);
                box.StartBringIntoView();
            });
        }
    }

    /// <summary>
    /// A slide as a Show page Table row: the number cell in the full card color (with the slide menu under the number),
    /// then the label and the words on the deep shade.
    /// </summary>
    Grid MakeCard(int index, Slide slide)
    {
        var color = SlideItem.Readable(slide.GroupColor);
        var card = new Grid { Style = S("ReflowSlideCardStyle"), Background = new SolidColorBrush(SlideItem.Shade(color)) };
        card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var cell = new Grid { Style = S("ReflowSlideNumberCellStyle"), Background = new SolidColorBrush(color) };
        cell.Children.Add(new TextBlock { Text = (index + 1).ToString(), Style = S("ReflowSlideNumberStyle") });
        var menu = new Button { Style = S("ReflowSlideMenuStyle"), Content = new FontIcon { Glyph = "\uE712", FontSize = 14 } };
        OnColor(menu.Resources, "Button");
        cell.Children.Add(menu);
        card.Children.Add(cell);

        var body = new StackPanel { Style = S("ReflowSlideBodyStyle") };
        Grid.SetColumn(body, 1);
        string labelText = slide.IsEnabled ? slide.SlideLabel : JoinLabel(slide.SlideLabel, "disabled");
        if (labelText.Length > 0) body.Children.Add(new TextBlock { Text = labelText, Style = S("ReflowSlideLabelStyle") });
        card.Children.Add(body);
        AutomationProperties.SetAutomationId(menu, $"ReflowSlideMenu{index + 1}");
        AutomationProperties.SetName(menu, $"Slide {index + 1} options");
        ToolTipService.SetToolTip(menu, "Slide options");
        var flyout = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight };
        flyout.Opening += (_, _) => FillSlideMenu(flyout, slide);
        menu.Flyout = flyout;

        // The style sets AcceptsReturn, so it must come before Text: a single-line box drops the line breaks.
        var box = new TextBox { Style = S("ReflowSlideBoxStyle") };
        OnColor(box.Resources, "TextControl");
        box.FontSize = _fontSize;
        box.Text = slide.Text;
        AutomationProperties.SetAutomationId(box, $"ReflowSlide{index + 1}");
        AutomationProperties.SetName(box, $"Slide {index + 1}, {slide.Group}");
        box.TextChanged += OnBoxTextChanged;
        box.PreviewKeyDown += OnBoxKeyDown;
        box.GotFocus += (_, _) => { _lastBox = box; MarkCards(SlideOfBox(box)); };
        box.LostFocus += (_, _) => FlushPending();
        body.Children.Add(box);
        _boxes.Add(box);
        return card;
    }

    static readonly SolidColorBrush White = new(Microsoft.UI.Colors.White);
    static readonly SolidColorBrush Clear = new(Microsoft.UI.Colors.Transparent);
    static readonly SolidColorBrush Hover = new(Windows.UI.Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush Press = new(Windows.UI.Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush Hint = new(Windows.UI.Color.FromArgb(0xB3, 0xFF, 0xFF, 0xFF));

    /// <summary>
    /// White text and see-through fills for a control that sits on a group color, like the Show page's Table text.
    /// Only the rest, hover and press states change: a focused text box keeps the theme's field colors, so the box being
    /// edited reads as a normal field. Requires: called before the control applies its template.
    /// </summary>
    static void OnColor(ResourceDictionary r, string prefix)
    {
        foreach (var state in new[] { "", "PointerOver", "Pressed" })
        {
            r[$"{prefix}Foreground{state}"] = White;
            r[$"{prefix}Background{state}"] = state switch { "PointerOver" => Hover, "Pressed" => Press, _ => Clear };
            r[$"{prefix}BorderBrush{state}"] = state == "PointerOver" ? Hover : Clear;
        }
        if (prefix == "TextControl") r["TextControlPlaceholderForeground"] = Hint;
    }

    static string JoinLabel(string a, string b) => a.Length == 0 ? b : $"{a} · {b}";

    Slide? SlideOfBox(TextBox box)
    {
        int i = _boxes.IndexOf(box);
        return _item is { } item && i >= 0 && i < item.Slides.Count ? item.Slides[i] : null;
    }

    /// <summary>The slide menu: the edits that change slides, with the group list built when it opens.</summary>
    void FillSlideMenu(MenuFlyout menu, Slide slide)
    {
        menu.Items.Clear();
        if (_item is not { } item) return;
        int index = item.Slides.IndexOf(slide);
        if (index < 0) return;
        var box = index < _boxes.Count ? _boxes[index] : null;
        int caret = box?.SelectionStart ?? 0;
        bool canSplit = box is not null && ReferenceEquals(_lastBox, box) && caret > 0 && caret < Normalize(box.Text).Length;

        menu.Items.Add(Item("Insert slide break at the caret", "\uE8C6", "ReflowMenuBreak", canSplit, () => { _lastBox = box; InsertBreak(); }));
        menu.Items.Add(Item("Add slide after", "\uE710", "ReflowMenuAdd", true, () => EditSlides("Add slide", () => item.Slides.IndexOf(SongEdit.InsertAfter(item, slide)))));
        menu.Items.Add(Item("Duplicate slide", "\uE8C8", "ReflowMenuDuplicate", true, () => EditSlides("Duplicate slide", () => item.Slides.IndexOf(SongEdit.Duplicate(item, slide)))));
        menu.Items.Add(Item("Merge with the slide above", "\uE8C4", "ReflowMenuMerge", index > 0, () => EditSlides("Merge slides", () => item.Slides.IndexOf(SongEdit.MergeWithPrevious(item, slide)))));

        var group = new MenuFlyoutSubItem { Text = "Group", Icon = new FontIcon { Glyph = "\uE8EC" } };
        AutomationProperties.SetAutomationId(group, "ReflowMenuGroup");
        foreach (var g in SongEdit.Groups(item))
        {
            var gi = new RadioMenuFlyoutItem { Text = g, GroupName = "ReflowSlideGroup", IsChecked = g == slide.Group };
            AutomationProperties.SetAutomationId(gi, "ReflowMenuGroup_" + g.Replace(" ", ""));
            gi.Click += (_, _) => { if (g != slide.Group) EditSlides("Change group", () => { SongEdit.SetGroup(item, slide, g); return item.Slides.IndexOf(slide); }); };
            group.Items.Add(gi);
        }
        menu.Items.Add(group);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item("Delete slide", "\uE74D", "ReflowMenuDelete", item.Slides.Count > 1, () => EditSlides("Delete slide", () =>
        {
            SongEdit.Remove(item, slide);
            return Math.Min(index, item.Slides.Count - 1);
        })));
    }

    static MenuFlyoutItem Item(string text, string glyph, string id, bool enabled, Action click)
    {
        var mi = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph }, IsEnabled = enabled };
        AutomationProperties.SetAutomationId(mi, id);
        mi.Click += (_, _) => click();
        return mi;
    }

    /// <summary>Runs a slide edit from the menu as one undo step, then rebuilds the cards with focus on the slide it returns.</summary>
    void EditSlides(string name, Func<int> change)
    {
        FlushPending();
        if (_item is not { } item) return;
        var before = SongEdit.Take(item);
        int focus = -1;
        RunOwn(() => focus = change());
        var after = SongEdit.Take(item);
        UndoStack.Edit.Record(name, () => SongEdit.Restore(item, after), () => SongEdit.Restore(item, before));
        RebuildBoxes(focus);
    }

    void RefreshIssues()
    {
        int n = _item is null ? 0 : SongEdit.TooLong(_item, MaxChars, MaxLines).Count;
        ReflowIssues.IsOpen = n > 0;
        ReflowIssues.Message = n == 1
            ? $"1 slide has a long line or more than {MaxLines} lines"
            : $"{n} slides have long lines or more than {MaxLines} lines";
    }

    // ===== Typing =====

    void OnBoxTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_syncing) return;
        _timer.Stop();
        _timer.Start();
    }

    void FlushPending()
    {
        if (!_timer.IsRunning) return;
        _timer.Stop();
        ApplyTyped();
    }

    static string Normalize(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    /// <summary>
    /// The boxes as Reflow text: each run starts with its "[Group]" line and each box is one slide. A blank line or a
    /// "[Group]" line typed inside a box still splits or regroups, because the whole text goes through ApplyReflow.
    /// </summary>
    string ComposeBoxes()
    {
        var parts = new List<string>();
        for (int i = 0; i < _boxes.Count; i++)
        {
            var words = Normalize(_boxes[i].Text);
            parts.Add(_runStarts[i] is { } group ? $"[{group}]\n{words}" : words);
        }
        return string.Join("\n\n", parts);
    }

    /// <summary>Builds the slides from the boxes and records one undo step for it.</summary>
    void ApplyTyped()
    {
        if (_item is not { } item || _boxes.Count != item.Slides.Count) return;
        int focused = FocusedIndex();
        // An emptied box removes its slide, but only once the operator leaves it, so retyping a slide does not lose the box.
        if (focused >= 0 && Normalize(_boxes[focused].Text).Trim().Length == 0) return;
        bool changed = false;
        for (int i = 0; i < _boxes.Count && !changed; i++) changed = Normalize(_boxes[i].Text) != item.Slides[i].Text;
        if (!changed) return;
        int caret = focused >= 0 ? _boxes[focused].SelectionStart : 0;
        string focusedText = focused >= 0 ? Normalize(_boxes[focused].Text) : "";
        // Emptied boxes above the focused one lose their slides, which moves the focused slide up.
        int removedAbove = focused < 0 ? 0 : _boxes.Take(focused).Count(b => Normalize(b.Text).Trim().Length == 0);
        var before = SongEdit.Take(item);
        RunOwn(() => SongEdit.ApplyReflow(item, ComposeBoxes()));
        var after = SongEdit.Take(item);
        UndoStack.Edit.Record("Typing", () => SongEdit.Restore(item, after), () => SongEdit.Restore(item, before));
        if (BoxesMatch()) { RefreshBoxLabels(); return; }
        // A blank line or a group line split the box: keep the caret on the slide that now holds it.
        int target = focused < 0 ? -1 : focused - removedAbove + focusedText[..Math.Min(caret, focusedText.Length)].Split("\n\n").Length - 1;
        RebuildBoxes(Math.Min(target, item.Slides.Count - 1));
    }

    /// <summary>Box names follow their slide's group after an edit that kept the slides and runs.</summary>
    void RefreshBoxLabels()
    {
        if (_item is null) return;
        for (int i = 0; i < _boxes.Count; i++) AutomationProperties.SetName(_boxes[i], $"Slide {i + 1}, {_item.Slides[i].Group}");
    }

    void RunOwn(Action change)
    {
        _applying = true;
        try { change(); }
        finally { _applying = false; }
    }

    void OnTextSizeChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        _fontSize = e.NewValue;
        foreach (var box in _boxes) box.FontSize = _fontSize;
    }

    void OnCardSizeChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (ReflowSlides.Layout is UniformGridLayout grid) grid.MinItemWidth = e.NewValue;
    }

    // ===== Header commands =====

    void OnInsertBreak(object sender, RoutedEventArgs e) => InsertBreak();

    /// <summary>Splits the slide of the last focused box at its caret, as one undo step, and moves focus to the new slide.</summary>
    void InsertBreak()
    {
        if (_item is not { } item || _lastBox is not { } box) return;
        int index = _boxes.IndexOf(box);
        if (index < 0) return;
        int caret = box.SelectionStart;
        FlushPending();
        if (_boxes.Count != item.Slides.Count || index >= item.Slides.Count) return;
        var slide = item.Slides[index];
        caret = Math.Clamp(caret, 0, slide.Text.Length);
        var before = SongEdit.Take(item);
        RunOwn(() => SongEdit.Split(item, slide, caret));
        var after = SongEdit.Take(item);
        UndoStack.Edit.Record("Insert slide break", () => SongEdit.Restore(item, after), () => SongEdit.Restore(item, before));
        RebuildBoxes(index + 1);
    }

    /// <summary>Ctrl+Enter splits the slide; Up at the start and Down at the end move to the box above or below.</summary>
    void OnBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (sender is not TextBox box) return;
        int index = _boxes.IndexOf(box);
        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (e.Key == VirtualKey.Enter && ctrl)
        {
            e.Handled = true;
            _lastBox = box;
            InsertBreak();
        }
        else if (e.Key == VirtualKey.Up && !ctrl && box.SelectionLength == 0 && box.SelectionStart == 0 && index > 0)
        {
            e.Handled = true;
            var prev = _boxes[index - 1];
            prev.Focus(FocusState.Keyboard);
            prev.SelectionStart = prev.Text.Length;
        }
        else if (e.Key == VirtualKey.Down && !ctrl && box.SelectionLength == 0 && box.SelectionStart == box.Text.Length && index < _boxes.Count - 1)
        {
            e.Handled = true;
            var next = _boxes[index + 1];
            next.Focus(FocusState.Keyboard);
            next.SelectionStart = 0;
        }
    }

    void OnSplitLong(object sender, RoutedEventArgs e)
    {
        FlushPending();
        if (_item is not { } item) return;
        var before = SongEdit.Take(item);
        if (SongEdit.SplitLongLines(item, MaxChars) == 0) return;
        var after = SongEdit.Take(item);
        UndoStack.Edit.Record("Split long lines", () => SongEdit.Restore(item, after), () => SongEdit.Restore(item, before));
    }

    void OnUndo(object sender, RoutedEventArgs e)
    {
        FlushPending();
        UndoStack.Edit.Undo();
    }

    void OnRedo(object sender, RoutedEventArgs e)
    {
        FlushPending();
        UndoStack.Edit.Redo();
    }

    void RefreshHistory()
    {
        var h = UndoStack.Edit;
        EdUndo.IsEnabled = h.CanUndo;
        EdRedo.IsEnabled = h.CanRedo;
        ToolTipService.SetToolTip(EdUndo, h.CanUndo ? $"Undo {h.UndoName} (Ctrl+Z)" : "Undo (Ctrl+Z)");
        ToolTipService.SetToolTip(EdRedo, h.CanRedo ? $"Redo {h.RedoName} (Ctrl+Y)" : "Redo (Ctrl+Y)");
    }

    // ===== Slide grid (right) =====

    /// <summary>The grid shows what the selected arrangement plays, repeats included, so an order change shows at once.</summary>
    void RebuildCards()
    {
        if (_item is not { } item) return;
        double offset = ReflowSlides.ScrollView?.VerticalOffset ?? 0;
        var slides = Selected is { } arr ? SongEdit.SlidesOf(item, arr) : item.Slides;
        _cards = slides.Select(s => new SlideItem { Slide = s, IsSelected = ReferenceEquals(s, _focusedSlide) }).ToList();
        ReflowSlides.ItemsSource = _cards;
        ReflowEmpty.Visibility = _cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (offset <= 0) return;
        // Typing rebuilds the cards often; keep the place the operator was looking at.
        DispatcherQueue.TryEnqueue(() => ReflowSlides.ScrollView?.ScrollTo(0, offset, new ScrollingScrollOptions(ScrollingAnimationMode.Disabled)));
    }

    /// <summary>Marks the cards of the slide being edited and brings the first one into view.</summary>
    void MarkCards(Slide? slide)
    {
        _focusedSlide = slide;
        int first = -1;
        for (int i = 0; i < _cards.Count; i++)
        {
            bool on = slide is not null && ReferenceEquals(_cards[i].Slide, slide);
            _cards[i].IsSelected = on;
            if (on && first < 0) first = i;
        }
        if (first >= 0) ReflowSlides.StartBringItemIntoView(first, new BringIntoViewOptions { AnimationDesired = false });
    }

    /// <summary>Clicking a card puts the caret at the end of that slide's words.</summary>
    void OnCardInvoked(ItemsView sender, ItemsViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is not SlideItem card || _item is not { } item) return;
        int index = item.Slides.IndexOf(card.Slide);
        if (index < 0 || index >= _boxes.Count) return;
        var box = _boxes[index];
        box.Focus(FocusState.Programmatic);
        box.SelectionStart = box.Text.Length;
        box.StartBringIntoView();
    }

    // ===== Arrangements =====

    /// <summary>The arrangement shown; none for an item that is not a song, because the show plays its slides as written.</summary>
    SongArrangement? Selected => _item is not { IsSong: true } ? null : ArrangementBox.SelectedItem as SongArrangement;

    /// <summary>The name of the arrangement the show plays. An item with no choice yet plays its first one.</summary>
    string PlayingName => _item is null ? "" : _item.Arrangement.Length > 0 ? _item.Arrangement : _item.Arrangements.FirstOrDefault()?.Name ?? "";

    void RefreshArrangements()
    {
        if (_item is null) return;
        var target = _wantSelect ?? Selected;
        _wantSelect = null;
        if (target is null || !_item.Arrangements.Contains(target))
            target = _item.Arrangements.FirstOrDefault(a => a.Name == PlayingName) ?? _item.Arrangements.FirstOrDefault();
        _syncing = true;
        ArrangementBox.SelectedItem = target;
        _syncing = false;
        RefreshOrder();
    }

    void OnArrangementChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncing) RefreshOrder();
    }

    void RefreshOrder()
    {
        RebuildChips();
        RebuildAddMenu();
        RebuildUnused();
        RefreshSummary();
        RefreshUse();
        RefreshButtons();
        RebuildCards();
    }

    void RebuildChips()
    {
        // An edit rebuilds the strip more than once (slides change, then history); keep the chip the operator works on.
        if (_wantChip < 0 && ArrOrder.SelectedIndex >= 0) _wantChip = ArrOrder.SelectedIndex;
        _chips.Clear();
        if (_item is not { } item || Selected is not { } arr) return;
        var groups = SongEdit.Groups(item);
        for (int i = 0; i < arr.Order.Count; i++)
        {
            var g = arr.Order[i];
            _chips.Add(new ChipItem { Name = g, Index = i, Fill = new SolidColorBrush(SlideItem.Readable(SongEdit.GroupColor(item, g))), Missing = !groups.Contains(g) });
        }
        if (_wantChip >= 0 && _chips.Count > 0) ArrOrder.SelectedIndex = Math.Min(_wantChip, _chips.Count - 1);
        _wantChip = -1;
    }

    void RebuildAddMenu()
    {
        ArrAddMenu.Items.Clear();
        if (_item is not { } item) return;
        foreach (var g in SongEdit.Groups(item))
        {
            var mi = new MenuFlyoutItem { Text = g, Tag = g };
            AutomationProperties.SetAutomationId(mi, "ArrAdd_" + g.Replace(" ", ""));
            mi.Click += OnAddGroup;
            ArrAddMenu.Items.Add(mi);
        }
    }

    /// <summary>The song's groups that the selected arrangement never plays, each as a one-click "+ name" button.</summary>
    void RebuildUnused()
    {
        ArrUnused.Children.Clear();
        if (_item is not { } item || Selected is not { } arr) return;
        foreach (var g in SongEdit.Groups(item).Where(g => !arr.Order.Contains(g)))
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            content.Children.Add(new FontIcon { Glyph = "\uE710", FontSize = 10 });
            content.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse { Style = S("ReflowGroupDotStyle"), Fill = new SolidColorBrush(SlideItem.Readable(SongEdit.GroupColor(item, g))) });
            content.Children.Add(new TextBlock { Text = g, VerticalAlignment = VerticalAlignment.Center });
            var button = new Button { Style = S("ReflowUnusedGroupStyle"), Content = content, Tag = g };
            AutomationProperties.SetAutomationId(button, "ArrUnused_" + g.Replace(" ", ""));
            AutomationProperties.SetName(button, $"Add {g}, not in this arrangement");
            ToolTipService.SetToolTip(button, $"{g} is not in this arrangement, so its slides do not play. Click to add it.");
            button.Click += OnAddGroup;
            ArrUnused.Children.Add(button);
        }
    }

    void RefreshSummary()
    {
        if (_item is not { } item) { ArrSummary.Text = ""; return; }
        if (Selected is not { } arr) { ArrSummary.Text = item.Slides.Count == 1 ? "Plays 1 slide" : $"Plays {item.Slides.Count} slides"; return; }
        int count = SongEdit.SlidesOf(item, arr).Count;
        var repeats = arr.Order.GroupBy(g => g).Where(g => g.Count() > 1).Select(g => $"{g.Key} ×{g.Count()}");
        string plays = count == 0 ? "Plays every slide in order" : count == 1 ? "Plays 1 slide" : $"Plays {count} slides";
        ArrSummary.Text = string.Join(" · ", new[] { plays }.Concat(repeats));
    }

    /// <summary>Shows a check and accent text when the selected arrangement is the one the show plays.</summary>
    void RefreshUse()
    {
        bool used = Selected is { } arr && arr.Name == PlayingName;
        ArrUseCheck.Visibility = used ? Visibility.Visible : Visibility.Collapsed;
        // A library item is not in the show yet; its chosen arrangement is the one it plays once added.
        bool library = _item is not null && Library.IsOpened(_item);
        ArrUseText.Text = library ? (used ? "Default arrangement" : "Make default") : used ? "Used in the show" : "Use in the show";
        ArrUseText.Style = used ? (Style)Resources["ArrUsedTextStyle"] : null;
        ArrUse.IsEnabled = Selected is not null;
        AutomationProperties.SetName(ArrUse, ArrUseText.Text);
        AutomationProperties.SetHelpText(ArrUse, library
            ? (used ? "This arrangement plays when the item is added to a service" : "Another arrangement plays when the item is added to a service")
            : used ? "This arrangement plays in the show" : "The show plays another arrangement");
    }

    void RefreshButtons()
    {
        int count = _item?.Arrangements.Count ?? 0;
        bool has = Selected is not null;
        int at = ArrOrder.SelectedIndex;
        ArrNew.IsEnabled = _item is not null;
        ArrDuplicate.IsEnabled = has;
        ArrRename.IsEnabled = has;
        ArrDelete.IsEnabled = has && count > 1;
        ArrLeft.IsEnabled = at > 0;
        ArrRight.IsEnabled = at >= 0 && at < _chips.Count - 1;
        ArrAdd.IsEnabled = has && ArrAddMenu.Items.Count > 0;
    }

    void OnChipSelected(object sender, SelectionChangedEventArgs e) => RefreshButtons();

    void OnChipsReordered(UIElement sender, DragItemsCompletedEventArgs args) =>
        EditOrder("Reorder groups", order => { order.Clear(); order.AddRange(_chips.Select(c => c.Name)); });

    void OnArrLeft(object sender, RoutedEventArgs e) => MoveChip(-1);

    void OnArrRight(object sender, RoutedEventArgs e) => MoveChip(1);

    void MoveChip(int delta)
    {
        int at = ArrOrder.SelectedIndex, to = at + delta;
        if (at < 0 || to < 0 || to >= _chips.Count) return;
        _wantChip = to;
        EditOrder("Move group", order => { (order[at], order[to]) = (order[to], order[at]); });
    }

    void OnChipRemove(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: int at }) RemoveChip(at);
    }

    void RemoveChip(int at)
    {
        if (at < 0 || at >= _chips.Count) return;
        _wantChip = Math.Min(at, _chips.Count - 2);
        EditOrder("Remove group", order => order.RemoveAt(at));
    }

    /// <summary>Delete removes the selected chip; Ctrl+Left and Ctrl+Right move it.</summary>
    void OnOrderKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (e.Key is VirtualKey.Delete or VirtualKey.Back) { e.Handled = true; RemoveChip(ArrOrder.SelectedIndex); }
        else if (ctrl && e.Key == VirtualKey.Left) { e.Handled = true; MoveChip(-1); }
        else if (ctrl && e.Key == VirtualKey.Right) { e.Handled = true; MoveChip(1); }
    }

    void OnAddGroup(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string group) return;
        int at = ArrOrder.SelectedIndex;
        int insert = at < 0 ? _chips.Count : at + 1;
        _wantChip = insert;
        EditOrder("Add group", order => order.Insert(insert, group));
    }

    /// <summary>Changes the selected arrangement's order as one undo step that restores the previous order.</summary>
    void EditOrder(string name, Action<List<string>> change)
    {
        if (_item is not { } item || Selected is not { } arr) return;
        var before = arr.Order.ToList();
        var after = before.ToList();
        change(after);
        if (after.SequenceEqual(before)) { _wantChip = -1; RefreshOrder(); return; }
        UndoStack.Edit.Do(name, () => SetOrder(item, arr, after), () => SetOrder(item, arr, before));
    }

    void SetOrder(ServiceItem item, SongArrangement arr, IReadOnlyList<string> order)
    {
        arr.Order.Clear();
        foreach (var g in order) arr.Order.Add(g);
        if (arr.Name == item.Arrangement) RebuildLiveSlides(item);
    }

    /// <summary>
    /// The Show page plays the arrangement, so it must rebuild its slide list. Not a text change, so the TextBox stays.
    /// An undo step can run after this editor closed, when it has no item, so the step names its item.
    /// </summary>
    void RebuildLiveSlides(ServiceItem item) => RunOwn(() => EditSession.SlidesEdited(item));

    void OnArrUse(object sender, RoutedEventArgs e)
    {
        if (_item is not { } item || Selected is not { } arr || arr.Name == PlayingName) return;
        string before = item.Arrangement, name = arr.Name;
        UndoStack.Edit.Do("Use arrangement", () => UseArrangement(item, name), () => UseArrangement(item, before));
    }

    void UseArrangement(ServiceItem item, string name)
    {
        item.Arrangement = name;
        RebuildLiveSlides(item);
    }

    void OnArrNew(object sender, RoutedEventArgs e)
    {
        if (_item is not { } item) return;
        var template = item.Arrangements.FirstOrDefault(a => a.Name == "Default") ?? item.Arrangements.FirstOrDefault();
        AddArrangement(item, UniqueName(item, $"Arrangement {item.Arrangements.Count + 1}"), template?.Order ?? []);
    }

    void OnArrDuplicate(object sender, RoutedEventArgs e)
    {
        if (_item is not { } item || Selected is not { } arr) return;
        AddArrangement(item, UniqueName(item, arr.Name + " copy"), arr.Order);
    }

    static string UniqueName(ServiceItem item, string wanted)
    {
        string name = wanted;
        for (int n = 2; item.Arrangements.Any(a => a.Name == name); n++) name = $"{wanted} {n}";
        return name;
    }

    void AddArrangement(ServiceItem item, string name, IEnumerable<string> order)
    {
        var arr = new SongArrangement { Name = name };
        foreach (var g in order) arr.Order.Add(g);
        _wantSelect = arr;
        UndoStack.Edit.Do("New arrangement", () => item.Arrangements.Add(arr), () => item.Arrangements.Remove(arr));
    }

    void OnArrDelete(object sender, RoutedEventArgs e)
    {
        if (_item is not { } item || Selected is not { } arr || item.Arrangements.Count < 2) return;
        int index = item.Arrangements.IndexOf(arr);
        string playing = item.Arrangement;
        // The show must never play a deleted arrangement, so it moves to the first one left.
        string fallback = item.Arrangements.First(a => a != arr).Name;
        UndoStack.Edit.Do("Delete arrangement",
            () => { item.Arrangements.Remove(arr); if (playing == arr.Name) UseArrangement(item, fallback); },
            () => { item.Arrangements.Insert(index, arr); _wantSelect = arr; if (playing == arr.Name) UseArrangement(item, playing); });
    }

    // ===== Rename =====

    Flyout RenameFlyout => (Flyout)Resources["RenameFlyout"];
    TextBox RenameText => (TextBox)((StackPanel)RenameFlyout.Content).Children[1];

    void OnArrRename(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } arr) return;
        RenameText.Text = arr.Name;
        RenameText.SelectAll();
        RenameFlyout.ShowAt(ArrangementBox);
    }

    void OnRenameKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;
        e.Handled = true;
        Rename();
    }

    void OnRenameSave(object sender, RoutedEventArgs e) => Rename();

    /// <summary>Renames the selected arrangement as one undo step. The show keeps playing it under the new name.</summary>
    void Rename()
    {
        RenameFlyout.Hide();
        if (_item is not { } item || Selected is not { } arr) return;
        string old = arr.Name, wanted = RenameText.Text.Trim();
        if (wanted.Length == 0 || wanted == old) return;
        string name = item.Arrangements.Any(a => a != arr && a.Name == wanted) ? UniqueName(item, wanted) : wanted;
        bool playing = item.Arrangement == old;
        _wantSelect = arr;
        UndoStack.Edit.Do("Rename arrangement",
            () => { arr.Name = name; if (playing) item.Arrangement = name; _wantSelect = arr; },
            () => { arr.Name = old; if (playing) item.Arrangement = old; _wantSelect = arr; });
    }
}
