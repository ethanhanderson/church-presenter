using ChurchPresenter.Data;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System.Collections.ObjectModel;
using Windows.System;

namespace ChurchPresenter.Pages.Edit;

/// <summary>One group in an arrangement's order, drawn as a chip.</summary>
public sealed class ChipItem
{
    public string Name { get; init; } = "";
    public Brush Fill { get; init; } = null!;
    /// <summary>True when the song no longer has this group, for example after a reflow renamed it.</summary>
    public bool Missing { get; init; }
    public Visibility MissingVisibility => Missing ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>
/// The Reflow editor: one text box per slide on the left, grouped under its group label in slide order, as ProPresenter's
/// Reflow lists them; the live slides and the song's arrangements on the right.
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
    /// <summary>The last slide box that had focus, so the header's "Insert slide break" knows where the caret is.</summary>
    TextBox? _lastBox;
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

    /// <summary>Slides changed. Cards always rebuild; the text reloads only when this editor did not cause the change.</summary>
    void OnSlidesChanged()
    {
        RebuildCards();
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
        ArrangementBox.ItemsSource = item.Arrangements;
        RebuildBoxes(focus: -1);
        RebuildCards();
        RefreshIssues();
        RefreshHistory();
        _wantSelect = null;
        RefreshArrangements();
    }

    // ===== Slide boxes =====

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

    /// <summary>
    /// Builds one section per run of a group: a bar in the group color, the group name and a box for each slide.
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
                run = new StackPanel();
                run.Children.Add(new TextBlock { Text = slide.Group, Style = (Style)Application.Current.Resources["ReflowGroupLabelStyle"] });
                var section = new Grid { Style = (Style)Application.Current.Resources["ReflowGroupStyle"] };
                section.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                section.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                // The group color comes from the song's data, like the slide cards' group bars.
                section.Children.Add(new Microsoft.UI.Xaml.Shapes.Rectangle
                {
                    Style = (Style)Application.Current.Resources["ReflowGroupBarStyle"],
                    Fill = new SolidColorBrush(slide.GroupColor),
                });
                Grid.SetColumn(run, 1);
                section.Children.Add(run);
                AutomationProperties.SetName(section, slide.Group);
                SlideBoxes.Children.Add(section);
            }
            run.Children.Add(MakeRow(i, slide));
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

    Grid MakeRow(int index, Slide slide)
    {
        var row = new Grid { Style = (Style)Application.Current.Resources["ReflowSlideRowStyle"] };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(new TextBlock { Text = (index + 1).ToString(), Style = (Style)Application.Current.Resources["ReflowSlideNumberStyle"] });
        // The style sets AcceptsReturn, so it must come before Text: a single-line box drops the line breaks.
        var box = new TextBox { Style = (Style)Application.Current.Resources["ReflowSlideBoxStyle"] };
        box.FontSize = _fontSize;
        box.Text = slide.Text;
        AutomationProperties.SetAutomationId(box, $"ReflowSlide{index + 1}");
        AutomationProperties.SetName(box, $"Slide {index + 1}, {slide.Group}");
        box.TextChanged += OnBoxTextChanged;
        box.PreviewKeyDown += OnBoxKeyDown;
        box.GotFocus += (_, _) => _lastBox = box;
        box.LostFocus += (_, _) => FlushPending();
        Grid.SetColumn(box, 1);
        row.Children.Add(box);
        _boxes.Add(box);
        return row;
    }

    void RebuildCards()
    {
        if (_item is null) return;
        double offset = ReflowSlides.ScrollView?.VerticalOffset ?? 0;
        ReflowSlides.ItemsSource = _item.Slides.Select(s => new SlideItem { Slide = s }).ToList();
        if (offset <= 0) return;
        // Typing rebuilds the cards often; keep the place the operator was looking at.
        DispatcherQueue.TryEnqueue(() => ReflowSlides.ScrollView?.ScrollTo(0, offset, new ScrollingScrollOptions(ScrollingAnimationMode.Disabled)));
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

    // ===== Arrangements =====

    SongArrangement? Selected => ArrangementBox.SelectedItem as SongArrangement;

    ChipItem? SelectedChip => ArrOrder.SelectedItem as ChipItem;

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
        RefreshSummary();
        RefreshUse();
        RefreshButtons();
    }

    void RebuildChips()
    {
        _chips.Clear();
        if (_item is not { } item || Selected is not { } arr) return;
        var groups = SongEdit.Groups(item);
        foreach (var g in arr.Order)
            _chips.Add(new ChipItem { Name = g, Fill = new SolidColorBrush(SongEdit.GroupColor(item, g)), Missing = !groups.Contains(g) });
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

    void RefreshSummary()
    {
        if (_item is not { } item || Selected is not { } arr) { ArrSummary.Text = ""; return; }
        int count = SongEdit.SlidesOf(item, arr).Count;
        var repeats = arr.Order.GroupBy(g => g).Where(g => g.Count() > 1).Select(g => $"{g.Key} ×{g.Count()}");
        string plays = count == 1 ? "Plays 1 slide" : $"Plays {count} slides";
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
        ArrDelete.IsEnabled = has && count > 1;
        ArrLeft.IsEnabled = at > 0;
        ArrRight.IsEnabled = at >= 0 && at < _chips.Count - 1;
        ArrRemove.IsEnabled = at >= 0;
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

    void OnArrRemove(object sender, RoutedEventArgs e)
    {
        int at = ArrOrder.SelectedIndex;
        if (at < 0) return;
        _wantChip = at;
        EditOrder("Remove group", order => order.RemoveAt(at));
    }

    void OnAddGroup(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: string group }) return;
        int at = ArrOrder.SelectedIndex;
        int insert = at < 0 ? _chips.Count : at + 1;
        _wantChip = insert;
        EditOrder("Add group", order => order.Insert(insert, group));
    }

    /// <summary>Changes the selected arrangement's order as one undo step that restores the previous order.</summary>
    void EditOrder(string name, Action<List<string>> change)
    {
        if (Selected is not { } arr) return;
        var before = arr.Order.ToList();
        var after = before.ToList();
        change(after);
        if (after.SequenceEqual(before)) { _wantChip = -1; RefreshOrder(); return; }
        UndoStack.Edit.Do(name, () => SetOrder(arr, after), () => SetOrder(arr, before));
    }

    void SetOrder(SongArrangement arr, IReadOnlyList<string> order)
    {
        arr.Order.Clear();
        foreach (var g in order) arr.Order.Add(g);
        if (arr.Name == PlayingName) RebuildLiveSlides();
    }

    /// <summary>The Show page plays the arrangement, so it must rebuild its slide list. Not a text change, so the TextBox stays.</summary>
    void RebuildLiveSlides()
    {
        if (_item is { } item) RunOwn(() => EditSession.SlidesEdited(item));
    }

    void OnArrUse(object sender, RoutedEventArgs e)
    {
        if (_item is not { } item || Selected is not { } arr || arr.Name == PlayingName) return;
        string before = item.Arrangement, name = arr.Name;
        UndoStack.Edit.Do("Use arrangement", () => UseArrangement(item, name), () => UseArrangement(item, before));
    }

    void UseArrangement(ServiceItem item, string name)
    {
        item.Arrangement = name;
        RebuildLiveSlides();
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
}
