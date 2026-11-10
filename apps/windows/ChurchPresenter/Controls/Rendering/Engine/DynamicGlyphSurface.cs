#nullable enable
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Editor;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI.Composition;
using Microsoft.UI.Composition;
using System.Numerics;
using Windows.Foundation;
using Windows.UI.Text;
namespace ChurchPresenter.Controls.Rendering.Engine;
/// <summary>
/// Per-node Win2D glyph surface refreshed on provider ticks without rebuilding static batches
/// (REQ-OBJ-052, REQ-OBJ-054, AC-OBJ-008).
/// </summary>
internal sealed class DynamicGlyphSurface : IDisposable
{
    private readonly CompositionSurfacePool _pool;
    private readonly string _nodeKey;
    private readonly SceneTextLayoutCache _textLayouts = new();
    private CompositionDrawingSurface? _surface;
    private CompositionSurfaceBrush? _brush;
    private SpriteVisual? _visual;
    public DynamicGlyphSurface(CompositionSurfacePool pool, string nodeKey)
    {
        _pool = pool ?? throw new ArgumentNullException(nameof(pool));
        _nodeKey = nodeKey ?? throw new ArgumentNullException(nameof(nodeKey));
    }
    public SpriteVisual EnsureVisual(Compositor compositor, Vector2 slotSize)
    {
        if (_visual != null)
            return _visual;
        _visual = compositor.CreateSpriteVisual();
        _visual.Size = slotSize;
        _visual.Opacity = 1f;
        return _visual;
    }
    public void ApplyTokens(
        Compositor compositor,
        DynamicTextSceneNode node,
        string resolvedText,
        SlideScene scene,
        PixelSize renderSize,
        Vector2 slotSize)
    {
        (double scale, double offsetX, double offsetY) =
            SlideSceneFitter.ResolvePresentationFitTransform(scene.RenderSize, renderSize);
        SceneNodeTransform transform = node.Transform;
        double left = offsetX + (transform.X * scale);
        double top = offsetY + (transform.Y * scale);
        double width = Math.Max(1, transform.Width * scale);
        double height = Math.Max(1, transform.Height * scale);
        int surfaceWidth = Math.Max(1, (int)Math.Round(width));
        int surfaceHeight = Math.Max(1, (int)Math.Round(height));
        _surface = _pool.Acquire(_nodeKey, new Size(surfaceWidth, surfaceHeight));
        SpriteVisual visual = EnsureVisual(compositor, slotSize);
        visual.Offset = new Vector3((float)left, (float)top, 0);
        visual.Size = new Vector2(surfaceWidth, surfaceHeight);
        using (CanvasDrawingSession session = CanvasComposition.CreateDrawingSession(_surface))
        {
            SceneSurfaceRenderer.ConfigureOutputDrawingSession(session);
            session.Clear(SceneColor.Transparent);
            DrawDynamicGlyphs(session, node, resolvedText, surfaceWidth, surfaceHeight);
        }
        _brush ??= compositor.CreateSurfaceBrush(_surface);
        _brush.Stretch = CompositionStretch.Fill;
        visual.Brush = _brush;
        visual.Opacity = (float)Math.Clamp(transform.Opacity, 0d, 1d);
        ApplyClip(visual, transform, width, height);
    }
    private void DrawDynamicGlyphs(
        CanvasDrawingSession session,
        DynamicTextSceneNode text,
        string resolvedText,
        int width,
        int height)
    {
        double padding = Math.Max(0, text.Padding);
        var layoutBounds = new Rect(
            padding,
            padding,
            Math.Max(1, width - padding * 2),
            Math.Max(1, height - padding * 2));
        using CanvasTextFormat format = CreateTextFormat(text);
        CanvasVerticalAlignment placedAlignment = format.VerticalAlignment;
        if (SceneTextTypePaint.IsCapHeight(text))
            format.VerticalAlignment = CanvasVerticalAlignment.Top;
        CanvasTextLayout layout = _textLayouts.GetOrCreate(new SceneTextLayoutCache.CanvasTextLayoutSource
        {
            ResourceCreator = session,
            Text = resolvedText,
            Format = format,
            LayoutWidth = (float)layoutBounds.Width,
            LayoutHeight = (float)layoutBounds.Height,
            LetterSpacing = (float)text.LetterSpacing,
            Dpi = session.Dpi,
        });
        float drawY = (float)layoutBounds.Y;
        if (SceneTextTypePaint.IsCapHeight(text)
            && SceneTextTypePaint.TryMeasureCapTrim(layout, format, out VerticalTrimPolicy.Edges edges))
        {
            string alignment = placedAlignment switch
            {
                CanvasVerticalAlignment.Bottom => "bottom",
                CanvasVerticalAlignment.Center => "middle",
                _ => "top",
            };
            drawY = (float)VerticalTrimPolicy.PlacedTop(layoutBounds.Y, layoutBounds.Height, alignment, edges);
        }

        bool drawFill = TextGlyphFillPolicy.DrawsGlyphFill(text.Fills);
        var glyphColor = SceneColor.Parse(text.Color, SceneColor.White);
        if (drawFill && text.Fills.FirstOrDefault(static fill => fill.Enabled) is { } paintFill)
            glyphColor = SceneColor.WithOpacity(glyphColor, paintFill.Opacity);
        SceneShadowEffects.DrawTextLayoutWithPaint(
            session,
            layout,
            (float)layoutBounds.X,
            drawY,
            glyphColor,
            text.Outline,
            text.TextShadow,
            drawFill);
        var paintBounds = new Rect(layoutBounds.X, drawY, layoutBounds.Width, layoutBounds.Height);
        SceneTextPaint.DrawGlyphStrokes(
            session,
            layout,
            paintBounds,
            new Rect(0, 0, width, height),
            text.Strokes,
            _textLayouts);
    }
    private static CanvasTextFormat CreateTextFormat(DynamicTextSceneNode text)
    {
        var format = new CanvasTextFormat
        {
            FontFamily = string.IsNullOrWhiteSpace(text.FontFamily) ? "Segoe UI" : text.FontFamily,
            FontSize = (float)Math.Max(1, text.FontSize),
            FontWeight = new FontWeight { Weight = (ushort)Math.Clamp(text.FontWeight, 1, 999) },
            FontStyle = text.IsItalic ? FontStyle.Italic : FontStyle.Normal,
            HorizontalAlignment = ParseHorizontalAlignment(text.Alignment),
            VerticalAlignment = ParseVerticalAlignment(text.VerticalAlignment),
            WordWrapping = CanvasWordWrapping.Wrap,
            LineSpacingMode = CanvasLineSpacingMode.Proportional,
        };
        if (text.LineHeight is { } lineHeight && lineHeight > 0)
            format.LineSpacing = (float)lineHeight;
        return format;
    }
    private static CanvasHorizontalAlignment ParseHorizontalAlignment(string alignment) =>
        alignment?.ToLowerInvariant() switch
        {
            "left" => CanvasHorizontalAlignment.Left,
            "right" => CanvasHorizontalAlignment.Right,
            "justified" or "justify" => CanvasHorizontalAlignment.Justified,
            _ => CanvasHorizontalAlignment.Center,
        };
    private static CanvasVerticalAlignment ParseVerticalAlignment(string alignment) =>
        alignment?.ToLowerInvariant() switch
        {
            "top" => CanvasVerticalAlignment.Top,
            "bottom" => CanvasVerticalAlignment.Bottom,
            _ => CanvasVerticalAlignment.Center,
        };
    private static void ApplyClip(SpriteVisual visual, SceneNodeTransform transform, double width, double height)
    {
        double radius = transform.CornerRadius ?? 0;
        if (!transform.ClipContent)
        {
            visual.Clip = null;
            return;
        }
        RectangleClip clip = visual.Compositor.CreateRectangleClip();
        clip.Left = 0;
        clip.Top = 0;
        clip.Right = (float)width;
        clip.Bottom = (float)height;
        if (radius > 0)
        {
            var corner = new Vector2((float)radius, (float)radius);
            clip.TopLeftRadius = corner;
            clip.TopRightRadius = corner;
            clip.BottomLeftRadius = corner;
            clip.BottomRightRadius = corner;
        }
        visual.Clip = clip;
    }
    public void Dispose()
    {
        _textLayouts.Dispose();
        _brush?.Dispose();
        _brush = null;
        _surface = null;
        _visual = null;
    }
}
