using ChurchPresenter.Data;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System.ComponentModel;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Shape and Text tabs for one CanvasObject. Each field writes the object at once (the canvas redraws from the object's
/// change notifications) and records one undo step in UndoStack.Edit when the edit is committed.
/// A locked object shows its values read-only. AutomationIds: InsShapeTab, InsTextTab, InsX, InsY, InsW, InsH, InsRotation,
/// InsOpacity, InsForm, InsPoints, InsDepth, InsRadius, InsMaterial, InsEditMaterial, InsFill, InsBorder, InsBorderColor, InsFrameLeft/Center/Right/Top/Middle/Bottom, InsKeepRatio,
/// InsCopyStyle, InsPasteStyle, InsWords, InsFont, InsFontMissing, InsSize, InsBold, InsItalic, InsCase, InsAlign, InsVAlign,
/// InsSource, InsShow, InsShowFor, InsLive, InsSpacing, InsLineSpacing, InsShadowBlur, InsColor, InsFit, InsStroke, InsStrokeColor, InsShadow, InsShadowDistance, InsShadowAngle, InsShadowColor.
/// </summary>
public sealed partial class ObjectInspector : UserControl
{
    public static readonly DependencyProperty TargetProperty = DependencyProperty.Register(nameof(Target), typeof(CanvasObject), typeof(ObjectInspector), new PropertyMetadata(null, (d, e) => ((ObjectInspector)d).OnTargetChanged((CanvasObject?)e.OldValue, (CanvasObject?)e.NewValue)));
    public CanvasObject? Target { get => (CanvasObject?)GetValue(TargetProperty); set => SetValue(TargetProperty, value); }

    /// <summary>The selection of the editor. Target is the object that was picked last, and a change goes to all of its kind.</summary>
    internal ObjectSelection? Selection
    {
        get;
        set
        {
            if (field is not null) field.Changed -= OnSelection;
            field = value;
            if (field is not null) field.Changed += OnSelection;
            OnSelection();
        }
    }

    void OnSelection()
    {
        Flush();
        Target = Selection?.Main;
    }

    /// <summary>The background whose layers this inspector edits; null on a slide.</summary>
    public Shader? Within { get; set; }

    /// <summary>The object is on a slide. A slide has no words or pictures of slides in it.</summary>
    public bool IsForSlide { get; set; } = true;

    /// <summary>The canvas that can show the code of a shader layer; null when the editor has its own place for code.</summary>
    public EditorCanvas? Canvas { get; set; }

    /// <summary>The tab that shows (0 Shape, 1 Text, 2 Effects).</summary>
    public int SelectedTab
    {
        get => _tab;
        set { _tab = value; Bar.SelectedItem = Bar.Items[Math.Clamp(value, 0, 2)]; ShowTab(); }
    }

    /// <summary>Shows the words of the object with all of them selected, so the next key replaces them.</summary>
    internal void EditWords()
    {
        SelectedTab = 1;
        if (!_showWords) return;
        TextTab.UpdateLayout();
        InsWords.Focus(FocusState.Programmatic);
        InsWords.SelectAll();
    }

    /// <summary>When false, the Words box is hidden (theme slides, whose words are sample text).</summary>
    public bool ShowWords
    {
        get => _showWords;
        set { _showWords = value; InsWords.Visibility = InsLive.Visibility = Ui.Vis(value); }
    }

    /// <summary>An edit not yet on the undo stack. Slider and color drags join into one step.</summary>
    sealed class Step(string label, List<CanvasObject> targets, Action undo)
    {
        public string Label { get; } = label;
        public List<CanvasObject> Targets { get; } = targets;
        public Action Undo { get; } = undo;
        public Action Redo { get; set; } = () => { };
    }

    /// <summary>When false, the Shape and Text tabs are hidden, for a page that shows its own tabs and sets SelectedTab.</summary>
    public bool ShowTabs
    {
        get => _showTabs;
        set { _showTabs = value; Refresh(); }
    }

    /// <summary>When false, the Effects tab has no choice for the mix with what is below, for something that is not an object of a slide.</summary>
    public bool ShowBlend { set => Effects.ShowBlend = value; }

    int _tab;
    bool _showWords = true, _showTabs = true, _loading;
    CanvasObject? _wordsTarget;
    string _wordsBefore = "";
    readonly Dictionary<string, Step> _steps = [];
    readonly DispatcherTimer _settle;
    readonly Control[] _fields;

    /// <summary>The style that Copy style took, shared by every inspector, so a style can move from a slide to a prop.</summary>
    static CanvasObject? s_copied;

    /// <summary>The fonts on this computer, read once.</summary>
    static readonly Lazy<string[]> s_fonts = new(() =>
        [.. Microsoft.Graphics.Canvas.Text.CanvasTextFormat.GetSystemFontFamilies().Distinct().Order(StringComparer.CurrentCultureIgnoreCase)]);

    public ObjectInspector()
    {
        InitializeComponent();
        Effects.Owner = this;
        _settle = Ui.Pause(500, Flush);
        InsFont.ItemsSource = s_fonts.Value;
        InsForm.ItemsSource = Enum.GetNames<ShapeForm>();
        _fields = [InsX, InsY, InsW, InsH, InsRotation, InsFlipX, InsFlipY, InsOpacity, InsForm, InsPoints, InsDepth, InsRadius, InsMaterial, MaterialBox, EditMaterial, InsFill, InsBorder, InsBorderColor, InsKeepRatio, InsPasteStyle,
            InsWords, InsFont, InsSize, InsBold, InsItalic, InsCase, InsFit, InsShadow, InsShadowDistance, InsShadowAngle, InsShadowColor,
            InsStroke, InsStrokeColor, InsColor, InsSource, InsShow, InsShowFor, InsLive, InsSpacing, InsLineSpacing, InsShadowBlur];
        foreach (var s in new[] { InsRotation, InsOpacity, InsRadius, InsDepth, InsShadowBlur })
            s.AddHandler(PointerCaptureLostEvent, new PointerEventHandler((_, _) => Flush()), true);
        Bar.SelectedItem = Bar.Items[0];
        Loaded += (_, _) => { UndoStack.Edit.Settling -= Flush; UndoStack.Edit.Settling += Flush; Follow(); Refresh(); };
        Unloaded += (_, _) => { UndoStack.Edit.Settling -= Flush; Follow(); Flush(); };
        Refresh();
    }

    CanvasObject? _followed;

    /// <summary>The object lives in the library. It would keep this inspector and its page in memory, so the inspector follows it only while it shows.</summary>
    void Follow()
    {
        if (_followed is not null) _followed.PropertyChanged -= OnTargetProperty;
        _followed = IsLoaded ? Target : null;
        if (_followed is not null) _followed.PropertyChanged += OnTargetProperty;
    }

    // ---- Target ----

    void OnTargetChanged(CanvasObject? old, CanvasObject? now)
    {
        Flush();
        // Only a text object has words, so a shape or a picture opens on the Shape tab and hides the Text tab.
        bool words = now is null || now.Kind == CanvasKind.Text;
        TextTabItem.Visibility = words ? Visibility.Visible : Visibility.Collapsed;
        // The code or the filters are the point of such a layer.
        if (now?.Kind is CanvasKind.Shader or CanvasKind.Filter && _showTabs) SelectedTab = 2;
        else if (!words && _tab == 1) SelectedTab = 0;
        Follow();
        Refresh();
    }

    void OnTargetProperty(object? sender, PropertyChangedEventArgs e) => Refresh();

    void OnTabChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        _tab = Math.Max(0, sender.Items.IndexOf(sender.SelectedItem));
        ShowTab();
    }

    void ShowTab()
    {
        bool has = Target is not null;
        ShapeTab.Visibility = has && _tab == 0 ? Visibility.Visible : Visibility.Collapsed;
        TextTab.Visibility = has && _tab == 1 ? Visibility.Visible : Visibility.Collapsed;
        EffectsTab.Visibility = Ui.Vis(has && _tab == 2);
    }

    /// <summary>Loads every field from the target. The guard stops the field events from writing the values back.</summary>
    void Refresh()
    {
        _loading = true;
        try
        {
            var t = Target;
            Hint.Visibility = t is null ? Visibility.Visible : Visibility.Collapsed;
            Bar.Visibility = t is null || !_showTabs ? Visibility.Collapsed : Visibility.Visible;
            ShowTab();
            if (t is null) return;
            LoadShape(t);
            LoadText(t);
            Effects.Load(t);
            bool open = !t.IsLocked;
            foreach (var f in _fields) f.IsEnabled = open;
            InsAlign.IsEnabled = open;
            InsVAlign.IsEnabled = open;
            InsAlignFrame.IsHitTestVisible = open;
            InsAlignFrame.Opacity = open ? 1 : 0.5;
            InsPasteStyle.IsEnabled = open && s_copied is not null;
        }
        finally { _loading = false; }
    }

    void LoadShape(CanvasObject t)
    {
        Put(InsX, t.X); Put(InsY, t.Y); Put(InsW, t.W); Put(InsH, t.H);
        Put(InsRotation, t.Rotation); Put(InsOpacity, t.Opacity * 100); Put(InsRadius, t.CornerRadius);
        InsFill.Color = t.Fill;
        FlipPanel.Visibility = Ui.Vis(t.Kind == CanvasKind.Media);
        (InsFlipX.IsChecked, InsFlipY.IsChecked) = ((t.Flip & Flip.Horizontal) != 0, (t.Flip & Flip.Vertical) != 0);
        bool shape = t.Kind == CanvasKind.Shape;
        var material = shape && t.Material.Length > 0 ? ShaderCatalog.FindEffect(ShaderUse.Shape, t.Material) : null;
        FormPanel.Visibility = MaterialPanel.Visibility = Ui.Vis(shape);
        InsForm.SelectedIndex = (int)t.Form;
        Put(InsPoints, t.Points);
        InsPoints.Header = t.Form == ShapeForm.Polygon ? "Corners" : t.Form == ShapeForm.Flower ? "Petals" : "Points";
        InsPoints.Visibility = Ui.Vis(t.Form is ShapeForm.Polygon or ShapeForm.Star or ShapeForm.Flower);
        Put(InsDepth, t.Depth * 100);
        InsDepth.Header = t.Form switch { ShapeForm.Ring or ShapeForm.Cross => "Thickness", ShapeForm.Arc => "Length", ShapeForm.Trapezoid or ShapeForm.Parallelogram => "Slant", _ => "Depth" };
        InsDepth.Visibility = Ui.Vis(t.Form is ShapeForm.Star or ShapeForm.Flower or ShapeForm.Crescent or ShapeForm.Ring or ShapeForm.Arc or ShapeForm.Cross or ShapeForm.Trapezoid or ShapeForm.Parallelogram);
        InsRadius.Visibility = Ui.Vis(!shape || t.Form is ShapeForm.Box or ShapeForm.Polygon or ShapeForm.Star or ShapeForm.Cross or ShapeForm.Trapezoid or ShapeForm.Parallelogram);
        InsMaterial.Content = t.Material.Length > 0 ? t.Material : "Plain color";
        MaterialGone.Visibility = Ui.Vis(t.Material.Length > 0 && material is null);
        MaterialValues.Show(material?.Inputs ?? [], t.Values);
        EditMaterial.Content = material?.Category == ShaderCatalog.Mine ? "Edit this material" : "Make my own copy";
        EditMaterial.Visibility = Ui.Vis(material is not null);
        FillPanel.Visibility = Ui.Vis(t.Kind is not (CanvasKind.Shader or CanvasKind.Filter) && material is null);
        BorderPanel.Visibility = Ui.Vis((shape || t.Kind == CanvasKind.Live) && material is null);
        Put(InsBorder, t.StrokeWidth);
        InsBorderColor.Color = t.StrokeColor;
        LoadLive(t);
    }

    // ---- What changes with the show ----

    /// <summary>The values of the choices in InsSource and InsShowFor, in their order.</summary>
    List<string> _sources = [], _showsFor = [];

    void LoadLive(CanvasObject t)
    {
        InsSource.Visibility = Ui.Vis(t.Kind == CanvasKind.Live);
        if (t.Kind == CanvasKind.Live)
        {
            _sources = [.. IsForSlide ? [] : new[] { LiveParts.CurrentSlide, LiveParts.NextSlide }, .. LiveState.Current.Screens.Select(s => LiveParts.ScreenPrefix + s.Key)];
            if (!_sources.Contains(t.Source)) _sources.Add(t.Source);
            Choose(InsSource, _sources.Select(LiveParts.NameOf), _sources.IndexOf(t.Source));
        }
        InsShow.SelectedIndex = (int)t.Show;
        InsShowFor.Visibility = Ui.Vis(t.Show is ShowRule.TimerRuns or ShowRule.Captures);
        if (t.Show is not (ShowRule.TimerRuns or ShowRule.Captures)) return;
        bool timers = t.Show == ShowRule.TimerRuns;
        _showsFor = ["", .. timers ? LiveState.Current.Timers.Select(x => x.Name) : Captures.All.Select(x => x.Name)];
        if (!_showsFor.Contains(t.ShowFor)) _showsFor.Add(t.ShowFor);
        Choose(InsShowFor, _showsFor.Select(n => n.Length > 0 ? n : timers ? "Any timer" : "Any recording or stream"), _showsFor.IndexOf(t.ShowFor));
    }

    /// <summary>New items close an open list, so they come only when they are other ones.</summary>
    static void Choose(ComboBox box, IEnumerable<string> names, int at)
    {
        var all = names.ToList();
        if ((box.ItemsSource as List<string>)?.SequenceEqual(all) != true) box.ItemsSource = all;
        box.SelectedIndex = at;
    }

    void OnSource(object s, SelectionChangedEventArgs e)
    {
        if (_loading || Target is not { } t || InsSource.SelectedIndex < 0 || _sources[InsSource.SelectedIndex] is not { } source || source == t.Source) return;
        var others = (Canvas?.Objects ?? []).Where(o => o != t).Select(o => o.Name);
        Change("source", "Change what it shows", o => (o.Source, o.Name), (o, v) => (o.Source, o.Name) = v, (source, LiveParts.NameFor(t, source, others)), true);
    }
    void OnShow(object s, SelectionChangedEventArgs e) => Change("show", "Change when it shows", o => (o.Show, o.ShowFor), (o, v) => (o.Show, o.ShowFor) = v, ((ShowRule)Math.Max(0, InsShow.SelectedIndex), ""), true);
    void OnShowFor(object s, SelectionChangedEventArgs e) { if (InsShowFor.SelectedIndex >= 0) Change("show for", "Change when it shows", o => o.ShowFor, (o, v) => o.ShowFor = v, _showsFor[InsShowFor.SelectedIndex], true); }

    void OnLiveTextOpening(object? sender, object e)
    {
        LiveTextMenu.Items.Clear();
        foreach (var p in LiveParts.All.Where(p => p.OnSlides || !IsForSlide)) LiveTextMenu.Items.Add(BinMenu.Command(p.Name, p.Glyph, true, () => PutInWords(p.Text)));
        if (LiveState.Current.Timers.Count > 0) LiveTextMenu.Items.Add(new MenuFlyoutSeparator());
        foreach (var t in LiveState.Current.Timers) LiveTextMenu.Items.Add(BinMenu.Command(t.Name, "\uE916", true, () => PutInWords($"{{timer:{t.Name}}}")));
    }

    /// <summary>Puts a live part where the cursor was, in place of the words that were selected.</summary>
    void PutInWords(string part)
    {
        if (Target is not { IsLocked: false } t) return;
        int at = Math.Min(InsWords.SelectionStart, t.Text.Length), end = Math.Min(at + InsWords.SelectionLength, t.Text.Length);
        Change("live text", "Insert live text", o => o.Text, (o, v) => o.Text = v, t.Text[..at] + part + t.Text[end..], true);
        InsWords.Focus(FocusState.Programmatic);
        InsWords.Select(at + part.Length, 0);
    }

    void LoadText(CanvasObject t)
    {
        if (Lines(InsWords.Text) != t.Text) InsWords.Text = t.Text;
        // A font that is not on this computer stays on the object (the show may run on another PC) and gets a warning.
        bool installed = s_fonts.Value.Contains(t.FontFamily, StringComparer.OrdinalIgnoreCase);
        InsFont.SelectedItem = installed ? s_fonts.Value.First(f => string.Equals(f, t.FontFamily, StringComparison.OrdinalIgnoreCase)) : null;
        InsFont.PlaceholderText = t.FontFamily;
        FontMissing.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
        FontMissingText.Text = $"{t.FontFamily} is not on this computer, so the screens use a stand-in font.";
        Put(InsSize, t.FontSize);
        Put(InsSpacing, t.LetterSpacing);
        Put(InsLineSpacing, t.LineSpacing);
        InsBold.IsChecked = t.Bold;
        InsItalic.IsChecked = t.Italic;
        InsCase.SelectedIndex = (int)t.Case;
        InsAlign.SelectedIndex = (int)t.Align;
        InsVAlign.SelectedIndex = (int)t.VAlign;
        InsColor.Color = t.TextColor;
        InsFit.IsOn = t.ScaleToFit;
        InsShadow.IsOn = t.Shadow;
        ShadowPanel.Visibility = t.Shadow ? Visibility.Visible : Visibility.Collapsed;
        Put(InsShadowDistance, t.ShadowDistance);
        Put(InsShadowAngle, t.ShadowAngle);
        Put(InsShadowBlur, t.ShadowBlur);
        InsShadowColor.Color = t.ShadowColor;
        Put(InsStroke, t.StrokeWidth);
        InsStrokeColor.Color = t.StrokeColor;
    }

    static void Put(NumberBox b, double v) { if (b.Value != v) b.Value = v; }
    static void Put(Slider s, double v) { if (s.Value != v) s.Value = v; }

    // ---- Writing ----

    /// <summary>
    /// Writes a value to the target at once. The undo step opens with the value before the first change and ends with the
    /// last one; <paramref name="commit"/> closes it now, otherwise it closes when the edits pause.
    /// </summary>
    internal void Change<T>(string key, string label, Func<CanvasObject, T> get, Action<CanvasObject, T> set, T value, bool commit)
    {
        if (_loading || Target is not { } t) return;
        bool isForAll = key is "x" or "y" or "w" or "h" or "rot" or "opacity";
        var all = (Selection?.Free ?? []).Where(o => !ReferenceEquals(o, t) && (isForAll || o.Kind == t.Kind)).Prepend(t).ToList();
        if (!_steps.TryGetValue(key, out var step) || !step.Targets.SequenceEqual(all))
        {
            if (all.TrueForAll(o => EqualityComparer<T>.Default.Equals(get(o), value))) return;
            Flush();
            var old = all.Select(o => (Object: o, Value: get(o))).ToList();
            step = new Step(label, all, () => old.ForEach(x => set(x.Object, x.Value)));
            _steps[key] = step;
        }
        void Do() => all.ForEach(o => set(o, value));
        Do();
        step.Redo = Do;
        if (commit) Flush(); else { _settle.Stop(); _settle.Start(); }
    }

    void Flush()
    {
        _settle.Stop();
        var done = _steps.Values.ToList();
        _steps.Clear();
        foreach (var s in done) UndoStack.Edit.Record(s.Label, s.Redo, s.Undo);
    }

    static bool Valid(NumberBox b) => !double.IsNaN(b.Value);

    void OnX(NumberBox s, NumberBoxValueChangedEventArgs e) { if (Valid(s)) Change("x", "Change X", o => o.X, (o, v) => o.X = v, s.Value, true); }
    void OnY(NumberBox s, NumberBoxValueChangedEventArgs e) { if (Valid(s)) Change("y", "Change Y", o => o.Y, (o, v) => o.Y = v, s.Value, true); }
    void OnW(NumberBox s, NumberBoxValueChangedEventArgs e)
    {
        if (!Valid(s) || Target is not { } t) return;
        if (InsKeepRatio.IsChecked == true && t.W > 0) Resize(t, s.Value, Math.Round(s.Value * t.H / t.W));
        else Change("w", "Change width", o => o.W, (o, v) => o.W = v, s.Value, true);
    }

    void OnH(NumberBox s, NumberBoxValueChangedEventArgs e)
    {
        if (!Valid(s) || Target is not { } t) return;
        if (InsKeepRatio.IsChecked == true && t.H > 0) Resize(t, Math.Round(s.Value * t.W / t.H), s.Value);
        else Change("h", "Change height", o => o.H, (o, v) => o.H = v, s.Value, true);
    }

    /// <summary>Sets width and height together as one undo step (Keep proportions).</summary>
    void Resize(CanvasObject t, double w, double h)
    {
        if (_loading || (t.W == w && t.H == h)) return;
        Flush();
        var (ow, oh) = (t.W, t.H);
        t.W = w; t.H = h;
        UndoStack.Edit.Record("Resize", () => { t.W = w; t.H = h; }, () => { t.W = ow; t.H = oh; });
    }

    /// <summary>Moves the object against an edge or the center of the 1920×1080 screen, as one undo step.</summary>
    void OnAlignFrame(object s, RoutedEventArgs e)
    {
        if (Target is not { IsLocked: false } t || s is not Button { Tag: string where }) return;
        Flush();
        var (ox, oy) = (t.X, t.Y);
        double x = where switch { "L" => 0, "C" => Math.Round((1920 - t.W) / 2), "R" => 1920 - t.W, _ => t.X };
        double y = where switch { "T" => 0, "M" => Math.Round((1080 - t.H) / 2), "B" => 1080 - t.H, _ => t.Y };
        if (x == ox && y == oy) return;
        t.X = x; t.Y = y;
        UndoStack.Edit.Record("Align to the screen", () => { t.X = x; t.Y = y; }, () => { t.X = ox; t.Y = oy; });
    }

    void OnCopyStyle(object s, RoutedEventArgs e)
    {
        if (Target is not { } t) return;
        s_copied = t.Clone();
        InsPasteStyle.IsEnabled = !t.IsLocked;
    }

    void OnPasteStyle(object s, RoutedEventArgs e)
    {
        if (Target is not { IsLocked: false } t || s_copied is not { } style) return;
        Flush();
        var before = t.Clone();
        var after = style.Clone();
        t.CopyStyleFrom(after, false);
        UndoStack.Edit.Record("Paste style", () => t.CopyStyleFrom(after, false), () => t.CopyStyleFrom(before, false));
    }
    void OnSize(NumberBox s, NumberBoxValueChangedEventArgs e) { if (Valid(s)) Change("size", "Change font size", o => o.FontSize, (o, v) => o.FontSize = v, s.Value, true); }
    void OnSpacing(NumberBox s, NumberBoxValueChangedEventArgs e) { if (Valid(s)) Change("spacing", "Change letter spacing", o => o.LetterSpacing, (o, v) => o.LetterSpacing = v, s.Value, true); }
    void OnLineSpacing(NumberBox s, NumberBoxValueChangedEventArgs e) { if (Valid(s)) Change("lines", "Change line spacing", o => o.LineSpacing, (o, v) => o.LineSpacing = v, Math.Round(s.Value, 2), true); }
    void OnShadowBlur(object s, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e) => Change("sblur", "Change shadow softness", o => o.ShadowBlur, (o, v) => o.ShadowBlur = v, e.NewValue, false);
    void OnStroke(NumberBox s, NumberBoxValueChangedEventArgs e) { if (Valid(s)) Change("stroke", "Change outline width", o => o.StrokeWidth, (o, v) => o.StrokeWidth = v, s.Value, true); }
    void OnShadowDistance(NumberBox s, NumberBoxValueChangedEventArgs e) { if (Valid(s)) Change("sdist", "Change shadow distance", o => o.ShadowDistance, (o, v) => o.ShadowDistance = v, s.Value, true); }
    void OnShadowAngle(NumberBox s, NumberBoxValueChangedEventArgs e) { if (Valid(s)) Change("sangle", "Change shadow angle", o => o.ShadowAngle, (o, v) => o.ShadowAngle = v, s.Value, true); }

    void OnRotation(object s, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e) => Change("rot", "Change rotation", o => o.Rotation, (o, v) => o.Rotation = v, e.NewValue, false);
    void OnFlip(object s, RoutedEventArgs e) => Change("flip", "Flip", o => o.Flip, (o, v) => o.Flip = v, (InsFlipX.IsChecked == true ? Flip.Horizontal : Flip.None) | (InsFlipY.IsChecked == true ? Flip.Vertical : Flip.None), false);
    void OnOpacity(object s, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e) => Change("opacity", "Change opacity", o => o.Opacity, (o, v) => o.Opacity = v, e.NewValue / 100, false);
    void OnRadius(object s, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e) => Change("radius", "Change corner radius", o => o.CornerRadius, (o, v) => o.CornerRadius = v, e.NewValue, false);

    // ---- Form and material ----

    void OnForm(object s, SelectionChangedEventArgs e) => Change("form", "Change form", o => o.Form, (o, v) => o.Form = v, (ShapeForm)Math.Max(0, InsForm.SelectedIndex), true);
    void OnPoints(NumberBox s, NumberBoxValueChangedEventArgs e) { if (Valid(s)) Change("points", "Change points", o => o.Points, (o, v) => o.Points = v, (int)Math.Round(s.Value), true); }
    void OnDepth(object s, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e) => Change("depth", "Change depth", o => o.Depth, (o, v) => o.Depth = v, e.NewValue / 100, false);
    void OnMaterialValues(ShaderValues values) => Change("material values", "Change material values", o => o.Values, (o, v) => o.Values = v, values, false);

    void OnMaterialOpening(object? s, object e)
    {
        Materials.Selected = Target?.Material is { Length: > 0 } now ? now : ShaderCatalog.PlainShape.Name;
        Materials.Fill();
    }

    /// <summary>The values of the old material have no use for another one.</summary>
    void SetMaterial(string name) => Change("material", "Change material", o => (o.Material, o.Values), (o, v) => (o.Material, o.Values) = v, (name, ShaderValues.None), true);

    void OnMaterial(EffectTile tile)
    {
        MaterialFlyout.Hide();
        SetMaterial(tile.Effect == ShaderCatalog.PlainShape ? "" : tile.Name);
    }

    /// <summary>A material of the app cannot change, so the library gets a copy, and this shape uses it.</summary>
    void OnEditMaterial(object s, RoutedEventArgs e)
    {
        if (Target is not { IsLocked: false } t || ShaderCatalog.FindEffect(ShaderUse.Shape, t.Material) is not { } effect) return;
        var shader = ShaderCatalog.All.FirstOrDefault(x => x.Use == ShaderUse.Shape && x.Name == effect.Name);
        if (shader is null)
        {
            shader = ShaderCatalog.CopyOf(effect);
            Change("material", "Use my own material", o => o.Material, (o, v) => o.Material = v, shader.Name, true);
        }
        Pages.EditPage.Open(shader);
    }

    void OnFill(object? s, Color c) => Change("fill", "Change fill", o => o.Fill, (o, v) => o.Fill = v, c, false);
    void OnColor(object? s, Color c) => Change("color", "Change text color", o => o.TextColor, (o, v) => o.TextColor = v, c, false);
    void OnStrokeColor(object? s, Color c) => Change("scolor", "Change outline color", o => o.StrokeColor, (o, v) => o.StrokeColor = v, c, false);
    void OnShadowColor(object? s, Color c) => Change("shcolor", "Change shadow color", o => o.ShadowColor, (o, v) => o.ShadowColor = v, c, false);

    void OnFont(object s, SelectionChangedEventArgs e)
    {
        if (InsFont.SelectedItem is string f) Change("font", "Change font", o => o.FontFamily, (o, v) => o.FontFamily = v, f, true);
    }

    void OnBold(object s, RoutedEventArgs e) => Change("bold", "Change bold", o => o.Bold, (o, v) => o.Bold = v, InsBold.IsChecked == true, true);
    void OnAlign(object? s, EventArgs e) => Change("align", "Change alignment", o => o.Align, (o, v) => o.Align = v, (TextAlign)InsAlign.SelectedIndex, true);
    void OnItalic(object s, RoutedEventArgs e) => Change("italic", "Change italic", o => o.Italic, (o, v) => o.Italic = v, InsItalic.IsChecked == true, true);
    void OnVAlign(object? s, EventArgs e) => Change("valign", "Change place in the box", o => o.VAlign, (o, v) => o.VAlign = v, (TextVAlign)Math.Max(0, InsVAlign.SelectedIndex), true);
    void OnCase(object s, SelectionChangedEventArgs e) => Change("case", "Change capitalization", o => o.Case, (o, v) => o.Case = v, (TextCase)Math.Max(0, InsCase.SelectedIndex), true);
    void OnFit(object s, RoutedEventArgs e) => Change("fit", "Change shrink to fit", o => o.ScaleToFit, (o, v) => o.ScaleToFit = v, InsFit.IsOn, true);
    void OnShadow(object s, RoutedEventArgs e) => Change("shadow", "Change shadow", o => o.Shadow, (o, v) => o.Shadow = v, InsShadow.IsOn, true);

    // ---- Words ----

    void OnWords(object s, TextChangedEventArgs e)
    {
        if (!_loading && Target is { } t && t.Text != Lines(InsWords.Text)) t.Text = Lines(InsWords.Text);
    }

    // A TextBox gives "\r" line breaks. Slides keep "\n", so the line checks and Reflow see each line.
    static string Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    void OnWordsFocus(object s, RoutedEventArgs e)
    {
        _wordsTarget = Target;
        _wordsBefore = Target?.Text ?? "";
    }

    /// <summary>One undo step for a whole typing session in the box, from focus to focus loss.</summary>
    void OnWordsLost(object s, RoutedEventArgs e)
    {
        if (_wordsTarget is not { } t) return;
        string before = _wordsBefore, after = t.Text;
        _wordsTarget = null;
        if (before == after) return;
        UndoStack.Edit.Record("Change words", () => t.Text = after, () => t.Text = before);
    }
}
