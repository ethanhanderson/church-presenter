#nullable enable

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Editor;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;

using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Shared object paint stack for shapes and vectors: fills, strokes, shadow, feather.
/// </summary>
internal static class SceneObjectPaint
{
    public static void DrawPaintedGeometry(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        Rect bounds,
        SlideSceneNode node,
        ISceneImageSource? images,
        SceneDrawOptions options)
    {
        if (node.Effects.Count > 0)
        {
            SceneBlendEffects.DrawWithBlend(
                session,
                geometry.ComputeBounds(),
                node.Blend,
                target => SceneLayerEffectDrawing.Draw(
                    target,
                    geometry,
                    bounds,
                    node,
                    SceneLayerEffectDrawing.Backdrop,
                    inner =>
                    {
                        foreach (SceneFill fill in PaintStackOrder.BottomToTop(node.Fills))
                        {
                            if (fill.Enabled)
                                DrawFill(inner, geometry, bounds, fill, images, options);
                        }
                    },
                    inner => SceneStrokeDrawing.DrawStrokes(inner, geometry, node.Strokes, bounds)));
            return;
        }

        IReadOnlyList<SceneShadow> shadows = node.Shadows.Count > 0
            ? node.Shadows
            : node.Shadow.Enabled ? (SceneShadow[])[node.Shadow] : [];
        foreach (SceneShadow shadow in PaintStackOrder.BottomToTop(shadows))
        {
            if (shadow.Enabled)
                SceneShadowEffects.DrawGeometryDropShadow(session, geometry, shadow);
        }

        SceneBlendEffects.DrawWithBlend(
            session,
            geometry.ComputeBounds(),
            node.Blend,
            target => SceneFeatherEffects.DrawWithFeather(
                target,
                geometry,
                node.Feather,
                inner =>
                {
                    foreach (SceneFill fill in PaintStackOrder.BottomToTop(node.Fills))
                    {
                        if (fill.Enabled)
                            DrawFill(inner, geometry, bounds, fill, images, options);
                    }

                    SceneStrokeDrawing.DrawStrokes(inner, geometry, node.Strokes, bounds);
                }));
    }

    public static void DrawShape(
        CanvasDrawingSession session,
        ShapeSceneNode shape,
        Rect bounds,
        ISceneImageSource? images,
        SceneDrawOptions options)
    {
        using CanvasGeometry geometry = SceneShapeGeometry.CreateShapeGeometry(session, shape, shape.Transform, bounds);
        DrawPaintedGeometry(session, geometry, bounds, shape, images, options);
    }

    public static void DrawVector(
        CanvasDrawingSession session,
        VectorSceneNode vector,
        Rect bounds,
        ISceneImageSource? images,
        SceneDrawOptions options)
    {
        using CanvasGeometry? geometry = SceneShapeGeometry.TryCreateVectorGeometry(session, vector, bounds);
        if (geometry == null)
        {
            DrawVectorFallback(session, vector, bounds);
            return;
        }

        DrawPaintedGeometry(session, geometry, bounds, vector, images, options);
    }

    internal static void FillGeometry(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        Rect bounds,
        SceneFill fill,
        ISceneImageSource? images) =>
        DrawFill(session, geometry, bounds, fill, images, SceneDrawOptions.Output);

    private static void DrawFill(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        Rect bounds,
        SceneFill fill,
        ISceneImageSource? images,
        SceneDrawOptions options)
    {
        switch (fill.Kind)
        {
            case ObjectFillKind.LinearGradient:
            case ObjectFillKind.RadialGradient:
            case ObjectFillKind.AngleGradient:
            case ObjectFillKind.DiamondGradient:
                if (SceneGradientBrushes.TryFillGeometry(session, geometry, bounds, fill))
                    return;
                break;
            case ObjectFillKind.Image:
                if (TryDrawImageFill(session, geometry, bounds, fill, images))
                    return;
                break;
            case ObjectFillKind.Video:
            case ObjectFillKind.LiveInput:
            case ObjectFillKind.Web:
            case ObjectFillKind.BackgroundBlur:
            case ObjectFillKind.BackgroundInvert:
            case ObjectFillKind.ObjectRef:
                if (options.OmitLiveNodes)
                    return;

                break;
        }

        session.FillGeometry(
            geometry,
            SceneColor.WithOpacity(SceneColor.Parse(fill.Color, SceneColor.White), fill.Opacity));
    }

    private static bool TryDrawImageFill(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        Rect bounds,
        SceneFill fill,
        ISceneImageSource? images)
    {
        if (string.IsNullOrWhiteSpace(fill.MediaId) || images?.TryGetBitmap(fill.MediaId) is not { } bitmap)
            return false;

        Rect imageBounds = SceneSurfaceRenderer.ComputeFitRect(bitmap.Size, bounds, fill.Fit ?? "cover");
        using CanvasActiveLayer layer = session.CreateLayer((float)Math.Clamp(fill.Opacity, 0d, 1d), geometry);
        session.DrawImage(bitmap, imageBounds, new Rect(0, 0, bitmap.Size.Width, bitmap.Size.Height));
        return true;
    }

    private static void DrawVectorFallback(CanvasDrawingSession session, VectorSceneNode vector, Rect bounds)
    {
        Color fallback = vector.Fills.Count > 0
            ? SceneColor.WithOpacity(SceneColor.Parse(vector.Fills[0].Color, SceneColor.White), vector.Fills[0].Opacity)
            : SceneColor.White;
        session.FillRectangle(bounds, fallback);
    }
}
