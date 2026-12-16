#nullable enable

using ChurchPresenter.Backend.Rendering;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;

using System.Numerics;

using Windows.UI;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Win2D drop-shadow helpers using <see cref="CanvasCommandList"/> and <see cref="GaussianBlurEffect"/>.
/// </summary>
internal static class SceneShadowEffects
{
    /// <summary>Draws an object drop shadow behind geometry using a blurred alpha mask.</summary>
    public static void DrawGeometryDropShadow(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        SceneShadow shadow)
    {
        if (!shadow.Enabled || shadow.Radius <= 0 && shadow.Offset <= 0)
            return;

        (float offsetX, float offsetY) = ResolveShadowOffset(shadow);
        float blurRadius = (float)Math.Max(0, shadow.Radius);
        Color tint = ResolveShadowTint(shadow);

        using CanvasCommandList shadowMask = new(session.Device);
        using (CanvasDrawingSession maskSession = shadowMask.CreateDrawingSession())
        {
            maskSession.Clear(Color.FromArgb(0, 0, 0, 0));
            maskSession.FillGeometry(geometry, tint);
        }

        using GaussianBlurEffect blur = new()
        {
            Source = shadowMask,
            BlurAmount = blurRadius,
            // Soft lets the blur spread past the mask; Hard clamps it to the glyph or shape bounds and cuts the shadow off.
            BorderMode = EffectBorderMode.Soft,
            Optimization = EffectOptimization.Speed,
        };

        using CanvasActiveLayer layer = session.CreateLayer((float)Math.Clamp(shadow.Opacity, 0d, 1d));
        session.DrawImage(blur, offsetX, offsetY);
    }

    /// <summary>Draws a text drop shadow behind a cached layout.</summary>
    public static void DrawTextDropShadow(
        CanvasDrawingSession session,
        CanvasTextLayout layout,
        float x,
        float y,
        SceneShadow shadow)
    {
        if (!shadow.Enabled || shadow.Radius <= 0 && shadow.Offset <= 0)
            return;

        (float offsetX, float offsetY) = ResolveShadowOffset(shadow);
        float blurRadius = (float)Math.Max(0, shadow.Radius);
        Color tint = ResolveShadowTint(shadow);

        using CanvasCommandList shadowMask = new(session.Device);
        using (CanvasDrawingSession maskSession = shadowMask.CreateDrawingSession())
        {
            maskSession.Clear(Color.FromArgb(0, 0, 0, 0));
            maskSession.DrawTextLayout(layout, 0, 0, tint);
        }

        using GaussianBlurEffect blur = new()
        {
            Source = shadowMask,
            BlurAmount = blurRadius,
            // Soft lets the blur spread past the mask; Hard clamps it to the glyph or shape bounds and cuts the shadow off.
            BorderMode = EffectBorderMode.Soft,
            Optimization = EffectOptimization.Speed,
        };

        using CanvasActiveLayer layer = session.CreateLayer((float)Math.Clamp(shadow.Opacity, 0d, 1d));
        session.DrawImage(blur, x + offsetX, y + offsetY);
    }

    /// <summary>Draws glyph outline and fill for a text layout.</summary>
    public static void DrawTextLayoutWithPaint(
        CanvasDrawingSession session,
        CanvasTextLayout layout,
        float x,
        float y,
        Color fillColor,
        SceneTextOutline outline,
        SceneShadow textShadow)
    {
        DrawTextLayoutWithPaint(session, layout, x, y, fillColor, outline, textShadow, drawFill: true);
    }

    /// <summary>Draws glyph outline and, when <paramref name="drawFill"/> is set, the glyph fill.</summary>
    public static void DrawTextLayoutWithPaint(
        CanvasDrawingSession session,
        CanvasTextLayout layout,
        float x,
        float y,
        Color fillColor,
        SceneTextOutline outline,
        SceneShadow textShadow,
        bool drawFill) =>
        DrawTextLayoutCore(session, layout, x, y, fillColor, outline, textShadow, drawFill);

    /// <summary>Draws glyph outline and custom brush fill for a text layout.</summary>
    public static void DrawTextLayoutWithPaint(
        CanvasDrawingSession session,
        CanvasTextLayout layout,
        float x,
        float y,
        ICanvasBrush fillBrush,
        SceneTextOutline outline,
        SceneShadow textShadow)
    {
        DrawTextDropShadow(session, layout, x, y, textShadow);

        if (outline.Enabled && outline.Width > 0)
        {
            using CanvasGeometry textGeometry = CanvasGeometry.CreateText(layout);
            session.DrawGeometry(
                textGeometry,
                x,
                y,
                SceneColor.Parse(outline.Color, SceneColor.Black),
                (float)Math.Max(0.5, outline.Width));
        }

        session.DrawTextLayout(layout, x, y, fillBrush);
    }

    private static void DrawTextLayoutCore(
        CanvasDrawingSession session,
        CanvasTextLayout layout,
        float x,
        float y,
        Color fillColor,
        SceneTextOutline outline,
        SceneShadow textShadow,
        bool drawFill)
    {
        DrawTextDropShadow(session, layout, x, y, textShadow);

        if (outline.Enabled && outline.Width > 0)
        {
            using CanvasGeometry textGeometry = CanvasGeometry.CreateText(layout);
            session.DrawGeometry(
                textGeometry,
                x,
                y,
                SceneColor.Parse(outline.Color, SceneColor.Black),
                (float)Math.Max(0.5, outline.Width));
        }

        if (drawFill)
            session.DrawTextLayout(layout, x, y, fillColor);
    }

    private static (float OffsetX, float OffsetY) ResolveShadowOffset(SceneShadow shadow)
    {
        double radians = shadow.AngleDegrees * Math.PI / 180d;
        float offsetX = (float)(Math.Cos(radians) * shadow.Offset);
        float offsetY = (float)(Math.Sin(radians) * shadow.Offset);

        if (offsetX == 0 && offsetY == 0 && shadow.Offset > 0)
        {
            offsetX = (float)shadow.Offset;
        }

        return (offsetX, offsetY);
    }

    private static Color ResolveShadowTint(SceneShadow shadow)
    {
        Color parsed = SceneColor.Parse(shadow.Color, SceneColor.Black);
        return Color.FromArgb(255, parsed.R, parsed.G, parsed.B);
    }
}
