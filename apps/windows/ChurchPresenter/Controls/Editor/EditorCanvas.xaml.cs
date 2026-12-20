using ChurchPresenter.Data;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System.Collections.Specialized;
using System.ComponentModel;
using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// The shared editing canvas. Set Objects and Backdrop; read and set SelectedObject.
/// A click on an unlocked, visible object selects it; a click on empty frame clears the selection.
/// Ensures: the canvas redraws when Objects changes, when any object's property changes, and when SelectedObject changes.
/// Hidden objects are not drawn; locked objects are drawn but cannot be picked.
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

    /// <summary>A drag in progress: the object, where the pointer started and where the object started.</summary>
    sealed record Drag(CanvasObject Target, Point Start, double X, double Y)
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
    }

    static FrameworkElement Build(CanvasObject o)
    {
        var box = new Border
        {
            Width = o.W, Height = o.H, Opacity = o.Opacity,
            CornerRadius = new CornerRadius(o.CornerRadius),
            Background = new SolidColorBrush(o.Fill),
            Padding = o.Kind == CanvasKind.Text ? new Thickness(Pad) : new Thickness(0),
            Child = o.Kind switch { CanvasKind.Text => TextContent(o), CanvasKind.Media => MediaContent(o), _ => null },
        };
        Place(box, o);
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

    static UIElement TextContent(CanvasObject o)
    {
        double width = Math.Max(8, o.W - 2 * Pad);
        var holder = new Grid { Width = width, VerticalAlignment = VerticalAlignment.Center };
        if (o.Shadow)
        {
            var shade = Words(o, Color.FromArgb(160, 0, 0, 0));
            shade.RenderTransform = new TranslateTransform { X = 3, Y = 3 };
            holder.Children.Add(shade);
        }
        holder.Children.Add(Words(o, o.TextColor));
        if (!o.ScaleToFit) return holder;
        return new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Child = holder };
    }

    static TextBlock Words(CanvasObject o, Color color) => new()
    {
        Text = o.ShownText, Foreground = new SolidColorBrush(color),
        FontFamily = new FontFamily(o.FontFamily), FontSize = o.ShownSize,
        FontWeight = o.Bold ? FontWeights.SemiBold : FontWeights.Normal,
        TextAlignment = o.Align switch { TextAlign.Left => TextAlignment.Left, TextAlign.Right => TextAlignment.Right, _ => TextAlignment.Center },
        TextWrapping = TextWrapping.Wrap,
    };

    static UIElement MediaContent(CanvasObject o)
    {
        var light = new SolidColorBrush(Color.FromArgb(255, 220, 220, 225));
        var stack = new StackPanel { Spacing = 12, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(new FontIcon { Glyph = "\uEB9F", FontSize = 96, Foreground = light });
        stack.Children.Add(new TextBlock { Text = o.MediaFile, FontSize = 40, Foreground = light, TextTrimming = TextTrimming.CharacterEllipsis });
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
        var hit = HitTest(p);
        if (!ReferenceEquals(hit, SelectedObject))
        {
            SelectedObject = hit;
            RaiseSelection(hit);
        }
        if (hit is null) return;
        _drag = new Drag(hit, p, hit.X, hit.Y);
        Frame.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    void OnMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_drag is not { } d) return;
        var p = e.GetCurrentPoint(Frame).Position;
        d.Moved = true;
        // The frame is inside a Viewbox, so its own coordinates are already in output pixels.
        d.Target.X = Math.Round(d.X + p.X - d.Start.X);
        d.Target.Y = Math.Round(d.Y + p.Y - d.Start.Y);
    }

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
        if (!d.Moved) return;
        var (o, ox, oy, nx, ny) = (d.Target, d.X, d.Y, d.Target.X, d.Target.Y);
        if (nx == ox && ny == oy) return;
        UndoStack.Edit.Record($"Move {o.Name}", () => { o.X = nx; o.Y = ny; }, () => { o.X = ox; o.Y = oy; });
    }

    void RaiseSelection(CanvasObject? o) => SelectionChanged?.Invoke(this, o);
}
