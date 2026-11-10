#nullable enable

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls.Rendering.Engine.Gradients;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Geometry;

using Windows.Foundation;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Host facade for object-paint gradient brushes (REQ-OBJ-013).
/// </summary>
internal static class SceneGradientBrushes
{
    public static bool TryFillGeometry(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        Rect bounds,
        SceneFill fill)
    {
        if (fill.Gradient?.Stops.Count is not > 0)
            return false;

        using ICanvasBrush brush = CreateBrush(session, bounds, fill.Kind, fill.Gradient, fill.Opacity);
        session.FillGeometry(geometry, brush);
        return true;
    }

    public static bool TryStrokeGeometry(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        Rect bounds,
        ObjectFillKind kind,
        SceneGradient? gradient,
        double opacity,
        float width,
        CanvasStrokeStyle style)
    {
        if (!ObjectFillKindExtensions.IsGradient(kind) || gradient?.Stops.Count is not > 0)
            return false;

        using ICanvasBrush brush = CreateBrush(session, bounds, kind, gradient, opacity);
        session.DrawGeometry(geometry, brush, width, style);
        return true;
    }

    public static ICanvasBrush CreateBrush(
        CanvasDrawingSession session,
        Rect bounds,
        ObjectFillKind kind,
        SceneGradient gradient,
        double opacity) =>
        SceneGradientRendererCatalog.Resolve(kind).CreateBrush(session, bounds, gradient, opacity);
}
