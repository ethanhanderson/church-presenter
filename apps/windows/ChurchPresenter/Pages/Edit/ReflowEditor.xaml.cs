using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;

namespace ChurchPresenter.Pages.Edit;

/// <summary>
/// The Reflow editor. It shows one arrangement of a song, which the tab holds and which can differ from the one the show plays.
/// Left: one card per slide with its words in a text box, in the arrangement's order, with each group once; groups that the
/// arrangement leaves out come last. Right: the slides the arrangement plays, repeats included, in blocks of one group each.
/// Dragging a block, or its menu, changes the order.
/// Requires: the Edit page calls Activated each time it shows this editor.
/// </summary>
public sealed partial class ReflowEditor : UserControl, IEditorView
{
    const int MaxChars = 40, MaxLines = 4;

    readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _timer;
    ServiceItem? _item;
    /// <summary>One slide on the left. Heading is the group name where a run of the group starts, else null. Plays counts how often the arrangement plays the group.</summary>
    readonly record struct WordsRow(Slide Slide, string? Heading, int Plays);
    /// <summary>The slides on the left, top first. This order is the arrangement's, not the order of item.Slides.</summary>
    List<WordsRow> _rows = [];
    /// <summary>The slide boxes; box i edits the slide of row i.</summary>
    readonly List<TextBox> _boxes = [];
    /// <summary>The cards on the right, rebuilt from the arrangement shown.</summary>
    readonly List<(SlideItem Item, SlideCard View)> _cards = [];
    /// <summary>The group blocks on the right; for a song, block i is place i in the arrangement's order.</summary>
    readonly List<UserControl> _blocks = [];
    /// <summary>The block being dragged, or -1.</summary>
    int _dragFrom = -1;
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

    public ReflowEditor()
    {
        InitializeComponent();
        Switch.Current = PresentationView.Reflow;
        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(400);
        _timer.IsRepeating = false;
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            // Applying the words rebuilds the blocks, which would end a drag; wait until the drop.
            if (_dragFrom >= 0) _timer.Start();
            else ApplyTyped();
        };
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

    /// <summary>Slides changed. The blocks always rebuild; the text reloads only when this editor did not cause the change.</summary>
    void OnSlidesChanged()
    {
        RefreshIssues();
        RefreshOrder();
        SyncBoxes();
    }

    // ===== Loading =====

    void LoadItem()
    {
        FlushPending();
        var item = EditSession.CurrentItem;
        HookItem(item);
        SongEdit.EnsureArrangements(item);
        ArrStrip.Visibility = item.IsSong ? Visibility.Visible : Visibility.Collapsed;
        _syncing = true;
        ArrangementBox.ItemsSource = item.Arrangements;
        _syncing = false;
        _focusedSlide = null;
        RunOwn(RefreshArrangements);
        RebuildBoxes(null);
        RefreshIssues();
        RefreshHistory();
    }

    // ===== Slide cards (left) =====

    /// <summary>
    /// The slides the left side must show. With an arrangement, each group stands once, where the arrangement first plays it,
    /// and the groups it leaves out follow. An empty arrangement plays every slide, so nothing is left out of it.
    /// </summary>
    List<WordsRow> WantedRows()
    {
        if (_item is not { } item) return [];
        var order = Selected is { } arr ? arr.Order.ToList() : [];
        int Plays(Slide s) => order.Count == 0 ? 1 : order.Count(g => g == s.Group);
        var slides = order.Distinct().SelectMany(g => item.Slides.Where(s => s.Group == g)).ToList();
        slides.AddRange(item.Slides.Where(s => !order.Contains(s.Group)));
        return slides.Select((s, i) => new WordsRow(s, i == 0 || slides[i - 1].Group != s.Group ? s.Group : null, Plays(s))).ToList();
    }

    bool BoxesMatch() => _rows.SequenceEqual(WantedRows());

    /// <summary>
    /// Puts changed words into the boxes in place, so focus and caret stay; rebuilds when the slides, groups or order changed.
    /// Does nothing while this editor makes the change itself or typed words still wait.
    /// </summary>
    void SyncBoxes()
    {
        if (_item is null || _applying || _timer.IsRunning) return;
        if (!BoxesMatch()) { RebuildBoxes(FocusedIndex() is >= 0 and var at ? _rows[at].Slide : null); return; }
        _syncing = true;
        for (int i = 0; i < _boxes.Count; i++)
        {
            var text = _rows[i].Slide.Text;
            if (Normalize(_boxes[i].Text) != text) _boxes[i].Text = text;
        }
        _syncing = false;
    }

    int FocusedIndex() => _boxes.FindIndex(b => b.FocusState != FocusState.Unfocused);

    TextBox? BoxOf(Slide slide) => _rows.FindIndex(r => ReferenceEquals(r.Slide, slide)) is >= 0 and var at ? _boxes[at] : null;

    static Style S(string key) => (Style)Application.Current.Resources[key];

    /// <summary>
    /// Builds one section per run of a group: a dot in the group color, the group name and a card for each slide.
    /// Ensures: _boxes[i] edits _rows[i].Slide; the box of the focus slide (if any) gets focus with the caret at its start.
    /// </summary>
    void RebuildBoxes(Slide? focus)
    {
        _boxes.Clear();
        _rows = WantedRows();
        SlideBoxes.Children.Clear();
        _lastBox = null;
        StackPanel? run = null;
        bool leftOut = false;
        foreach (var (slide, start, plays) in _rows)
        {
            if (start is not null || run is null)
            {
                if (plays == 0 && !leftOut)
                {
                    leftOut = true;
                    SlideBoxes.Children.Add(new TextBlock { Text = "Not in this arrangement", Style = S("ReflowLeftOutHeadingStyle") });
                }
                // The heading that the Show page's "Slides by group" view uses: a dot in the card color, then the name.
                run = new StackPanel { Style = S("ReflowGroupStyle") };
                var heading = new StackPanel { Style = S("ReflowGroupHeadingStyle") };
                heading.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse { Style = S("ReflowGroupDotStyle"), Fill = new SolidColorBrush(SlideItem.Readable(slide.GroupColor)) });
                heading.Children.Add(new TextBlock { Text = slide.Group, Style = S("ReflowGroupLabelStyle") });
                if (plays > 1)
                {
                    var times = new TextBlock { Text = $"×{plays}", Style = S("ReflowGroupPlaysStyle") };
                    AutomationProperties.SetName(times, $"Plays {plays} times");
                    heading.Children.Add(times);
                }
                run.Children.Add(heading);
                AutomationProperties.SetName(run, slide.Group);
                SlideBoxes.Children.Add(run);
            }
            run.Children.Add(MakeCard(slide));
        }
        if (focus is not null && BoxOf(focus) is { } box)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                box.Focus(FocusState.Programmatic);
                box.SelectionStart = 0;
                box.StartBringIntoView();
            });
        }
    }

    /// <summary>
    /// A slide as a Show page Table row: the number cell in the full card color (with the slide menu under the number),
    /// then the label and the words on the deep shade.
    /// </summary>
    Grid MakeCard(Slide slide)
    {
        var color = SlideItem.Readable(slide.GroupColor);
        var card = new Grid { Style = S("ReflowSlideCardStyle"), Background = new SolidColorBrush(SlideItem.Shade(color)) };
        card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var cell = new Grid { Style = S("ReflowSlideNumberCellStyle"), Background = new SolidColorBrush(color) };
        cell.Children.Add(new TextBlock { Text = slide.NumberText, Style = S("ReflowSlideNumberStyle") });
        var menu = new Button { Style = S("ReflowSlideMenuStyle"), Content = new FontIcon { Glyph = "\uE712", FontSize = 14 } };
        OnColor(menu.Resources, "Button");
        cell.Children.Add(menu);
        card.Children.Add(cell);

        var body = new StackPanel { Style = S("ReflowSlideBodyStyle") };
        Grid.SetColumn(body, 1);
        string labelText = slide.IsEnabled ? slide.SlideLabel : JoinLabel(slide.SlideLabel, "disabled");
        if (labelText.Length > 0) body.Children.Add(new TextBlock { Text = labelText, Style = S("ReflowSlideLabelStyle") });
        card.Children.Add(body);
        AutomationProperties.SetAutomationId(menu, $"ReflowSlideMenu{slide.Number}");
        AutomationProperties.SetName(menu, $"Slide {slide.Number} options");
        ToolTipService.SetToolTip(menu, "Slide options");
        var flyout = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight };
        flyout.Opening += (_, _) => FillSlideMenu(flyout, slide);
        menu.Flyout = flyout;

        // The style sets AcceptsReturn, so it must come before Text: a single-line box drops the line breaks.
        var box = new TextBox { Style = S("ReflowSlideBoxStyle") };
        OnColor(box.Resources, "TextControl");
        box.FontSize = _fontSize;
        box.Text = slide.Text;
        AutomationProperties.SetAutomationId(box, $"ReflowSlide{slide.Number}");
        AutomationProperties.SetName(box, $"Slide {slide.Number}, {slide.Group}");
        box.TextChanged += OnBoxTextChanged;
        box.PreviewKeyDown += OnBoxKeyDown;
        box.GotFocus += (_, _) => { _lastBox = box; MarkCards(SlideOfBox(box)); };
        // Not only pending words: an emptied box waits for this moment to remove its slide.
        box.LostFocus += (_, _) => { _timer.Stop(); if (_dragFrom < 0) ApplyTyped(); else _timer.Start(); };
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
        return i >= 0 ? _rows[i].Slide : null;
    }

    /// <summary>The slide menu: the edits that change slides, with the group list built when it opens.</summary>
    void FillSlideMenu(MenuFlyout menu, Slide slide)
    {
        menu.Items.Clear();
        if (_item is not { } item) return;
        int index = item.Slides.IndexOf(slide), row = _rows.FindIndex(r => ReferenceEquals(r.Slide, slide));
        if (index < 0 || row < 0) return;
        var box = _boxes[row];
        int caret = box.SelectionStart;
        // The arrangement can put another slide above this one; merging joins neighbors in the song, so both must agree.
        bool canMerge = index > 0 && row > 0 && ReferenceEquals(_rows[row - 1].Slide, item.Slides[index - 1]);
        bool canSplit = ReferenceEquals(_lastBox, box) && caret > 0 && caret < Normalize(box.Text).Length;

        menu.Items.Add(Item("Insert slide break at the caret", "\uE8C6", "ReflowMenuBreak", canSplit, () => { _lastBox = box; InsertBreak(); }));
        menu.Items.Add(Item("Add slide after", "\uE710", "ReflowMenuAdd", true, () => EditSlides("Add slide", () => SongEdit.InsertAfter(item, slide))));
        menu.Items.Add(Item("Duplicate slide", "\uE8C8", "ReflowMenuDuplicate", true, () => EditSlides("Duplicate slide", () => SongEdit.Duplicate(item, slide))));
        menu.Items.Add(Item("Merge with the slide above", "\uE8C4", "ReflowMenuMerge", canMerge, () => EditSlides("Merge slides", () => SongEdit.MergeWithPrevious(item, slide))));

        var group = new MenuFlyoutSubItem { Text = "Group", Icon = new FontIcon { Glyph = "\uE8EC" } };
        AutomationProperties.SetAutomationId(group, "ReflowMenuGroup");
        foreach (var g in GroupCatalog.Choices(item))
        {
            var gi = new RadioMenuFlyoutItem { Text = g, GroupName = "ReflowSlideGroup", IsChecked = g == slide.Group };
            AutomationProperties.SetAutomationId(gi, "ReflowMenuGroup_" + g.Replace(" ", ""));
            gi.Click += (_, _) => { if (g != slide.Group) EditSlides("Change group", () => { SongEdit.SetGroup(item, slide, g); return slide; }); };
            group.Items.Add(gi);
        }
        menu.Items.Add(group);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item("Delete slide", "\uE74D", "ReflowMenuDelete", item.Slides.Count > 1, () => EditSlides("Delete slide", () =>
        {
            SongEdit.Remove(item, slide);
            return row + 1 < _rows.Count ? _rows[row + 1].Slide : _rows[row - 1].Slide;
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
    void EditSlides(string name, Func<Slide> change)
    {
        FlushPending();
        if (_item is not { } item) return;
        Slide? focus = null;
        RecordEdit(item, name, () => focus = change());
        RebuildBoxes(focus);
    }

    /// <summary>
    /// Runs a change to the item's slides as one undo step. A group that the change makes also joins the arrangement shown,
    /// so new words do not drop to "Not in this arrangement". The caller updates the boxes.
    /// </summary>
    void RecordEdit(ServiceItem item, string name, Action change) => RunOwn(() =>
    {
        var before = SongEdit.Take(item);
        var known = SongEdit.Groups(item);
        change();
        if (Selected is { } arr) SongEdit.AddNewGroups(item, arr, known);
        var after = SongEdit.Take(item);
        UndoStack.Edit.Record(name, () => SongEdit.Restore(item, after), () => SongEdit.Restore(item, before));
    });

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
        if (!_timer.IsRunning || _dragFrom >= 0) return;
        _timer.Stop();
        ApplyTyped();
    }

    static string Normalize(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    /// <summary>
    /// The words as Reflow text, in the song's own slide order, because ApplyReflow puts them on the slides in that order:
    /// each run starts with its "[Group]" line. A blank line or a "[Group]" line typed inside a box still splits or
    /// regroups, because the whole text goes through ApplyReflow.
    /// </summary>
    static string Compose(ServiceItem item, Dictionary<Slide, string> words) =>
        string.Join("\n\n", item.Slides.Select((s, i) => i == 0 || item.Slides[i - 1].Group != s.Group ? $"[{s.Group}]\n{words[s]}" : words[s]));

    /// <summary>Builds the slides from the boxes and records one undo step for it.</summary>
    void ApplyTyped()
    {
        if (_item is not { } item) return;
        var words = _rows.Select((r, i) => (r.Slide, Text: Normalize(_boxes[i].Text))).ToDictionary(p => p.Slide, p => p.Text);
        if (words.Count != item.Slides.Count || !item.Slides.All(words.ContainsKey)) return;
        int focused = FocusedIndex();
        // An emptied box removes its slide, but only once the operator leaves it, so retyping a slide does not lose the box.
        if (focused >= 0 && words[_rows[focused].Slide].Trim().Length == 0) return;
        if (item.Slides.All(s => words[s] == s.Text)) return;
        // Where the caret's slide ends up: emptied slides before it move it up, and blank lines before the caret split it.
        int target = -1;
        if (focused >= 0)
        {
            var slide = _rows[focused].Slide;
            var before = words[slide][..Math.Min(_boxes[focused].SelectionStart, words[slide].Length)];
            int at = item.Slides.IndexOf(slide);
            target = at - item.Slides.Take(at).Count(s => words[s].Trim().Length == 0) + before.Split("\n\n").Length - 1;
        }
        RecordEdit(item, "Typing", () => SongEdit.ApplyReflow(item, Compose(item, words)));
        if (BoxesMatch()) { RefreshBoxLabels(); return; }
        RebuildBoxes(target < 0 ? null : item.Slides[Math.Min(target, item.Slides.Count - 1)]);
    }

    /// <summary>Box names follow their slide's group after an edit that kept the slides and runs.</summary>
    void RefreshBoxLabels()
    {
        for (int i = 0; i < _boxes.Count; i++) AutomationProperties.SetName(_boxes[i], $"Slide {_rows[i].Slide.Number}, {_rows[i].Slide.Group}");
    }

    void RunOwn(Action change)
    {
        bool outer = _applying;
        _applying = true;
        try { change(); }
        finally { _applying = outer; }
    }

    void OnTextSizeChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        _fontSize = e.NewValue;
        foreach (var box in _boxes) box.FontSize = _fontSize;
    }

    void OnCardSizeChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        foreach (var (_, view) in _cards) view.Width = e.NewValue;
    }

    // ===== Header commands =====

    void OnInsertBreak(object sender, RoutedEventArgs e) => InsertBreak();

    /// <summary>Splits the slide of the last focused box at its caret, as one undo step, and moves focus to the new slide.</summary>
    void InsertBreak()
    {
        if (_item is not { } item || _lastBox is not { } box) return;
        if (SlideOfBox(box) is not { } slide) return;
        int caret = box.SelectionStart;
        FlushPending();
        if (!item.Slides.Contains(slide)) return;
        Slide? added = null;
        RecordEdit(item, "Insert slide break", () => added = SongEdit.Split(item, slide, Math.Clamp(caret, 0, slide.Text.Length)));
        RebuildBoxes(added);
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

    /// <summary>The blocks show what the arrangement plays, repeats included, so an order change shows at once.</summary>
    void RebuildCards()
    {
        if (_item is not { } item) return;
        double offset = OrderScroll.VerticalOffset;
        _cards.Clear();
        _blocks.Clear();
        ReflowSlides.Children.Clear();
        if (Selected is { } arr)
            for (int i = 0; i < arr.Order.Count; i++) AddBlock(arr.Order[i], item.Slides.Where(s => s.Group == arr.Order[i]), arr.Order.Count);
        else
            for (int i = 0; i < item.Slides.Count;)
            {
                var run = item.Slides.Skip(i).TakeWhile(s => s.Group == item.Slides[i].Group).ToList();
                AddBlock(run[0].Group, run, places: 0);
                i += run.Count;
            }
        ReflowEmpty.Visibility = _blocks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (offset <= 0) return;
        // Typing rebuilds the blocks often; keep the place the operator was looking at.
        OrderScroll.UpdateLayout();
        OrderScroll.ChangeView(null, offset, null, disableAnimation: true);
    }

    /// <summary>
    /// Adds one group block: its heading, a menu, and its slides. A block of an arrangement is one place in the order: it can
    /// be dragged, and its keys are Ctrl+Left and Ctrl+Right to move, Delete to remove and Enter to edit the words.
    /// Requires: places is the length of the order, or 0 for an item that has no arrangement.
    /// </summary>
    void AddBlock(string group, IEnumerable<Slide> slides, int places)
    {
        int at = _blocks.Count;
        var body = new StackPanel { Style = S("ReflowBlockBodyStyle") };
        var heading = new StackPanel { Style = S("ReflowBlockHeadingStyle") };
        heading.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse { Style = S("ReflowGroupDotStyle"), Fill = new SolidColorBrush(SlideItem.Readable(SongEdit.GroupColor(_item!, group))) });
        heading.Children.Add(new TextBlock { Text = group, Style = S("ReflowGroupLabelStyle") });
        body.Children.Add(heading);
        var cards = new CommunityToolkit.WinUI.Controls.WrapPanel { HorizontalSpacing = 10, VerticalSpacing = 10 };
        body.Children.Add(cards);

        var words = slides.ToList();
        foreach (var slide in words)
        {
            // The heading names the group, so the cards do not repeat it.
            var card = new SlideItem { Slide = slide, IsGroupStart = false, IsSelected = ReferenceEquals(slide, _focusedSlide) };
            var view = new SlideCard { Item = card, ShowCheck = false, Width = ReflowCardSize.Value };
            AutomationProperties.SetName(view, card.Name);
            view.Tapped += (_, _) => FocusWords(slide);
            cards.Children.Add(view);
            _cards.Add((card, view));
        }
        if (words.Count == 0) body.Children.Add(new TextBlock { Text = "Not in the song, so it plays nothing", Style = S("ReflowMissingGroupStyle") });

        var block = new UserControl { Content = body, Style = S("ReflowBlockStyle") };
        AutomationProperties.SetAutomationId(block, $"ReflowBlock{at + 1}");
        AutomationProperties.SetName(block, places > 0 ? $"{group}, position {at + 1} of {places}" : group);
        if (places > 0)
        {
            var menu = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedLeft };
            menu.Items.Add(Item("Repeat group", "\uE8EE", "ReflowBlockRepeat", true, () => EditOrder("Repeat group", at + 1, order => order.Insert(at + 1, group))));
            menu.Items.Add(Item("Move earlier", "\uE72B", "ReflowBlockEarlier", at > 0, () => MoveBlock(at, at - 1)));
            menu.Items.Add(Item("Move later", "\uE72A", "ReflowBlockLater", at < places - 1, () => MoveBlock(at, at + 1)));
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(Item("Remove from order", "\uE711", "ReflowBlockRemove", true, () => RemoveBlock(at)));
            var more = new Button { Style = S("ReflowBlockMenuStyle"), Content = new FontIcon { Glyph = "\uE712", FontSize = 14 }, Flyout = menu };
            AutomationProperties.SetAutomationId(more, $"ReflowBlockMenu{at + 1}");
            AutomationProperties.SetName(more, $"{group}, position {at + 1}, options");
            ToolTipService.SetToolTip(more, "Repeat, move or remove this group");
            heading.Children.Add(more);
            block.ContextFlyout = menu;
            block.IsTabStop = true;
            block.CanDrag = true;
            block.DragStarting += (_, e) => { _dragFrom = at; e.Data.RequestedOperation = DataPackageOperation.Move; block.Opacity = 0.4; };
            block.DropCompleted += (_, _) => { block.Opacity = 1; EndDrag(); };
            block.KeyDown += (_, e) => OnBlockKeyDown(e, at, words);
        }
        _blocks.Add(block);
        ReflowSlides.Children.Add(block);
    }

    void OnBlockKeyDown(KeyRoutedEventArgs e, int at, List<Slide> words)
    {
        // Keys on the menu button inside the block belong to the button.
        if (!ReferenceEquals(e.OriginalSource, _blocks.ElementAtOrDefault(at))) return;
        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (e.Key == VirtualKey.Delete) RemoveBlock(at);
        else if (ctrl && e.Key == VirtualKey.Left) MoveBlock(at, at - 1);
        else if (ctrl && e.Key == VirtualKey.Right) MoveBlock(at, at + 1);
        else if (e.Key == VirtualKey.Enter && words.Count > 0) FocusWords(words[0]);
        else return;
        e.Handled = true;
    }

    /// <summary>Marks the cards of the slide being edited and brings the first one into view.</summary>
    void MarkCards(Slide? slide)
    {
        _focusedSlide = slide;
        SlideCard? first = null;
        foreach (var (card, view) in _cards)
        {
            card.IsSelected = slide is not null && ReferenceEquals(card.Slide, slide);
            if (card.IsSelected) first ??= view;
        }
        first?.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
    }

    /// <summary>Puts the caret at the end of a slide's words.</summary>
    void FocusWords(Slide slide)
    {
        if (BoxOf(slide) is not { } box) return;
        box.Focus(FocusState.Programmatic);
        box.SelectionStart = box.Text.Length;
        box.StartBringIntoView();
    }

    // ===== Dragging a block =====

    /// <summary>The place in the order where a drop at this point puts the block, and the block and side to draw the line at.</summary>
    (int To, int Beside, bool After) DropPlace(Point p)
    {
        var bounds = _blocks.Select(b => b.TransformToVisual(ReflowSlides).TransformBounds(new Rect(0, 0, b.ActualWidth, b.ActualHeight))).ToList();
        // Blocks in one row share their top edge. The row is the last one that starts above the pointer.
        double top = bounds.Where(b => b.Top <= p.Y).Select(b => b.Top).DefaultIfEmpty(bounds[0].Top).Max();
        int last = bounds.FindLastIndex(b => Math.Abs(b.Top - top) < 1);
        int before = bounds.FindIndex(b => Math.Abs(b.Top - top) < 1 && p.X < b.Left + b.Width / 2);
        return before >= 0 ? (before, before, false) : (last + 1, last, true);
    }

    void OnBlockDragOver(object sender, DragEventArgs e)
    {
        if (_dragFrom < 0) return;
        e.AcceptedOperation = DataPackageOperation.Move;
        e.DragUIOverride.IsCaptionVisible = false;
        e.DragUIOverride.IsGlyphVisible = false;
        // Near the top or bottom edge, the list scrolls so a block can go past what is in view.
        double y = e.GetPosition(OrderScroll).Y;
        if (y < 40) OrderScroll.ChangeView(null, OrderScroll.VerticalOffset - 24, null, disableAnimation: true);
        else if (y > OrderScroll.ActualHeight - 40) OrderScroll.ChangeView(null, OrderScroll.VerticalOffset + 24, null, disableAnimation: true);

        var (to, beside, after) = DropPlace(e.GetPosition(ReflowSlides));
        // A drop beside its own place changes nothing, so no line shows there.
        DropLine.Visibility = to == _dragFrom || to == _dragFrom + 1 ? Visibility.Collapsed : Visibility.Visible;
        var block = _blocks[beside];
        var origin = block.TransformToVisual(ReflowSlides).TransformPoint(new Point(0, 0));
        double gap = (ReflowSlides.HorizontalSpacing + DropLine.Width) / 2;
        Canvas.SetLeft(DropLine, after ? origin.X + block.ActualWidth + gap - DropLine.Width : origin.X - gap);
        Canvas.SetTop(DropLine, origin.Y);
        DropLine.Height = block.ActualHeight;
    }

    void OnBlockDragLeave(object sender, DragEventArgs e) => DropLine.Visibility = Visibility.Collapsed;

    void OnBlockDrop(object sender, DragEventArgs e)
    {
        if (_dragFrom < 0) return;
        int from = _dragFrom, to = DropPlace(e.GetPosition(ReflowSlides)).To;
        EndDrag();
        MoveBlock(from, to > from ? to - 1 : to);
    }

    void EndDrag()
    {
        _dragFrom = -1;
        DropLine.Visibility = Visibility.Collapsed;
    }

    // ===== Arrangements =====

    /// <summary>The arrangement shown; none for an item that is not a song, because the show plays its slides as written.</summary>
    SongArrangement? Selected => _item is not { IsSong: true } ? null : ArrangementBox.SelectedItem as SongArrangement;

    /// <summary>Makes an arrangement the one that Reflow shows for an item. The tab keeps it, so undo steps can call this after the editor closed.</summary>
    static void Show(ServiceItem item, SongArrangement? arrangement)
    {
        if (EditSession.DocumentOf(item) is { } doc) doc.Arrangement = arrangement;
    }

    /// <summary>Lists the arrangements again and shows the tab's one, or the one that plays if the tab's one is gone.</summary>
    void RefreshArrangements()
    {
        if (_item is not { } item) return;
        var target = EditSession.DocumentOf(item)?.Arrangement ?? Selected;
        if (target is null || !item.Arrangements.Contains(target)) target = SongEdit.PlayingArrangement(item);
        Show(item, item.IsSong ? target : null);
        _syncing = true;
        ArrangementBox.SelectedItem = target;
        _syncing = false;
        RefreshOrder();
        SyncBoxes();
    }

    void OnArrangementChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || _item is not { } item || Selected is not { } arr) return;
        Show(item, arr);
        FlushPending();
        RefreshOrder();
        SyncBoxes();
    }

    void RefreshOrder()
    {
        RebuildUnused();
        RefreshSummary();
        RefreshUse();
        RefreshButtons();
        RebuildCards();
    }

    /// <summary>The song's groups that the selected arrangement never plays, each as a one-click "+ name" button.</summary>
    void RebuildUnused()
    {
        ArrUnused.Children.Clear();
        ArrUnusedRow.Visibility = Visibility.Collapsed;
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
            ToolTipService.SetToolTip(button, $"{g} is not in this arrangement, so its slides do not play. Click to add it at the end.");
            button.Click += (_, _) => EditOrder("Add group", arr.Order.Count, order => order.Add(g));
            ArrUnused.Children.Add(button);
            ArrUnusedRow.Visibility = Visibility.Visible;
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
        bool used = _item is not null && Selected is { } arr && arr == SongEdit.PlayingArrangement(_item);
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
        ArrNew.IsEnabled = _item is not null;
        ArrDuplicate.IsEnabled = has;
        ArrRename.IsEnabled = has;
        ArrDelete.IsEnabled = has && count > 1;
    }

    /// <summary>Moves the group at one place in the order to another. The other groups keep their order.</summary>
    void MoveBlock(int from, int to)
    {
        if (to < 0 || to >= _blocks.Count) return;
        EditOrder("Move group", to, order => { var g = order[from]; order.RemoveAt(from); order.Insert(to, g); });
    }

    void RemoveBlock(int at) => EditOrder("Remove group", at, order => order.RemoveAt(at));

    /// <summary>Changes the shown arrangement's order as one undo step, then puts focus on the block at a place in the new order.</summary>
    void EditOrder(string name, int focus, Action<List<string>> change)
    {
        FlushPending();
        if (_item is not { } item || Selected is not { } arr) return;
        var before = arr.Order.ToList();
        var after = before.ToList();
        change(after);
        if (after.SequenceEqual(before)) return;
        UndoStack.Edit.Do(name, () => SetOrder(item, arr, after), () => SetOrder(item, arr, before));
        // The menu that asked for this returns focus to its button, which is gone; the block at the new place takes it.
        DispatcherQueue.TryEnqueue(() => _blocks.ElementAtOrDefault(Math.Min(focus, _blocks.Count - 1))?.Focus(FocusState.Programmatic));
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
        if (_item is not { } item || Selected is not { } arr || arr == SongEdit.PlayingArrangement(item)) return;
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
        AddArrangement(item, UniqueName(item, $"Arrangement {item.Arrangements.Count + 1}"), SongEdit.DefaultArrangement(item).Order);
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
        var shown = Selected;
        UndoStack.Edit.Do("New arrangement",
            () => { item.Arrangements.Add(arr); Show(item, arr); },
            () => { Show(item, shown); item.Arrangements.Remove(arr); });
    }

    void OnArrDelete(object sender, RoutedEventArgs e)
    {
        if (_item is not { } item || Selected is not { } arr || item.Arrangements.Count < 2) return;
        int index = item.Arrangements.IndexOf(arr);
        string playing = item.Arrangement;
        // The show must never play a deleted arrangement, so it moves to the first one left.
        var fallback = item.Arrangements.First(a => a != arr);
        UndoStack.Edit.Do("Delete arrangement",
            () => { Show(item, fallback); item.Arrangements.Remove(arr); if (playing == arr.Name) UseArrangement(item, fallback.Name); },
            () => { item.Arrangements.Insert(index, arr); Show(item, arr); if (playing == arr.Name) UseArrangement(item, playing); });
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
        UndoStack.Edit.Do("Rename arrangement",
            () => { arr.Name = name; if (playing) item.Arrangement = name; Show(item, arr); },
            () => { arr.Name = old; if (playing) item.Arrangement = old; Show(item, arr); });
    }
}
