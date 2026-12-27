using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System.Collections.ObjectModel;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;

namespace ChurchPresenter.Pages.Edit;

/// <summary>
/// The Reflow editor. It shows one arrangement of a song, which the tab holds and which can differ from the one the show plays.
/// Left: one card per slide with its words in a text box, in the arrangement's order, with each group once; groups that the
/// arrangement leaves out come last. Right: the slides the arrangement plays, repeats included, in blocks of one group each.
/// Dragging a block, or its menu, changes the order. A long item has hundreds of slides, so both sides make only what is near the
/// view, and an edit changes only the rows and blocks that it touches.
/// Requires: the Edit page calls Activated each time it shows this editor.
/// </summary>
public sealed partial class ReflowEditor : UserControl, IEditorView
{
    const int MaxChars = 40, MaxLines = 4;

    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    ServiceItem? _item;
    /// <summary>The slides on the left, top first. This order is the arrangement's, not the order of item.Slides.</summary>
    List<ReflowRow> _rows = [];
    /// <summary>What the list on the left counts: one empty object for each of _rows. A row shows the slide at its place in _rows.</summary>
    ObservableCollection<object> _places = [];
    /// <summary>Null while the page is being made: the slider for the text size already raises its event then.</summary>
    readonly ReflowStack? _stack;
    /// <summary>The rows that exist now, in no order: the ones near the view, and the one with the focus.</summary>
    readonly List<ReflowWords> _shown = [];
    /// <summary>Words that the operator typed and that are not on their slide yet. They stay here when the box goes to another slide.</summary>
    readonly Dictionary<Slide, string> _typed = [];
    /// <summary>One place in the order on the right, or one run of a group for an item with no arrangement. At is its place, from 0.</summary>
    sealed class Block(UserControl view, ReflowCards cards, string group, List<Slide> slides, Windows.UI.Color color)
    {
        public UserControl View => view;
        public ReflowCards Cards => cards;
        public string Group => group;
        public List<Slide> Slides => slides;
        public Windows.UI.Color Color => color;
        public int At { get; set; }
    }
    readonly List<Block> _blocks = [];
    readonly ReflowCards.Shelf _shelf;
    /// <summary>The block being dragged, or -1.</summary>
    int _dragFrom = -1;
    /// <summary>The box that had the focus last, so the header's "Insert slide break" knows where to split.</summary>
    ReflowWords? _lastBox;
    /// <summary>The row that gets the focus next, or -1. It must not go away before it has the focus.</summary>
    int _next = -1;
    /// <summary>Its slide and caret, after the operator scrolled so far that the box went to another slide.</summary>
    (Slide Slide, int Caret)? _last;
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
        _shelf = new(FocusWords);
        SlideBoxes.Layout = _stack = new(i => (_rows[i].Slide.Text.Count(c => c == '\n'), _rows[i].Heading is not null, _rows[i].LeftOut), () => (HeldAt, _next));
        SlideBoxes.ItemsSource = _places;
        // A key that the box does not use, such as End at the end of the words, would scroll the list away from the caret.
        SlideBoxes.KeyDown += (_, e) => e.Handled |= e.OriginalSource is TextBox && e.Key is VirtualKey.Up or VirtualKey.Down or VirtualKey.Home or VirtualKey.End;
        // At once, also when a box asks for it: each new request starts the animation again, so the view would stay behind while the operator holds a key.
        SlideBoxes.BringIntoViewRequested += (_, e) => e.AnimationDesired = false;
        Switch.Current = PresentationView.Reflow;
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            // Applying the words rebuilds the blocks, which would end a drag; wait until the drop.
            if (_dragFrom >= 0) _timer.Start();
            else ApplyTyped();
        };
        // The first Activated comes before Loaded. A page that comes back can show another editor.
        Loaded += (_, _) => { if (!_attached && !IsHidden) Activated(); };
        Unloaded += (_, _) => Detach();
    }

    public void Activated()
    {
        // Each editor has its own switch; it keeps the last choice while hidden, so set it again.
        Switch.Current = PresentationView.Reflow;
        Attach();
        LoadItem();
    }

    /// <summary>True while the Edit page shows another editor. Activated reads the item again, so a hidden editor follows nothing.</summary>
    bool IsHidden => Visibility == Visibility.Collapsed;

    // ===== Hooks =====

    void Attach()
    {
        if (_attached) return;
        _attached = true;
        EditSession.CurrentItemChanged += OnSessionItemChanged;
        UndoStack.Edit.Changed += OnHistoryChanged;
        UndoStack.Edit.Settling += FlushPending;
    }

    void Detach()
    {
        FlushPending();
        _timer.Stop();
        if (!_attached) return;
        _attached = false;
        EditSession.CurrentItemChanged -= OnSessionItemChanged;
        UndoStack.Edit.Changed -= OnHistoryChanged;
        UndoStack.Edit.Settling -= FlushPending;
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
        if (IsHidden) FlushPending();
        else if (!ReferenceEquals(_item, EditSession.CurrentItem)) LoadItem();
    }

    void OnHistoryChanged()
    {
        if (IsHidden) return;
        RefreshHistory();
        RefreshArrangements();
    }

    void OnItemPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ServiceItem.Arrangement)) RefreshUse();
    }

    /// <summary>Slides changed. The blocks always follow; the text reloads only when this editor did not cause the change.</summary>
    void OnSlidesChanged()
    {
        if (IsHidden) return;
        RefreshIssues();
        RefreshOrder();
        SyncBoxes();
    }

    // ===== Loading =====

    void LoadItem()
    {
        FlushPending();
        var item = EditSession.CurrentItem;
        if (!ReferenceEquals(item, _item))
        {
            SlideScroll.ChangeView(null, 0, null, disableAnimation: true);
            OrderScroll.ChangeView(null, 0, null, disableAnimation: true);
        }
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
    List<ReflowRow> WantedRows()
    {
        if (_item is not { } item) return [];
        var plays = Selected?.Order.CountBy(g => g).ToDictionary() ?? [];
        var groups = item.Slides.ToLookup(s => s.Group);
        var slides = plays.Count == 0 ? item.Slides : [.. Selected!.Order.Distinct().SelectMany(g => groups[g]), .. item.Slides.Where(s => !plays.ContainsKey(s.Group))];
        var rows = new List<ReflowRow>(slides.Count);
        foreach (var s in slides)
        {
            int times = plays.Count == 0 ? 1 : plays.GetValueOrDefault(s.Group);
            var above = rows.Count > 0 ? rows[^1] : null;
            rows.Add(new(s, above?.Slide.Group == s.Group ? null : s.Group, times, times == 0 && above?.Plays != 0));
        }
        return rows;
    }

    bool RowsMatch() => _rows.SequenceEqual(WantedRows());

    /// <summary>How many places at the start and at the end of two lists are the same, so that only the middle has to change.</summary>
    static (int Head, int Tail) SameEnds(int before, int after, Func<int, int, bool> same)
    {
        int most = Math.Min(before, after), head = 0, tail = 0;
        while (head < most && same(head, head)) head++;
        while (tail < most - head && same(before - 1 - tail, after - 1 - tail)) tail++;
        return (head, tail);
    }

    /// <summary>
    /// Puts changed words into the boxes in place, so focus and caret stay; changes the rows when the slides, groups or order changed.
    /// Does nothing while this editor makes the change itself or typed words still wait.
    /// </summary>
    void SyncBoxes()
    {
        if (_item is null || _applying || _timer.IsEnabled) return;
        if (!RowsMatch()) { RebuildBoxes(Focused is { } words ? StillThere(words.Slide) : null); return; }
        _typed.Clear();
        RefreshBoxes();
    }

    /// <summary>The slide, or the one above it if the slide is gone. So an undo of a split puts the caret in the slide that was split.</summary>
    Slide? StillThere(Slide slide) => _item!.Slides.Contains(slide) ? slide : _rows.Take(RowOf(slide)).LastOrDefault(row => _item.Slides.Contains(row.Slide))?.Slide;

    /// <summary>The row with the caret, if any. A row with the focus stays when the operator scrolls away from it.</summary>
    ReflowWords? Focused => _shown.Find(w => w.Box.FocusState != FocusState.Unfocused);

    static Style S(string key) => (Style)Application.Current.Resources[key];

    /// <summary>
    /// The place of the row with the focus, in its box or its menu button, or -1. That row must not go away: see <see cref="RebuildBoxes"/>.
    /// It is read and not kept, because the events of the focus come after the layout that needs it.
    /// </summary>
    int HeldAt
    {
        get
        {
            var e = XamlRoot is { } root ? FocusManager.GetFocusedElement(root) as DependencyObject : null;
            while (e is not (null or ReflowWords)) e = VisualTreeHelper.GetParent(e);
            return e is ReflowWords words ? SlideBoxes.GetElementIndex(words) : -1;
        }
    }

    /// <summary>
    /// Makes the left side show the item's slides as they are. The box of the focus slide (if any) gets focus with the caret at its start;
    /// if it has the focus already, the caret stays. The row with the focus stays also when its slide goes, and shows another slide:
    /// an ItemsRepeater that loses that row gives the focus to some other row and scrolls there.
    /// </summary>
    void RebuildBoxes(Slide? focus)
    {
        _typed.Clear();
        _lastBox = Focused;
        _last = null;
        var before = _rows;
        _rows = WantedRows();
        int change = _rows.Count - before.Count, held = HeldAt;
        // Another item. One new list is less work than many single changes.
        if (held < 0 && Math.Abs(change) > 50) SlideBoxes.ItemsSource = _places = new(_rows.Select(_ => new object()));
        else
        {
            var (_, tail) = SameEnds(before.Count, _rows.Count, (a, b) => before[a] == _rows[b]);
            int at = before.Count - tail;
            for (; change > 0; change--) _places.Insert(at, new object());
            for (; change < 0; change++)
            {
                if (--at == held) at = held > 0 ? held - 1 : 1;
                _places.RemoveAt(at);
                if (at < held) held--;
            }
        }
        RefreshBoxes();
        if (focus is not null) DispatcherQueue.TryEnqueue(() => { if (Focused?.Slide != focus) FocusBox(focus, atEnd: false, FocusState.Programmatic); else MarkCards(focus); });
    }

    /// <summary>Shows each row again after an edit. While the operator types, the box with the caret keeps its text, because a space or an empty line at the end is not on the slide.</summary>
    void RefreshBoxes(bool typing = false)
    {
        foreach (var words in _shown.ToList())
            if (SlideBoxes.GetElementIndex(words) is >= 0 and var at) words.Show(_rows[at], at == 0, typing && words == Focused ? null : _rows[at].Slide.Text, _fontSize);
    }

    void OnWordsPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs e)
    {
        var words = (ReflowWords)e.Element;
        var row = _rows[e.Index];
        words.Show(row, e.Index == 0, WordsOf(row.Slide), _fontSize);
        _shown.Add(words);
        if (words.IsHooked) return;
        words.IsHooked = true;
        words.Menu.Opening += (_, _) => FillSlideMenu(words.Menu, words.Slide);
        words.Box.TextChanged += (_, _) => OnTyped(words);
        words.Box.PreviewKeyDown += (_, e) => OnBoxKeyDown(words, e);
        words.Box.GotFocus += (_, _) =>
        {
            // The event can come after the caret went on to another slide. Its cards would scroll back to this one.
            if (words != Focused) return;
            _lastBox = words;
            MarkCards(words.Slide);
        };
        // Not only pending words: an emptied box waits for this moment to remove its slide.
        words.Box.LostFocus += (_, _) =>
        {
            _timer.Stop();
            // Not now: this comes before the list knows which row has the focus next.
            if (_dragFrom < 0) DispatcherQueue.TryEnqueue(ApplyTyped); else _timer.Start();
        };
    }

    void OnWordsClearing(ItemsRepeater sender, ItemsRepeaterElementClearingEventArgs e)
    {
        var words = (ReflowWords)e.Element;
        _shown.Remove(words);
        if (words != _lastBox) return;
        _last = (words.Slide, words.Box.SelectionStart);
        _lastBox = null;
    }

    /// <summary>The slide menu: the edits that change slides, with the group list built when it opens.</summary>
    void FillSlideMenu(MenuFlyout menu, Slide slide)
    {
        menu.Items.Clear();
        if (_item is not { } item) return;
        int index = item.Slides.IndexOf(slide), row = RowOf(slide);
        if (index < 0 || row < 0) return;
        // The arrangement can put another slide above this one; merging joins neighbors in the song, so both must agree.
        bool canMerge = index > 0 && row > 0 && ReferenceEquals(_rows[row - 1].Slide, item.Slides[index - 1]);
        int caret = Caret is { } place && place.Slide == slide ? place.Caret : 0;
        bool canSplit = caret > 0 && caret < WordsOf(slide).Length;

        menu.Items.Add(Item("Insert slide break at the caret", "\uE8C6", "ReflowMenuBreak", canSplit, () => InsertBreak(slide, caret)));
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

    /// <summary>The words of a slide as its box has them, or would have them.</summary>
    string WordsOf(Slide slide) => _typed.GetValueOrDefault(slide, slide.Text);

    int RowOf(Slide slide)
    {
        for (int i = 0; i < _rows.Count; i++) if (ReferenceEquals(_rows[i].Slide, slide)) return i;
        return -1;
    }

    /// <summary>The slide and the place in its words where the caret is, or was last.</summary>
    (Slide Slide, int Caret)? Caret => (Focused ?? _lastBox) is { } words ? (words.Slide, words.Box.SelectionStart) : _last;

    /// <summary>The event comes a moment after the change, also when code set the text, so it says nothing when the box has the words that it must have.</summary>
    void OnTyped(ReflowWords box)
    {
        var words = box.Words;
        if (words == WordsOf(box.Slide)) return;
        if (words == box.Slide.Text) _typed.Remove(box.Slide);
        else _typed[box.Slide] = words;
        _timer.Stop();
        _timer.Start();
    }

    void FlushPending()
    {
        if (!_timer.IsEnabled || _dragFrom >= 0) return;
        _timer.Stop();
        ApplyTyped();
    }

    /// <summary>
    /// The words as Reflow text, in the song's own slide order, because ApplyReflow puts them on the slides in that order:
    /// each run starts with its "[Group]" line. A blank line or a "[Group]" line typed inside a box still splits or
    /// regroups, because the whole text goes through ApplyReflow.
    /// </summary>
    static string Compose(ServiceItem item, Func<Slide, string> words) =>
        string.Join("\n\n", item.Slides.Select((s, i) => i == 0 || item.Slides[i - 1].Group != s.Group ? $"[{s.Group}]\n{words(s)}" : words(s)));

    /// <summary>Builds the slides from the typed words and records one undo step for it.</summary>
    void ApplyTyped()
    {
        if (_item is not { } item || _typed.Count == 0) return;
        // Someone took the slide away while its words waited.
        if (!_typed.Keys.All(item.Slides.Contains)) { _typed.Clear(); return; }
        var focused = Focused;
        // An emptied box removes its slide, but only once the operator leaves it, so retyping a slide does not lose the box.
        if (focused is not null && WordsOf(focused.Slide).Trim().Length == 0) return;
        // Where the caret's slide ends up: emptied slides before it move it up, and blank lines before the caret split it.
        int target = -1;
        if (focused is not null)
        {
            var words = WordsOf(focused.Slide);
            var before = words[..Math.Min(focused.Box.SelectionStart, words.Length)];
            int at = item.Slides.IndexOf(focused.Slide);
            target = at - item.Slides.Take(at).Count(s => WordsOf(s).Trim().Length == 0) + before.Split("\n\n").Length - 1;
        }
        RecordEdit(item, "Typing", () => SongEdit.ApplyReflow(item, Compose(item, WordsOf)));
        _typed.Clear();
        if (RowsMatch()) RefreshBoxes(typing: true);
        else RebuildBoxes(target < 0 ? null : item.Slides[Math.Min(target, item.Slides.Count - 1)]);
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
        foreach (var words in _shown) words.Box.FontSize = _fontSize;
        _stack?.Forget();
    }

    void OnCardSizeChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        foreach (var b in _blocks) b.Cards.CardWidth = e.NewValue;
    }

    // ===== Header commands =====

    void OnInsertBreak(object sender, RoutedEventArgs e) => InsertBreak();

    /// <summary>Splits the slide at the caret, as one undo step, and moves focus to the new slide.</summary>
    void InsertBreak() { if (Caret is { } place) InsertBreak(place.Slide, place.Caret); }

    void InsertBreak(Slide slide, int caret)
    {
        FlushPending();
        if (_item is not { } item || !item.Slides.Contains(slide)) return;
        Slide? added = null;
        RecordEdit(item, "Insert slide break", () => added = SongEdit.Split(item, slide, Math.Clamp(caret, 0, slide.Text.Length)));
        RebuildBoxes(added);
    }

    /// <summary>
    /// Ctrl+Enter splits the slide; Up at the start and Down at the end move to the box above or below. Ctrl+Z and Ctrl+Y use the
    /// steps of the editor and not those of the box, because a box does not know about a split, a merge or another slide.
    /// </summary>
    void OnBoxKeyDown(ReflowWords words, KeyRoutedEventArgs e)
    {
        var box = words.Box;
        int row = RowOf(words.Slide);
        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        // AltGr also counts as Ctrl, and some keyboards type a letter with AltGr+Z.
        var alt = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (e.Key == VirtualKey.Enter && ctrl) InsertBreak(words.Slide, box.SelectionStart);
        else if (e.Key == VirtualKey.Z && ctrl && !alt) UndoInBox(words.Slide);
        else if (e.Key == VirtualKey.Y && ctrl && !alt) UndoStack.Edit.Redo();
        else if (e.Key == VirtualKey.Up && !ctrl && box.SelectionLength == 0 && box.SelectionStart == 0 && row > 0) FocusBox(_rows[row - 1].Slide, atEnd: true, FocusState.Keyboard);
        else if (e.Key == VirtualKey.Down && !ctrl && box.SelectionLength == 0 && box.SelectionStart == box.Text.Length && row >= 0 && row < _rows.Count - 1) FocusBox(_rows[row + 1].Slide, atEnd: false, FocusState.Keyboard);
        else return;
        e.Handled = true;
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

    void OnUndo(object sender, RoutedEventArgs e) => UndoStack.Edit.Undo();
    void OnRedo(object sender, RoutedEventArgs e) => UndoStack.Edit.Redo();

    /// <summary>An emptied box is no step yet, because its slide goes only when the operator leaves the box. So the words come back first.</summary>
    void UndoInBox(Slide slide)
    {
        if (_typed.TryGetValue(slide, out var words) && words.Trim().Length == 0)
        {
            _timer.Stop();
            _typed.Remove(slide);
            RefreshBoxes();
        }
        else UndoStack.Edit.Undo();
    }

    void RefreshHistory()
    {
        var h = UndoStack.Edit;
        // A button that goes off gives its focus to the next control. That is a box, and the slides would scroll to it. So the other button takes the focus.
        EdUndo.IsEnabled |= h.CanUndo;
        EdRedo.IsEnabled |= h.CanRedo;
        if (!h.CanUndo && EdUndo.FocusState is not FocusState.Unfocused and var undo) EdRedo.Focus(undo);
        else if (!h.CanRedo && EdRedo.FocusState is not FocusState.Unfocused and var redo) EdUndo.Focus(redo);
        EdUndo.IsEnabled = h.CanUndo;
        EdRedo.IsEnabled = h.CanRedo;
        ToolTipService.SetToolTip(EdUndo, h.CanUndo ? $"Undo {h.UndoName} (Ctrl+Z)" : "Undo (Ctrl+Z)");
        ToolTipService.SetToolTip(EdRedo, h.CanRedo ? $"Redo {h.RedoName} (Ctrl+Y)" : "Redo (Ctrl+Y)");
    }

    // ===== Slide grid (right) =====

    /// <summary>The blocks show what the arrangement plays, repeats included, so an order change shows at once. Blocks with the same slides stay.</summary>
    void RefreshBlocks()
    {
        if (_item is not { } item) return;
        var want = new List<(string Group, List<Slide> Slides, Windows.UI.Color Color)>();
        int places = 0;
        if (Selected is { } arr)
        {
            var groups = item.Slides.GroupBy(s => s.Group).ToDictionary(g => g.Key, g => g.ToList());
            foreach (var g in arr.Order) want.Add(groups.TryGetValue(g, out var slides) ? (g, slides, slides[0].GroupColor) : (g, [], SongEdit.GroupColor(item, g)));
            places = want.Count;
        }
        else
            foreach (var s in item.Slides)
                if (want.Count > 0 && want[^1].Group == s.Group) want[^1].Slides.Add(s);
                else want.Add((s.Group, [s], s.GroupColor));

        var (head, tail) = SameEnds(_blocks.Count, want.Count, (a, b) => _blocks[a].Group == want[b].Group && _blocks[a].Color == want[b].Color && _blocks[a].Slides.SequenceEqual(want[b].Slides));
        for (int i = _blocks.Count - tail - 1; i >= head; i--)
        {
            _blocks[i].Cards.Release();
            _blocks.RemoveAt(i);
            ReflowSlides.Children.RemoveAt(i);
        }
        for (int i = head; i < want.Count - tail; i++)
        {
            var block = MakeBlock(want[i].Group, want[i].Slides, want[i].Color, places > 0);
            _blocks.Insert(i, block);
            ReflowSlides.Children.Insert(i, block.View);
        }
        for (int i = 0; i < _blocks.Count; i++)
        {
            var b = _blocks[i];
            b.At = i;
            b.Cards.Refresh();
            AutomationProperties.SetAutomationId(b.View, $"ReflowBlock{i + 1}");
            AutomationProperties.SetName(b.View, places > 0 ? $"{b.Group}, position {i + 1} of {places}" : b.Group);
            if (b.View.Tag is not Button more) continue;
            AutomationProperties.SetAutomationId(more, $"ReflowBlockMenu{i + 1}");
            AutomationProperties.SetName(more, $"{b.Group}, position {i + 1}, options");
        }
        ReflowEmpty.Visibility = _blocks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Makes one group block: its heading, a menu, and its slides. A block of an arrangement is one place in the order: it can
    /// be dragged, and its keys are Ctrl+Left and Ctrl+Right to move, Delete to remove and Enter to edit the words.
    /// The caller gives the block its place and its names.
    /// </summary>
    Block MakeBlock(string group, List<Slide> slides, Windows.UI.Color color, bool inOrder)
    {
        var body = new StackPanel { Style = S("ReflowBlockBodyStyle") };
        var heading = new StackPanel { Style = S("ReflowBlockHeadingStyle") };
        heading.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse { Style = S("ReflowGroupDotStyle"), Fill = new SolidColorBrush(SlideItem.Readable(color)) });
        heading.Children.Add(new TextBlock { Text = group, Style = S("ReflowGroupLabelStyle") });
        body.Children.Add(heading);
        // The heading names the group, so the cards do not repeat it.
        var cards = new ReflowCards(slides.Select(s => new SlideItem { Slide = s, IsGroupStart = false, IsSelected = ReferenceEquals(s, _focusedSlide) }).ToList(), ReflowCardSize.Value, _shelf);
        body.Children.Add(cards);
        if (slides.Count == 0) body.Children.Add(new TextBlock { Text = "Not in the song, so it plays nothing", Style = S("ReflowMissingGroupStyle") });

        var view = new UserControl { Content = body, Style = S("ReflowBlockStyle") };
        var block = new Block(view, cards, group, slides, color);
        if (!inOrder) return block;
        var menu = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedLeft };
        menu.Opening += (_, _) => FillBlockMenu(menu, block);
        var more = new Button { Style = S("ReflowBlockMenuStyle"), Content = new FontIcon { Glyph = "\uE712", FontSize = 14 }, Flyout = menu };
        ToolTipService.SetToolTip(more, "Repeat, move or remove this group");
        heading.Children.Add(more);
        view.Tag = more;
        view.ContextFlyout = menu;
        view.IsTabStop = true;
        view.CanDrag = true;
        view.DragStarting += (_, e) => { _dragFrom = block.At; e.Data.RequestedOperation = DataPackageOperation.Move; view.Opacity = 0.4; };
        view.DropCompleted += (_, _) => { view.Opacity = 1; EndDrag(); };
        view.KeyDown += (_, e) => OnBlockKeyDown(e, block);
        return block;
    }

    void FillBlockMenu(MenuFlyout menu, Block block)
    {
        int at = block.At;
        menu.Items.Clear();
        menu.Items.Add(Item("Repeat group", "\uE8EE", "ReflowBlockRepeat", true, () => EditOrder("Repeat group", at + 1, order => order.Insert(at + 1, block.Group))));
        menu.Items.Add(Item("Move earlier", "\uE72B", "ReflowBlockEarlier", at > 0, () => MoveBlock(at, at - 1)));
        menu.Items.Add(Item("Move later", "\uE72A", "ReflowBlockLater", at < _blocks.Count - 1, () => MoveBlock(at, at + 1)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item("Remove from order", "\uE711", "ReflowBlockRemove", true, () => RemoveBlock(at)));
    }

    void OnBlockKeyDown(KeyRoutedEventArgs e, Block block)
    {
        int at = block.At;
        // Keys on the menu button inside the block belong to the button.
        if (!ReferenceEquals(e.OriginalSource, block.View)) return;
        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (e.Key == VirtualKey.Delete) RemoveBlock(at);
        else if (ctrl && e.Key == VirtualKey.Left) MoveBlock(at, at - 1);
        else if (ctrl && e.Key == VirtualKey.Right) MoveBlock(at, at + 1);
        else if (e.Key == VirtualKey.Enter && block.Slides.Count > 0) FocusWords(block.Slides[0]);
        else return;
        e.Handled = true;
    }

    /// <summary>Marks the cards of the slide being edited and brings the first one into view.</summary>
    void MarkCards(Slide? slide)
    {
        _focusedSlide = slide;
        bool isFirst = true;
        foreach (var cards in _blocks.Select(b => b.Cards))
            for (int i = 0; i < cards.Items.Count; i++)
            {
                cards.Items[i].IsSelected = slide is not null && ReferenceEquals(cards.Items[i].Slide, slide);
                if (cards.Items[i].IsSelected && isFirst) { cards.BringIntoView(i); isFirst = false; }
            }
    }

    /// <summary>Puts the caret at the end of a slide's words.</summary>
    void FocusWords(Slide slide) => FocusBox(slide, atEnd: true, FocusState.Programmatic);

    /// <summary>Puts the caret in a slide's words. A slide far from the view has no box yet, so this makes it first and gives it a place.</summary>
    void FocusBox(Slide slide, bool atEnd, FocusState state)
    {
        if (RowOf(slide) is not (>= 0 and var row)) return;
        _next = row;
        var words = (ReflowWords)SlideBoxes.GetOrCreateElement(row);
        words.UpdateLayout();
        words.StartBringIntoView();
        words.Box.Focus(state);
        _next = -1;
        words.Box.SelectionStart = atEnd ? words.Box.Text.Length : 0;
        // Not only by the event of the focus: the box can have the focus already.
        _lastBox = words;
        MarkCards(slide);
    }

    // ===== Dragging a block =====

    /// <summary>The place in the order where a drop at this point puts the block, and the block and side to draw the line at.</summary>
    (int To, int Beside, bool After) DropPlace(Point p)
    {
        var bounds = _blocks.Select(b => b.View).Select(b => b.TransformToVisual(ReflowSlides).TransformBounds(new Rect(0, 0, b.ActualWidth, b.ActualHeight))).ToList();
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
        var block = _blocks[beside].View;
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
        RefreshBlocks();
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
        DispatcherQueue.TryEnqueue(() => _blocks.ElementAtOrDefault(Math.Min(focus, _blocks.Count - 1))?.View.Focus(FocusState.Programmatic));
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
