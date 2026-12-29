using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
using Windows.UI;

namespace ChurchPresenter.Pages.Edit;

/// <summary>
/// The Themes editor: a theme picker, the theme's slides, the shared canvas for one theme slide, and an Apply flow.
/// The view reads its state from the fields below. Edits change the data inside undo steps, then <see cref="Refresh"/> redraws.
/// </summary>
public sealed partial class ThemesEditor : UserControl, IEditorView
{
    /// <summary>"None", then the items of the media bin. A name that is not in the bin any more stays in the list while a theme slide has it.</summary>
    List<string> _mediaChoices = [];
    const string SampleLabel = "Sample text", LongestLabel = "Longest slide in the service";

    Theme? _theme;
    ThemeSlide? _slide;
    CanvasObject? _selected, _previewObj;
    List<(string Label, string? Words)> _choices = [];
    bool _syncing, _hooked;

    public ThemesEditor()
    {
        InitializeComponent();
        Canvas.Behind = _ => PlanBuilder.Behind(_slide?.Background ?? default);
        Ins.Canvas = Canvas;
        WireEvents();
        Loaded += (_, _) => Hook();
        Unloaded += (_, _) => Unhook();
        // The editor is only hidden when another editor opens, so the preview words must leave the theme then.
        RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => OnVisibilityChanged());
    }

    /// <summary>The backdrop of a theme slide: its background color, or the checkerboard when it is transparent.</summary>

    void WireEvents()
    {
        ThemeName.LostFocus += (_, _) => CommitThemeName();
        ThemeName.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) CommitThemeName(); };
        ThemeSlideList.SelectionChanged += OnSlidePicked;
        ThemeInsertText.Click += (_, _) => Insert("Insert text", new CanvasObject { Kind = CanvasKind.Text, Name = "Text", Text = "Text", X = 160, Y = 120, W = 800, H = 160, FontSize = 64 });
        ShapeFlyout.Opening += (_, _) => ShapeGallery.Fill();
        ShapeGallery.Picked += tile => { ShapeFlyout.Hide(); Insert("Insert shape", ShaderCatalog.ShapeOf(tile.Effect)); };
        ShaderFlyout.Opening += (_, _) => ShaderGallery.Fill();
        ShaderGallery.Picked += tile => { ShaderFlyout.Hide(); Insert("Insert shader", InsertMenus.Layer(tile), _slide?.BackgroundPlace); };
        ShaderGallery.OwnClicked += () => { ShaderFlyout.Hide(); Insert("Insert shader", InsertMenus.NewCode(), _slide?.BackgroundPlace); };
        FilterFlyout.Opening += (_, _) => FilterGallery.Fill();
        FilterGallery.Picked += tile => { FilterFlyout.Hide(); Insert("Insert filter", ShaderCatalog.FilterLayer(tile.Name)); };
        ThemeSlideNew.Click += (_, _) => AddSlide(false);
        ThemeSlideDuplicate.Click += (_, _) => AddSlide(true);
        ThemeSlideDelete.Click += (_, _) => DeleteSlide();
        ThemeSlideList.KeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Delete) return;
            e.Handled = true;
            if (!ThemeSlideDelete.IsEnabled || e.KeyStatus.WasKeyDown) return;
            DeleteSlide();
            DispatcherQueue.TryEnqueue(() => (ThemeSlideList.ContainerFromItem(ThemeSlideList.SelectedItem) as Control)?.Focus(FocusState.Programmatic));
        };
        EdUndo.Click += (_, _) => UndoStack.Edit.Undo();
        EdRedo.Click += (_, _) => UndoStack.Edit.Redo();
        ThemeApplyMatch.Click += (_, _) => ApplyToItem(null);
        ThemeApplyItem.Click += (_, _) => ApplyToItem(_slide);
        ThemeApplySongs.Click += (_, _) => ApplyToSongs();
        ThemePreviewWords.SelectionChanged += (_, _) => { if (!_syncing) Refresh(); };
        SafeAreaToggle.Click += (_, _) => Canvas.ShowSafeArea = SafeAreaToggle.IsChecked == true;
        Canvas.SelectionChanged += (_, o) => Select(o);
        Canvas.DeleteSelected = ObjList.DeleteSelected;
        Canvas.EditWords = Ins.EditWords;
        ObjList.SelectionChanged += (_, o) => Select(o);
        InsDeselect.Click += (_, _) => Select(null);
        ThemeSlideName.LostFocus += (_, _) => CommitName();
        ThemeSlideName.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) CommitName(); };
        ThemeBackground.ColorChanged += (_, c) => CommitBackground(c);
        ThemeMedia.SelectionChanged += (_, _) => CommitMedia();
    }

    // ---- Lifetime ----

    void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        UndoStack.Edit.Changed += Refresh;
    }

    void Unhook()
    {
        if (!_hooked) return;
        _hooked = false;
        UndoStack.Edit.Changed -= Refresh;
        RestorePreview();
    }

    void OnVisibilityChanged()
    {
        if (Visibility == Visibility.Collapsed) RestorePreview();
    }

    /// <summary>Shows a theme; the Edit page calls Activated next. Returns this editor, for the page to show.</summary>
    public ThemesEditor Open(Theme theme)
    {
        if (ReferenceEquals(theme, _theme)) return this;
        RestorePreview();
        (_theme, _slide, _selected) = (theme, null, null);
        ThemeName.Text = theme.Name;
        return this;
    }

    public void Activated()
    {
        Hook();
        Refresh();
    }

    // ---- Refresh ----

    void Refresh()
    {
        var all = ThemeCatalog.All;
        _syncing = true;
        try
        {
            if (_theme is null || !all.Contains(_theme)) _theme = all.FirstOrDefault();
            if (_slide is null || _theme is null || !_theme.Slides.Contains(_slide)) _slide = _theme?.Slides.FirstOrDefault();
            if (_selected is not null && _slide?.Objects.Contains(_selected) != true) _selected = null;
            SyncNavigator();
            SyncPreviewChoices();
        }
        finally { _syncing = false; }
        ApplyPreview();
        SyncCanvas();
        SyncPanel();
        ShowSelection();
        UpdateButtons();
        UpdateFit();
    }

    void SyncNavigator()
    {
        if (ThemeName.FocusState == FocusState.Unfocused) ThemeName.Text = _theme?.Name ?? "";
        foreach (var s in _theme?.Slides ?? []) s.RaiseUse();
        if (!ReferenceEquals(ThemeSlideList.ItemsSource, _theme?.Slides)) ThemeSlideList.ItemsSource = _theme?.Slides;
        if (!ReferenceEquals(ThemeSlideList.SelectedItem, _slide)) ThemeSlideList.SelectedItem = _slide;
        if (!ReferenceEquals(ObjList.Objects, _slide?.Objects)) ObjList.Objects = _slide?.Objects;
    }

    void SyncCanvas()
    {
        if (!ReferenceEquals(Canvas.Objects, _slide?.Objects)) Canvas.Objects = _slide?.Objects;
        Canvas.DrawPicture();
    }

    void SyncPanel()
    {
        if (_slide is null) return;
        _syncing = true;
        try
        {
            if (ThemeSlideName.Text != _slide.Name) ThemeSlideName.Text = _slide.Name;
            ThemeUse.Content = _slide.UseText;
            ThemeBackground.Color = _slide.Background;
            var action = _slide.MediaAction;
            List<string> choices = ["None", .. MediaBin.Items.Where(i => !i.IsAudio).Select(i => i.Name)];
            if (action.Length > 0 && !choices.Contains(action)) choices.Add(action);
            if (!choices.SequenceEqual(_mediaChoices)) ThemeMedia.ItemsSource = _mediaChoices = choices;
            ThemeMedia.SelectedIndex = action.Length == 0 ? 0 : _mediaChoices.IndexOf(action, 1);
            ThemeUsedBy.Text = UsedByText();
        }
        finally { _syncing = false; }
    }

    string UsedByText()
    {
        if (_theme is null || _slide is null) return "Not used yet";
        var users = ThemeCatalog.UsedBy(_theme, _slide);
        return users.Count == 0 ? "Not used yet" : string.Join("\n", users.Select(i => i.Title).Distinct());
    }

    void ShowSelection()
    {
        Canvas.SelectedObject = _selected;
        ObjList.SelectedObject = _selected;
        Ins.Target = _selected;
        var on = _selected is not null;
        ThemeSlideTab.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        ObjectPanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        ObjectTitle.Text = _selected?.Name ?? "";
    }

    void Select(CanvasObject? o)
    {
        if (_syncing) return;
        _selected = o;
        ShowSelection();
    }

    void UpdateButtons()
    {
        var has = _slide is not null;
        ThemeInsertText.IsEnabled = ThemeInsertShape.IsEnabled = ThemeInsertShader.IsEnabled = ThemeInsertFilter.IsEnabled = ThemeSlideNew.IsEnabled = ThemeSlideDuplicate.IsEnabled = has;
        ThemeSlideDelete.IsEnabled = has && _theme!.Slides.Count > 1;
        var items = EditSession.TextItems;
        ThemeApply.IsEnabled = has && items.Count > 0;
        if (items.Count > 0) (ThemeApplyMatch.Text, ThemeApplyItem.Text) = ($"Apply the theme to {EditSession.CurrentItem.Title}", $"Give all slides of {EditSession.CurrentItem.Title} this theme slide");
        var u = UndoStack.Edit;
        EdUndo.IsEnabled = u.CanUndo;
        EdRedo.IsEnabled = u.CanRedo;
        ToolTipService.SetToolTip(EdUndo, u.CanUndo ? $"Undo {u.UndoName} (Ctrl+Z)" : "Undo (Ctrl+Z)");
        ToolTipService.SetToolTip(EdRedo, u.CanRedo ? $"Redo {u.RedoName} (Ctrl+Y)" : "Redo (Ctrl+Y)");
    }

    /// <summary>Renames the theme as one undo step. A blank or taken name is refused, because slides find theme slides by "Theme/Slide".</summary>
    void CommitThemeName()
    {
        if (_theme is not { } theme) return;
        var name = ThemeName.Text.Trim();
        var before = theme.Name;
        if (name.Length == 0 || name == before || ThemeCatalog.All.Any(t => t != theme && t.Name == name)) { ThemeName.Text = before; return; }
        UndoStack.Edit.Do("Rename theme", () => Rename(theme, name), () => Rename(theme, before));
    }

    // An item names its theme slide as "Theme/Slide", so everything that uses the theme follows its new name.
    static void Rename(Theme theme, string to)
    {
        theme.Name = to;
        ContentNames.Sync();
    }

    void OnSlidePicked(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || ThemeSlideList.SelectedItem is not ThemeSlide s || ReferenceEquals(s, _slide)) return;
        (_slide, _selected) = (s, null);
        Refresh();
    }

    // ---- Preview words ----

    static CanvasObject? TextBoxOf(ThemeSlide? s) => s?.Objects.FirstOrDefault(o => o.Kind == CanvasKind.Text);

    void SyncPreviewChoices()
    {
        var items = LiveState.Current.Items.ToList();
        var longest = items.SelectMany(i => i.Slides).MaxBy(s => s.Text.Length)?.Text;
        var choices = new List<(string, string?)> { (SampleLabel, null), (LongestLabel, longest) };
        choices.AddRange(items.Where(i => i.IsSong && i.Slides.Count > 0).Select(i => ($"{i.Title}: first slide", (string?)i.Slides[0].Text)));
        var chosen = (ThemePreviewWords.SelectedItem as string) ?? SampleLabel;
        if (!choices.Select(c => c.Item1).SequenceEqual(_choices.Select(c => c.Label)))
            ThemePreviewWords.ItemsSource = choices.Select(c => c.Item1).ToList();
        _choices = choices;
        var index = Math.Max(0, choices.FindIndex(c => c.Item1 == chosen));
        if (ThemePreviewWords.SelectedIndex != index) ThemePreviewWords.SelectedIndex = index;
    }

    string? SelectedWords()
    {
        var i = ThemePreviewWords.SelectedIndex;
        return i > 0 && i < _choices.Count ? _choices[i].Words : null;
    }

    // The preview has its own words, so the theme keeps its text.
    void ApplyPreview()
    {
        var tb = TextBoxOf(_slide);
        if (_previewObj is not null && !ReferenceEquals(_previewObj, tb)) RestorePreview();
        var words = SelectedWords();
        if (words is null || tb is null) { RestorePreview(); return; }
        _previewObj = tb;
        tb.PreviewText = words;
    }

    void RestorePreview()
    {
        if (_previewObj is null) return;
        _previewObj.PreviewText = null;
        _previewObj = null;
    }

    // ---- Fit warning ----

    void UpdateFit()
    {
        var problem = TextBoxOf(_slide) is { } tb ? FitProblem(tb) : null;
        FitPanel.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
        ThemeFitWarning.Text = problem ?? "";
    }

    /// <summary>An estimate, not a layout pass: lines times size against the box height, or a very long line at a large size.</summary>
    static string? FitProblem(CanvasObject tb)
    {
        var lines = tb.ShownText.Split('\n');
        if (lines.Length * tb.FontSize * 1.25 > tb.H) return $"These words are taller than the box ({lines.Length} lines).";
        if (tb.FontSize >= 64 && lines.Any(l => l.Length > 40)) return "A line is longer than 40 characters at this size.";
        return null;
    }

    // ---- Insert, new, duplicate, delete ----

    /// <param name="place">How many objects stay below it; null puts it on top.</param>
    void Insert(string step, CanvasObject o, int? place = null)
    {
        if (_slide is not { } slide) return;
        int at = place ?? slide.Objects.Count;
        o.Among(slide.Objects);
        UndoStack.Edit.Do(step,
            () => { slide.Objects.Insert(at, o); _selected = o; },
            () => { slide.Objects.Remove(o); if (ReferenceEquals(_selected, o)) _selected = null; });
    }

    ThemeSlide MakeSlide(bool copy)
    {
        var names = _theme!.Slides.Select(s => s.Name).ToHashSet();
        var baseName = copy ? _slide!.Name + " copy" : "Theme slide";
        var name = baseName;
        for (var n = 2; names.Contains(name); n++) name = $"{baseName} {n}";
        var ns = new ThemeSlide { Name = name, Sample = copy ? _slide!.Sample : "Sample words", Background = copy ? _slide!.Background : default, MediaAction = copy ? _slide!.MediaAction : "" };
        if (copy) foreach (var o in _slide!.Objects) ns.Objects.Add(o.Clone());
        else ns.Objects.Add(NewTextBox(ns.Sample));
        return ns;
    }

    CanvasObject NewTextBox(string sample)
    {
        var o = TextBoxOf(_slide)?.Clone() ?? new CanvasObject { Kind = CanvasKind.Text, X = 160, Y = 700, W = 1600, H = 280, FontSize = 72 };
        o.Name = "Words";
        o.Text = sample;
        return o;
    }

    void AddSlide(bool copy)
    {
        if (_theme is not { } theme || _slide is not { } before) return;
        var ns = MakeSlide(copy);
        UndoStack.Edit.Do(copy ? "Duplicate theme slide" : "New theme slide",
            () => { theme.Slides.Insert(theme.Slides.IndexOf(before) + 1, ns); (_slide, _selected) = (ns, null); },
            () => { theme.Slides.Remove(ns); (_slide, _selected) = (before, null); });
    }

    void DeleteSlide()
    {
        if (_theme is not { } theme || _slide is not { } s || theme.Slides.Count < 2) return;
        var index = theme.Slides.IndexOf(s);
        UndoStack.Edit.Do("Delete theme slide",
            () => { theme.Slides.Remove(s); (_slide, _selected) = (theme.Slides[Math.Min(index, theme.Slides.Count - 1)], null); },
            () => { theme.Slides.Insert(Math.Min(index, theme.Slides.Count), s); (_slide, _selected) = (s, null); });
    }

    // ---- Theme slide panel ----

    void Edit<T>(string name, T from, T to, Action<ThemeSlide, T> set)
    {
        if (_syncing || _slide is not { } s || EqualityComparer<T>.Default.Equals(from, to)) return;
        UndoStack.Edit.Do(name, () => set(s, to), () => set(s, from));
    }

    void CommitName()
    {
        if (_syncing || _theme is not { } theme || _slide is not { } slide) return;
        var to = ThemeSlideName.Text.Trim();
        var taken = theme.Slides.Any(o => !ReferenceEquals(o, slide) && o.Name == to);
        if (to.Length == 0 || taken) { ThemeSlideName.Text = slide.Name; return; }
        var from = slide.Name;
        if (from == to) return;
        UndoStack.Edit.Do("Rename theme slide", () => Rename(slide, to), () => Rename(slide, from));
    }

    static void Rename(ThemeSlide slide, string to)
    {
        slide.Name = to;
        ContentNames.Sync();
    }

    /// <summary>The kinds and the groups as check boxes. One that another theme slide has says so, and a check takes it from there.</summary>
    void OnUseOpening(object? sender, object e)
    {
        if (_theme is not { } theme || _slide is not { } slide) return;
        var boxes = new List<(CheckBox Box, Func<ThemeSlide, bool> Has, string Name)>();
        CheckBox Choice(string name, Func<ThemeSlide, bool> has)
        {
            var box = new CheckBox { IsChecked = has(slide) };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(box, $"Use_{name}");
            boxes.Add((box, has, name));
            return box;
        }
        void Say() { foreach (var (box, has, name) in boxes) box.Content = theme.Slides.FirstOrDefault(s => s != slide && has(s)) is { } other ? $"{name} (now {other.Name})" : name; }
        void Commit(IReadOnlyList<string> groups, IReadOnlyList<ItemKind> kinds) { ThemeCatalog.SetUse(theme, slide, groups, kinds); Say(); }

        var form = new StackPanel { Spacing = 2, Width = 300, Margin = new(0, 0, 14, 0) };
        TextBlock Heading(string text) => new() { Text = text, Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"], Margin = new(0, form.Children.Count == 0 ? 0 : 10, 0, 2) };
        form.Children.Add(Heading("Slides of a group"));
        // A group that an agent wrote, such as Verse 2, is in the list while the theme has it.
        foreach (var group in ThemeCatalog.Groups.Concat(theme.Slides.SelectMany(s => s.Groups)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var box = Choice(group, s => s.Groups.Contains(group, StringComparer.OrdinalIgnoreCase));
            box.Click += (_, _) => Commit(box.IsChecked == true ? slide.Groups.Append(group).ToArray() : slide.Groups.Where(g => !g.Equals(group, StringComparison.OrdinalIgnoreCase)).ToArray(), slide.Kinds);
            form.Children.Add(box);
        }
        form.Children.Add(Heading("Other slides of"));
        foreach (var kind in ThemeCatalog.Kinds)
        {
            var box = Choice(ThemeCatalog.KindName(kind), s => s.Kinds.Contains(kind));
            box.Click += (_, _) => Commit(slide.Groups, box.IsChecked == true ? slide.Kinds.Append(kind).ToArray() : slide.Kinds.Where(k => k != kind).ToArray());
            form.Children.Add(box);
        }
        // Some theme slide always has these, so the box is not there to be cleared.
        bool isDefault = ThemeCatalog.Default(theme) == slide;
        var others = new CheckBox { IsChecked = isDefault, IsEnabled = !isDefault, Margin = new(0, 10, 0, 0) };
        others.Content = isDefault ? "All other slides" : $"All other slides (now {ThemeCatalog.Default(theme).Name})";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(others, "Use_Others");
        others.Click += (_, _) => { ThemeCatalog.SetDefault(theme, slide); (others.Content, others.IsEnabled) = ("All other slides", false); };
        form.Children.Add(others);
        Say();
        UseFlyout.Content = new ScrollViewer { Content = form, MaxHeight = 520 };
    }

    void CommitBackground(Color c) => Edit("Change theme background", _slide?.Background ?? default, c, (s, v) => s.Background = v);

    void CommitMedia()
    {
        var i = ThemeMedia.SelectedIndex;
        if (_syncing || i < 0) return;
        Edit("Change theme media action", _slide?.MediaAction ?? "", i == 0 ? "" : _mediaChoices[i], (s, v) => s.MediaAction = v);
    }

    // ---- Apply ----

    void ApplyToItem(ThemeSlide? slide)
    {
        if (EditSession.TextItems.Count == 0) return;
        var item = EditSession.CurrentItem;
        ApplyTo(new List<ServiceItem> { item }, slide, $"Apply theme to {item.Title}");
    }

    void ApplyToSongs() => ApplyTo(LiveState.Current.Items.Where(i => i.IsSong).ToList(), null, "Apply theme to every song");

    /// <param name="slide">The theme slide for all slides, or null: each one takes the theme slide that is for it.</param>
    void ApplyTo(IReadOnlyList<ServiceItem> items, ThemeSlide? slide, string name)
    {
        if (_theme is not { } theme || items.Count == 0) return;
        var (apply, back) = ThemeCatalog.Steps(theme, slide, items.SelectMany(i => i.Slides).ToList());
        UndoStack.Edit.Do(name, apply, back);
    }
}
