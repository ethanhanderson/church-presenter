using System.Collections.ObjectModel;
using System.Collections.Specialized;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

using Windows.Foundation;
using Windows.UI;

using MediaGradientStop = Microsoft.UI.Xaml.Media.GradientStop;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Figma-style tall rounded stop bar with pin handles on the track (AUTH-083).
/// </summary>
public sealed class InspectorGradientRamp : Grid
{
    private const double HandleSize = 18;
    private const double PointerWidth = 10;
    private const double PointerHeight = 6;
    private const double TrackHeight = 32;
    private const double TrackInset = 10;
    private const double HitSlop = 14;
    private const double ControlHeight = 50;

    public static readonly DependencyProperty SelectedIndexProperty =
        DependencyProperty.Register(
            nameof(SelectedIndex),
            typeof(int),
            typeof(InspectorGradientRamp),
            new PropertyMetadata(0, OnSelectedIndexChanged));

    private readonly ThemeTransparencyPaperHost _paper = new()
    {
        PaperCornerRadius = new CornerRadius(8),
    };

    private readonly Border _fill = new()
    {
        CornerRadius = new CornerRadius(8),
        IsHitTestVisible = false,
    };

    private readonly Border _track = new()
    {
        Height = TrackHeight,
        Margin = new Thickness(TrackInset, 0, TrackInset, 0),
        VerticalAlignment = VerticalAlignment.Bottom,
        CornerRadius = new CornerRadius(8),
        BorderThickness = new Thickness(1),
    };

    private readonly Canvas _handleLayer = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
    };

    private ObservableCollection<InspectorColorSwatch>? _stops;
    private int _dragIndex = -1;
    private bool _dragging;

    public InspectorGradientRamp()
    {
        MinHeight = ControlHeight;
        Height = ControlHeight;
        IsTabStop = false;
        Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));

        var trackHost = new Grid();
        trackHost.Children.Add(_paper);
        trackHost.Children.Add(_fill);
        _track.Child = trackHost;

        Children.Add(_track);
        Children.Add(_handleLayer);

        if (Application.Current?.Resources.TryGetValue("CardStrokeColorDefaultBrush", out object? stroke) == true
            && stroke is Brush strokeBrush)
        {
            _track.BorderBrush = strokeBrush;
        }

        SizeChanged += (_, _) => LayoutHandles();
        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PointerCanceled += OnPointerReleased;
        PointerCaptureLost += OnPointerReleased;
    }

    public event EventHandler<int>? StopSelected;

    public event EventHandler<GradientRampPositionEventArgs>? StopPositionChanged;

    public event EventHandler<double>? AddStopAtRequested;

    public int SelectedIndex
    {
        get => (int)GetValue(SelectedIndexProperty);
        set => SetValue(SelectedIndexProperty, value);
    }

    public void SetStops(ObservableCollection<InspectorColorSwatch> stops)
    {
        if (_stops is not null)
            _stops.CollectionChanged -= OnStopsChanged;

        _stops = stops;
        _stops.CollectionChanged += OnStopsChanged;
        RebuildHandles();
        RefreshBrush();
    }

    public void RefreshBrush(bool layoutHandles = true)
    {
        if (_stops is null || _stops.Count == 0)
        {
            _fill.Background = null;
            return;
        }

        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0.5),
            EndPoint = new Point(1, 0.5),
            MappingMode = BrushMappingMode.RelativeToBoundingBox,
        };

        foreach (InspectorColorSwatch stop in _stops.OrderBy(static item => item.Position))
        {
            brush.GradientStops.Add(new MediaGradientStop
            {
                Color = stop.Color,
                Offset = Math.Clamp(stop.Position / 100d, 0d, 1d),
            });
        }

        if (brush.GradientStops.Count == 1)
        {
            MediaGradientStop only = brush.GradientStops[0];
            brush.GradientStops.Add(new MediaGradientStop { Color = only.Color, Offset = 1 });
        }

        _fill.Background = brush;
        if (layoutHandles)
            LayoutHandles();
    }

    public void LayoutHandles()
    {
        if (_stops is null)
            return;

        double width = ActualWidth;
        if (width <= 0)
            return;

        double trackWidth = Math.Max(1, width - (TrackInset * 2));
        for (int index = 0; index < _handleLayer.Children.Count && index < _stops.Count; index++)
        {
            if (_handleLayer.Children[index] is not FrameworkElement handle)
                continue;

            double x = TrackInset + ((_stops[index].Position / 100d) * trackWidth) - (HandleSize / 2d);
            Canvas.SetLeft(handle, x);
            Canvas.SetTop(handle, 0);
            ApplyHandleChrome(handle, _stops[index], index == SelectedIndex);
        }
    }

    private static void OnSelectedIndexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is InspectorGradientRamp ramp)
            ramp.LayoutHandles();
    }

    private void OnStopsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_dragging)
            return;

        RebuildHandles();
        RefreshBrush();
    }

    private void RebuildHandles()
    {
        _handleLayer.Children.Clear();
        if (_stops is null)
            return;

        for (int index = 0; index < _stops.Count; index++)
        {
            InspectorColorSwatch stop = _stops[index];
            var square = new Border
            {
                Width = HandleSize,
                Height = HandleSize,
                CornerRadius = new CornerRadius(4),
                HorizontalAlignment = HorizontalAlignment.Center,
            };

            var paper = new ThemeTransparencyPaperHost
            {
                PaperCornerRadius = new CornerRadius(3),
                IsHitTestVisible = false,
            };
            var colorLayer = new Border
            {
                CornerRadius = new CornerRadius(3),
                Background = stop.Fill,
                IsHitTestVisible = false,
            };
            var inner = new Grid();
            inner.Children.Add(paper);
            inner.Children.Add(colorLayer);
            square.Child = inner;

            var pointer = new Polygon
            {
                Width = PointerWidth,
                Height = PointerHeight,
                HorizontalAlignment = HorizontalAlignment.Center,
                Points =
                [
                    new Point(0, 0),
                    new Point(PointerWidth, 0),
                    new Point(PointerWidth / 2d, PointerHeight),
                ],
                Stretch = Stretch.Fill,
            };

            var handle = new StackPanel
            {
                Width = HandleSize,
                Spacing = 0,
                Tag = index,
            };
            handle.Children.Add(square);
            handle.Children.Add(pointer);
            _handleLayer.Children.Add(handle);
        }

        LayoutHandles();
    }

    private static void ApplyHandleChrome(FrameworkElement handle, InspectorColorSwatch stop, bool selected)
    {
        if (handle is not StackPanel panel || panel.Children.Count < 2)
            return;

        Brush ring = ResolveBrush(
            selected ? "AccentFillColorDefaultBrush" : "CardStrokeColorDefaultBrush",
            Color.FromArgb(255, selected ? (byte)0x00 : (byte)0xC2, selected ? (byte)0x78 : (byte)0xC7, selected ? (byte)0xD4 : (byte)0xD0));

        if (panel.Children[0] is Border square)
        {
            square.BorderThickness = new Thickness(selected ? 2 : 1);
            square.BorderBrush = ring;
            if (square.Child is Grid inner && inner.Children.Count > 1 && inner.Children[1] is Border colorLayer)
                colorLayer.Background = stop.Fill;
        }

        if (panel.Children[1] is Polygon pointer)
            pointer.Fill = ring;
    }

    private static Brush ResolveBrush(string key, Color fallback)
    {
        if (Application.Current?.Resources.TryGetValue(key, out object? resource) == true
            && resource is Brush brush)
        {
            return brush;
        }

        return new SolidColorBrush(fallback);
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        CapturePointer(e.Pointer);
        Point point = e.GetCurrentPoint(this).Position;
        int hit = HitTestHandle(point);
        if (hit >= 0)
        {
            _dragIndex = hit;
            _dragging = true;
            if (hit != SelectedIndex)
            {
                SelectedIndex = hit;
                StopSelected?.Invoke(this, hit);
            }

            e.Handled = true;
            return;
        }

        double position = PositionFromX(point.X);
        AddStopAtRequested?.Invoke(this, position);
        e.Handled = true;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_dragging || _dragIndex < 0 || _stops is null || _dragIndex >= _stops.Count)
            return;

        double position = PositionFromX(e.GetCurrentPoint(this).Position.X);
        _stops[_dragIndex].Position = position;
        LayoutHandles();
        RefreshBrush();
        StopPositionChanged?.Invoke(this, new GradientRampPositionEventArgs(_dragIndex, position));
        e.Handled = true;
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_dragging && _dragIndex >= 0 && _stops is not null && _dragIndex < _stops.Count)
            StopPositionChanged?.Invoke(this, new GradientRampPositionEventArgs(_dragIndex, _stops[_dragIndex].Position));

        _dragging = false;
        _dragIndex = -1;
        ReleasePointerCapture(e.Pointer);
    }

    private int HitTestHandle(Point point)
    {
        if (_stops is null)
            return -1;

        double width = Math.Max(1, ActualWidth);
        double trackWidth = Math.Max(1, width - (TrackInset * 2));
        int best = -1;
        double bestDistance = HitSlop;
        for (int index = 0; index < _stops.Count; index++)
        {
            double center = TrackInset + ((_stops[index].Position / 100d) * trackWidth);
            double distance = Math.Abs(point.X - center);
            if (distance > bestDistance)
                continue;

            bestDistance = distance;
            best = index;
        }

        return best;
    }

    private double PositionFromX(double x)
    {
        double trackWidth = Math.Max(1, ActualWidth - (TrackInset * 2));
        double t = (x - TrackInset) / trackWidth;
        return Math.Clamp(t * 100d, 0d, 100d);
    }
}

public sealed class GradientRampPositionEventArgs : EventArgs
{
    public GradientRampPositionEventArgs(int index, double position)
    {
        Index = index;
        Position = position;
    }

    public int Index { get; }

    public double Position { get; }
}
