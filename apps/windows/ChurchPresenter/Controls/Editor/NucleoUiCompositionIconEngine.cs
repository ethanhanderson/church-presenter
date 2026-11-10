using System.Numerics;
using System.Runtime.InteropServices.WindowsRuntime;

using ChurchPresenter.Services.Icons;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;

using Windows.Storage;
using Windows.Storage.Streams;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Draws a parsed Nucleo UI outline SVG with Win2D geometry (stroked lines,
/// rounded rects, and paths). This is the same GPU path as live scene strokes —
/// not Direct2D's static SVG loader. Hosts put the result in an
/// <see cref="Microsoft.UI.Xaml.Controls.BitmapIcon"/> mask PNG so MenuFlyout
/// items can show the pixels and follow disabled Foreground.
/// </summary>
internal static class NucleoUiCompositionIconEngine
{
    public static Uri EnsureMaskPng(
        NucleoUiSvgDocument document,
        float strokeWidth,
        float dipSize,
        float dpi,
        string cacheFileName)
    {
        string directory;
        Uri uri;
        try
        {
            directory = Path.Combine(ApplicationData.Current.TemporaryFolder.Path, "NucleoMasks");
            uri = new Uri($"ms-appdata:///temp/NucleoMasks/{cacheFileName}");
        }
        catch (InvalidOperationException)
        {
            directory = Path.Combine(Path.GetTempPath(), "ChurchPresenter", "NucleoMasks");
            uri = new Uri(Path.Combine(directory, cacheFileName));
        }

        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, cacheFileName);
        if (File.Exists(path) && new FileInfo(path).Length > 0)
            return uri;

        CanvasDevice device = CanvasDevice.GetSharedDevice();
        using CanvasRenderTarget target = new(device, dipSize, dipSize, dpi);
        using (CanvasDrawingSession session = target.CreateDrawingSession())
        {
            session.Clear(Color.FromArgb(0, 0, 0, 0));
            Draw(session, document, Color.FromArgb(255, 255, 255, 255), strokeWidth, dipSize, dipSize);
        }

        using FileStream file = File.Create(path);
        IRandomAccessStream randomAccess = file.AsRandomAccessStream();
        target.SaveAsync(randomAccess, CanvasBitmapFileFormat.Png).AsTask().GetAwaiter().GetResult();
        return uri;
    }

    private static void Draw(
        CanvasDrawingSession session,
        NucleoUiSvgDocument document,
        Color color,
        float strokeWidth,
        float destWidth,
        float destHeight)
    {
        if (document.ViewBoxWidth <= 0 || document.ViewBoxHeight <= 0)
            return;

        float scale = MathF.Min(destWidth / document.ViewBoxWidth, destHeight / document.ViewBoxHeight);
        float offsetX = (destWidth - document.ViewBoxWidth * scale) / 2f - document.ViewBoxX * scale;
        float offsetY = (destHeight - document.ViewBoxHeight * scale) / 2f - document.ViewBoxY * scale;
        Matrix3x2 fit = Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(offsetX, offsetY);

        using CanvasStrokeStyle strokeStyle = new()
        {
            StartCap = CanvasCapStyle.Round,
            EndCap = CanvasCapStyle.Round,
            LineJoin = CanvasLineJoin.Round,
        };

        CanvasDevice device = CanvasDevice.GetSharedDevice();
        foreach (NucleoUiSvgPrimitive primitive in document.Primitives)
        {
            if (!primitive.HasFill && !primitive.HasStroke)
                continue;

            using CanvasGeometry? geometry = CreateGeometry(device, primitive);
            if (geometry is null)
                continue;

            session.Transform = primitive.Transform * fit;
            if (primitive.HasFill)
                session.FillGeometry(geometry, color);
            if (primitive.HasStroke)
                session.DrawGeometry(geometry, color, strokeWidth, strokeStyle);
        }

        session.Transform = Matrix3x2.Identity;
    }

    private static CanvasGeometry? CreateGeometry(CanvasDevice device, NucleoUiSvgPrimitive primitive)
    {
        switch (primitive.Kind)
        {
            case NucleoUiSvgPrimitiveKind.Line:
            {
                using CanvasPathBuilder builder = new(device);
                builder.BeginFigure(new Vector2(primitive.X1, primitive.Y1));
                builder.AddLine(new Vector2(primitive.X2, primitive.Y2));
                builder.EndFigure(CanvasFigureLoop.Open);
                return CanvasGeometry.CreatePath(builder);
            }
            case NucleoUiSvgPrimitiveKind.Rect:
            {
                float radiusY = primitive.RadiusY > 0 ? primitive.RadiusY : primitive.RadiusX;
                return CanvasGeometry.CreateRoundedRectangle(
                    device,
                    primitive.X,
                    primitive.Y,
                    primitive.Width,
                    primitive.Height,
                    primitive.RadiusX,
                    radiusY);
            }
            case NucleoUiSvgPrimitiveKind.Circle:
            {
                float radiusY = primitive.RadiusY > 0 ? primitive.RadiusY : primitive.RadiusX;
                return CanvasGeometry.CreateEllipse(device, primitive.X, primitive.Y, primitive.RadiusX, radiusY);
            }
            case NucleoUiSvgPrimitiveKind.Polyline:
                return primitive.Points.Count == 0 ? null : CreatePolyline(device, primitive.Points);
            case NucleoUiSvgPrimitiveKind.Path:
                return string.IsNullOrWhiteSpace(primitive.PathData) ? null : CreatePath(device, primitive.PathData);
            default:
                return null;
        }
    }

    private static CanvasGeometry CreatePolyline(CanvasDevice device, IReadOnlyList<Vector2> points)
    {
        using CanvasPathBuilder builder = new(device);
        builder.BeginFigure(points[0]);
        for (int i = 1; i < points.Count; i++)
            builder.AddLine(points[i]);
        builder.EndFigure(CanvasFigureLoop.Open);
        return CanvasGeometry.CreatePath(builder);
    }

    private static CanvasGeometry CreatePath(CanvasDevice device, string data)
    {
        using CanvasPathBuilder builder = new(device);
        var sink = new CanvasPathSink(builder);
        NucleoUiSvgParser.EmitPath(data, sink);
        sink.EndOpenFigure();
        return CanvasGeometry.CreatePath(builder);
    }

    private sealed class CanvasPathSink : INucleoUiSvgPathFigureSink
    {
        private readonly CanvasPathBuilder _builder;
        private bool _inFigure;

        public CanvasPathSink(CanvasPathBuilder builder)
        {
            _builder = builder;
        }

        public void BeginFigure(float x, float y)
        {
            EndOpenFigure();
            _builder.BeginFigure(new Vector2(x, y));
            _inFigure = true;
        }

        public void LineTo(float x, float y)
        {
            EnsureFigure(x, y);
            _builder.AddLine(new Vector2(x, y));
        }

        public void CubicTo(float x1, float y1, float x2, float y2, float x, float y)
        {
            EnsureFigure(x, y);
            _builder.AddCubicBezier(new Vector2(x1, y1), new Vector2(x2, y2), new Vector2(x, y));
        }

        public void QuadTo(float x1, float y1, float x, float y)
        {
            EnsureFigure(x, y);
            _builder.AddQuadraticBezier(new Vector2(x1, y1), new Vector2(x, y));
        }

        public void ArcTo(float radiusX, float radiusY, float rotationDegrees, bool largeArc, bool sweep, float x, float y)
        {
            EnsureFigure(x, y);
            _builder.AddArc(
                new Vector2(x, y),
                MathF.Abs(radiusX),
                MathF.Abs(radiusY),
                rotationDegrees * (MathF.PI / 180f),
                sweep ? CanvasSweepDirection.Clockwise : CanvasSweepDirection.CounterClockwise,
                largeArc ? CanvasArcSize.Large : CanvasArcSize.Small);
        }

        public void Close()
        {
            if (!_inFigure)
                return;

            _builder.EndFigure(CanvasFigureLoop.Closed);
            _inFigure = false;
        }

        public void EndOpenFigure()
        {
            if (!_inFigure)
                return;

            _builder.EndFigure(CanvasFigureLoop.Open);
            _inFigure = false;
        }

        private void EnsureFigure(float x, float y)
        {
            if (_inFigure)
                return;

            _builder.BeginFigure(new Vector2(x, y));
            _inFigure = true;
        }
    }
}
