#nullable enable

using System.Collections;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices.WindowsRuntime;

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls.Rendering.Engine;
using ChurchPresenter.Controls.Rendering.Engine.Gradients;
using ChurchPresenter.Services.Editor;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

using Windows.Foundation;
using Windows.UI;

using MediaGradientStop = ChurchPresenter.Models.Documents.GradientStop;
using XamlGradientStop = Microsoft.UI.Xaml.Media.GradientStop;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Rounded inspector swatch that previews solid, object-bounds gradient, or media paint (AUTH-083).
/// </summary>
public sealed class InspectorPaintPreview : Grid
{
    private const float RasterDip = 32f;

    public static readonly DependencyProperty PaintKindProperty =
        DependencyProperty.Register(
            nameof(PaintKind),
            typeof(string),
            typeof(InspectorPaintPreview),
            new PropertyMetadata("solid", OnPaintChanged));

    public static readonly DependencyProperty ColorTextProperty =
        DependencyProperty.Register(
            nameof(ColorText),
            typeof(string),
            typeof(InspectorPaintPreview),
            new PropertyMetadata(string.Empty, OnPaintChanged));

    public static readonly DependencyProperty PaintOpacityProperty =
        DependencyProperty.Register(
            nameof(PaintOpacity),
            typeof(double),
            typeof(InspectorPaintPreview),
            new PropertyMetadata(1d, OnPaintChanged));

    public static readonly DependencyProperty GradientAngleProperty =
        DependencyProperty.Register(
            nameof(GradientAngle),
            typeof(double),
            typeof(InspectorPaintPreview),
            new PropertyMetadata(90d, OnPaintChanged));

    public static readonly DependencyProperty GradientStopItemsProperty =
        DependencyProperty.Register(
            nameof(GradientStopItems),
            typeof(object),
            typeof(InspectorPaintPreview),
            new PropertyMetadata(null, OnPaintChanged));

    public static readonly DependencyProperty ImagePathProperty =
        DependencyProperty.Register(
            nameof(ImagePath),
            typeof(string),
            typeof(InspectorPaintPreview),
            new PropertyMetadata(string.Empty, OnPaintChanged));

    public static readonly DependencyProperty RevisionProperty =
        DependencyProperty.Register(
            nameof(Revision),
            typeof(int),
            typeof(InspectorPaintPreview),
            new PropertyMetadata(0, OnPaintChanged));

    private readonly ThemeTransparencyPaperHost _paper = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
        IsHitTestVisible = false,
    };

    private readonly Border _paint = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
        IsHitTestVisible = false,
    };

    private readonly Border _frame = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
        IsHitTestVisible = false,
    };

    private readonly SolidColorBrush _solid = new(SceneColor.Black);

    private readonly LinearGradientBrush _linear = new()
    {
        MappingMode = BrushMappingMode.RelativeToBoundingBox,
    };

    private readonly RadialGradientBrush _radial = new()
    {
        MappingMode = BrushMappingMode.RelativeToBoundingBox,
        Center = new Point(0.5, 0.5),
        RadiusX = 0.5,
        RadiusY = 0.5,
    };

    private bool _rebuildQueued;
    private Color? _liveColor;
    private int _liveStopIndex = -1;

    public InspectorPaintPreview()
    {
        IsHitTestVisible = false;
        var host = new Grid();
        host.Children.Add(_paper);
        host.Children.Add(_paint);
        _frame.Child = host;
        Children.Add(_frame);
        RegisterPropertyChangedCallback(CornerRadiusProperty, (_, _) => SyncFrame());
        RegisterPropertyChangedCallback(BorderBrushProperty, (_, _) => SyncFrame());
        RegisterPropertyChangedCallback(BorderThicknessProperty, (_, _) => SyncFrame());
        SyncFrame();
        Loaded += (_, _) => Rebuild();
        ActualThemeChanged += (_, _) => QueueRebuild();
    }

    public string PaintKind
    {
        get => (string)GetValue(PaintKindProperty);
        set => SetValue(PaintKindProperty, value);
    }

    public string ColorText
    {
        get => (string)GetValue(ColorTextProperty);
        set => SetValue(ColorTextProperty, value);
    }

    public double PaintOpacity
    {
        get => (double)GetValue(PaintOpacityProperty);
        set => SetValue(PaintOpacityProperty, value);
    }

    public double GradientAngle
    {
        get => (double)GetValue(GradientAngleProperty);
        set => SetValue(GradientAngleProperty, value);
    }

    public object? GradientStopItems
    {
        get => GetValue(GradientStopItemsProperty);
        set => SetValue(GradientStopItemsProperty, value);
    }

    public string ImagePath
    {
        get => (string)GetValue(ImagePathProperty);
        set => SetValue(ImagePathProperty, value);
    }

    public int Revision
    {
        get => (int)GetValue(RevisionProperty);
        set => SetValue(RevisionProperty, value);
    }

    internal void ApplyLiveColor(Color color, int stopIndex = -1)
    {
        _liveColor = color;
        _liveStopIndex = stopIndex;
        ObjectFillKind kind = ObjectFillKindExtensions.Parse(PaintKind);
        if (kind is ObjectFillKind.AngleGradient or ObjectFillKind.DiamondGradient)
        {
            QueueRebuild();
            return;
        }

        ApplyPaint(kind);
    }

    internal void ClearLiveColor()
    {
        _liveColor = null;
        _liveStopIndex = -1;
    }

    private static void OnPaintChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not InspectorPaintPreview preview)
            return;

        preview.ClearLiveColor();
        preview.QueueRebuild();
    }

    private void SyncFrame()
    {
        _frame.CornerRadius = CornerRadius;
        _frame.BorderBrush = BorderBrush;
        _frame.BorderThickness = BorderThickness;
        _paper.PaperCornerRadius = CornerRadius;
        _paint.CornerRadius = CornerRadius;
    }

    private void QueueRebuild()
    {
        if (_rebuildQueued)
            return;

        _rebuildQueued = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            _rebuildQueued = false;
            Rebuild();
        });
    }

    private void Rebuild()
    {
        SyncFrame();
        ApplyPaint(ObjectFillKindExtensions.Parse(PaintKind));
    }

    private void ApplyPaint(ObjectFillKind kind)
    {
        double opacity = Math.Clamp(PaintOpacity, 0d, 1d);

        if (kind is ObjectFillKind.Image or ObjectFillKind.Video)
        {
            _paint.Background = TryCreateMediaBrush() is { } media
                ? media
                : _solid;
            if (_paint.Background == _solid)
                _solid.Color = SceneColor.Transparent;
            return;
        }

        if (ObjectFillKindExtensions.IsGradient(kind))
        {
            SceneGradient gradient = ToSceneGradient(GradientStopItems, GradientAngle, ColorText);
            if (gradient.Stops.Count > 0)
            {
                Brush brush = kind switch
                {
                    ObjectFillKind.RadialGradient => BindRadial(gradient, opacity),
                    ObjectFillKind.LinearGradient => BindLinear(gradient, opacity),
                    _ => TryCreateGradientBrush(kind, gradient, opacity) is { } raster
                        ? raster
                        : BindLinear(gradient, opacity),
                };
                _paint.Background = brush;
                return;
            }
        }

        _solid.Color = _liveColor
            ?? SceneColor.WithOpacity(EditorColorHex.ParseOrBlack(ColorText), opacity);
        _paint.Background = _solid;
    }

    private LinearGradientBrush BindLinear(SceneGradient gradient, double opacity)
    {
        (Vector2 start, Vector2 end) = LinearSceneGradientRenderer.ResolveEndpoints(
            new Rect(0, 0, 1, 1),
            gradient.Angle ?? 0);
        _linear.StartPoint = new Point(start.X, start.Y);
        _linear.EndPoint = new Point(end.X, end.Y);
        ReplaceStops(_linear.GradientStops, gradient, opacity);
        return _linear;
    }

    private RadialGradientBrush BindRadial(SceneGradient gradient, double opacity)
    {
        ReplaceStops(_radial.GradientStops, gradient, opacity);
        return _radial;
    }

    private static void ReplaceStops(IList<XamlGradientStop> target, SceneGradient gradient, double opacity)
    {
        WriteStops(target, gradient, opacity);
    }

    private static void ReplaceStops(
        Windows.Foundation.Collections.IObservableVector<XamlGradientStop> target,
        SceneGradient gradient,
        double opacity)
    {
        List<SceneGradientStop> ordered = [.. gradient.Stops.OrderBy(static item => item.Position)];
        if (target.Count == ordered.Count)
        {
            for (int i = 0; i < ordered.Count; i++)
            {
                SceneGradientStop stop = ordered[i];
                XamlGradientStop existing = target[i];
                existing.Color = SceneColor.WithOpacity(
                    SceneColor.Parse(stop.Color, SceneColor.Black),
                    opacity * Math.Clamp(stop.Opacity, 0d, 1d));
                existing.Offset = Math.Clamp(stop.Position / 100d, 0d, 1d);
            }

            return;
        }

        target.Clear();
        foreach (SceneGradientStop stop in ordered)
        {
            target.Add(new XamlGradientStop
            {
                Color = SceneColor.WithOpacity(
                    SceneColor.Parse(stop.Color, SceneColor.Black),
                    opacity * Math.Clamp(stop.Opacity, 0d, 1d)),
                Offset = Math.Clamp(stop.Position / 100d, 0d, 1d),
            });
        }
    }

    private static void WriteStops(IList<XamlGradientStop> target, SceneGradient gradient, double opacity)
    {
        List<SceneGradientStop> ordered = [.. gradient.Stops.OrderBy(static item => item.Position)];
        if (target.Count == ordered.Count)
        {
            for (int i = 0; i < ordered.Count; i++)
            {
                SceneGradientStop stop = ordered[i];
                target[i].Color = SceneColor.WithOpacity(
                    SceneColor.Parse(stop.Color, SceneColor.Black),
                    opacity * Math.Clamp(stop.Opacity, 0d, 1d));
                target[i].Offset = Math.Clamp(stop.Position / 100d, 0d, 1d);
            }

            return;
        }

        target.Clear();
        foreach (SceneGradientStop stop in ordered)
        {
            target.Add(new XamlGradientStop
            {
                Color = SceneColor.WithOpacity(
                    SceneColor.Parse(stop.Color, SceneColor.Black),
                    opacity * Math.Clamp(stop.Opacity, 0d, 1d)),
                Offset = Math.Clamp(stop.Position / 100d, 0d, 1d),
            });
        }
    }

    private SceneGradient ToSceneGradient(object? items, double angle, string fallbackColor)
    {
        var stops = new List<SceneGradientStop>();
        if (items is IEnumerable enumerable)
        {
            foreach (object item in enumerable)
            {
                if (item is MediaGradientStop stop)
                {
                    stops.Add(new SceneGradientStop
                    {
                        Color = stop.Color,
                        Position = stop.Position,
                        Opacity = stop.Opacity,
                    });
                }
                else if (item is InspectorColorSwatch swatch)
                {
                    stops.Add(new SceneGradientStop
                    {
                        Color = swatch.Hex,
                        Position = swatch.Position,
                        Opacity = swatch.Opacity,
                    });
                }
            }
        }

        if (stops.Count == 0 && !string.IsNullOrWhiteSpace(fallbackColor))
        {
            stops.Add(new SceneGradientStop { Color = fallbackColor, Position = 0, Opacity = 1 });
            stops.Add(new SceneGradientStop { Color = fallbackColor, Position = 100, Opacity = 1 });
        }

        if (_liveColor is { } live && stops.Count > 0)
        {
            int index = Math.Clamp(_liveStopIndex < 0 ? 0 : _liveStopIndex, 0, stops.Count - 1);
            stops[index] = stops[index] with
            {
                Color = CssHexColor.FormatRgb(live.R, live.G, live.B),
                Opacity = live.A / 255d,
            };
        }

        return new SceneGradient { Angle = angle, Stops = stops };
    }

    private static ImageBrush? TryCreateGradientBrush(
        ObjectFillKind kind,
        SceneGradient gradient,
        double opacity)
    {
        try
        {
            CanvasDevice device = CanvasDevice.GetSharedDevice();
            using CanvasRenderTarget target = new(device, RasterDip, RasterDip, 96);
            ICanvasBrush? brush = null;
            try
            {
                using CanvasDrawingSession session = target.CreateDrawingSession();
                session.Clear(SceneColor.Transparent);
                brush = SceneGradientRendererCatalog
                    .Resolve(kind)
                    .CreateBrush(session, new Rect(0, 0, RasterDip, RasterDip), gradient, opacity);
                session.FillRectangle(0, 0, RasterDip, RasterDip, brush);
            }
            finally
            {
                brush?.Dispose();
            }

            int width = (int)target.SizeInPixels.Width;
            int height = (int)target.SizeInPixels.Height;
            byte[] pixels = target.GetPixelBytes();
            var bitmap = new WriteableBitmap(width, height);
            using (Stream stream = bitmap.PixelBuffer.AsStream())
                stream.Write(pixels, 0, pixels.Length);

            return new ImageBrush
            {
                ImageSource = bitmap,
                Stretch = Stretch.Fill,
            };
        }
        catch (Exception)
        {
            return null;
        }
    }

    private ImageBrush? TryCreateMediaBrush()
    {
        if (TryCreateImageSource(ImagePath) is not { } source)
            return null;

        return new ImageBrush
        {
            ImageSource = source,
            Stretch = Stretch.UniformToFill,
            AlignmentX = AlignmentX.Center,
            AlignmentY = AlignmentY.Center,
        };
    }

    private static ImageSource? TryCreateImageSource(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        try
        {
            if (Uri.TryCreate(path, UriKind.Absolute, out Uri? uri)
                && (uri.IsFile || uri.Scheme is "http" or "https" or "ms-appx" or "ms-appdata"))
            {
                return new BitmapImage(uri);
            }

            if (File.Exists(path))
                return new BitmapImage(new Uri(Path.GetFullPath(path)));
        }
        catch (Exception)
        {
            return null;
        }

        return null;
    }
}
