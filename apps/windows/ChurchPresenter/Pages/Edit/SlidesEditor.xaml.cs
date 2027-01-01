using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using System.ComponentModel;
using Windows.UI;

namespace ChurchPresenter.Pages.Edit;

/// <summary>
/// The Slides editor: slides and objects on the left, the canvas and notes in the middle, and a context-aware inspector on the right.
/// Every change goes through UndoStack.Edit, so Undo and Redo cover slide edits, objects and presentation settings.
/// </summary>
public sealed partial class SlidesEditor : UserControl, IEditorView
{

    ServiceItem? _item;
    Slide? _slide;
    CanvasObject? _obj;
    int _index;
    /// <summary>A drag in the list changes the order here first, and then the slides follow.</summary>
    System.Collections.ObjectModel.ObservableCollection<SlideItem> _rows = [];
    readonly TypedText _title;
    // Set while code fills a control, so the control's own events do not write back.
    bool _syncing, _hooked, _scaleDirty;
    double _scaleStart = 1;

    public SlidesEditor()
    {
        InitializeComponent();
        Switch.Current = PresentationView.Slides;
        SlideCanvas.SelectionChanged += (_, o) => SetObject(o);
        SlideCanvas.Connect(ObjList, ObjInspector, Zoom, Tools, Versions, HoldTo.Middle);
        Versions.Picked += ShowObjects;
        Builds.Picked += o => SlideCanvas.Selection.Only(SlideCanvas.Objects?.FirstOrDefault(x => x.Whole == o));
        // Before the list, which has its own use for the arrow keys.
        SlideList.PreviewKeyDown += OnSlideKey;
        _notesRest = Ui.Pause(1000, KeepNotes);
        _title = TypedText.Name(PresTitle, () => _item?.Title, _ => false, to => { if (_item is { } item) Commit("Rename", item.Title, to, v => Library.Rename(item, v)); });
        PresSize.Picked += size => { if (_item is { } item) SlideSize.Change(item, size); };
        Insert.Inserted += AddObject;
        // The slider thumb captures the pointer and may mark the release handled, so listen for handled events too.
        PresTextScale.AddHandler(PointerCaptureLostEvent, new PointerEventHandler((_, _) => CommitScale()), true);
        Loaded += (_, _) => { Hook(); Reload(); };
        Unloaded += (_, _) => Unhook();
    }

    public void Activated() { Switch.Current = PresentationView.Slides; Hook(); Reload(); }

    static Visibility Vis(bool on) => on ? Visibility.Visible : Visibility.Collapsed;

    // ---- Hooks and reload ----

    void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        EditSession.CurrentItemChanged += OnItemChanged;
        UndoStack.Edit.Changed += OnUndoChanged;
        UndoStack.Edit.Settling += KeepNotes;
    }

    // Events from shared singletons would keep this editor alive and run for a page that is gone.
    void Unhook()
    {
        if (!_hooked) return;
        _hooked = false;
        KeepNotes();
        EditSession.CurrentItemChanged -= OnItemChanged;
        UndoStack.Edit.Changed -= OnUndoChanged;
        UndoStack.Edit.Settling -= KeepNotes;
        AttachItem(null);
        AttachSlide(null);
    }

    void OnItemChanged() => Reload();

    void Reload()
    {
        var item = EditSession.CurrentItem;
        AttachItem(item);
        var pending = PendingSlide;
        PendingSlide = null;
        bool asked = pending is not null && item is not null && item.Slides.Contains(pending);
        RebuildRows(asked ? pending : _slide);
        if (asked) ShowSlideTab();
        RefreshPlacement();
    }

    // The Edit page builds this editor before it is in the window. A SelectorBar that is not in the window yet applies
    // its XAML selection (Presentation) when it loads, so the Slide tab is set again after the bar's first layout.
    void ShowSlideTab()
    {
        InsPresentationTab.IsSelected = false;
        InsSlideTab.IsSelected = true;
        if (InsTabs.IsLoaded) return;
        void OnLoaded(object sender, RoutedEventArgs e)
        {
            InsTabs.Loaded -= OnLoaded;
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => InsTabs.SelectedItem = InsSlideTab);
        }
        InsTabs.Loaded += OnLoaded;
    }
    /// <summary>A library item cannot go live until it is in the service, so its header offers that step instead.</summary>
    void RefreshPlacement()
    {
        var inLibrary = _item is not null && Library.IsOpened(_item);
        EdAddToService.Visibility = inLibrary ? Visibility.Visible : Visibility.Collapsed;
        EdShowSlide.Visibility = inLibrary ? Visibility.Collapsed : Visibility.Visible;
        if (_slide is not null) EdShowSlide.IsEnabled = LiveState.Current.Slides.Contains(_slide);
    }

    void OnAddToService(object sender, RoutedEventArgs e)
    {
        if (_item is not null) EditSession.AddToService(_item);
    }

    void AttachItem(ServiceItem? item)
    {
        if (ReferenceEquals(_item, item)) return;
        _title.Commit();
        KeepNotes();
        if (_item is not null) { _item.SlidesChanged -= OnSlidesChanged; _item.PropertyChanged -= OnItemChanged; }
        _item = item;
        if (item is not null) { item.SlidesChanged += OnSlidesChanged; item.PropertyChanged += OnItemChanged; }
    }

    void AttachSlide(Slide? slide)
    {
        if (ReferenceEquals(_slide, slide)) return;
        KeepNotes();
        if (_slide is not null) _slide.PropertyChanged -= OnSlideProperty;
        _slide = slide;
        if (slide is not null) slide.PropertyChanged += OnSlideProperty;
    }

    void OnSlidesChanged() => RebuildRows(_slide);

    void OnSlideProperty(object? sender, PropertyChangedEventArgs e)
    {
        UpdateFit();
        RefreshSlideButtons();
        RefreshPosition();
    }

    void OnUndoChanged()
    {
        RefreshPlacement();
        if (_item is null || _slide is null) return;
        ShowObjects();
        RefreshUndoButtons();
        RefreshSlideButtons();
        UpdateFit();
        FillInspector();
        ShowNotes(_slide);
        // An undone text size changes no object, so the canvas does not redraw by itself.
        SlideCanvas.Redraw();
    }

    // ---- Header ----

    void RefreshUndoButtons()
    {
        var undo = UndoStack.Edit;
        EdUndo.IsEnabled = undo.CanUndo;
        EdRedo.IsEnabled = undo.CanRedo;
        ToolTipService.SetToolTip(EdUndo, undo.CanUndo ? $"Undo {undo.UndoName} (Ctrl+Z)" : "Undo (Ctrl+Z)");
        ToolTipService.SetToolTip(EdRedo, undo.CanRedo ? $"Redo {undo.RedoName} (Ctrl+Y)" : "Redo (Ctrl+Y)");
    }

    void OnUndo(object sender, RoutedEventArgs e) => UndoStack.Edit.Undo();
    void OnRedo(object sender, RoutedEventArgs e) => UndoStack.Edit.Redo();

    void OnShowSlide(object sender, RoutedEventArgs e)
    {
        if (_slide is null) return;
        int index = LiveState.Current.Slides.IndexOf(_slide);
        if (index < 0) return;
        LiveState.Current.TakeSlide(index);
        UpdateLive();
    }

    // ---- Slide list ----

    void RebuildRows(Slide? keep)
    {
        if (_item is not { Slides.Count: > 0 } item) return;
        var picked = Picked;
        // New rows drop the focus, and the keys must go on in the list, for example after an undo.
        bool keys = SlideList.FocusState != FocusState.Unfocused || XamlRoot is { } root && FocusManager.GetFocusedElement(root) is ListViewItem { Content: SlideItem };
        _syncing = true;
        _rows = new(item.Slides.Select(s => new SlideItem { Slide = s }));
        SlideList.ItemsSource = _rows;
        _syncing = false;
        var pick = keep is not null && item.Slides.Contains(keep) ? keep : item.Slides[Math.Clamp(_index, 0, item.Slides.Count - 1)];
        SelectSlide(pick, picked.Contains(pick) ? picked : null);
        if (keys) FocusRow();
    }

    /// <summary>The selected slides, in the order of the presentation. The commands of the list are for all of them.</summary>
    List<Slide> Picked => SlideList.SelectedItems.OfType<SlideItem>().Select(r => r.Slide).OrderBy(s => _item?.Slides.IndexOf(s) ?? 0).ToList();

    /// <summary>Shows a slide in the editor.</summary>
    /// <param name="with">All slides that are selected then, this one too; null for only this one.</param>
    void SelectSlide(Slide slide, IReadOnlyCollection<Slide>? with = null)
    {
        if (_item is null) return;
        bool same = ReferenceEquals(slide, _slide);
        AttachSlide(slide);
        _index = _item.Slides.IndexOf(slide);
        var row = _rows.FirstOrDefault(r => ReferenceEquals(r.Slide, slide));
        _syncing = true;
        // A list with several selected rows has the first of them as its selected one, so the others come after it.
        if (with is null || with.Count < 2) { if (SlideList.SelectedItems.Count != 1 || SlideList.SelectedItem != row) SlideList.SelectedItem = row; }
        else if (!Picked.ToHashSet().SetEquals(with)) { SlideList.SelectedItems.Clear(); foreach (var r in _rows.Where(r => with.Contains(r.Slide))) SlideList.SelectedItems.Add(r); }
        _syncing = false;
        MarkRows();
        UpdateLive();
        if (row is not null) SlideList.ScrollIntoView(row);
        BindSlide(slide, same);
    }

    void MarkRows()
    {
        var picked = SlideList.SelectedItems.OfType<SlideItem>().ToHashSet();
        foreach (var r in _rows) r.IsSelected = picked.Contains(r);
    }

    /// <summary>Selects what an edit made or moved, and the keys stay in the list.</summary>
    void Pick(IReadOnlyList<Slide> slides)
    {
        if (slides.Count == 0 || _item?.Slides.Contains(slides[0]) != true) return;
        SelectSlide(slides[0], slides);
        FocusRow();
    }

    void FocusRow() => DispatcherQueue.TryEnqueue(() => (_rows.FirstOrDefault(r => r.Slide == _slide) is { } row ? SlideList.ContainerFromItem(row) as Control : null)?.Focus(FocusState.Programmatic));

    /// <summary>Shows the objects as the chosen screens have them. The same object stays selected.</summary>
    void ShowObjects()
    {
        if (_slide is not { } slide) return;
        Versions.Layer = _item is { } shown ? LiveState.Current.LayerOf(shown).Key : "slide";
        Versions.Show(slide, slide.Objects);
        if (!ReferenceEquals(SlideCanvas.Objects, Versions.Objects)) SlideCanvas.Objects = Versions.Objects;
        if (!ReferenceEquals(ObjList.Objects, Versions.Objects)) ObjList.Objects = Versions.Objects;
        if (Versions.Here(_obj) is var here && here != _obj) SetObject(here);
    }

    void BindSlide(Slide slide, bool same)
    {
        SlideCanvas.FrameSize = slide.Size;
        SlideCanvas.Behind = b => b.Behind(slide, Versions.Set, isAlone: true);
        ShowObjects();
        if (!same) SetObject(null);
        ShowNotes(slide);
        RefreshUndoButtons();
        RefreshSlideButtons();
        RefreshPosition();
        UpdateFit();
        FillInspector();
    }

    void UpdateLive()
    {
        var live = LiveState.Current;
        foreach (var r in _rows) r.IsLive = live.SlidesTaken.Contains(r.Slide);
    }

    void OnSlideSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || SlideList.SelectedItems.Count == 0) return;
        // The editor shows the slide that was picked last. It goes to another one only when that is not selected any more.
        var picked = Picked;
        var show = e.AddedItems.OfType<SlideItem>().LastOrDefault()?.Slide ?? (_slide is { } now && picked.Contains(now) ? now : picked[0]);
        if (show != _slide) SelectSlide(show, picked); else { MarkRows(); RefreshSlideButtons(); }
    }

    // ---- Slide commands ----

    void RefreshSlideButtons()
    {
        if (_item is null || _slide is null) return;
        int count = _item.Slides.Count;
        bool words = !_slide.IsMedia;
        var picked = Picked;
        bool many = picked.Count > 1;
        SlideSplit.IsEnabled = words && !many && MiddleLine(_slide.Text) > 0;
        SlideMerge.IsEnabled = words && (many || _index > 0);
        SlideUp.IsEnabled = !picked.Contains(_item.Slides[0]);
        SlideDown.IsEnabled = !picked.Contains(_item.Slides[^1]);
        SlideDelete.IsEnabled = count > Math.Max(1, picked.Count);
        void Say(Button b, string one, string all) { var text = many ? string.Format(all, picked.Count) : one; ToolTipService.SetToolTip(b, text); AutomationProperties.SetName(b, text); }
        Say(SlideDuplicate, "Duplicate slide (Ctrl+D)", "Duplicate {0} slides (Ctrl+D)");
        Say(SlideMerge, "Merge with the slide before", "Merge {0} slides");
        Say(SlideUp, "Move up (Alt+Up)", "Move {0} slides up (Alt+Up)");
        Say(SlideDown, "Move down (Alt+Down)", "Move {0} slides down (Alt+Down)");
        Say(SlideDelete, "Delete slide (Delete)", "Delete {0} slides (Delete)");
        SlideDuplicate.IsEnabled = words;
        EdShowSlide.IsEnabled = LiveState.Current.Slides.Contains(_slide);
    }

    /// <summary>The caret at the line break that halves the lines, or 0 for a slide of one line.</summary>
    static int MiddleLine(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        return string.Join('\n', lines.Take(lines.Length / 2)).Length;
    }

    void RefreshPosition()
    {
        if (_item is null || _slide is null) return;
        PositionText.Text = $"Slide {_index + 1} of {_item.Slides.Count} · {_slide.Group}{(SlideList.SelectedItems.Count is > 1 and var n ? $" · {n} selected" : "")}";
    }

    void UpdateFit()
    {
        bool bad = _item is not null && _slide is not null && SongEdit.TooLong(_item, 40, 4).Contains(_slide);
        FitWarning.Visibility = Vis(bad);
        if (!bad || _slide is null) return;
        FitText.Text = FitReason(_slide.Text);
        AutomationProperties.SetName(FitWarning, FitText.Text);
    }

    static string FitReason(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var reasons = new List<string>();
        if (lines.Any(l => l.Length > 40)) reasons.Add("Line longer than 40 characters");
        if (lines.Length > 4) reasons.Add("More than 4 lines");
        return string.Join(" · ", reasons);
    }

    /// <summary>Shows the choice on a button, and names the button with its label, which is only a text above it.</summary>
    static void Say(ContentControl button, string label, string choice)
    {
        button.Content = choice;
        AutomationProperties.SetName(button, $"{label}: {choice}");
    }

    // ---- Notes ----

    /// <summary>The slide whose notes the user types, with its notes from before. A pause of the typing ends the step.</summary>
    (Slide Slide, string Was)? _noted;
    readonly DispatcherTimer _notesRest;

    // A TextBox has "\r" for a line break.
    string NotesText => SlideNotes.Text.Replace("\r\n", "\n").Replace('\r', '\n');

    void ShowNotes(Slide slide) { if (NotesText != slide.Notes) SlideNotes.Text = slide.Notes; }

    /// <summary>The event comes a moment after the change, also when another slide shows here, so it says nothing when the slide has these notes.</summary>
    void OnNotesChanged(object sender, TextChangedEventArgs e)
    {
        if (_slide is not { } slide || SlideNotes.FocusState == FocusState.Unfocused || NotesText is var text && text == slide.Notes) return;
        _noted ??= (slide, slide.Notes);
        slide.Notes = text;
        _notesRest.Stop();
        _notesRest.Start();
    }

    void OnNotesLeft(object sender, RoutedEventArgs e) => KeepNotes();

    void KeepNotes()
    {
        _notesRest.Stop();
        if (_noted is not var (slide, was)) return;
        _noted = null;
        var now = slide.Notes;
        if (now != was) UndoStack.Edit.Record("Change notes", () => slide.Notes = now, () => slide.Notes = was);
    }

    // Slide edits change order and groups, so one snapshot before and one after make each a single undo step.
    void Edit(string name, Func<Slide?> op)
    {
        if (_item is not { } item) return;
        var before = SongEdit.Take(item);
        SongEdit.Snapshot? after = null;
        Slide? made = null;
        UndoStack.Edit.Do(name,
            () => { if (after is null) { made = op(); after = SongEdit.Take(item); } else SongEdit.Restore(item, after); },
            () => SongEdit.Restore(item, before));
        if (made is not null && item.Slides.Contains(made)) SelectSlide(made);
    }

    void OnSlideOp(string name, Func<ServiceItem, Slide, Slide?> op)
    {
        if (_item is { } item && _slide is { } slide) Edit(name, () => op(item, slide));
    }

    void OnSlideNew(object sender, RoutedEventArgs e) => OnSlideOp("New slide", SongEdit.InsertAfter);
    void OnSlideDuplicate(object sender, RoutedEventArgs e) => Pick(SlideEdits.Duplicate(Picked));
    void OnSlideSplit(object sender, RoutedEventArgs e) => OnSlideOp("Split slide", (i, s) => SongEdit.Split(i, s, MiddleLine(s.Text)));
    void OnSlideUp(object sender, RoutedEventArgs e) => SlideEdits.Shift(Picked, up: true);
    void OnSlideDown(object sender, RoutedEventArgs e) => SlideEdits.Shift(Picked, up: false);
    void OnSlideDelete(object sender, RoutedEventArgs e) => DeleteSlides("Delete");

    void OnSlideMerge(object sender, RoutedEventArgs e)
    {
        if (Picked is not { Count: > 0 } picked) return;
        if (SlideEdits.Merge(picked, out var why) is { } kept) SelectSlide(kept); else LiveState.Current.Announce($"Merge did nothing: {why}");
    }

    void DeleteSlides(string verb)
    {
        if (_item is not { } item || Picked is not { Count: > 0 } picked) return;
        if (SlideEdits.WhyKeep(picked) is { } why) { LiveState.Current.Announce($"{verb} did nothing: {why}"); return; }
        if (verb == "Cut" && !SlideClipboard.Copy(picked)) return;
        // The next slide comes in their place, or at the end the one before them.
        int at = item.Slides.IndexOf(picked[^1]);
        var next = item.Slides.Skip(at + 1).FirstOrDefault() ?? item.Slides.Take(at).Last(s => !picked.Contains(s));
        SlideEdits.Delete(picked, verb);
        Pick(new[] { next });
    }

    async void PasteSlides()
    {
        if (Picked is [.., var after] && after.Item.HasWords) Pick(await SlideClipboard.PasteAsync(after));
    }

    void OnSlideKey(object sender, KeyRoutedEventArgs e)
    {
        var (key, held) = (e.Key, Ui.HeldModifiers());
        Action? act = held switch
        {
            0 when key == Windows.System.VirtualKey.Delete => () => DeleteSlides("Delete"),
            Windows.System.VirtualKeyModifiers.Menu when key == Windows.System.VirtualKey.Up => () => { SlideEdits.Shift(Picked, up: true); FocusRow(); },
            Windows.System.VirtualKeyModifiers.Menu when key == Windows.System.VirtualKey.Down => () => { SlideEdits.Shift(Picked, up: false); FocusRow(); },
            Windows.System.VirtualKeyModifiers.Control => key switch
            {
                Windows.System.VirtualKey.C => () => SlideClipboard.Copy(Picked), Windows.System.VirtualKey.X => () => DeleteSlides("Cut"), Windows.System.VirtualKey.V => PasteSlides,
                Windows.System.VirtualKey.D => () => Pick(SlideEdits.Duplicate(Picked)), _ => null,
            },
            _ => null,
        };
        if (act is null || _item?.HasWords != true || SlideList.SelectedItems.Count == 0) return;
        e.Handled = true;
        // A held key must not delete slide after slide.
        if (!e.KeyStatus.WasKeyDown || held == Windows.System.VirtualKeyModifiers.Menu) act();
    }

    void OnSlidesReordered(ListViewBase sender, DragItemsCompletedEventArgs e)
    {
        if (_item is not { } item) return;
        var order = _rows.Select(r => r.Slide).ToList();
        if (e.DropResult == Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move && order.Count == item.Slides.Count && order.All(item.Slides.Contains))
        {
            var moved = e.Items.OfType<SlideItem>().Select(r => r.Slide).OrderBy(order.IndexOf).ToList();
            SlideEdits.Arrange(item, order, moved.Count);
            Pick(moved); // The list shows the selected slide, so what the user moved stays in view.
        }
        else RebuildRows(_slide);
    }

    void OnSlideMenu(UIElement sender, ContextRequestedEventArgs e)
    {
        if (_item is not { HasWords: true }) return;
        for (var at = e.OriginalSource as DependencyObject; at is not null; at = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(at))
            if (at is ListViewItem { Content: SlideItem row }) { if (!SlideList.SelectedItems.Contains(row)) SelectSlide(row.Slide); break; }
        if (Picked is not { Count: > 0 } picked) return;
        e.Handled = true;
        string Of(string text) => picked.Count == 1 ? text : $"{text} {picked.Count} slides";
        MenuFlyoutItem One(string text, string glyph, string key, bool enabled, Action act) { var item = BinMenu.Command(text, glyph, enabled, act); item.KeyboardAcceleratorTextOverride = key; return item; }
        var why = SlideEdits.WhyKeep(picked);
        var menu = new MenuFlyout();
        menu.Items.Add(One(why is null ? Of("Cut") : $"{Of("Cut")} ({why})", "\uE8C6", "Ctrl+X", why is null, () => DeleteSlides("Cut")));
        menu.Items.Add(One(Of("Copy"), "\uE8C8", "Ctrl+C", true, () => SlideClipboard.Copy(picked)));
        menu.Items.Add(One("Paste after", "\uE77F", "Ctrl+V", SlideClipboard.HasSlides, PasteSlides));
        menu.Items.Add(One(Of("Duplicate"), "\uF413", "Ctrl+D", true, () => OnSlideDuplicate(this, new())));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(One("New slide after", "\uE710", "", true, () => OnSlideNew(this, new())));
        menu.Items.Add(One(picked.Count > 1 ? Of("Merge") : "Merge with the slide before", "\uEA3C", "", SlideMerge.IsEnabled, () => OnSlideMerge(this, new())));
        menu.Items.Add(One("Move up", "\uE74A", "Alt+Up", SlideUp.IsEnabled, () => OnSlideUp(this, new())));
        menu.Items.Add(One("Move down", "\uE74B", "Alt+Down", SlideDown.IsEnabled, () => OnSlideDown(this, new())));
        menu.Items.Add(new MenuFlyoutSeparator());
        bool on = picked.Any(s => s.IsEnabled);
        menu.Items.Add(BinMenu.Command(Of(on ? "Disable" : "Enable"), on ? "\uE733" : "\uE73E", true, () => SlideEdits.SetEnabled(picked, !on)));
        menu.Items.Add(One(why is null ? Of("Delete") : $"{Of("Delete")} ({why})", "\uE74D", "Delete", why is null, () => DeleteSlides("Delete")));
        var spot = e.TryGetPosition(SlideList, out var p) ? p : new(24, 24);
        menu.ShowAt(SlideList, new FlyoutShowOptions { Position = spot });
    }

    // ---- Objects ----

    void SetObject(CanvasObject? o)
    {
        _obj = o;
        SlideCanvas.SelectedObject = o;
        PanelDocument.Visibility = Vis(o is null);
        ApplyPanel.Visibility = Vis(o is { IsSlideText: true });
    }

    void AddObject(CanvasObject obj)
    {
        if (_slide is null || Versions.Objects is not { } list) return;
        SlideSize.Fit(obj, SlideSize.Normal, _slide.Size).Among(list, _slide.Size);
        // A shader fills the frame, so it goes behind the words, as on a theme slide. On top it would hide them.
        int at = obj.Kind == CanvasKind.Shader ? CanvasObject.BackgroundPlace(list) : list.Count;
        UndoStack.Edit.Do($"Add {obj.Name}", () => list.Insert(Math.Min(at, list.Count), obj), () => list.Remove(obj));
        SetObject(obj);
        SlideCanvas.TypeNew(obj);
    }

    void OnApplyStyle(object sender, RoutedEventArgs e)
    {
        if (_item is not { } item || _slide is not { } slide || _obj is not { IsSlideText: true } source) return;
        var scope = ApplyScope.SelectedIndex == 0 ? item.Slides.Where(s => s.Group == slide.Group) : item.Slides;
        // The style that some screens have goes to the other slides for the same screens.
        var saved = scope.Select(WordsOf).OfType<CanvasObject>().Select(w => source.VersionOf is { } set ? w.VersionFor(set) : w).Where(w => !ReferenceEquals(w, source)).Select(w => (Words: w, Style: w.Clone())).ToList();
        var style = source.Clone();
        UndoStack.Edit.Do("Apply style",
            () => saved.ForEach(p => p.Words.CopyStyleFrom(style, true)),
            () => saved.ForEach(p => p.Words.CopyStyleFrom(p.Style, true)));
    }

    static CanvasObject? WordsOf(Slide s) => s.Objects.FirstOrDefault(o => o.IsSlideText);

    // ---- Inspector, no object picked ----

    void OnInspectorTab(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (SlideScroll is null || PresScroll is null) return;
        bool presentation = ReferenceEquals(sender.SelectedItem, InsPresentationTab);
        PresScroll.Visibility = Vis(presentation);
        SlideScroll.Visibility = Vis(!presentation);
    }

    void FillInspector()
    {
        if (_item is null || _slide is null) return;
        _syncing = true;
        FillPresentation(_item);
        FillSlideTab(_item, _slide);
        _syncing = false;
    }

    void OnSongVersions(object? sender, object e)
    {
        if (sender is not MenuFlyout menu || _item is not { } item) return;
        menu.Items.Clear();
        foreach (var version in SongVersions.Of(item))
        {
            var choice = new RadioMenuFlyoutItem { Text = SongVersions.Label(version), GroupName = "songversion", IsChecked = version.Id == item.Id };
            choice.Click += (_, _) => { if (version.Id != item.Id) EditPage.Open(EditSession.TextItems.FirstOrDefault(i => i.Id == version.Id) ?? Library.Open(version)); };
            menu.Items.Add(choice);
        }
    }

    void FillPresentation(ServiceItem item)
    {
        _title.Show(item.Title);
        var version = SongVersions.LabelOf(item);
        SongVersionPanel.Visibility = Vis(version.Length > 0);
        if (version.Length > 0) Say(PresVersion, "Version", version);
        ArrangementPanel.Visibility = Vis(item.IsSong);
        if (item.IsSong)
        {
            SongEdit.EnsureArrangements(item);
            SetChoices(PresArrangement, item.Arrangements.Select(a => a.Name).ToList(), item.Arrangement);
        }
        Say(PresTheme, "Theme", ThemeCatalog.TextOf(item.Theme));
        PresSize.Show(item.Size);
        PresTextScale.Value = Math.Round(item.TextScale * 100);
        PresTextScale.Header = $"Text size · {PresTextScale.Value}%";
        _scaleStart = item.TextScale;
        _scaleDirty = false;
        PresTransition.Place = TransitionPlace.Of(item);
        PlacePanel.Visibility = Vis(item.HasWords);
        ShowPlace(item);
    }

    void ShowPlace(ServiceItem item)
    {
        var layer = LiveState.Current.LayerOf(item);
        (PlaceIcon.Glyph, PlaceText.Text, PlaceHelp.Text) = (layer.Glyph, layer.Name, PlaceMenu.HelpOf(layer));
        AutomationProperties.SetName(PresPlace, $"Layer on the screens, {layer.Name}");
        // The screens that a slide can look different for are those that show its layer.
        if (Versions.Layer != layer.Key) ShowObjects();
    }

    void OnPlaceMenu(object sender, object e)
    {
        if (sender is not MenuFlyout menu || _item is not { } item) return;
        menu.Items.Clear();
        PlaceMenu.Fill(menu.Items, item, PresPlace);
    }

    void OnItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName == nameof(ServiceItem.PlaceTip) && _item is { } item) ShowPlace(item); }

    // A ComboBox rebuilt inside its own SelectionChanged misbehaves, so the list is only rewritten when it differs.
    static void SetChoices(ComboBox box, IReadOnlyList<string> names, string selected)
    {
        if (!box.Items.OfType<string>().SequenceEqual(names))
        {
            box.Items.Clear();
            foreach (var n in names) box.Items.Add(n);
        }
        int index = names.ToList().IndexOf(selected);
        if (box.SelectedIndex != index) box.SelectedIndex = index;
    }

    void FillSlideTab(ServiceItem item, Slide slide)
    {
        var label = slide.SlideLabel.Length > 0 ? slide.SlideLabel : NoLabel;
        SetChoices(SlideLabelBox, new[] { NoLabel }.Concat(LabelCatalog.All.Select(l => l.Name).Union(item.Slides.Select(s => s.SlideLabel).Where(l => l.Length > 0))).ToList(), label);
        if (SlideLabelBox.Text != label) SlideLabelBox.Text = label;
        SetChoices(SlideGroupBox, GroupCatalog.Choices(item), slide.Group);
        SlideThemePanel.Visibility = Vis(item.HasWords);
        Say(SlideTheme, "Theme slide", slide.Theme.Length > 0 ? ThemeCatalog.TextOf(slide.Theme) : ThemeCatalog.For(item.Theme, slide) is { } match ? $"As the presentation ({match.Name})" : "No theme");
        SlideEnabled.IsOn = slide.IsEnabled;
        if (SlideHotKey.Text != slide.KeyText) SlideHotKey.Text = slide.KeyText;
        HotKeyNote.Text = Shortcuts.SlideNote(slide) ?? "";
        HotKeyWarning.Visibility = Ui.Has(HotKeyNote.Text);
        HotKeyHelp.Visibility = HotKeyNote.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        Say(SlideBackground, "Background", BackgroundOf(slide));
        SlideTransition.Place = TransitionPlace.Of(new[] { slide });
        Builds.Show(slide.Objects);
        FillActions(slide);
    }

    static string BackgroundOf(Slide slide)
    {
        if (slide.Media is { } m) return string.Join(" · ", new[] { m.KindName, m.Name, m.Length }.Where(x => x.Length > 0));
        return slide.Shader.Length > 0 ? $"Shader · {slide.Shader}" : "Theme background";
    }

    /// <summary>The shader behind the words. A media action of the slide covers it, so the menu says so.</summary>
    void OnBackgroundMenuOpening(object sender, object e)
    {
        BackgroundMenu.Items.Clear();
        if (_slide is not { } slide || _item is not { } item) return;
        if (slide.Media is not null)
        {
            BackgroundMenu.Items.Add(new MenuFlyoutItem { Text = "The media action of the slide covers the background", IsEnabled = false });
            BackgroundMenu.Items.Add(new MenuFlyoutSeparator());
        }
        foreach (var name in ShaderCatalog.Backgrounds.Select(b => b.Name).Prepend(""))
        {
            var choice = new RadioMenuFlyoutItem { Text = name.Length == 0 ? "Theme background" : name, GroupName = "SlideShader", IsChecked = name == slide.Shader };
            choice.Click += (_, _) => Commit("Change background", slide.Shader, name, v => slide.Shader = v);
            BackgroundMenu.Items.Add(choice);
        }
        BackgroundMenu.Items.Add(new MenuFlyoutSeparator());
        BackgroundMenu.Items.Add(BinMenu.Command("All backgrounds…", Glyphs.Shader, true, () => DispatcherQueue.TryEnqueue(() => { BackgroundGallery.Fill(); FlyoutBase.ShowAttachedFlyout(SlideBackground); })));
        BackgroundMenu.Items.Add(BinMenu.Command("Use on all slides", "\uE8C8", item.Slides.Any(s => s.Shader != slide.Shader), () =>
        {
            var (name, before) = (slide.Shader, item.Slides.Select(s => (Slide: s, s.Shader)).ToList());
            UndoStack.Edit.Do("Change background of all slides", () => before.ForEach(b => b.Slide.Shader = name), () => before.ForEach(b => b.Slide.Shader = b.Shader));
        }));
        if (ShaderCatalog.Find(slide.Shader) is { } shader) BackgroundMenu.Items.Add(BinMenu.Command($"Edit {shader.Name}", "\uE70F", true, () => EditPage.Open(shader)));
    }

    /// <summary>A slide uses a background of the library, so one of the app goes into the library first.</summary>
    void OnBackgroundPicked(EffectTile tile)
    {
        BackgroundFlyout.Hide();
        if (_slide is not { } slide) return;
        var name = (tile.Background ?? ShaderCatalog.InLibrary(tile.Effect)).Name;
        Commit("Change background", slide.Shader, name, v => slide.Shader = v);
    }

    void Commit<T>(string name, T before, T after, Action<T> set)
    {
        if (EqualityComparer<T>.Default.Equals(before, after)) return;
        UndoStack.Edit.Do(name, () => set(after), () => set(before));
    }

    void OnArrangementChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || _item is not { } item || PresArrangement.SelectedItem is not string name) return;
        Commit("Change arrangement", item.Arrangement, name, v => { item.Arrangement = v; EditSession.SlidesEdited(item); });
    }

    void OnEditArrangements(object sender, RoutedEventArgs e) => EditPage.Open(EditSession.CurrentItem, PresentationView.Reflow);

    void OnPickTheme(object sender, RoutedEventArgs e) { if (_item is { } item) ThemePicker.Open(PresTheme, item, FlyoutPlacementMode.Left); }
    void OnPickSlideTheme(object sender, RoutedEventArgs e) { if (_slide is { } slide) ThemePicker.Open(SlideTheme, new[] { slide }, side: FlyoutPlacementMode.Left); }

    void OnScaleChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        PresTextScale.Header = $"Text size · {e.NewValue}%";
        if (_syncing || _item is null) return;
        _item.TextScale = e.NewValue / 100;
        SlideCanvas.Redraw();
        _scaleDirty = true;
    }

    void OnScaleLostFocus(object sender, RoutedEventArgs e) => CommitScale();
    void OnScaleKeyUp(object sender, KeyRoutedEventArgs e) => CommitScale();

    // The slider changes the size live; one undo step is recorded when the drag or key press ends.
    void CommitScale()
    {
        if (!_scaleDirty || _item is not { } item) return;
        _scaleDirty = false;
        double before = _scaleStart, after = item.TextScale;
        if (before == after) return;
        _scaleStart = after;
        UndoStack.Edit.Record("Change text size", () => item.TextScale = after, () => item.TextScale = before);
    }

    // ---- Inspector, Slide tab ----

    void OnLabelChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncing && SlideLabelBox.SelectedItem is string label) CommitLabel(label);
    }

    /// <summary>The row that takes the label away. An empty box cannot do that, because the box puts its last text back.</summary>
    const string NoLabel = "No label";

    /// <summary>A label that is typed belongs to this slide only.</summary>
    void OnLabelSubmitted(ComboBox sender, ComboBoxTextSubmittedEventArgs args)
    {
        args.Handled = true;
        if (!_syncing) CommitLabel(args.Text.Trim());
    }

    void CommitLabel(string label)
    {
        if (label.Equals(NoLabel, StringComparison.OrdinalIgnoreCase)) label = "";
        if (_slide is { } s) Commit("Change label", s.SlideLabel, label, v => s.SlideLabel = v);
    }

    void OnEditGroups(object sender, RoutedEventArgs e) => MainWindow.Current?.OpenSettings(typeof(GroupsSettingsPage));

    void OnHotKeyChanging(TextBox sender, TextBoxBeforeTextChangingEventArgs args) => args.Cancel = args.NewText.Length > 0 && Shortcuts.SlideKey(args.NewText) is null;

    /// <summary>The key is one character, so it is whole as soon as it is typed. The next one that is typed replaces it.</summary>
    void OnHotKeyChanged(object sender, TextChangedEventArgs e)
    {
        if (SlideHotKey.FocusState != FocusState.Unfocused) SlideHotKey.SelectAll();
        // The box also changes when another slide shows here, and then it has the key of that slide.
        if (_slide is { } s && Shortcuts.SlideKey(SlideHotKey.Text)?.ToString() is var key && (key ?? "") != s.KeyText) Commit("Change hot key", s.HotKey, key ?? "", v => s.HotKey = v);
    }

    void OnHotKeyFocus(object sender, RoutedEventArgs e) => SlideHotKey.SelectAll();

    void OnEnabledToggled(object sender, RoutedEventArgs e)
    {
        if (!_syncing && _slide is { } s) Commit("Enable or disable slide", s.IsEnabled, SlideEnabled.IsOn, v => s.IsEnabled = v);
    }

    void OnGroupChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncing && SlideGroupBox.SelectedItem is string group) CommitGroup(group);
    }

    void OnGroupSubmitted(ComboBox sender, ComboBoxTextSubmittedEventArgs args)
    {
        args.Handled = true;
        if (!_syncing) CommitGroup(args.Text);
    }

    // ---- Inspector, Slide tab: actions ----

    /// <summary>
    /// A slide that the Show page's "Edit actions…" asks for. The next reload picks it and shows the Slide inspector.
    /// </summary>
    public static Slide? PendingSlide { get; set; }

    // The list shows a copy, so a drag reorders the copy and the slide's own list changes only through an undo step.
    readonly System.Collections.ObjectModel.ObservableCollection<MacroStep> _actionRows = [];

    /// <summary>Shows the slide's actions in the list, and the empty hint when it has none.</summary>
    void FillActions(Slide slide)
    {
        if (SlideActionsList.ItemsSource is null) SlideActionsList.ItemsSource = _actionRows;
        if (!_actionRows.SequenceEqual(slide.Actions.Steps))
        {
            _actionRows.Clear();
            foreach (var a in slide.Actions.Steps) _actionRows.Add(a);
        }
        bool any = slide.Actions.Count > 0;
        SlideActionsList.Visibility = Vis(any);
        SlideNoActions.Visibility = Vis(!any);
        _rows.FirstOrDefault(r => ReferenceEquals(r.Slide, slide))?.RefreshActions();
    }

    /// <summary>Fills the Add menu from the show's current timers, props, looks, messages, macros and media.</summary>
    void OnAddActionOpening(object sender, object e)
    {
        SlideAddActionMenu.Items.Clear();
        if (_slide is not { } slide) return;
        SlideActionMenu.AddChoices(SlideAddActionMenu.Items, LiveState.Current, chosen => SlideActionMenu.SetUp(SlideAddAction, chosen, step =>
        {
            SlideActionMenu.Add(slide, step);
            // A new stage message has no words yet: ask for them at once, under the Add button.
            if (step is StageMessageStep words) SlideActionMenu.EditWords(SlideAddAction, words);
        }));
    }

    /// <summary>Opens a row's menu: Change (the shared menu, replacing this action), Move up, Move down, Remove.</summary>
    void OnActionMore(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: MacroStep step } button || _slide is not { } slide) return;
        var menu = new MenuFlyout();
        SlideActionMenu.AddActionCommands(menu.Items, slide, step, LiveState.Current, button);
        menu.ShowAt(button);
    }

    /// <summary>
    /// A drag in the list has moved an action. Requires: the ListView shows a copy of the list, so the drag changes the
    /// copy. Ensures: the slide's list is put in the copy's order through <see cref="SlideActionList.Move"/>, as one undo step.
    /// </summary>
    void OnActionsReordered(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        if (_slide is not { } slide || args.DropResult != Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move) return;
        if (args.Items.FirstOrDefault() is not MacroStep step) return;
        int to = _actionRows.IndexOf(step);
        if (to >= 0) SlideActionMenu.Move(slide, step, to);
        // A drop that changed nothing still leaves the copy in the slide's order.
        FillActions(slide);
    }

    void CommitGroup(string group)
    {
        group = group.Trim();
        if (_item is not { } item || _slide is not { } slide || group.Length == 0 || group == slide.Group) return;
        Edit("Change group", () => { SongEdit.SetGroup(item, slide, group); return slide; });
    }
}
