#nullable enable

using ChurchPresenter.Backend.Rendering;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Geometry;

using System.Numerics;

using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Controls.Rendering.Engine.Gradients;

/// <summary>
/// Conical/angular gradient as an object-bounds image brush (REQ-OBJ-013).
/// </summary>
internal sealed class AngularSceneGradientRenderer : ISceneGradientRenderer
{
    public ICanvasBrush CreateBrush(
        CanvasDrawingSession session,
        Rect bounds,
        SceneGradient gradient,
        double opacity)
    {
        CanvasGradientStop[] stops = SceneGradientStopSampler.Build(gradient.Stops, opacity);
        float widthDip = (float)Math.Max(1, bounds.Width);
        float heightDip = (float)Math.Max(1, bounds.Height);
        float dpi = session.Dpi > 0 ? session.Dpi : LastMileRasterBudget.DefaultCompositionDpi;
        var target = new CanvasRenderTarget(
            session.Device ?? throw new InvalidOperationException("Canvas device required."),
            widthDip,
            heightDip,
            dpi);
        using (CanvasDrawingSession gradientSession = target.CreateDrawingSession())
        {
            DrawWedges(gradientSession, new Rect(0, 0, widthDip, heightDip), gradient.Angle ?? 0, stops);
        }

        return new CanvasImageBrush(session, target)
        {
            SourceRectangle = new Rect(0, 0, widthDip, heightDip),
            Interpolation = CanvasImageInterpolation.NearestNeighbor,
            Transform = Matrix3x2.CreateTranslation((float)bounds.X, (float)bounds.Y),
        };
    }

    private static void DrawWedges(
        CanvasDrawingSession session,
        Rect bounds,
        double angleDegrees,
        CanvasGradientStop[] stops)
    {
        if (stops.Length == 0)
            return;

        var center = new Vector2(
            (float)(bounds.X + bounds.Width / 2),
            (float)(bounds.Y + bounds.Height / 2));
        double baseAngle = angleDegrees * Math.PI / 180d;
        int segments = Math.Max(24, stops.Length * 12);
        double sweep = Math.PI * 2d / segments;

        for (int segment = 0; segment < segments; segment++)
        {
            double start = baseAngle + segment * sweep;
            double end = start + sweep;
            double midpoint = (start + end) / 2d;
            float t = (float)(((midpoint / (Math.PI * 2d)) % 1d + 1d) % 1d);
            Color color = SceneGradientStopSampler.Sample(stops, t);

            float radius = (float)Math.Max(bounds.Width, bounds.Height);
            var p2 = new Vector2(
                center.X + (float)(Math.Cos(start) * radius),
                center.Y + (float)(Math.Sin(start) * radius));
            var p3 = new Vector2(
                center.X + (float)(Math.Cos(end) * radius),
                center.Y + (float)(Math.Sin(end) * radius));

            using CanvasPathBuilder builder = new(session);
            builder.BeginFigure(center);
            builder.AddLine(p2);
            builder.AddLine(p3);
            builder.EndFigure(CanvasFigureLoop.Closed);
            using CanvasGeometry wedge = CanvasGeometry.CreatePath(builder);
            session.FillGeometry(wedge, color);
        }
    }
}
