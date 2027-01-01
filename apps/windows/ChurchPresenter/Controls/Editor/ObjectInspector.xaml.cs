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
/// InsStack, InsStackGap, InsStackAlign, InsHoldX, InsHoldY, InsFrameLeft/Center/Right/Top/Middle/Bottom, InsAcross, InsDown, InsX, InsY, InsW, InsH, InsKeepRatio, InsRotation, InsRadius, InsFlipX, InsFlipY,
/// InsForm, InsPoints, InsDepth, InsWords, InsLive, InsClearLook, InsFont, InsFontMissing, InsWeight, InsSize, InsBold, InsItalic, InsUnderline, InsStrike, InsBullets, InsNumbers,
/// InsDetails, InsWidth, InsParagraph, InsSpacing,
/// InsLineSpacing, InsInset, InsAlign, InsVAlign, InsCase, InsFit, InsBorder, InsBorderPlace, InsDash, InsGap, InsShadowSwitch,
/// InsShadowColor, InsShadowBlur, InsShadowDistance, InsShadowAngle, InsAddFilter, InsOpacity, InsBlend, InsShow, InsShowFor.
/// InsBuildIn and InsBuildOut are the sections of the builds: InsBuildInSwitch adds one, and InsBuildInStart, InsBuildInDelay, InsBuildInMove and InsBuildInLines are its fields.
/// StyleText, StyleText color, StyleFill and StyleBorder open the menus of the saved styles.
/// InsColor, InsFill and InsBorder are lists of fills: InsFillSwitch adds one, and InsFill1, InsFill1Opacity, InsFill1On and InsFill1Remove are its first line.
/// </summary>
public sealed partial class ObjectInspector : UserControl
{
    /// <summary>A field of the panel: the objects that have it, and how it shows them.</summary>
    sealed record Field(Func<CanvasObject, bool> On, Action<List<CanvasObject>> Show);

    readonly List<Field> _table = [];
    readonly PropertySteps _steps;
    readonly DispatcherTimer _settle;
    readonly TypedText _name;
    /// <summary>The objects that the panel shows: the selected ones that are not locked, or else all of them. With a group come the objects in it, so their words and fills can change together.</summary>
    List<CanvasObject> _shown = [], _followed = [];
    /// <summary>What the user picked of these: objects, and groups as a whole.</summary>
    List<CanvasObject> _units = [];
    bool _loading, _waiting;

    public ObjectInspector()
    {
        InitializeComponent();
        _steps = new(() => Selection?.Objects);
        _settle = Ui.Pause(500, Flush);
        _name = TypedText.Name(NameBox, () => _units is [var o] ? o.Name : null, _ => false, Rename);
        InsFont.Changed += OnFont;
        InsFont.Used = FontsInUse;
        InsForm.ItemsSource = Enum.GetNames<ShapeForm>();
        MakeTable();
        Loaded += (_, _) => { UndoStack.Edit.Settling -= Flush; UndoStack.Edit.Settling += Flush; LibraryFonts.Changed -= OnFontsFound; LibraryFonts.Changed += OnFontsFound; Refresh(); };
        Unloaded += (_, _) => { UndoStack.Edit.Settling -= Flush; LibraryFonts.Changed -= OnFontsFound; Flush(); Follow(); };
        Refresh();
    }

    internal ObjectSelection? Selection
    {
        get;
        set
        {
            if (field is not null) { field.Changing -= CommitTyped; field.Changed -= OnSelection; }
            field = value;
            if (field is not null) { field.Changing += CommitTyped; field.Changed += OnSelection; }
            OnSelection();
        }
    }

    /// <summary>The object that the user picked last, for what only makes sense for one; null when nothing is selected.</summary>
    CanvasObject? Target => Selection?.Main is { } main && _shown.Contains(main) ? main : _shown.LastOrDefault();

    /// <summary>The background whose layers this panel edits; null on a slide.</summary>
    public Shader? Within { get; set => field = TextFills.Within = BoxFills.Within = BorderFills.Within = value; }

    /// <summary>The object is on a slide. A slide has no words or pictures of slides in it.</summary>
    public bool IsForSlide { get; set; } = true;

    /// <summary>The canvas that can show the code of a shader layer; null when the editor has its own place for code.</summary>
    public EditorCanvas? Canvas { get; set; }

    /// <summary>Whether the words of an object are only a sample, as in the box of a theme slide that gets the words of the slides. Then nobody can write them here.</summary>
    internal Func<CanvasObject, bool> IsSample { get; set; } = _ => false;

    /// <summary>When false, there is no choice for the mix with what is below, for something that is not on a slide.</summary>
    public bool ShowBlend { set => InsBlend.Visibility = Ui.Vis(value); }

    /// <summary>What the editor shows under the sections.</summary>
    public object? Footer { get => FooterSlot.Content; set => FooterSlot.Content = value; }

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
        _waiting = DispatcherQueue.Post(Refresh);
    }

    void Refresh()
    {
        _waiting = false;
        var free = Selection?.FreeWithGroups ?? [];
        _units = free.Count > 0 ? Selection!.Units : Selection?.All.ToList() ?? [];
        _shown = free.Count > 0 ? free : _units;
        Follow();
        Visibility = Ui.Vis(_shown.Count > 0);
        if (Target is not { } t) return;
        // The guard stops the events of the fields from writing the values back.
        _loading = true;
        try
        {
            Fields.IsEnabled = free.Count > 0;
            bool one = _units.Count == 1;
            KindIcon.Glyph = one ? _units[0].Glyph : "\uE8B3";
            NameBox.Visibility = Ui.Vis(one);
            CountText.Visibility = Ui.Hide(one);
            CountText.Text = $"{_units.Count} objects";
            _name.Show(_units[0].Name);
            ShowSections(t, one);
            foreach (var f in _table) if (_shown.Where(f.On).ToList() is { Count: > 0 } on) f.Show(on);
        }
        finally { _loading = false; }
    }

    void ShowSections(CanvasObject t, bool one)
    {
        bool Any(Func<CanvasObject, bool> on) => _shown.Exists(o => on(o));
        InsAcross.Visibility = InsDown.Visibility = Ui.Vis(_units.Count > 2);
        InsRotation.Visibility = Ui.Vis(Any(CanTurn));
        ShowLayout();
        InsRadius.Visibility = Ui.Vis(Any(HasCorners));
        FlipPanel.Visibility = Ui.Vis(Any(IsMedia));
        TextSection.Visibility = ColorSection.Visibility = ShadowSection.Visibility = Ui.Vis(Any(IsText));
        InsWords.Visibility = InsLive.Visibility = Ui.Vis(one && IsText(t) && !IsSample(t));
        FillSection.Visibility = Ui.Vis(Any(HasFill));
        FillSection.IsEmpty = !Any(o => HasFill(o) && PaintsOf(o, PaintPart.Box).Count > 0);
        ColorSection.IsEmpty = !Any(o => IsText(o) && PaintsOf(o, PaintPart.Words).Count > 0);
        BorderSection.Visibility = Ui.Vis(Any(HasBorder));
        BorderSection.IsEmpty = !Any(o => HasBorder(o) && o.StrokeWidth > 0) && !_steps.IsOpen("stroke");
        bool words = !Any(o => HasBorder(o) && !IsText(o));
        (BorderSection.Title, BorderSection.Thing) = words ? ("Outline", "outline") : ("Border", "border");
        ShadowSection.IsEmpty = !Any(o => IsText(o) && o.Shadow);
        ShaderSection.Visibility = Ui.Vis(_shown.TrueForAll(IsShader));
        ShapeSection.Visibility = Ui.Vis(Any(IsShape));
        LiveSection.Visibility = Ui.Vis(one && t.Kind == CanvasKind.Live);
        ShowBuilds();
        ShowFilters(t);
        ShowVersions(t);
        ShowStyles();
    }

    static bool Same<T>(List<CanvasObject> on, Func<CanvasObject, T> get) => on.TrueForAll(o => EqualityComparer<T>.Default.Equals(get(o), get(on[0])));

    // ---- The table of fields ----

    static bool All(CanvasObject o) => true;
    /// <summary>What the user picked, and not what is in a picked group.</summary>
    bool Unit(CanvasObject o) => _units.Contains(o);
    bool CanTurn(CanvasObject o) => Unit(o) && !IsGroup(o);
    static bool IsText(CanvasObject o) => o.Kind == CanvasKind.Text;
    static bool IsShape(CanvasObject o) => o.Kind == CanvasKind.Shape;
    static bool IsShader(CanvasObject o) => o.Kind == CanvasKind.Shader;
    static bool IsMedia(CanvasObject o) => o.Kind == CanvasKind.Media;
    static bool HasPoints(CanvasObject o) => IsShape(o) && o.Form is ShapeForm.Polygon or ShapeForm.Star or ShapeForm.Flower;
    static bool HasDepth(CanvasObject o) => IsShape(o) && o.Form is ShapeForm.Star or ShapeForm.Flower or ShapeForm.Crescent or ShapeForm.Ring or ShapeForm.Arc or ShapeForm.Cross or ShapeForm.Trapezoid or ShapeForm.Parallelogram;
    static bool HasCorners(CanvasObject o) => o.Kind is not (CanvasKind.Filter or CanvasKind.Group) && (!IsShape(o) || o.Form is ShapeForm.Box or ShapeForm.Polygon or ShapeForm.Star or ShapeForm.Cross or ShapeForm.Trapezoid or ShapeForm.Parallelogram);
    static bool HasFill(CanvasObject o) => o.Kind is not (CanvasKind.Shader or CanvasKind.Filter or CanvasKind.Group);
    static bool HasBorder(CanvasObject o) => o.Kind is not (CanvasKind.Filter or CanvasKind.Group);

    void MakeTable()
    {
        Number(InsX, "x", "Change X", Unit, o => o.X, (o, v) => Put(o, TurnedBox.Of(o) with { X = v }));
        Number(InsY, "y", "Change Y", Unit, o => o.Y, (o, v) => Put(o, TurnedBox.Of(o) with { Y = v }));
        _table.Add(new(Unit, on => { InsW.Show(Same(on, o => o.W) ? on[0].W : double.NaN); InsH.Show(Same(on, o => o.H) ? on[0].H : double.NaN); }));
        InsW.Stepped += by => { Flush(); Resize("w", "Change width", was => (by(was.W), InsKeepRatio.IsChecked == true ? Math.Round(by(was.W) * was.H / was.W) : was.H), true); };
        InsH.Stepped += by => { Flush(); Resize("h", "Change height", was => (InsKeepRatio.IsChecked == true ? Math.Round(by(was.H) * was.W / was.H) : was.W, by(was.H)), true); };
        InsW.Changed += (v, done) => Resize("w", "Change width", was => (v, InsKeepRatio.IsChecked == true ? Math.Round(v * was.H / was.W) : was.H), done);
        InsH.Changed += (v, done) => Resize("h", "Change height", was => (InsKeepRatio.IsChecked == true ? Math.Round(v * was.W / was.H) : was.W, v), done);
        Number(InsRotation, "rot", "Change rotation", CanTurn, o => o.Rotation, (o, v) => o.Rotation = v);
        Number(InsRadius, "radius", "Change corner radius", HasCorners, o => o.CornerRadius, (o, v) => o.CornerRadius = v);
        Switch(InsFlipX, "flip", "Flip", IsMedia, o => (o.Flip & Flip.Horizontal) != 0, (o, v) => o.Flip = v ? o.Flip | Flip.Horizontal : o.Flip & ~Flip.Horizontal);
        Switch(InsFlipY, "flip", "Flip", IsMedia, o => (o.Flip & Flip.Vertical) != 0, (o, v) => o.Flip = v ? o.Flip | Flip.Vertical : o.Flip & ~Flip.Vertical);

        MakeLayoutTable();
        Pick(InsForm, "form", "Change form", IsShape, o => (int)o.Form, (o, v) => o.Form = (ShapeForm)v);
        Number(InsPoints, "points", "Change points", HasPoints, o => o.Points, (o, v) => o.Points = (int)Math.Round(v));
        Number(InsDepth, "depth", "Change depth", HasDepth, o => o.Depth * 100, (o, v) => o.Depth = v / 100);
        _table.Add(new(IsShape, ShowShape));

        _table.Add(new(IsText, ShowText));
        Number(InsSize, "size", "Change text size", IsText, o => o.FontSize, (o, v) => o.FontSize = v);
        Number(InsSpacing, "spacing", "Change letter spacing", IsText, o => o.LetterSpacing, (o, v) => o.LetterSpacing = v);
        Number(InsLineSpacing, "lines", "Change line spacing", IsText, o => o.LineSpacing, (o, v) => o.LineSpacing = v);
        Switch(InsBold, "weight", "Change weight", IsText, o => o.ShownWeight, w => w >= 600, on => on ? 600 : 400, (o, v) => o.ShownWeight = v);
        Switch(InsItalic, "italic", "Change italic", IsText, o => o.Italic, (o, v) => o.Italic = v);
        Switch(InsUnderline, "under", "Change underline", IsText, o => o.Underline, (o, v) => o.Underline = v);
        Switch(InsStrike, "strike", "Change strikethrough", IsText, o => o.Strike, (o, v) => o.Strike = v);
        Switch(InsBullets, "list", "Change list", IsText, o => o.List, l => l == TextList.Bullets, on => on ? TextList.Bullets : TextList.None, (o, v) => o.List = v);
        Switch(InsNumbers, "list", "Change list", IsText, o => o.List, l => l == TextList.Numbers, on => on ? TextList.Numbers : TextList.None, (o, v) => o.List = v);
        Number(InsParagraph, "para", "Change space between lines", IsText, o => o.ParagraphSpacing, (o, v) => o.ParagraphSpacing = v);
        Number(InsInset, "inset", "Change space in the box", IsText, o => o.Inset, (o, v) => o.Inset = v);
        Switch(InsFit, "fit", "Change shrink to fit", IsText, o => o.ScaleToFit, (o, v) => o.ScaleToFit = v);
        Pick(InsCase, "case", "Change capitalization", IsText, o => (int)o.Case, (o, v) => o.Case = (TextCase)v);
        Group(InsAlign, "align", "Change alignment", IsText, o => (int)o.Align, (o, v) => o.Align = (TextAlign)v);
        Group(InsVAlign, "valign", "Change place in the box", IsText, o => (int)o.VAlign, (o, v) => o.VAlign = (TextVAlign)v);

        Fill(TextFills, PaintPart.Words, "color", IsText);
        Fill(BoxFills, PaintPart.Box, "fill", HasFill);
        Fill(BorderFills, PaintPart.Border, "sfills", HasBorder);
        _table.Add(new(HasBorder, ShowBorder));
        Number(InsBorder, "stroke", "Change outline width", HasBorder, o => o.StrokeWidth, (o, v) => o.StrokeWidth = v);
        Pick(InsBorderPlace, "splace", "Change place of the border", HasBorder, PlaceOf, PlaceAt);
        Number(InsDash, "dash", "Change dashes", HasDashes, o => o.StrokeDash, (o, v) => o.StrokeDash = v);
        Number(InsGap, "gap", "Change dashes", HasDashes, o => o.StrokeGap > 0 ? o.StrokeGap : o.StrokeDash, (o, v) => o.StrokeGap = v);
        Number(InsShadowDistance, "sdist", "Change shadow distance", IsText, o => o.ShadowDistance, (o, v) => o.ShadowDistance = v);
        Number(InsShadowAngle, "sangle", "Change shadow direction", IsText, o => o.ShadowAngle, (o, v) => o.ShadowAngle = v);
        Number(InsShadowBlur, "sblur", "Change shadow softness", IsText, o => o.ShadowBlur, (o, v) => o.ShadowBlur = v);
        Well(InsShadowColor, "shcolor", "Change shadow color", IsText, o => o.ShadowColor, (o, v) => o.ShadowColor = v);

        Number(InsOpacity, "opacity", "Change opacity", Unit, o => o.Opacity * 100, (o, v) => o.Opacity = v / 100);
        Pick(InsBlend, "blend", "Change mix", Unit, o => (int)o.Blend, (o, v) => o.Blend = (PictureBlend)v);
        _table.Add(new(Unit, ShowRules));
        _table.Add(new(IsShader, ShowShader));
        _table.Add(new(o => o.Kind == CanvasKind.Live, on => ShowSource(on[0])));
        MakeBuildTable();
    }

    void Number(NumberField f, string key, string label, Func<CanvasObject, bool> on, Func<CanvasObject, double> get, Action<CanvasObject, double> set)
    {
        f.Changed += (v, done) => Change(key, label, on, get, set, (_, _) => v, done);
        // Each object goes on from its own value, so this also works where they differ.
        f.Stepped += by => { Flush(); Change(key, label, on, get, set, (_, was) => by(was), true); };
        _table.Add(new(on, all => f.Show(Same(all, get) ? get(all[0]) : double.NaN)));
    }

    void Resize(string key, string label, Func<(double W, double H), (double W, double H)> next, bool done) =>
        Change(key, label, Unit, o => (o.W, o.H), (o, v) => Put(o, TurnedBox.Of(o) with { W = v.W, H = v.H }), (_, was) => next(was), done);

    void Put(CanvasObject o, TurnedBox to) { if (IsGroup(o) && Selection is { } s) s.Tree.Put(o, to); else to.To(o); }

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

    /// <summary>A button for one of several values.</summary>
    void Switch<T>(Microsoft.UI.Xaml.Controls.Primitives.ToggleButton box, string key, string label, Func<CanvasObject, bool> on, Func<CanvasObject, T> get, Func<T, bool> has, Func<bool, T> value, Action<CanvasObject, T> set)
    {
        box.Click += (_, _) => { var v = value(!_shown.Where(on).All(o => has(get(o)))); Change(key, label, on, get, set, (_, _) => v, true); Later(); };
        _table.Add(new(on, all => box.IsChecked = Same(all, o => has(get(o))) ? has(get(all[0])) : null));
    }

    void Group(ButtonGroup box, string key, string label, Func<CanvasObject, bool> on, Func<CanvasObject, int> get, Action<CanvasObject, int> set)
    {
        box.SelectionChanged += (_, _) => { int v = box.SelectedIndex; Change(key, label, on, get, set, (_, _) => v, true); };
        _table.Add(new(on, all => { box.IsEnabled = Fields.IsEnabled; box.SelectedIndex = Same(all, get) ? get(all[0]) : -1; }));
    }

    /// <summary>A group of buttons for a value that depends on the one before.</summary>
    void Group<T>(ButtonGroup box, string key, string label, Func<CanvasObject, bool> on, Func<CanvasObject, T> get, Func<T, int> index, Func<CanvasObject, T, int, T> next, Action<CanvasObject, T> set)
    {
        box.SelectionChanged += (_, _) => { int v = box.SelectedIndex; Change(key, label, on, get, set, (o, was) => next(o, was, v), true); };
        _table.Add(new(on, all => { box.IsEnabled = Fields.IsEnabled; box.SelectedIndex = Same(all, o => index(get(o))) ? index(get(all[0])) : -1; }));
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
        if (_loading || Selection?.FreeWithGroups.Where(on).ToList() is not { Count: > 0 } all) return;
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

    void Rename(string to)
    {
        if (_units is not [var o]) return;
        var from = o.Name;
        UndoStack.Edit.Do("Rename object", () => o.Name = to, () => o.Name = from);
    }

    /// <summary>The selection changes in a moment. What the user typed and did not enter is for the objects that are selected now.</summary>
    void CommitTyped()
    {
        _name.Commit();
        for (var e = XamlRoot is { } root ? FocusManager.GetFocusedElement(root) as DependencyObject : null; e is not null; e = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(e))
            if (e is NumberField field) { field.Commit(); return; }
    }

    void OnAlignObjects(object s, RoutedEventArgs e)
    {
        Flush();
        if (s is Button { Tag: string side }) Selection?.Align(Enum.Parse<AlignTo>(side));
    }

    void OnDistribute(object s, RoutedEventArgs e) { Flush(); Selection?.Distribute(ReferenceEquals(s, InsAcross)); }

    void OnStyleMenu(object? s, object e) => (InsCopyStyle.IsEnabled, InsPasteStyle.IsEnabled) = (Selection?.CanCopyStyle == true, Selection?.CanPasteStyle == true);
    void OnCopyStyle(object s, RoutedEventArgs e) => Selection?.CopyStyle();
    void OnPasteStyle(object s, RoutedEventArgs e) => Selection?.PasteStyle();

    // ---- What an object can have or not ----

    void OnShadowAdded() => Change("shadow", "Add shadow", IsText, o => o.Shadow, (o, v) => o.Shadow = v, (_, _) => true, true);
    void OnShadowRemoved() => Change("shadow", "Remove shadow", IsText, o => o.Shadow, (o, v) => o.Shadow = v, (_, _) => false, true);
}
