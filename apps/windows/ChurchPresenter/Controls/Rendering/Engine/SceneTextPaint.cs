#nullable enable

using System.Numerics;

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Editor;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;

using Windows.Foundation;
using Windows.UI;
using Windows.UI.Text;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Text paint helpers: letter spacing, scale-to-fit, line-behind-text, capitalization (REQ-OBJ-021/023/025).
/// </summary>
internal static class SceneTextPaint
{
    public static void DrawTextNode(
        CanvasDrawingSession session,
        TextSceneNode text,
        Rect bounds,
        SceneTextLayoutCache textLayouts,
        ISceneImageSource? images,
        SceneDrawOptions options)
    {
        DrawTextNodeCore(session, text, bounds, textLayouts, text.Text ?? string.Empty, images, options);
    }

    public static void DrawDynamicTextNode(
        CanvasDrawingSession session,
        DynamicTextSceneNode text,
        Rect bounds,
        SceneTextLayoutCache textLayouts,
        ISceneImageSource? images,
        SceneDrawOptions options)
    {
        string resolved = string.IsNullOrWhiteSpace(text.Binding.Fallback)
            ? text.Binding.ProviderId
            : text.Binding.Fallback;
        DrawTextNodeCore(session, text, bounds, textLayouts, resolved, images, options);
    }

    private static void DrawTextNodeCore(
        CanvasDrawingSession session,
        SlideSceneNode node,
        Rect bounds,
        SceneTextLayoutCache textLayouts,
        string content,
        ISceneImageSource? images,
        SceneDrawOptions options)
    {
        using CanvasTextFormat format = CreateTextFormat(node);
        CanvasVerticalAlignment placedAlignment = format.VerticalAlignment;
        if (SceneTextTypePaint.IsCapHeight(node))
            format.VerticalAlignment = CanvasVerticalAlignment.Top;
        Rect layoutBounds = ResolveTextLayoutBounds(node, bounds);
        ICanvasResourceCreator layoutCreator = session;
        TextTypeFormatting.PreparedText prepared = SceneTextTypePaint.Prepare(
            node,
            content,
            format,
            ref layoutBounds,
            layoutCreator,
            wrap: true);
        string displayText = prepared.Text;

        TextScaleBehavior scaleBehavior = node switch
        {
            TextSceneNode text => text.ScaleBehavior,
            DynamicTextSceneNode dynamic => dynamic.ScaleBehavior,
            _ => TextScaleBehavior.None,
        };

        double letterSpacing = node switch
        {
            TextSceneNode text => text.LetterSpacing,
            DynamicTextSceneNode dynamic => dynamic.LetterSpacing,
            _ => 0,
        };

        ApplyScaleBehavior(format, displayText, layoutCreator, scaleBehavior, layoutBounds, (float)letterSpacing);

        CanvasTextLayout layout = textLayouts.GetOrCreate(new SceneTextLayoutCache.CanvasTextLayoutSource
        {
            ResourceCreator = layoutCreator,
            Text = displayText,
            Format = format,
            LayoutWidth = (float)layoutBounds.Width,
            LayoutHeight = (float)layoutBounds.Height,
            LetterSpacing = (float)letterSpacing,
            ScaleBehavior = scaleBehavior,
            Dpi = session.Dpi,
            Type = SceneTextTypePaint.TypeOf(node),
            Capitalization = SceneTextTypePaint.CapitalizationOf(node),
            Spacers = prepared.SpacerIndexes,
            ExtraKey = SceneTextTypePaint.TypeOf(node).CacheKey()
                + "|"
                + SceneTextTypePaint.CapitalizationOf(node)
                + "|"
                + FontAxesOf(node),
        });

        SceneLineFillMask? lineFillMask = node switch
        {
            TextSceneNode text => text.LineFillMask,
            DynamicTextSceneNode dynamic => dynamic.LineFillMask,
            _ => null,
        };

        float drawY = ResolveCapTrimY(node, format, layout, layoutBounds, placedAlignment);
        var paintBounds = new Rect(layoutBounds.X, drawY, layoutBounds.Width, layoutBounds.Height);

        if (lineFillMask is { Enabled: true })
            DrawLineFillMask(session, layout, paintBounds, lineFillMask, node);

        void DrawGlyphs(CanvasDrawingSession target, bool includeStrokes = true)
        {
            Color glyphColor = node switch
            {
                TextSceneNode text => SceneColor.Parse(text.Color, SceneColor.White),
                DynamicTextSceneNode dynamic => SceneColor.Parse(dynamic.Color, SceneColor.White),
                _ => SceneColor.White,
            };
            bool drawFill = TextGlyphFillPolicy.DrawsGlyphFill(node.Fills);
            Color fillColor = glyphColor;
            if (drawFill && node.Fills.FirstOrDefault(static fill => fill.Enabled) is { } paintFill)
                fillColor = SceneColor.WithOpacity(glyphColor, paintFill.Opacity);

            SceneTextOutline outline = node switch
            {
                TextSceneNode text => text.Outline,
                DynamicTextSceneNode dynamic => dynamic.Outline,
                _ => new SceneTextOutline(),
            };

            SceneShadow textShadow = node switch
            {
                TextSceneNode text => text.TextShadow,
                DynamicTextSceneNode dynamic => dynamic.TextShadow,
                _ => new SceneShadow(),
            };

            if (!TryDrawGlyphGradientFill(target, layout, paintBounds, node, outline, textShadow))
            {
                SceneShadowEffects.DrawTextLayoutWithPaint(
                    target,
                    layout,
                    (float)paintBounds.X,
                    (float)paintBounds.Y,
                    fillColor,
                    outline,
                    textShadow,
                    drawFill);
            }

            if (includeStrokes)
                DrawGlyphStrokes(target, layout, paintBounds, bounds, node.Strokes, textLayouts);

            SceneTextTypePaint.DrawDecorations(
                target,
                layout,
                paintBounds,
                SceneTextTypePaint.TypeOf(node),
                fillColor,
                format,
                images,
                textFillPaints: drawFill,
                textFill: drawFill ? node.Fills.FirstOrDefault(static fill => fill.Enabled) : null,
                strokes: node.Strokes,
                strokeBounds: bounds);
        }

        if (node.Effects.Count > 0)
        {
            using CanvasGeometry glyphs = CanvasGeometry.CreateText(layout);
            using CanvasGeometry placed = glyphs.Transform(
                Matrix3x2.CreateTranslation((float)paintBounds.X, (float)paintBounds.Y));
            SceneBlendEffects.DrawWithBlend(
                session,
                layoutBounds,
                node.Blend,
                target => SceneLayerEffectDrawing.Draw(
                    target,
                    placed,
                    paintBounds,
                    node,
                    SceneLayerEffectDrawing.Backdrop,
                    inner => DrawGlyphs(inner, includeStrokes: false),
                    inner => DrawGlyphStrokes(inner, layout, paintBounds, bounds, node.Strokes, textLayouts)));
            return;
        }

        if (node.Shadow.Enabled)
        {
            using CanvasGeometry textBounds = CanvasGeometry.CreateRectangle(
                session,
                (float)layoutBounds.X,
                (float)layoutBounds.Y,
                (float)layoutBounds.Width,
                (float)layoutBounds.Height);
            SceneShadowEffects.DrawGeometryDropShadow(session, textBounds, node.Shadow);
        }

        SceneBlendEffects.DrawWithBlend(session, layoutBounds, node.Blend, target => DrawGlyphs(target));
    }

    internal static void DrawGlyphStrokes(
        CanvasDrawingSession session,
        CanvasTextLayout layout,
        Rect paintBounds,
        Rect gradientBounds,
        IReadOnlyList<SceneStroke> strokes,
        SceneTextLayoutCache? outlines = null)
    {
        if (strokes.Count == 0 || !strokes.Any(static stroke => stroke.Enabled))
            return;

        CanvasGeometry glyphs = outlines is null
            ? CanvasGeometry.CreateText(layout)
            : outlines.GetGlyphOutline(layout);
        bool ownsGlyphs = outlines is null;
        try
        {
            using CanvasGeometry placed = glyphs.Transform(
                Matrix3x2.CreateTranslation((float)paintBounds.X, (float)paintBounds.Y));
            SceneStrokeDrawing.DrawStrokes(session, placed, strokes, gradientBounds);
        }
        finally
        {
            if (ownsGlyphs)
                glyphs.Dispose();
        }
    }

    private static float ResolveCapTrimY(
        SlideSceneNode node,
        CanvasTextFormat format,
        CanvasTextLayout layout,
        Rect layoutBounds,
        CanvasVerticalAlignment placedAlignment)
    {
        if (!SceneTextTypePaint.IsCapHeight(node)
            || !SceneTextTypePaint.TryMeasureCapTrim(layout, format, out VerticalTrimPolicy.Edges edges))
        {
            return (float)layoutBounds.Y;
        }

        string alignment = placedAlignment switch
        {
            CanvasVerticalAlignment.Bottom => "bottom",
            CanvasVerticalAlignment.Center => "middle",
            _ => "top",
        };
        return (float)VerticalTrimPolicy.PlacedTop(layoutBounds.Y, layoutBounds.Height, alignment, edges);
    }

    private static string FontAxesOf(SlideSceneNode node) => node switch
    {
        TextSceneNode text => text.FontAxes,
        DynamicTextSceneNode dynamic => dynamic.FontAxes,
        _ => string.Empty,
    };

    private static CanvasTextFormat CreateTextFormat(SlideSceneNode node)
    {
        return node switch
        {
            TextSceneNode text => SceneSurfaceRenderer.CreateTextFormat(
                text.FontFamily,
                text.FontSize,
                text.FontWeight,
                text.IsItalic,
                text.Alignment,
                text.VerticalAlignment,
                text.LineHeight,
                text.LetterSpacing),
            DynamicTextSceneNode dynamic => SceneSurfaceRenderer.CreateTextFormat(
                dynamic.FontFamily,
                dynamic.FontSize,
                dynamic.FontWeight,
                dynamic.IsItalic,
                dynamic.Alignment,
                dynamic.VerticalAlignment,
                dynamic.LineHeight,
                dynamic.LetterSpacing),
            _ => new CanvasTextFormat { FontFamily = "Segoe UI", FontSize = 12 },
        };
    }

    private static Rect ResolveTextLayoutBounds(SlideSceneNode node, Rect bounds)
    {
        double padding = node switch
        {
            TextSceneNode text => text.Padding,
            DynamicTextSceneNode dynamic => dynamic.Padding,
            _ => 0,
        };

        double resolvedPadding = Math.Max(0, padding);
        return new Rect(
            bounds.X + resolvedPadding,
            bounds.Y + resolvedPadding,
            Math.Max(1, bounds.Width - resolvedPadding * 2),
            Math.Max(1, bounds.Height - resolvedPadding * 2));
    }

    private static string ApplyCapitalization(string text, SlideSceneNode node)
    {
        string? capitalization = SceneModelAccess.TryGetString(node, "Capitalization")
            ?? SceneModelAccess.TryGetString(node, "TextCapitalization");
        if (string.IsNullOrWhiteSpace(capitalization))
            return text;

        return capitalization.ToLowerInvariant() switch
        {
            "allcaps" or "all-caps" or "all_caps" or "uppercase" => text.ToUpperInvariant(),
            "lowercase" => text.ToLowerInvariant(),
            "titlecase" or "title-case" or "title_case" or "title" => ToTitleCase(text),
            _ => text,
        };
    }

    private static string ToTitleCase(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return text;

        return string.Join(
            ' ',
            text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(static word => word.Length == 0
                    ? word
                    : char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant()));
    }

    private static void ApplyScaleBehavior(
        CanvasTextFormat format,
        string text,
        ICanvasResourceCreator resourceCreator,
        TextScaleBehavior behavior,
        Rect layoutBounds,
        float letterSpacing)
    {
        if (behavior == TextScaleBehavior.None)
            return;

        float maxWidth = (float)layoutBounds.Width;
        float maxHeight = (float)layoutBounds.Height;
        if (maxWidth <= 0 || maxHeight <= 0)
            return;

        using var probeFormat = new CanvasTextFormat
        {
            FontFamily = format.FontFamily,
            FontSize = format.FontSize,
            FontWeight = format.FontWeight,
            FontStyle = format.FontStyle,
            HorizontalAlignment = format.HorizontalAlignment,
            VerticalAlignment = format.VerticalAlignment,
            WordWrapping = format.WordWrapping,
            LineSpacing = format.LineSpacing,
            LineSpacingMode = format.LineSpacingMode,
        };

        switch (behavior)
        {
            case TextScaleBehavior.ShrinkToFit:
            case TextScaleBehavior.ShrinkOrGrowToFit:
                while (probeFormat.FontSize > 4 && !Fits(probeFormat, text, resourceCreator, maxWidth, maxHeight, letterSpacing))
                    probeFormat.FontSize -= 0.5f;

                if (behavior == TextScaleBehavior.ShrinkOrGrowToFit)
                {
                    while (probeFormat.FontSize < 4096 && CanGrow(probeFormat, text, resourceCreator, maxWidth, maxHeight, letterSpacing))
                        probeFormat.FontSize += 0.5f;
                }

                break;
            case TextScaleBehavior.GrowToFit:
                while (probeFormat.FontSize < 4096 && CanGrow(probeFormat, text, resourceCreator, maxWidth, maxHeight, letterSpacing))
                    probeFormat.FontSize += 0.5f;
                break;
        }

        format.FontSize = probeFormat.FontSize;
    }

    private static bool Fits(
        CanvasTextFormat format,
        string text,
        ICanvasResourceCreator resourceCreator,
        float maxWidth,
        float maxHeight,
        float letterSpacing)
    {
        using CanvasTextLayout layout = CreateProbeLayout(resourceCreator, text, format, maxWidth, maxHeight, letterSpacing);
        return layout.LayoutBounds.Width <= maxWidth + 0.5f && layout.LayoutBounds.Height <= maxHeight + 0.5f;
    }

    private static bool CanGrow(
        CanvasTextFormat format,
        string text,
        ICanvasResourceCreator resourceCreator,
        float maxWidth,
        float maxHeight,
        float letterSpacing)
    {
        using CanvasTextFormat next = new()
        {
            FontFamily = format.FontFamily,
            FontSize = format.FontSize + 0.5f,
            FontWeight = format.FontWeight,
            FontStyle = format.FontStyle,
            HorizontalAlignment = format.HorizontalAlignment,
            VerticalAlignment = format.VerticalAlignment,
            WordWrapping = format.WordWrapping,
            LineSpacing = format.LineSpacing,
            LineSpacingMode = format.LineSpacingMode,
        };

        using CanvasTextLayout layout = CreateProbeLayout(resourceCreator, text, next, maxWidth, maxHeight, letterSpacing);
        return layout.LayoutBounds.Width <= maxWidth * 0.98f && layout.LayoutBounds.Height <= maxHeight * 0.98f;
    }

    private static CanvasTextLayout CreateProbeLayout(
        ICanvasResourceCreator resourceCreator,
        string text,
        CanvasTextFormat format,
        float maxWidth,
        float maxHeight,
        float letterSpacing)
    {
        var layout = new CanvasTextLayout(resourceCreator, text, format, maxWidth, maxHeight);
        ApplyLetterSpacing(layout, text, letterSpacing);
        return layout;
    }

    internal static void ApplyLetterSpacing(CanvasTextLayout layout, string text, float letterSpacing)
    {
        if (Math.Abs(letterSpacing) < 0.01f || string.IsNullOrEmpty(text))
            return;

        layout.SetCharacterSpacing(0, text.Length, letterSpacing, 0, 0);
    }

    private static void DrawLineFillMask(
        CanvasDrawingSession session,
        CanvasTextLayout layout,
        Rect layoutBounds,
        SceneLineFillMask mask,
        SlideSceneNode node)
    {
        SceneFill? fill = node.Fills.FirstOrDefault(static candidate => candidate.Enabled)
            ?? new SceneFill { Kind = ObjectFillKind.Solid, Color = "#FFFFFF", Opacity = 0.35, Enabled = true };

        Color color = SceneColor.WithOpacity(SceneColor.Parse(fill.Color, SceneColor.White), fill.Opacity);
        float offsetX = (float)mask.OffsetX;
        float offsetY = (float)mask.OffsetY;
        float lineTop = (float)layoutBounds.Y + offsetY;
        float maxLineWidth = 0;

        CanvasLineMetrics[] lineMetrics = layout.LineMetrics;
        for (int lineIndex = 0; lineIndex < lineMetrics.Length; lineIndex++)
        {
            CanvasLineMetrics metrics = lineMetrics[lineIndex];
            float lineWidth = Math.Max(
                1f,
                (float)layoutBounds.Width - metrics.LeadingWhitespaceBefore - metrics.LeadingWhitespaceAfter);
            maxLineWidth = Math.Max(maxLineWidth, lineWidth);
            float lineHeight = metrics.Height;
            float width = ResolveLineMaskWidth(mask.Style, (float)layoutBounds.Width, lineWidth);
            float x = (float)layoutBounds.X + offsetX;
            if (string.Equals(mask.Style, "lineWidth", StringComparison.OrdinalIgnoreCase))
                x += ((float)layoutBounds.Width - lineWidth) / 2f;
            else if (string.Equals(mask.Style, "maxLineWidth", StringComparison.OrdinalIgnoreCase))
                x += ((float)layoutBounds.Width - width) / 2f;

            session.FillRectangle(x, lineTop, width, lineHeight, color);
            lineTop += lineHeight;
        }
    }

    private static float ResolveLineMaskWidth(string? style, float boxWidth, float lineWidth) =>
        style?.ToLowerInvariant() switch
        {
            "linewidth" or "line-width" or "line_width" => lineWidth,
            "maxlinewidth" or "max-line-width" or "max_line_width" => Math.Max(lineWidth, boxWidth * 0.75f),
            _ => boxWidth,
        };

    private static bool TryDrawGlyphGradientFill(
        CanvasDrawingSession session,
        CanvasTextLayout layout,
        Rect layoutBounds,
        SlideSceneNode node,
        SceneTextOutline outline,
        SceneShadow textShadow)
    {
        SceneFill? fill = node.Fills.FirstOrDefault(static candidate => candidate.Enabled);
        if (fill == null)
            return false;

        if (fill.Kind is ObjectFillKind.LinearGradient or ObjectFillKind.RadialGradient or ObjectFillKind.AngleGradient or ObjectFillKind.DiamondGradient
            && fill.Gradient?.Stops.Count > 0)
        {
            using ICanvasBrush brush = SceneGradientBrushes.CreateBrush(session, layoutBounds, fill.Kind, fill.Gradient, fill.Opacity);
            SceneShadowEffects.DrawTextLayoutWithPaint(
                session,
                layout,
                (float)layoutBounds.X,
                (float)layoutBounds.Y,
                brush,
                outline,
                textShadow);
            return true;
        }

        if (fill.Kind is ObjectFillKind.Image or ObjectFillKind.Video or ObjectFillKind.LiveInput)
            return false;

        return false;
    }

    /// <summary>
    /// Presentation-space frame for the in-place editor. Matches <see cref="DrawTextNode"/>:
    /// padding inset, text-fit font size, line height, and vertical alignment. Coordinates are
    /// the unrotated layer box.
    /// </summary>
    internal static EditorTextFrame MeasureEditorTextFrame(
        ICanvasResourceCreator resourceCreator,
        TextSceneNode text,
        Rect bounds)
    {
        using CanvasTextFormat format = CreateTextFormat(text);
        CanvasVerticalAlignment placedAlignment = format.VerticalAlignment;
        if (SceneTextTypePaint.IsCapHeight(text))
            format.VerticalAlignment = CanvasVerticalAlignment.Top;
        Rect layoutBounds = ResolveTextLayoutBounds(text, bounds);
        TextTypeFormatting.PreparedText prepared = SceneTextTypePaint.Prepare(
            text,
            text.Text ?? string.Empty,
            format,
            ref layoutBounds,
            resourceCreator,
            wrap: true);
        string displayText = prepared.Text;
        ApplyScaleBehavior(
            format,
            displayText,
            resourceCreator,
            text.ScaleBehavior,
            layoutBounds,
            (float)text.LetterSpacing);

        double firstLineTop = layoutBounds.Y;
        double firstGlyphX = layoutBounds.X;
        double lineHeight = format.FontSize;
        double baseline = format.FontSize;
        if (displayText.Length > 0)
        {
            using var layout = new CanvasTextLayout(
                resourceCreator,
                displayText,
                format,
                (float)layoutBounds.Width,
                (float)layoutBounds.Height);
            ApplyLetterSpacing(layout, displayText, (float)text.LetterSpacing);
            SceneTextTypePaint.Apply(layout, text.Type, text.Capitalization, prepared.SpacerIndexes, format.FontSize);
            CanvasLineMetrics[] lineMetrics = layout.LineMetrics;
            if (lineMetrics.Length > 0)
            {
                float totalHeight = 0;
                for (int i = 0; i < lineMetrics.Length; i++)
                    totalHeight += lineMetrics[i].Height;

                float blockOffsetY = format.VerticalAlignment switch
                {
                    CanvasVerticalAlignment.Bottom => Math.Max(0f, (float)layoutBounds.Height - totalHeight),
                    CanvasVerticalAlignment.Center => Math.Max(0f, (float)layoutBounds.Height - totalHeight) / 2f,
                    _ => 0f,
                };
                firstLineTop = SceneTextTypePaint.IsCapHeight(text)
                    ? ResolveCapTrimY(text, format, layout, layoutBounds, placedAlignment)
                    : layoutBounds.Y + blockOffsetY;
                lineHeight = lineMetrics[0].Height;
                baseline = lineMetrics[0].Baseline;
                if (TryMeasureGlyphSpan(layout, 0, Math.Max(1, lineMetrics[0].CharacterCount), lineMetrics[0], layoutBounds, out float x0, out _))
                    firstGlyphX = x0;
            }
        }

        return new EditorTextFrame(
            layoutBounds.X,
            layoutBounds.Y,
            layoutBounds.Width,
            layoutBounds.Height,
            format.FontSize,
            firstLineTop,
            firstGlyphX,
            lineHeight,
            baseline);
    }

    /// <summary>
    /// Laid-out text block in presentation pixels, ignoring the stored box height so a new
    /// line can grow the box (AUTH-086). One layout per call.
    /// </summary>
    internal static TextBlockMetrics MeasureTextBlock(
        ICanvasResourceCreator resourceCreator,
        TextSceneNode text,
        double wrapWidth,
        bool wrap)
    {
        string source = text.Text ?? string.Empty;
        bool empty = source.Length == 0;
        using CanvasTextFormat format = CreateTextFormat(text);
        format.WordWrapping = wrap ? CanvasWordWrapping.Wrap : CanvasWordWrapping.NoWrap;
        float layoutWidth = wrap ? (float)Math.Max(1, wrapWidth) : 1_000_000f;
        var layoutBounds = new Rect(0, 0, layoutWidth, 1_000_000);
        TextTypeFormatting.PreparedText prepared = SceneTextTypePaint.Prepare(
            text,
            empty ? " " : source,
            format,
            ref layoutBounds,
            resourceCreator,
            wrap);
        string displayText = prepared.Text.Length == 0 ? " " : prepared.Text;
        using var layout = new CanvasTextLayout(
            resourceCreator,
            displayText,
            format,
            layoutWidth,
            (float)layoutBounds.Height);
        ApplyLetterSpacing(layout, displayText, (float)text.LetterSpacing);
        SceneTextTypePaint.Apply(layout, text.Type, text.Capitalization, prepared.SpacerIndexes, format.FontSize);

        CanvasLineMetrics[] lines = layout.LineMetrics;
        double height = 0;
        double width = 0;
        double lineHeight = Math.Max(1, format.FontSize);
        double baseline = lineHeight * 0.8;
        int characterIndex = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            CanvasLineMetrics line = lines[i];
            height += line.Height;
            if (i == 0)
            {
                lineHeight = Math.Max(1, line.Height);
                baseline = line.Baseline;
            }

            int glyphCount = Math.Max(0, line.CharacterCount - line.TrailingWhitespaceCount);
            if (!empty && glyphCount > 0)
                width = Math.Max(width, MeasureLineInkWidth(layout, characterIndex, glyphCount));

            characterIndex += line.CharacterCount;
        }

        if (height < 1)
            height = lineHeight;

        if (SceneTextTypePaint.IsCapHeight(text)
            && SceneTextTypePaint.TryMeasureCapTrim(layout, format, out VerticalTrimPolicy.Edges edges))
        {
            height = edges.BlockHeight;
        }

        if (empty || width < 1)
            width = Math.Max(1, format.FontSize);

        return new TextBlockMetrics(width, height, lineHeight, baseline, format.FontSize);
    }

    private static double MeasureLineInkWidth(CanvasTextLayout layout, int characterIndex, int glyphCount)
    {
        try
        {
            CanvasTextLayoutRegion[] regions = layout.GetCharacterRegions(characterIndex, glyphCount);
            double minX = double.MaxValue;
            double maxX = double.MinValue;
            for (int i = 0; i < regions.Length; i++)
            {
                Rect bounds = regions[i].LayoutBounds;
                minX = Math.Min(minX, bounds.X);
                maxX = Math.Max(maxX, bounds.X + bounds.Width);
            }

            if (maxX > minX)
                return maxX - minX;
        }
        catch (Exception)
        {
            // Fall through to cluster widths.
        }

        return 0;
    }

    /// <summary>
    /// Unrotated presentation-space underlines at each laid-out line baseline inside the text box
    /// (REQ-SEL-034). Coordinates match <see cref="DrawTextNode"/> layout, before layer rotation/flip.
    /// </summary>
    internal static IReadOnlyList<TextBaselineSegment> MeasureBaselineUnderlines(
        ICanvasResourceCreator resourceCreator,
        TextSceneNode text,
        Rect bounds)
    {
        using CanvasTextFormat format = CreateTextFormat(text);
        CanvasVerticalAlignment placedAlignment = format.VerticalAlignment;
        bool capHeight = SceneTextTypePaint.IsCapHeight(text);
        if (capHeight)
            format.VerticalAlignment = CanvasVerticalAlignment.Top;
        Rect layoutBounds = ResolveTextLayoutBounds(text, bounds);
        TextTypeFormatting.PreparedText prepared = SceneTextTypePaint.Prepare(
            text,
            text.Text ?? string.Empty,
            format,
            ref layoutBounds,
            resourceCreator,
            wrap: true);
        string displayText = prepared.Text;
        ApplyScaleBehavior(
            format,
            displayText,
            resourceCreator,
            text.ScaleBehavior,
            layoutBounds,
            (float)text.LetterSpacing);

        using var layout = new CanvasTextLayout(
            resourceCreator,
            displayText.Length == 0 ? " " : displayText,
            format,
            (float)layoutBounds.Width,
            (float)layoutBounds.Height);
        ApplyLetterSpacing(layout, displayText, (float)text.LetterSpacing);
        SceneTextTypePaint.Apply(layout, text.Type, text.Capitalization, prepared.SpacerIndexes, format.FontSize);

        CanvasLineMetrics[] lineMetrics = layout.LineMetrics;
        if (lineMetrics.Length == 0)
            return Array.Empty<TextBaselineSegment>();

        float lineTop;
        if (capHeight)
        {
            lineTop = ResolveCapTrimY(text, format, layout, layoutBounds, placedAlignment);
        }
        else
        {
            float totalHeight = 0;
            for (int i = 0; i < lineMetrics.Length; i++)
                totalHeight += lineMetrics[i].Height;

            float blockOffsetY = placedAlignment switch
            {
                CanvasVerticalAlignment.Bottom => Math.Max(0f, (float)layoutBounds.Height - totalHeight),
                CanvasVerticalAlignment.Center => Math.Max(0f, (float)layoutBounds.Height - totalHeight) / 2f,
                _ => 0f,
            };
            lineTop = (float)layoutBounds.Y + blockOffsetY;
        }

        var segments = new List<TextBaselineSegment>(lineMetrics.Length);
        int characterIndex = 0;
        for (int i = 0; i < lineMetrics.Length; i++)
        {
            CanvasLineMetrics metrics = lineMetrics[i];
            int glyphCount = Math.Max(0, metrics.CharacterCount - metrics.TrailingWhitespaceCount);
            if (glyphCount > 0
                && TryMeasureGlyphSpan(layout, characterIndex, glyphCount, metrics, layoutBounds, out float x0, out float x1))
            {
                float y = lineTop + metrics.Baseline;
                segments.Add(new TextBaselineSegment(x0, y, x1, y));
            }

            characterIndex += metrics.CharacterCount;
            lineTop += metrics.Height;
        }

        return segments;
    }

    internal static bool TryMeasureGlyphSpan(
        CanvasTextLayout layout,
        int characterIndex,
        int glyphCount,
        CanvasLineMetrics metrics,
        Rect layoutBounds,
        out float x0,
        out float x1)
    {
        x0 = 0;
        x1 = 0;
        try
        {
            CanvasTextLayoutRegion[] regions = layout.GetCharacterRegions(characterIndex, glyphCount);
            if (regions.Length > 0)
            {
                double minX = double.MaxValue;
                double maxX = double.MinValue;
                for (int i = 0; i < regions.Length; i++)
                {
                    Rect bounds = regions[i].LayoutBounds;
                    minX = Math.Min(minX, bounds.X);
                    maxX = Math.Max(maxX, bounds.X + bounds.Width);
                }

                if (maxX - minX >= 0.5)
                {
                    x0 = (float)(layoutBounds.X + minX);
                    x1 = (float)(layoutBounds.X + maxX);
                    return true;
                }
            }
        }
            catch (Exception)
            {
            }

        float lineWidth = Math.Max(
            0f,
            (float)layoutBounds.Width - metrics.LeadingWhitespaceBefore - metrics.LeadingWhitespaceAfter);
        if (lineWidth < 0.5f)
            return false;

        x0 = (float)layoutBounds.X + metrics.LeadingWhitespaceBefore;
        x1 = x0 + lineWidth;
        return true;
    }
}

/// <summary>One unrotated text-box underline in presentation pixels.</summary>
internal readonly record struct TextBaselineSegment(double X1, double Y1, double X2, double Y2);

/// <summary>Unrotated text-block size used to hug a text box (AUTH-086).</summary>
internal readonly record struct TextBlockMetrics(
    double Width,
    double Height,
    double LineHeight,
    double Baseline,
    double FontSize);

/// <summary>Unrotated presentation-space text frame shared by the editor raster and the in-place editor.</summary>
internal readonly record struct EditorTextFrame(
    double ContentX,
    double ContentY,
    double ContentWidth,
    double ContentHeight,
    double FontSize,
    double FirstLineTop,
    double FirstGlyphX,
    double LineHeight,
    double Baseline);
