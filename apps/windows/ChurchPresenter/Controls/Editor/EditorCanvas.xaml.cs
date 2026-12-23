using ChurchPresenter.Data;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System.Collections.Specialized;
using System.ComponentModel;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.System;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// The shared editing canvas. Set Objects and Backdrop; read and set SelectedObject.
/// A click on an unlocked, visible object selects it; a click on empty frame clears the selection.
/// Ensures: the canvas redraws when Objects changes, when any object's property changes, and when SelectedObject changes.
/// Hidden objects are not drawn; locked objects are drawn but cannot be picked.
/// A drag on the selection moves it and snaps its edges and center to the frame, the safe area and the other objects
/// (hold Alt to place it freely). A drag on a handle resizes it; hold Shift on a corner to keep its shape.
/// Each drag is one undo step.
/// </summary>
public sealed partial class EditorCanvas : UserControl
{
    public static readonly DependencyProperty ObjectsProperty = DependencyProperty.Register(nameof(Objects), typeof(IList<CanvasObject>), typeof(EditorCanvas), new PropertyMetadata(null, (d, _) => ((EditorCanvas)d).OnObjectsChanged()));
    public static readonly DependencyProperty SelectedObjectProperty = DependencyProperty.Register(nameof(SelectedObject), typeof(CanvasObject), typeof(EditorCanvas), new PropertyMetadata(null, (d, _) => ((EditorCanvas)d).Redraw()));
    public static readonly DependencyProperty BackdropProperty = DependencyProperty.Register(nameof(Backdrop), typeof(Brush), typeof(EditorCanvas), new PropertyMetadata(null, (d, e) => ((EditorCanvas)d).Frame.Background = (Brush?)e.NewValue));
    public static readonly DependencyProperty ShowSafeAreaProperty = DependencyProperty.Register(nameof(ShowSafeArea), typeof(bool), typeof(EditorCanvas), new PropertyMetadata(false, (d, e) => ((EditorCanvas)d).SafeArea.Visibility = (bool)e.NewValue ? Visibility.Visible : Visibility.Collapsed));

    public IList<CanvasObject>? Objects { get => (IList<CanvasObject>?)GetValue(ObjectsProperty); set => SetValue(ObjectsProperty, value); }
    public CanvasObject? SelectedObject { get => (CanvasObject?)GetValue(SelectedObjectProperty); set => SetValue(SelectedObjectProperty, value); }
    /// <summary>What the frame shows behind the objects: the slide background, a checkerboard or a preview slide.</summary>
    public Brush? Backdrop { get => (Brush?)GetValue(BackdropProperty); set => SetValue(BackdropProperty, value); }
    public bool ShowSafeArea { get => (bool)GetValue(ShowSafeAreaProperty); set => SetValue(ShowSafeAreaProperty, value); }

    /// <summary>Raised when a click on the canvas changes the selection (not when SelectedObject is set in code).</summary>
    public event EventHandler<CanvasObject?>? SelectionChanged;

    /// <summary>Optional element drawn under the objects, inside the frame, such as a live slide behind a prop.</summary>
    public UIElement? Underlay
    {
        get => _underlay;
        set
        {
            if (_underlay is not null) Frame.Children.Remove(_underlay);
            _underlay = value;
            // Index 0 is the hit rectangle; the underlay goes right above it, below the objects.
            if (value is not null) Frame.Children.Insert(1, value);
        }
    }

    /// <summary>A drag in progress: the object, where the pointer started, the object's box then, and the handle (null to move).</summary>
    sealed record Drag(CanvasObject Target, Point Start, double X, double Y, double W, double H, (double Fx, double Fy)? Handle)
    {
        public bool Moved { get; set; }
    }

    UIElement? _underlay;
    Drag? _drag;
    INotifyCollectionChanged? _watched;
    readonly List<CanvasObject> _hooked = [];

    public EditorCanvas()
    {
        InitializeComponent();
        Frame.PointerPressed += OnPressed;
        Frame.PointerMoved += OnMoved;
        Frame.PointerReleased += OnReleased;
        Frame.PointerCaptureLost += OnCaptureLost;
        Unloaded += (_, _) => Unhook();
    }

    // ---- Watching the objects ----

    void OnObjectsChanged()
    {
        Unhook();
        if (Objects is INotifyCollectionChanged c) { _watched = c; c.CollectionChanged += OnCollectionChanged; }
        HookObjects();
        Redraw();
    }

    void Unhook()
    {
        if (_watched is not null) _watched.CollectionChanged -= OnCollectionChanged;
        _watched = null;
        UnhookObjects();
    }

    void HookObjects()
    {
        if (Objects is null) return;
        foreach (var o in Objects) { o.PropertyChanged += OnObjectChanged; _hooked.Add(o); }
    }

    void UnhookObjects()
    {
        foreach (var o in _hooked) o.PropertyChanged -= OnObjectChanged;
        _hooked.Clear();
    }

    void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        UnhookObjects();
        HookObjects();
        Redraw();
    }

    void OnObjectChanged(object? sender, PropertyChangedEventArgs e) => Redraw();

    // ---- Drawing ----

    /// <summary>Rebuilds the drawn objects and the selection outline.</summary>
    public void Redraw()
    {
        Layer.Children.Clear();
        SelectionLayer.Children.Clear();
        if (Objects is null) return;
        foreach (var o in Objects.Where(o => !o.IsHidden)) Layer.Children.Add(Build(o));
        if (SelectedObject is { IsHidden: false } sel && Objects.Contains(sel)) SelectionLayer.Children.Add(Outline(sel));
        DrawGuides();
    }

    static FrameworkElement Build(CanvasObject o)
    {
        // The screens' own drawing, so the editor is exactly what the audience sees.
        var box = ObjectVisual.Build(o, o.ShownText, o.Kind == CanvasKind.Media ? NoPicture(o) : null);
        Canvas.SetLeft(box, o.X);
        Canvas.SetTop(box, o.Y);
        AutomationProperties.SetName(box, o.Name);
        return box;
    }

    const double Pad = 16;

    /// <summary>Position and turn an element to match an object. The turn is about the center, as on the screens.</summary>
    static void Place(FrameworkElement e, CanvasObject o)
    {
        Canvas.SetLeft(e, o.X);
        Canvas.SetTop(e, o.Y);
        e.RenderTransformOrigin = new Point(0.5, 0.5);
        e.RenderTransform = new RotateTransform { Angle = o.Rotation };
    }

    /// <summary>Tells the user which media item has no picture. Only the editor shows it.</summary>
    static UIElement NoPicture(CanvasObject o)
    {
        var why = SourceCatalog.Find(o.MediaFile) switch { null => "not in the library", { Missing: true } => "file missing", _ => "no picture" };
        var light = new SolidColorBrush(Color.FromArgb(255, 220, 220, 225));
        var stack = new StackPanel { Spacing = 12, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(new FontIcon { Glyph = "\uEB9F", FontSize = 96, Foreground = light });
        stack.Children.Add(new TextBlock { Text = $"{o.MediaFile} · {why}", FontSize = 40, Foreground = light, TextTrimming = TextTrimming.CharacterEllipsis });
        return new Border { Background = new SolidColorBrush(Color.FromArgb(255, 28, 28, 32)), Child = stack, Padding = new Thickness(Pad) };
    }

    /// <summary>The outline and eight handles, in one canvas that turns with the object.</summary>
    static Canvas Outline(CanvasObject o)
    {
        var group = new Canvas { Width = o.W, Height = o.H };
        Place(group, o);
        group.Children.Add(new Border { Width = o.W, Height = o.H, Style = Res("EditorSelectionStyle") });
        foreach (var (fx, fy) in HandleSpots)
        {
            var h = new Border { Style = Res("EditorHandleStyle") };
            Canvas.SetLeft(h, o.W * fx - 10);
            Canvas.SetTop(h, o.H * fy - 10);
            group.Children.Add(h);
        }
        return group;
    }

    static readonly (double, double)[] HandleSpots = [(0, 0), (0.5, 0), (1, 0), (0, 0.5), (1, 0.5), (0, 1), (0.5, 1), (1, 1)];

    static Style Res(string key) => (Style)Application.Current.Resources[key];

    // ---- Picking and moving ----

    /// <summary>The top object under a point that is drawn and not locked.</summary>
    CanvasObject? HitTest(Point p) => Objects?.LastOrDefault(o => !o.IsHidden && !o.IsLocked && Contains(o, p));

    static bool Contains(CanvasObject o, Point p)
    {
        // Undo the object's turn so the test is a plain box test.
        double a = -o.Rotation * Math.PI / 180, dx = p.X - (o.X + o.W / 2), dy = p.Y - (o.Y + o.H / 2);
        double rx = dx * Math.Cos(a) - dy * Math.Sin(a), ry = dx * Math.Sin(a) + dy * Math.Cos(a);
        return Math.Abs(rx) <= o.W / 2 && Math.Abs(ry) <= o.H / 2;
    }

    void OnPressed(object sender, PointerRoutedEventArgs e)
    {
        var p = e.GetCurrentPoint(Frame).Position;
        // A handle of the selection wins over the objects under it.
        if (SelectedObject is { IsLocked: false, IsHidden: false } sel && HandleAt(sel, p) is { } handle)
        {
            _drag = new Drag(sel, p, sel.X, sel.Y, sel.W, sel.H, handle);
            Frame.CapturePointer(e.Pointer);
            e.Handled = true;
            return;
        }
        var hit = HitTest(p);
        if (!ReferenceEquals(hit, SelectedObject))
        {
            SelectedObject = hit;
            RaiseSelection(hit);
        }
        if (hit is null) return;
        _drag = new Drag(hit, p, hit.X, hit.Y, hit.W, hit.H, null);
        Frame.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_drag is not { } d) return;
        var p = e.GetCurrentPoint(Frame).Position;
        d.Moved = true;
        // The frame is inside a Viewbox, so its own coordinates are already in output pixels.
        double dx = p.X - d.Start.X, dy = p.Y - d.Start.Y;
        if (d.Handle is { } h) { Resize(d, h, dx, dy); return; }
        double x = d.X + dx, y = d.Y + dy;
        _guides.Clear();
        if (!IsDown(VirtualKey.Menu))
        {
            x = Snap(x, d.W, XLines(d.Target), true);
            y = Snap(y, d.H, YLines(d.Target), false);
        }
        d.Target.X = Math.Round(x);
        d.Target.Y = Math.Round(y);
        DrawGuides();
    }

    // ---- Resizing ----

    /// <summary>The handle of <paramref name="o"/> under the point, in the object's own turned frame.</summary>
    static (double, double)? HandleAt(CanvasObject o, Point p)
    {
        var (lx, ly) = Local(o, p);
        foreach (var (fx, fy) in HandleSpots)
            if (Math.Abs(lx - o.W * fx) <= 24 && Math.Abs(ly - o.H * fy) <= 24) return (fx, fy);
        return null;
    }

    /// <summary>A frame point in the object's own coordinates: origin at its top left, axes turned with it.</summary>
    static (double X, double Y) Local(CanvasObject o, Point p)
    {
        double a = -o.Rotation * Math.PI / 180, dx = p.X - (o.X + o.W / 2), dy = p.Y - (o.Y + o.H / 2);
        return (dx * Math.Cos(a) - dy * Math.Sin(a) + o.W / 2, dx * Math.Sin(a) + dy * Math.Cos(a) + o.H / 2);
    }

    /// <summary>Moves the dragged edges. The opposite edges stay where they were. Shift on a corner keeps the width to height ratio.</summary>
    static void Resize(Drag d, (double Fx, double Fy) h, double dx, double dy)
    {
        // Turn the pointer move into the object's axes, so a turned box resizes along its own sides.
        double a = -d.Target.Rotation * Math.PI / 180;
        double lx = dx * Math.Cos(a) - dy * Math.Sin(a), ly = dx * Math.Sin(a) + dy * Math.Cos(a);
        double w = h.Fx switch { 0 => d.W - lx, 1 => d.W + lx, _ => d.W };
        double hh = h.Fy switch { 0 => d.H - ly, 1 => d.H + ly, _ => d.H };
        if (h.Fx != 0.5 && h.Fy != 0.5 && IsDown(VirtualKey.Shift) && d.H > 0)
        {
            double ratio = d.W / d.H;
            if (Math.Abs(w - d.W) / d.W > Math.Abs(hh - d.H) / d.H) hh = w / ratio; else w = hh * ratio;
        }
        w = Math.Max(16, Math.Round(w));
        hh = Math.Max(16, Math.Round(hh));
        d.Target.X = h.Fx == 0 ? d.X + d.W - w : d.X;
        d.Target.Y = h.Fy == 0 ? d.Y + d.H - hh : d.Y;
        d.Target.W = w;
        d.Target.H = hh;
    }

    // ---- Snapping ----

    const double SnapDistance = 12;
    readonly List<(bool Vertical, double At)> _guides = [];

    /// <summary>Lines a moving object snaps to across: frame edges and center, the safe area, and the other drawn objects.</summary>
    IEnumerable<double> XLines(CanvasObject moving) =>
        new double[] { 0, 960, 1920, 96, 1824 }.Concat(Others(moving).SelectMany(o => new[] { o.X, o.X + o.W / 2, o.X + o.W }));

    IEnumerable<double> YLines(CanvasObject moving) =>
        new double[] { 0, 540, 1080, 54, 1026 }.Concat(Others(moving).SelectMany(o => new[] { o.Y, o.Y + o.H / 2, o.Y + o.H }));

    IEnumerable<CanvasObject> Others(CanvasObject moving) => Objects?.Where(o => !ReferenceEquals(o, moving) && !o.IsHidden) ?? [];

    /// <summary>Moves a start, center or end within SnapDistance onto the nearest line and records the guide to draw.</summary>
    double Snap(double start, double size, IEnumerable<double> lines, bool vertical)
    {
        double best = SnapDistance + 1, shift = 0, at = 0;
        foreach (var line in lines)
            foreach (var edge in new[] { start, start + size / 2, start + size })
            {
                double gap = line - edge;
                if (Math.Abs(gap) < best) { best = Math.Abs(gap); shift = gap; at = line; }
            }
        if (best > SnapDistance) return start;
        _guides.Add((vertical, at));
        return start + shift;
    }

    void DrawGuides()
    {
        foreach (var (vertical, at) in _guides)
        {
            var line = new Rectangle { Style = Res("EditorGuideStyle"), Width = vertical ? 3 : 1920, Height = vertical ? 1080 : 3 };
            Canvas.SetLeft(line, vertical ? at - 1.5 : 0);
            Canvas.SetTop(line, vertical ? 0 : at - 1.5);
            SelectionLayer.Children.Add(line);
        }
    }

    static bool IsDown(VirtualKey key) =>
        Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    void OnReleased(object sender, PointerRoutedEventArgs e)
    {
        Frame.ReleasePointerCapture(e.Pointer);
        EndDrag();
    }

    void OnCaptureLost(object sender, PointerRoutedEventArgs e) => EndDrag();

    /// <summary>Records one undo step for the whole drag, not one for each pointer move.</summary>
    void EndDrag()
    {
        if (_drag is not { } d) return;
        _drag = null;
        if (_guides.Count > 0) { _guides.Clear(); Redraw(); }
        if (!d.Moved) return;
        var o = d.Target;
        var (ox, oy, ow, oh) = (d.X, d.Y, d.W, d.H);
        var (nx, ny, nw, nh) = (o.X, o.Y, o.W, o.H);
        if (nx == ox && ny == oy && nw == ow && nh == oh) return;
        string verb = d.Handle is null ? "Move" : "Resize";
        UndoStack.Edit.Record($"{verb} {o.Name}", () => { o.X = nx; o.Y = ny; o.W = nw; o.H = nh; }, () => { o.X = ox; o.Y = oy; o.W = ow; o.H = oh; });
    }

    void RaiseSelection(CanvasObject? o) => SelectionChanged?.Invoke(this, o);
}
