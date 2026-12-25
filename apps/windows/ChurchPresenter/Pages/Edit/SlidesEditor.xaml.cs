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
    sealed record ThemeChoice(Theme Theme, ThemeSlide Slide);

    ServiceItem? _item;
    Slide? _slide;
    CanvasObject? _obj;
    int _index;
    List<SlideItem> _rows = [];
    List<ThemeChoice> _themes = [];
    // Set while code fills a control, so the control's own events do not write back.
    bool _syncing, _hooked, _scaleDirty;
    double _scaleStart = 1;

    public SlidesEditor()
    {
        InitializeComponent();
        Switch.Current = PresentationView.Slides;
        SlideCanvas.SelectionChanged += (_, o) => SetObject(o);
        ObjInspector.Canvas = SlideCanvas;
        ObjList.SelectionChanged += (_, o) => SetObject(o);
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
    }

    // Events from shared singletons would keep this editor alive and run for a page that is gone.
    void Unhook()
    {
        if (!_hooked) return;
        _hooked = false;
        EditSession.CurrentItemChanged -= OnItemChanged;
        UndoStack.Edit.Changed -= OnUndoChanged;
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
        if (_item is not null) _item.SlidesChanged -= OnSlidesChanged;
        _item = item;
        if (item is not null) item.SlidesChanged += OnSlidesChanged;
    }

    void AttachSlide(Slide? slide)
    {
        if (ReferenceEquals(_slide, slide)) return;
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
        if (_obj is not null && !_slide.Objects.Contains(_obj)) SetObject(null);
        RefreshUndoButtons();
        RefreshSlideButtons();
        UpdateFit();
        FillInspector();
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
        _syncing = true;
        _rows = item.Slides.Select(s => new SlideItem { Slide = s }).ToList();
        SlideList.ItemsSource = _rows;
        _syncing = false;
        var pick = keep is not null && item.Slides.Contains(keep) ? keep : item.Slides[Math.Clamp(_index, 0, item.Slides.Count - 1)];
        SelectSlide(pick);
    }

    void SelectSlide(Slide slide)
    {
        if (_item is null) return;
        bool same = ReferenceEquals(slide, _slide);
        AttachSlide(slide);
        _index = _item.Slides.IndexOf(slide);
        var row = _rows.FirstOrDefault(r => ReferenceEquals(r.Slide, slide));
        _syncing = true;
        SlideList.SelectedItem = row;
        _syncing = false;
        foreach (var r in _rows) r.IsSelected = ReferenceEquals(r, row);
        UpdateLive();
        if (row is not null) SlideList.ScrollIntoView(row);
        BindSlide(slide, same);
    }

    void BindSlide(Slide slide, bool same)
    {
        SlideCanvas.Objects = slide.Objects;
        ObjList.Objects = slide.Objects;
        SlideCanvas.Behind = b => b.Behind(slide);
        if (!same || (_obj is not null && !slide.Objects.Contains(_obj))) SetObject(null);
        _syncing = true;
        if (SlideNotes.Text != slide.Notes) SlideNotes.Text = slide.Notes;
        _syncing = false;
        RefreshUndoButtons();
        RefreshSlideButtons();
        RefreshPosition();
        UpdateFit();
        FillInspector();
    }

    void UpdateLive()
    {
        var live = LiveState.Current;
        foreach (var r in _rows) r.IsLive = ReferenceEquals(r.Slide, live.LiveSlide) || ReferenceEquals(r.Slide, live.Announcement);
    }

    void OnSlideSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || SlideList.SelectedItem is not SlideItem row) return;
        SelectSlide(row.Slide);
    }

    // ---- Slide commands ----

    void RefreshSlideButtons()
    {
        if (_item is null || _slide is null) return;
        int count = _item.Slides.Count;
        bool words = !_slide.IsMedia;
        SlideSplit.IsEnabled = words && MiddleLine(_slide.Text) > 0;
        SlideMerge.IsEnabled = words && _index > 0;
        SlideUp.IsEnabled = _index > 0;
        SlideDown.IsEnabled = _index < count - 1;
        SlideDelete.IsEnabled = count > 1;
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
        PositionText.Text = $"Slide {_index + 1} of {_item.Slides.Count} · {_slide.Group}";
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

    void OnNotesChanged(object sender, TextChangedEventArgs e)
    {
        if (!_syncing && _slide is not null) _slide.Notes = SlideNotes.Text;
    }

    void OnSafeArea(object sender, RoutedEventArgs e) => SlideCanvas.ShowSafeArea = SafeAreaToggle.IsChecked == true;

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
    void OnSlideDuplicate(object sender, RoutedEventArgs e) => OnSlideOp("Duplicate slide", SongEdit.Duplicate);
    void OnSlideSplit(object sender, RoutedEventArgs e) => OnSlideOp("Split slide", (i, s) => SongEdit.Split(i, s, MiddleLine(s.Text)));
    void OnSlideMerge(object sender, RoutedEventArgs e) => OnSlideOp("Merge slides", SongEdit.MergeWithPrevious);
    void OnSlideUp(object sender, RoutedEventArgs e) => OnSlideOp("Move slide up", (i, s) => { SongEdit.Move(i, s, -1); return s; });
    void OnSlideDown(object sender, RoutedEventArgs e) => OnSlideOp("Move slide down", (i, s) => { SongEdit.Move(i, s, 1); return s; });
    void OnSlideDelete(object sender, RoutedEventArgs e) => OnSlideOp("Delete slide", (i, s) => { SongEdit.Remove(i, s); return null; });

    // ---- Objects ----

    void SetObject(CanvasObject? o)
    {
        _obj = o;
        SlideCanvas.SelectedObject = o;
        ObjList.SelectedObject = o;
        ObjInspector.Target = o;
        PanelDocument.Visibility = Vis(o is null);
        PanelObject.Visibility = Vis(o is not null);
        if (o is null) return;
        ObjGlyph.Glyph = o.Glyph;
        ObjName.Text = o.Name;
        ApplyPanel.Visibility = Vis(o.IsSlideText);
    }

    void OnDeselect(object sender, RoutedEventArgs e) => SetObject(null);

    static CanvasObject NewObject(CanvasKind kind, string name, double w, double h) =>
        new() { Kind = kind, Name = name, W = w, H = h, X = (1920 - w) / 2, Y = (1080 - h) / 2 };

    void AddObject(CanvasObject obj)
    {
        if (_slide is not { } slide) return;
        var list = slide.Objects;
        UndoStack.Edit.Do($"Add {obj.Name}", () => list.Add(obj), () => list.Remove(obj));
        SetObject(obj);
    }

    void OnInsertText(object sender, RoutedEventArgs e)
    {
        var o = NewObject(CanvasKind.Text, "Text", 800, 200);
        o.Text = "New text";
        o.FontSize = 72;
        AddObject(o);
    }

    void OnMediaMenuOpening(object sender, object e) => InsertMenus.Media(MediaMenu.Items, InsertMedia);
    void OnShapeGalleryOpening(object sender, object e) => ShapeGallery.Fill();
    void OnShapePicked(EffectTile tile) { ShapeFlyout.Hide(); AddObject(ShaderCatalog.ShapeOf(tile.Effect)); }
    void OnShaderGalleryOpening(object sender, object e) => ShaderGallery.Fill();
    void OnShaderPicked(EffectTile tile) { ShaderFlyout.Hide(); AddObject(InsertMenus.Layer(tile)); }
    void OnShaderOwn() { ShaderFlyout.Hide(); AddObject(InsertMenus.NewCode()); }
    void OnFilterGalleryOpening(object sender, object e) => FilterGallery.Fill();
    void OnFilterPicked(EffectTile tile) { FilterFlyout.Hide(); AddObject(ShaderCatalog.FilterLayer(tile.Name)); }

    void InsertMedia(BinItem i)
    {
        // Half the slide at most, in the shape of the picture.
        double fit = i.Width > 0 && i.Height > 0 ? Math.Min(960.0 / i.Width, 540.0 / i.Height) : 0;
        var o = fit > 0 ? NewObject(CanvasKind.Media, i.Name, i.Width * fit, i.Height * fit) : NewObject(CanvasKind.Media, i.Name, 960, 540);
        o.MediaFile = i.Name;
        AddObject(o);
    }

    void OnApplyStyle(object sender, RoutedEventArgs e)
    {
        if (_item is not { } item || _slide is not { } slide || _obj is not { IsSlideText: true } source) return;
        var scope = ApplyScope.SelectedIndex == 0 ? item.Slides.Where(s => s.Group == slide.Group) : item.Slides;
        var saved = scope.Select(WordsOf).OfType<CanvasObject>().Where(w => !ReferenceEquals(w, source)).Select(w => (Words: w, Style: w.Clone())).ToList();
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

    void FillPresentation(ServiceItem item)
    {
        if (PresTitle.Text != item.Title) PresTitle.Text = item.Title;
        ArrangementPanel.Visibility = Vis(item.IsSong);
        if (item.IsSong)
        {
            SongEdit.EnsureArrangements(item);
            SetChoices(PresArrangement, item.Arrangements.Select(a => a.Name).ToList(), item.Arrangement);
        }
        _themes = ThemeCatalog.All.SelectMany(t => t.Slides.Select(s => new ThemeChoice(t, s))).ToList();
        SetChoices(PresTheme, _themes.Select(c => ThemeCatalog.PathOf(c.Theme, c.Slide)).ToList(), item.Theme);
        PresTextScale.Value = Math.Round(item.TextScale * 100);
        PresTextScale.Header = $"Text size · {PresTextScale.Value}%";
        _scaleStart = item.TextScale;
        _scaleDirty = false;
        PresTransition.Place = TransitionPlace.Of(item);
        PresDestination.Visibility = Vis(item.Kind != ItemKind.Media);
        PresDestination.SelectedIndex = (int)item.Destination;
    }

    void OnDestinationChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncing && _item is { } item && PresDestination.SelectedIndex >= 0) LiveState.Current.SetDestination(item, (Destination)PresDestination.SelectedIndex);
    }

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
        SetChoices(SlideLabelBox, LabelCatalog.All.Select(l => l.Name).Union(item.Slides.Select(s => s.SlideLabel).Where(l => l.Length > 0)).ToList(), slide.SlideLabel);
        if (SlideLabelBox.Text != slide.SlideLabel) SlideLabelBox.Text = slide.SlideLabel;
        SetChoices(SlideGroupBox, GroupCatalog.Choices(item), slide.Group);
        SlideEnabled.IsOn = slide.IsEnabled;
        if (SlideHotKey.Text != slide.KeyText) SlideHotKey.Text = slide.KeyText;
        HotKeyNote.Text = Shortcuts.SlideNote(slide) ?? "";
        HotKeyWarning.Visibility = Ui.Has(HotKeyNote.Text);
        HotKeyHelp.Visibility = HotKeyNote.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        SlideBackground.Content = BackgroundOf(slide);
        SlideTransition.Place = TransitionPlace.Of(new[] { slide });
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

    void OnTitleLostFocus(object sender, RoutedEventArgs e)
    {
        if (_item is { } item) {
            if (PresTitle.Text.Trim().Length == 0) { PresTitle.Text = item.Title; return; }
            Commit("Rename", item.Title, PresTitle.Text.Trim(), v => Library.Rename(item, v));
        }
    }

    void OnArrangementChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || _item is not { } item || PresArrangement.SelectedItem is not string name) return;
        Commit("Change arrangement", item.Arrangement, name, v => { item.Arrangement = v; EditSession.SlidesEdited(item); });
    }

    void OnEditArrangements(object sender, RoutedEventArgs e) => EditPage.Open(EditSession.CurrentItem, PresentationView.Reflow);

    void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || _item is not { } item || PresTheme.SelectedIndex < 0 || PresTheme.SelectedIndex >= _themes.Count) return;
        var choice = _themes[PresTheme.SelectedIndex];
        ThemeCatalog.ApplyTo(item, choice.Theme, choice.Slide);
    }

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

    /// <summary>A label that is typed belongs to this slide only. An empty box takes the label away.</summary>
    void OnLabelSubmitted(ComboBox sender, ComboBoxTextSubmittedEventArgs args)
    {
        args.Handled = true;
        if (!_syncing) CommitLabel(args.Text.Trim());
    }

    void CommitLabel(string label) { if (_slide is { } s) Commit("Change label", s.SlideLabel, label, v => s.SlideLabel = v); }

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
        SlideActionMenu.AddChoices(SlideAddActionMenu.Items, LiveState.Current, step =>
        {
            SlideActionMenu.Add(slide, step);
            // A new stage message has no words yet: ask for them at once, under the Add button.
            if (step is StageMessageStep words) SlideActionMenu.EditWords(SlideAddAction, words);
        });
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
