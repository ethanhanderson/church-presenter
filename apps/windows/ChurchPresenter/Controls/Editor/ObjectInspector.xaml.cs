using System.ComponentModel;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// The property panel of an editor. It shows the selected objects and hides itself when there are none. A section shows when one of
/// the objects can use it, and a change goes to all of them that can. A field says "Mixed" where they differ.
/// Ensures: each change writes the objects at once and becomes one undo step when it ends; locked objects do not change.
/// AutomationIds: LayerName, InsCount, InsMore, InsCopyStyle, InsPasteStyle, InsDeselect, InsShader, InsEditCode, InsSource,
/// InsFrameLeft/Center/Right/Top/Middle/Bottom, InsAcross, InsDown, InsX, InsY, InsW, InsH, InsKeepRatio, InsRotation, InsRadius, InsFlipX, InsFlipY,
/// InsForm, InsPoints, InsDepth, InsMaterial, InsEditMaterial, InsWords, InsLive, InsFont, InsFontMissing, InsSize, InsBold, InsItalic, InsSpacing,
/// InsLineSpacing, InsInset, InsAlign, InsVAlign, InsColor, InsCase, InsFit, InsFill, InsFillSwitch, InsBorder, InsBorderColor, InsBorderSwitch, InsShadowSwitch,
/// InsShadowColor, InsShadowBlur, InsShadowDistance, InsShadowAngle, InsAddFilter, InsOpacity, InsBlend, InsShow, InsShowFor.
/// </summary>
public sealed partial class ObjectInspector : UserControl
{
    /// <summary>A field of the panel: the objects that have it, and how it shows them.</summary>
    sealed record Field(Func<CanvasObject, bool> On, Action<List<CanvasObject>> Show);

    readonly List<Field> _table = [];
    readonly PropertySteps _steps = new();
    readonly DispatcherTimer _settle;
    /// <summary>The objects that the panel shows: the selected ones that are not locked, or else all of them.</summary>
    List<CanvasObject> _shown = [], _followed = [];
    bool _loading, _waiting, _showWords = true;

    public ObjectInspector()
    {
        InitializeComponent();
        _settle = Ui.Pause(500, Flush);
        InsFont.ItemsSource = s_fonts.Value;
        InsForm.ItemsSource = Enum.GetNames<ShapeForm>();
        MakeTable();
        Loaded += (_, _) => { UndoStack.Edit.Settling -= Flush; UndoStack.Edit.Settling += Flush; Refresh(); };
        Unloaded += (_, _) => { UndoStack.Edit.Settling -= Flush; Flush(); Follow(); };
        Refresh();
    }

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

    /// <summary>The object that the user picked last, for what only makes sense for one; null when nothing is selected.</summary>
    CanvasObject? Target => Selection?.Main is { } main && _shown.Contains(main) ? main : _shown.LastOrDefault();

    /// <summary>The background whose layers this panel edits; null on a slide.</summary>
    public Shader? Within { get; set; }

    /// <summary>The object is on a slide. A slide has no words or pictures of slides in it.</summary>
    public bool IsForSlide { get; set; } = true;

    /// <summary>The canvas that can show the code of a shader layer; null when the editor has its own place for code.</summary>
    public EditorCanvas? Canvas { get; set; }

    /// <summary>When false, there is no box for the words (theme slides, whose words are sample text).</summary>
    public bool ShowWords { get => _showWords; set { _showWords = value; Refresh(); } }

    /// <summary>When false, there is no choice for the mix with what is below, for something that is not on a slide.</summary>
    public bool ShowBlend { set => InsBlend.Visibility = Ui.Vis(value); }

    /// <summary>What the editor shows under the sections.</summary>
    public object? Footer { get => FooterSlot.Content; set => FooterSlot.Content = value; }

    /// <summary>Goes to the words of the object with all of them selected, so the next key replaces them.</summary>
    internal void EditWords()
    {
        if (!_showWords || _shown is not [{ Kind: CanvasKind.Text }]) return;
        UpdateLayout();
        TextSection.StartBringIntoView(new() { VerticalAlignmentRatio = 0, AnimationDesired = false });
        InsWords.Focus(FocusState.Programmatic);
        InsWords.SelectAll();
    }

    // ---- What shows ----

    void OnSelection()
    {
        Flush();
        var kind = Target?.Kind;
        Refresh();
        if (kind != Target?.Kind) Scroller.ChangeView(null, 0, null, true);
    }

    /// <summary>The objects live in the library. They would keep this panel and its page in memory, so it follows them only while it shows.</summary>
    void Follow()
    {
        var now = IsLoaded ? _shown : [];
        if (now.SequenceEqual(_followed)) return;
        foreach (var o in _followed) o.PropertyChanged -= OnProperty;
        _followed = [.. now];
        foreach (var o in _followed) o.PropertyChanged += OnProperty;
    }

    void OnProperty(object? sender, PropertyChangedEventArgs e) => Later();

    /// <summary>A drag on the canvas changes many properties at once. The panel shows them one time.</summary>
    void Later()
    {
        if (_waiting || !IsLoaded) return;
        _waiting = DispatcherQueue.TryEnqueue(Refresh);
    }

    void Refresh()
    {
        _waiting = false;
        var free = Selection?.Free ?? [];
        _shown = free.Count > 0 ? free : Selection?.All.ToList() ?? [];
        Follow();
        Visibility = Ui.Vis(_shown.Count > 0);
        if (Target is not { } t) return;
        // The guard stops the events of the fields from writing the values back.
        _loading = true;
        try
        {
            Fields.IsEnabled = free.Count > 0;
            bool one = _shown.Count == 1;
            KindIcon.Glyph = one ? t.Glyph : "\uE8B3";
            NameBox.Visibility = Ui.Vis(one);
            CountText.Visibility = Ui.Hide(one);
            CountText.Text = $"{_shown.Count} objects";
            if (NameBox.FocusState == FocusState.Unfocused) NameBox.Text = t.Name;
            ShowSections(t, one);
            foreach (var f in _table) if (_shown.Where(f.On).ToList() is { Count: > 0 } on) f.Show(on);
        }
        finally { _loading = false; }
    }

    void ShowSections(CanvasObject t, bool one)
    {
        bool Any(Func<CanvasObject, bool> on) => _shown.Exists(o => on(o));
        InsAcross.Visibility = InsDown.Visibility = Ui.Vis(_shown.Count > 2);
        InsRadius.Visibility = Ui.Vis(Any(HasCorners));
        FlipPanel.Visibility = Ui.Vis(Any(IsMedia));
        TextSection.Visibility = ShadowSection.Visibility = Ui.Vis(Any(IsText));
        InsWords.Visibility = InsLive.Visibility = Ui.Vis(one && _showWords);
        FillSection.Visibility = Ui.Vis(Any(HasFill));
        FillSection.IsEmpty = !Any(o => HasFill(o) && o.Fill.A > 0) && !_steps.IsOpen("fill") && !InsFill.IsOpen;
        BorderSection.Visibility = Ui.Vis(Any(HasBorder));
        BorderSection.IsEmpty = !Any(o => HasBorder(o) && o.StrokeWidth > 0) && !_steps.IsOpen("stroke");
        bool words = !Any(o => HasBorder(o) && !IsText(o));
        (BorderSection.Title, BorderSection.Thing) = words ? ("Outline", "outline") : ("Border", "border");
        InsBorderColor.IsAlphaEnabled = !words;
        ShadowSection.IsEmpty = !Any(o => IsText(o) && o.Shadow);
        ShaderSection.Visibility = Ui.Vis(_shown.TrueForAll(IsShader));
        ShapeSection.Visibility = Ui.Vis(Any(IsShape));
        LiveSection.Visibility = Ui.Vis(one && t.Kind == CanvasKind.Live);
        ShowFilters(t);
        ShowVersions(t);
    }

    static bool Same<T>(List<CanvasObject> on, Func<CanvasObject, T> get) => on.TrueForAll(o => EqualityComparer<T>.Default.Equals(get(o), get(on[0])));

    // ---- The table of fields ----

    static bool All(CanvasObject o) => true;
    static bool IsText(CanvasObject o) => o.Kind == CanvasKind.Text;
    static bool IsShape(CanvasObject o) => o.Kind == CanvasKind.Shape;
    static bool IsShader(CanvasObject o) => o.Kind == CanvasKind.Shader;
    static bool IsMedia(CanvasObject o) => o.Kind == CanvasKind.Media;
    static bool HasPoints(CanvasObject o) => IsShape(o) && o.Form is ShapeForm.Polygon or ShapeForm.Star or ShapeForm.Flower;
    static bool HasDepth(CanvasObject o) => IsShape(o) && o.Form is ShapeForm.Star or ShapeForm.Flower or ShapeForm.Crescent or ShapeForm.Ring or ShapeForm.Arc or ShapeForm.Cross or ShapeForm.Trapezoid or ShapeForm.Parallelogram;
    static bool HasCorners(CanvasObject o) => o.Kind != CanvasKind.Filter && (!IsShape(o) || o.Form is ShapeForm.Box or ShapeForm.Polygon or ShapeForm.Star or ShapeForm.Cross or ShapeForm.Trapezoid or ShapeForm.Parallelogram);
    /// <summary>A material gives a shape its whole look, so the plain color and the border do nothing.</summary>
    static bool IsPlain(CanvasObject o) => !IsShape(o) || o.Material.Length == 0 || ShaderCatalog.FindEffect(ShaderUse.Shape, o.Material) is null;
    static bool HasFill(CanvasObject o) => o.Kind is not (CanvasKind.Shader or CanvasKind.Filter) && IsPlain(o);
    static bool HasBorder(CanvasObject o) => o.Kind is CanvasKind.Text or CanvasKind.Shape or CanvasKind.Live && IsPlain(o);

    void MakeTable()
    {
        Number(InsX, "x", "Change X", All, o => o.X, (o, v) => o.X = v);
        Number(InsY, "y", "Change Y", All, o => o.Y, (o, v) => o.Y = v);
        _table.Add(new(All, on => { InsW.Show(Same(on, o => o.W) ? on[0].W : double.NaN); InsH.Show(Same(on, o => o.H) ? on[0].H : double.NaN); }));
        InsW.Changed += (v, done) => Resize("w", "Change width", was => (v, InsKeepRatio.IsChecked == true ? Math.Round(v * was.H / was.W) : was.H), done);
        InsH.Changed += (v, done) => Resize("h", "Change height", was => (InsKeepRatio.IsChecked == true ? Math.Round(v * was.W / was.H) : was.W, v), done);
        Number(InsRotation, "rot", "Change rotation", All, o => o.Rotation, (o, v) => o.Rotation = v);
        Number(InsRadius, "radius", "Change corner radius", HasCorners, o => o.CornerRadius, (o, v) => o.CornerRadius = v);
        Switch(InsFlipX, "flip", "Flip", IsMedia, o => (o.Flip & Flip.Horizontal) != 0, (o, v) => o.Flip = v ? o.Flip | Flip.Horizontal : o.Flip & ~Flip.Horizontal);
        Switch(InsFlipY, "flip", "Flip", IsMedia, o => (o.Flip & Flip.Vertical) != 0, (o, v) => o.Flip = v ? o.Flip | Flip.Vertical : o.Flip & ~Flip.Vertical);

        Pick(InsForm, "form", "Change form", IsShape, o => (int)o.Form, (o, v) => o.Form = (ShapeForm)v);
        Number(InsPoints, "points", "Change points", HasPoints, o => o.Points, (o, v) => o.Points = (int)Math.Round(v));
        Number(InsDepth, "depth", "Change depth", HasDepth, o => o.Depth * 100, (o, v) => o.Depth = v / 100);
        _table.Add(new(IsShape, ShowShape));

        _table.Add(new(IsText, ShowText));
        Number(InsSize, "size", "Change text size", IsText, o => o.FontSize, (o, v) => o.FontSize = v);
        Number(InsSpacing, "spacing", "Change letter spacing", IsText, o => o.LetterSpacing, (o, v) => o.LetterSpacing = v);
        Number(InsLineSpacing, "lines", "Change line spacing", IsText, o => o.LineSpacing, (o, v) => o.LineSpacing = v);
        Switch(InsBold, "bold", "Change bold", IsText, o => o.Bold, (o, v) => o.Bold = v);
        Switch(InsItalic, "italic", "Change italic", IsText, o => o.Italic, (o, v) => o.Italic = v);
        Number(InsInset, "inset", "Change space in the box", IsText, o => o.Inset, (o, v) => o.Inset = v);
        Switch(InsFit, "fit", "Change shrink to fit", IsText, o => o.ScaleToFit, (o, v) => o.ScaleToFit = v);
        Pick(InsCase, "case", "Change capitalization", IsText, o => (int)o.Case, (o, v) => o.Case = (TextCase)v);
        Group(InsAlign, "align", "Change alignment", IsText, o => (int)o.Align, (o, v) => o.Align = (TextAlign)v);
        Group(InsVAlign, "valign", "Change place in the box", IsText, o => (int)o.VAlign, (o, v) => o.VAlign = (TextVAlign)v);
        Well(InsColor, "color", "Change text color", IsText, o => o.TextColor, (o, v) => o.TextColor = v);

        Well(InsFill, "fill", "Change fill", HasFill, o => o.Fill, (o, v) => o.Fill = v);
        Number(InsBorder, "stroke", "Change outline width", HasBorder, o => o.StrokeWidth, (o, v) => o.StrokeWidth = v);
        Well(InsBorderColor, "scolor", "Change outline color", HasBorder, o => o.StrokeColor, (o, v) => o.StrokeColor = v);
        Number(InsShadowDistance, "sdist", "Change shadow distance", IsText, o => o.ShadowDistance, (o, v) => o.ShadowDistance = v);
        Number(InsShadowAngle, "sangle", "Change shadow direction", IsText, o => o.ShadowAngle, (o, v) => o.ShadowAngle = v);
        Number(InsShadowBlur, "sblur", "Change shadow softness", IsText, o => o.ShadowBlur, (o, v) => o.ShadowBlur = v);
        Well(InsShadowColor, "shcolor", "Change shadow color", IsText, o => o.ShadowColor, (o, v) => o.ShadowColor = v);

        Number(InsOpacity, "opacity", "Change opacity", All, o => o.Opacity * 100, (o, v) => o.Opacity = v / 100);
        Pick(InsBlend, "blend", "Change mix", All, o => (int)o.Blend, (o, v) => o.Blend = (PictureBlend)v);
        _table.Add(new(All, ShowRules));
        _table.Add(new(IsShader, ShowShader));
        _table.Add(new(o => o.Kind == CanvasKind.Live, on => ShowSource(on[0])));
    }

    void Number(NumberField f, string key, string label, Func<CanvasObject, bool> on, Func<CanvasObject, double> get, Action<CanvasObject, double> set)
    {
        f.Changed += (v, done) => Change(key, label, on, get, set, (_, _) => v, done);
        _table.Add(new(on, all => f.Show(Same(all, get) ? get(all[0]) : double.NaN)));
    }

    void Resize(string key, string label, Func<(double W, double H), (double W, double H)> next, bool done) =>
        Change(key, label, All, o => (o.W, o.H), (o, v) => (o.W, o.H) = v, (_, was) => next(was), done);

    void Pick(ComboBox box, string key, string label, Func<CanvasObject, bool> on, Func<CanvasObject, int> get, Action<CanvasObject, int> set)
    {
        box.PlaceholderText = "Mixed";
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex is >= 0 and var v) Change(key, label, on, get, set, (_, _) => v, true); };
        _table.Add(new(on, all => box.SelectedIndex = Same(all, get) ? get(all[0]) : -1));
    }

    /// <summary>A click turns it on for all, unless all have it already.</summary>
    void Switch(Microsoft.UI.Xaml.Controls.Primitives.ToggleButton box, string key, string label, Func<CanvasObject, bool> on, Func<CanvasObject, bool> get, Action<CanvasObject, bool> set)
    {
        box.Click += (_, _) => { bool v = !_shown.Where(on).All(get); Change(key, label, on, get, set, (_, _) => v, true); Later(); };
        _table.Add(new(on, all => box.IsChecked = Same(all, get) ? get(all[0]) : null));
    }

    void Group(ButtonGroup box, string key, string label, Func<CanvasObject, bool> on, Func<CanvasObject, int> get, Action<CanvasObject, int> set)
    {
        box.SelectionChanged += (_, _) => { int v = box.SelectedIndex; Change(key, label, on, get, set, (_, _) => v, true); };
        _table.Add(new(on, all => { box.IsEnabled = Fields.IsEnabled; box.SelectedIndex = Same(all, get) ? get(all[0]) : -1; }));
    }

    void Well(ColorWell box, string key, string label, Func<CanvasObject, bool> on, Func<CanvasObject, Color> get, Action<CanvasObject, Color> set)
    {
        box.ColorChanged += (_, v) => Change(key, label, on, get, set, (_, _) => v, false);
        _table.Add(new(on, all => box.Show(get(all[0]), !Same(all, get))));
    }

    // ---- Writing ----

    /// <summary>Writes a value to the selected objects that have it. The undo step ends now, or else when the changes pause.</summary>
    void Change<T>(string key, string label, Func<CanvasObject, bool> on, Func<CanvasObject, T> get, Action<CanvasObject, T> set, Func<CanvasObject, T, T> next, bool done)
    {
        if (_loading || Selection?.Free.Where(on).ToList() is not { Count: > 0 } all) return;
        _steps.Change(key, label, all, get, set, next);
        _settle.Stop();
        if (done) Flush(); else _settle.Start();
    }

    void Flush()
    {
        _settle.Stop();
        // A section can be empty now.
        if (_steps.Close()) Later();
    }

    // ---- The object itself ----

    void OnDone(object s, RoutedEventArgs e) => Selection?.Clear();

    void OnNameKey(object s, KeyRoutedEventArgs e) { if (e.Key == VirtualKey.Enter) Rename(); }
    void OnNameLost(object s, RoutedEventArgs e) => Rename();

    void Rename()
    {
        if (_shown is not [var o]) return;
        var (to, from) = (NameBox.Text.Trim(), o.Name);
        if (to.Length == 0 || to == from) { NameBox.Text = from; return; }
        Flush();
        UndoStack.Edit.Do("Rename object", () => o.Name = to, () => o.Name = from);
    }

    void OnAlignObjects(object s, RoutedEventArgs e)
    {
        Flush();
        if (s is Button { Tag: string side }) Selection?.Align(Enum.Parse<AlignTo>(side));
    }

    void OnDistribute(object s, RoutedEventArgs e) { Flush(); Selection?.Distribute(ReferenceEquals(s, InsAcross)); }

    /// <summary>The style that Copy style took, shared by every panel, so a style can move from a slide to a prop.</summary>
    static CanvasObject? s_copied;

    void OnStyleMenu(object? s, object e) => (InsCopyStyle.IsEnabled, InsPasteStyle.IsEnabled) = (_shown.Count == 1, s_copied is not null && Fields.IsEnabled);
    void OnCopyStyle(object s, RoutedEventArgs e) => s_copied = Target?.Clone();

    void OnPasteStyle(object s, RoutedEventArgs e)
    {
        if (s_copied?.Clone() is not { } style || Selection?.Free is not { Count: > 0 } all) return;
        Flush();
        var before = all.Select(o => (Object: o, Was: o.Clone())).ToList();
        UndoStack.Edit.Do("Paste style", () => all.ForEach(o => o.CopyStyleFrom(style, false)), () => before.ForEach(b => b.Object.CopyStyleFrom(b.Was, false)));
    }

    // ---- What an object can have or not ----

    void OnFillAdded() => Change("fill", "Add fill", HasFill, o => o.Fill, (o, v) => o.Fill = v,
        (o, was) => was.A > 0 ? was : was is not { R: 0, G: 0, B: 0 } ? Color.FromArgb(255, was.R, was.G, was.B) : IsText(o) ? Color.FromArgb(0x99, 0, 0, 0) : Color.FromArgb(255, 255, 255, 255), true);
    // The color stays, so "+" brings it back.
    void OnFillRemoved() => Change("fill", "Remove fill", HasFill, o => o.Fill, (o, v) => o.Fill = v, (_, was) => Color.FromArgb(0, was.R, was.G, was.B), true);
    void OnBorderAdded() => Change("stroke", "Add outline", HasBorder, o => o.StrokeWidth, (o, v) => o.StrokeWidth = v, (_, was) => was > 0 ? was : 4, true);
    void OnBorderRemoved() => Change("stroke", "Remove outline", HasBorder, o => o.StrokeWidth, (o, v) => o.StrokeWidth = v, (_, _) => 0, true);
    void OnShadowAdded() => Change("shadow", "Add shadow", IsText, o => o.Shadow, (o, v) => o.Shadow = v, (_, _) => true, true);
    void OnShadowRemoved() => Change("shadow", "Remove shadow", IsText, o => o.Shadow, (o, v) => o.Shadow = v, (_, _) => false, true);
    void OnWellClosed(object? s, EventArgs e) => Later();
}
