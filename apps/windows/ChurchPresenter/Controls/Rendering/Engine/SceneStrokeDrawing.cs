#nullable enable

using System.Numerics;

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Editor;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;

using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Stroke dash styles and inside/outside/center positioning (REQ-OBJ-013).
/// </summary>
internal static class SceneStrokeDrawing
{
    public static void DrawStrokes(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        IReadOnlyList<SceneStroke> strokes,
        Rect bounds)
    {
        foreach (SceneStroke stroke in PaintStackOrder.BottomToTop(strokes))
        {
            if (stroke.Enabled)
                DrawStroke(session, geometry, stroke, bounds);
        }
    }

    public static void DrawStroke(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        SceneStroke stroke,
        Rect bounds)
    {
        float width = (float)Math.Max(0.5, stroke.Width);
        Color color = SceneColor.WithOpacity(SceneColor.Parse(stroke.Color, SceneColor.Black), stroke.Opacity);
        using CanvasGeometry? profileGeometry = SceneStrokeWidthGeometry.TryCreate(session, geometry, stroke, width);
        if (profileGeometry is not null)
        {
            DrawFilledStroke(session, profileGeometry, stroke, bounds, color);
            return;
        }

        using CanvasStrokeStyle style = CreateStrokeStyle(stroke, width);

        string position = stroke.Position?.ToLowerInvariant() ?? "center";
        switch (position)
        {
            case "inside":
                DrawInsideStroke(session, geometry, stroke, bounds, color, width, style);
                break;
            case "outside":
                DrawOutsideStroke(session, geometry, stroke, bounds, color, width, style);
                break;
            default:
                DrawPaintedStroke(session, geometry, stroke, bounds, color, width, style);
                break;
        }
    }

    private static void DrawOutsideStroke(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        SceneStroke stroke,
        Rect bounds,
        Color color,
        float width,
        CanvasStrokeStyle style)
    {
        // A 2× stroke straddles the contour. Excluding the filled geometry leaves only the outside half,
        // so the fill stays whole (Figma/Sketch outside alignment).
        using CanvasGeometry ribbon = geometry.Stroke(width * 2f, style);
        using CanvasGeometry outside = ribbon.CombineWith(geometry, Matrix3x2.Identity, CanvasGeometryCombine.Exclude);
        DrawFilledStroke(session, outside, stroke, bounds, color);
    }

    private static void DrawInsideStroke(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        SceneStroke stroke,
        Rect bounds,
        Color color,
        float width,
        CanvasStrokeStyle style)
    {
        using CanvasActiveLayer layer = session.CreateLayer(1f, geometry);
        DrawPaintedStroke(session, geometry, stroke, bounds, color, width * 2f, style);
    }

    private static void DrawPaintedStroke(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        SceneStroke stroke,
        Rect bounds,
        Color color,
        float width,
        CanvasStrokeStyle style)
    {
        if (SceneGradientBrushes.TryStrokeGeometry(
                session,
                geometry,
                bounds,
                stroke.Kind,
                stroke.Gradient,
                stroke.Opacity,
                width,
                style))
        {
            return;
        }

        session.DrawGeometry(geometry, color, width, style);
    }

    private static void DrawFilledStroke(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        SceneStroke stroke,
        Rect bounds,
        Color color)
    {
        if (SceneGradientBrushes.TryFillGeometry(
                session,
                geometry,
                bounds,
                new SceneFill
                {
                    Kind = stroke.Kind,
                    Color = stroke.Color,
                    Opacity = stroke.Opacity,
                    Gradient = stroke.Gradient,
                    Enabled = true,
                }))
        {
            return;
        }

        session.FillGeometry(geometry, color);
    }

    public static CanvasStrokeStyle CreateStrokeStyle(SceneStroke stroke, float width)
    {
        var style = new CanvasStrokeStyle
        {
            LineJoin = ResolveLineJoin(stroke.Join),
            MiterLimit = StrokePaintOptions.MiterLimitFromAngleDegrees(stroke.MiterAngle),
            StartCap = CanvasCapStyle.Square,
            EndCap = CanvasCapStyle.Square,
        };

        IReadOnlyList<double>? customPattern = SceneModelAccess.TryGetDashPattern(stroke);
        if (customPattern is { Count: > 0 })
        {
            style.CustomDashStyle = customPattern.Select(static value => (float)Math.Max(0, value)).ToArray();
            style.DashCap = CanvasCapStyle.Square;
            return style;
        }

        switch (stroke.Style?.ToLowerInvariant())
        {
            case "squaredash":
            case "square-dash":
            case "square_dash":
                style.CustomDashStyle = [width, width];
                style.DashCap = CanvasCapStyle.Square;
                break;
            case "shortdash":
            case "short-dash":
            case "short_dash":
                style.DashStyle = CanvasDashStyle.Dash;
                break;
            case "longdash":
            case "long-dash":
            case "long_dash":
                style.CustomDashStyle = [width * 3f, width * 1.5f];
                style.DashCap = CanvasCapStyle.Square;
                break;
            case "dash":
                style.DashStyle = CanvasDashStyle.Dash;
                break;
            case "dot":
                style.DashStyle = CanvasDashStyle.Dot;
                break;
            default:
                style.DashStyle = CanvasDashStyle.Solid;
                break;
        }

        return style;
    }

    private static CanvasLineJoin ResolveLineJoin(string? join) =>
        StrokePaintOptions.NormalizeJoin(join) switch
        {
            "miter" => CanvasLineJoin.Miter,
            "bevel" => CanvasLineJoin.Bevel,
            _ => CanvasLineJoin.Round,
        };
}
