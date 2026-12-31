using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using System.Collections.ObjectModel;
using Windows.Foundation;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// The shared editing canvas. Set Objects and Behind, and call Connect once. The picture is a plan that the painter of the outputs
/// draws, so the editor is exactly what the audience sees.
/// Ensures: the canvas redraws when Objects changes, when any object's property changes, and when the selection changes.
/// Hidden objects are not drawn; locked objects are drawn but cannot be picked.
/// The other files of this class hold the zoom (View), what the pointer does (Pointer), the keys and the menu (Keys), the words (Typing), and the rulers and guides (Rulers).
/// </summary>
public sealed partial class EditorCanvas : UserControl
{
    public static readonly DependencyProperty ObjectsProperty = DependencyProperty.Register(nameof(Objects), typeof(ObservableCollection<CanvasObject>), typeof(EditorCanvas), new PropertyMetadata(null, (d, _) => ((EditorCanvas)d).OnObjectsChanged()));
    public static readonly DependencyProperty ShowSafeAreaProperty = DependencyProperty.Register(nameof(ShowSafeArea), typeof(bool), typeof(EditorCanvas), new PropertyMetadata(false, (d, e) => ((EditorCanvas)d).SafeArea.Visibility = Ui.Vis((bool)e.NewValue)));

    public ObservableCollection<CanvasObject>? Objects { get => (ObservableCollection<CanvasObject>?)GetValue(ObjectsProperty); set => SetValue(ObjectsProperty, value); }
    public bool ShowSafeArea { get => (bool)GetValue(ShowSafeAreaProperty); set => SetValue(ShowSafeAreaProperty, value); }

    /// <summary>What is selected. The object list and the inspector of the editor use the same one.</summary>
    public ObjectSelection Selection { get; } = new();

    /// <summary>The object that was picked last. Setting it to that object keeps the others selected too.</summary>
    public CanvasObject? SelectedObject
    {
        get => Selection.Main;
        set { if (!ReferenceEquals(value, Selection.Main)) Selection.Only(value); }
    }

    /// <summary>Raised when the selection changes, but not when the editor gives the canvas other Objects.</summary>
    public event EventHandler<CanvasObject?>? SelectionChanged;

    /// <summary>What the frame shows behind the objects. The canvas asks for it at each drawing.</summary>
    internal Func<PlanBuilder, Items<PlanItem>>? Behind { get; set { field = value; DrawPicture(); } }

    /// <summary>Makes the whole picture in place of the objects over Behind, for an editor whose objects do not show as they are.</summary>
    internal Func<PlanBuilder, FramePlan?>? Plan { get; set { field = value; DrawPicture(); } }

    /// <summary>The filters over all objects, as a background has them.</summary>
    internal IReadOnlyList<FilterUse> Filters { get; set { if (field.SequenceEqual(value)) return; field = value; DrawPicture(); } } = [];

    /// <summary>The code of the selected shader layer is open under the picture.</summary>
    public bool ShowsCode { get; set { field = value; SyncCode(); } }

    void SyncCode()
    {
        var o = ShowsCode && _following && Selection.All.Count == 1 && SelectedObject is { Kind: CanvasKind.Shader, IsLocked: false, Code.Length: > 0 } sel ? sel : null;
        if (o is null) Code.Leave();
        else Code.Show(o, o.Code, code => o.Code = code, () => Objects is { } all && ShaderCatalog.CodesOf(all.ToList()).Contains(new(o.Code, true)));
        Code.Visibility = Ui.Vis(o is not null);
        CodeRow.Height = o is null ? new(0) : new(2, GridUnitType.Star);
    }

    readonly PlanBuilder _builder = new(XamlFonts.Measure, _ => 0);
    readonly ObjectWatch _objects;

    public EditorCanvas()
    {
        InitializeComponent();
        _objects = new(DrawLater);
        Selection.Changed += OnSelection;
        StartView();
        StartPointer();
        StartKeys();
        StartTyping();
        Loaded += (_, _) => Follow();
        Unloaded += (_, _) => Follow();
    }

    /// <summary>Joins the parts of an editor, so that all of them work with one selection.</summary>
    /// <param name="side">Where an object goes on a screen that is wider than a slide: Middle, or Usual for the side of a prop. Null when that cannot be chosen.</param>
    internal void Connect(ObjectList rows, ObjectInspector inspector, ZoomButton zoom, CanvasTools tools, VersionBar? versions = null, HoldTo? side = null)
    {
        _versions = versions;
        tools.Connect(this, versions);
        rows.Selection = Selection;
        inspector.Canvas = this;
        inspector.Side = side;
        inspector.Selection = Selection;
        zoom.Canvas = this;
        _canType = o => !inspector.IsSample(o);
        Selection.Takes = o => !inspector.IsForSlide || o.Kind != CanvasKind.Live || LiveParts.ScreenOf(o.Source) is not null;
    }

    VersionBar? _versions;

    /// <summary>Says when the screens that the canvas is about show something else, because their layer set changes the slide.</summary>
    void SyncNote()
    {
        var text = _versions?.Note ?? "";
        if (Note.Message != text) Note.Message = text;
        NoteButton.Visibility = Ui.Vis(_versions?.HasPlate == true);
        Note.IsOpen = text.Length > 0;
    }

    void OnPlate(object sender, RoutedEventArgs e)
    {
        // The button goes with its note, and the keys are for the canvas then.
        Focus(FocusState.Programmatic);
        _versions?.StartWithPlate();
    }

    bool _following, _giving, _waiting;

    /// <summary>The events can come in the other order when an element moves, so only its state now counts.</summary>
    void Follow()
    {
        if (IsLoaded == _following) return;
        _following = IsLoaded;
        if (_following) UndoStack.Edit.Settling += SettleHand; else UndoStack.Edit.Settling -= SettleHand;
        if (_following) { SourceCatalog.Changed += DrawPicture; ThumbView.Changed += DrawPicture; CanvasGuides.Changed += DrawMarks; }
        else { SourceCatalog.Changed -= DrawPicture; ThumbView.Changed -= DrawPicture; CanvasGuides.Changed -= DrawMarks; EndNudge(); EndFade(); EndDrag(); EndTyping(); }
        _objects.Objects = _following ? Objects : null;
        Redraw();
    }

    void OnObjectsChanged()
    {
        _plays = null;
        EndDrag();
        EndTyping();
        _giving = true;
        Selection.Objects = Objects;
        _giving = false;
        if (!_following) return;
        _objects.Objects = Objects;
        Redraw();
    }

    void OnSelection()
    {
        DrawLater();
        SyncCode();
        if (!_giving) SelectionChanged?.Invoke(this, SelectedObject);
    }

    // ---- Drawing ----

    /// <summary>Draws one time for all the changes that come together, such as a move of ten objects.</summary>
    void DrawLater()
    {
        if (_waiting) return;
        _waiting = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.High, () => { _waiting = false; Redraw(); });
    }

    /// <summary>Draws the objects and the outlines again.</summary>
    public void Redraw()
    {
        Selection.Keep();
        SyncCode();
        SyncNote();
        DrawPicture();
        DrawBoxes();
        DrawMarks();
    }

    FramePlan? _frame;

    /// <summary>The picture can be another one now.</summary>
    internal event Action? PictureChanged;

    /// <summary>Draws only the picture. Nothing happens when it is the same.</summary>
    public void DrawPicture()
    {
        if (!_following) return;
        _frame = Plan?.Invoke(_builder) ?? (_plays is { } at && Objects is { } all ? _builder.Playing(at, Behind?.Invoke(_builder) ?? [], all, Filters, FrameSize) : _builder.Canvas(Behind?.Invoke(_builder) ?? [], Objects ?? [], Filters, FrameSize));
        ShowPicture();
        PictureChanged?.Invoke();
    }

    readonly Dictionary<CanvasObject, Border> _boxes = [];

    /// <summary>The objects that the canvas shows, the lowest first. A group is not one of them, but the objects in it are.</summary>
    List<CanvasObject> Drawn => Selection.Tree.InOrder().Where(o => o.IsOnCanvas && o.Kind != CanvasKind.Group).ToList();

    /// <summary>One box for each object that shows, in the units of the frame. A box stays while its object does.</summary>
    void DrawBoxes()
    {
        var shown = _following ? Drawn.ToHashSet() : [];
        foreach (var gone in _boxes.Keys.Where(o => !shown.Contains(o)).ToList()) { Layer.Children.Remove(_boxes[gone]); _boxes.Remove(gone); }
        foreach (var o in shown)
        {
            if (!_boxes.TryGetValue(o, out var box)) Layer.Children.Add(_boxes[o] = box = new() { RenderTransformOrigin = new(0.5, 0.5), RenderTransform = new RotateTransform() });
            (box.Width, box.Height, ((RotateTransform)box.RenderTransform).Angle) = (o.W, o.H, o.Rotation);
            Canvas.SetLeft(box, o.X);
            Canvas.SetTop(box, o.Y);
            if (AutomationProperties.GetName(box) != o.Name) AutomationProperties.SetName(box, o.Name);
        }
    }

    // ---- Outlines, handles and guides ----

    /// <summary>The elements of Marks by their style, with the number of them that this drawing uses. They stay for the next drawing.</summary>
    readonly Dictionary<string, (List<FrameworkElement> Made, int Used)> _marks = [];

    T Mark<T>(string style, double x, double y, double w, double h, double angle = 0) where T : FrameworkElement, new()
    {
        var (made, used) = _marks.TryGetValue(style, out var had) ? had : ([], 0);
        if (used == made.Count)
        {
            var add = new T { Style = (Style)Application.Current.Resources[style], RenderTransformOrigin = new(0.5, 0.5), RenderTransform = new RotateTransform() };
            made.Add(add);
            Marks.Children.Add(add);
        }
        var e = (T)made[used];
        _marks[style] = (made, used + 1);
        e.Visibility = Visibility.Visible;
        (e.Width, e.Height, ((RotateTransform)e.RenderTransform).Angle) = (w, h, angle);
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        return e;
    }

    void DrawMarks()
    {
        foreach (var key in _marks.Keys.ToList()) _marks[key] = (_marks[key].Made, 0);
        if (_following) DrawGuides();
        if (_following && Objects is { } all)
        {
            var tree = Selection.Tree;
            var picked = Selection.All.Where(o => o.IsOnCanvas && all.Contains(o) && tree.BoxOf(o) is not null).ToList();
            if (_hover is { IsOnCanvas: true } hover && !picked.Contains(hover) && tree.BoxOf(hover) is { } over) Outline("EditorHoverStyle", over);
            foreach (var o in picked) Outline(picked.Count > 1 ? "EditorHoverStyle" : "EditorSelectionStyle", tree.BoxOf(o)!.Value);
            // The groups around what is selected, so the user sees where the object is.
            foreach (var g in Selection.Open) if (tree.BoxOf(g) is { } around) Outline("EditorGroupStyle", around);
            if (_drag is null && _typing is null && picked is [var held]) DrawSides(held, tree.BoxOf(held)!.Value.Outer);
            if (Handles is { } box)
            {
                if (picked.Count > 1) Outline("EditorSelectionStyle", box);
                foreach (var spot in HandleSpots)
                {
                    var at = ToView(box.Out(box.W * spot.X, box.H * spot.Y));
                    // On a small object, the handles of the sides would cover it.
                    if (spot.X == 0.5 && box.W * _zoom < 40 || spot.Y == 0.5 && box.H * _zoom < 40) continue;
                    Mark<Border>("EditorHandleStyle", at.X - 6, at.Y - 6, 12, 12);
                }
                if (_turnAt is { } turn) Mark<FontIcon>("EditorTurnStyle", turn.X - 10, turn.Y - 10, 20, 20);
            }
            DrawTyping();
            foreach (var g in _guides) Line(g);
            if (_marquee is { } m) { var a = ToView((m.X, m.Y)); Mark<Rectangle>("EditorMarqueeStyle", a.X, a.Y, m.W * _zoom, m.H * _zoom); }
            if (_label is { } words && Handles is { } about)
            {
                var o = about.Outer;
                Label(words, ToView((o.CenterX, o.Bottom)) is var under ? new(under.X, under.Y + 20) : default);
            }
        }
        foreach (var (made, used) in _marks.Values) for (int i = used; i < made.Count; i++) made[i].Visibility = Visibility.Collapsed;
        DrawRulers();
    }

    /// <summary>A line to each side of the picture that the object holds to.</summary>
    void DrawSides(CanvasObject o, TurnedBox b)
    {
        if (o.HoldX is HoldTo.Start or HoldTo.Both && b.X > 0) Line(new(0, b.CenterY, b.X, b.CenterY));
        if (o.HoldX is HoldTo.End or HoldTo.Both && b.Right < FrameSize.W) Line(new(b.Right, b.CenterY, FrameSize.W, b.CenterY));
        if (o.HoldY is HoldTo.Start or HoldTo.Both && b.Y > 0) Line(new(b.CenterX, 0, b.CenterX, b.Y));
        if (o.HoldY is HoldTo.End or HoldTo.Both && b.Bottom < FrameSize.H) Line(new(b.CenterX, b.Bottom, b.CenterX, FrameSize.H));
    }

    void Outline(string style, TurnedBox b)
    {
        var center = ToView((b.CenterX, b.CenterY));
        double w = b.W * _zoom, h = b.H * _zoom;
        Mark<Border>(style, center.X - w / 2, center.Y - h / 2, w, h, b.Angle);
    }

    void Line(Guide g)
    {
        var (a, b) = (ToView((g.X1, g.Y1)), ToView((g.X2, g.Y2)));
        bool up = g.X1 == g.X2;
        Mark<Rectangle>("EditorGuideStyle", up ? a.X - 0.5 : a.X, up ? a.Y : a.Y - 0.5, up ? 1 : Math.Max(0, b.X - a.X), up ? Math.Max(0, b.Y - a.Y) : 1);
        if (g.Length is { } length) Label($"{length:0}", up ? new(a.X + 20, (a.Y + b.Y) / 2) : new((a.X + b.X) / 2, a.Y + 14));
    }

    /// <summary>A few words on the canvas with their middle at a point.</summary>
    void Label(string words, Point at)
    {
        double w = 12 + 7.2 * words.Length;
        var label = Mark<Border>("EditorLabelStyle", at.X - w / 2, at.Y - 10, w, 20);
        if (label.Child is not TextBlock text) label.Child = text = new() { Style = (Style)Application.Current.Resources["EditorLabelTextStyle"] };
        text.Text = words;
    }

    static readonly (double X, double Y)[] HandleSpots = [(0, 0), (0.5, 0), (1, 0), (0, 0.5), (1, 0.5), (0, 1), (0.5, 1), (1, 1)];

    /// <summary>The box that has the handles: the selected object, or the straight box around several; null when none of them can change, and while the user types.</summary>
    TurnedBox? Handles => _typing is not null ? null : Selection.Free.Where(o => o.IsOnCanvas).Select(TurnedBox.Of).ToList() switch { [] => null, [var one] => one, var several => TurnedBox.Around(several) };
}
