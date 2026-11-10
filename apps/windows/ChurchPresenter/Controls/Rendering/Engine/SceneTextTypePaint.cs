using System.Globalization;
using System.Numerics;

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Editor;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;

using Windows.Foundation;
using Windows.UI;
using Windows.UI.Text;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Applies compiled type settings to a Win2D text layout (REQ-OBJ-024).
/// </summary>
internal static class SceneTextTypePaint
{
    /// <summary>Fallback auto underline thickness when the face has no underline metric (6.25%).</summary>
    internal const double AutoUnderlineThicknessPercent = 100d / 16d;

    internal readonly record struct FontDecoration(float UnderlineTop, float UnderlineThickness, float StrikeTop, float StrikeThickness, float Descent);

    private static readonly Dictionary<string, FontDecoration> DecorationCache = new(StringComparer.Ordinal);

    internal static FontDecoration DecorationFor(CanvasTextFormat format)
    {
        string key = string.Create(
            CultureInfo.InvariantCulture,
            $"{format.FontFamily}|{format.FontWeight.Weight}|{(int)format.FontStyle}|{format.FontSize:0.###}");
        lock (DecorationCache)
        {
            if (DecorationCache.TryGetValue(key, out FontDecoration cached))
                return cached;
        }

        FontDecoration created = MeasureDecoration(format);
        lock (DecorationCache)
            DecorationCache[key] = created;

        return created;
    }

    private static FontDecoration MeasureDecoration(CanvasTextFormat format)
    {
        float size = Math.Max(1f, format.FontSize);
        float fallbackThickness = Math.Max(1f, size / 16f);
        var fallback = new FontDecoration(size * 0.1f, fallbackThickness, size * 0.28f, fallbackThickness, size * 0.2f);
        try
        {
            using CanvasFontSet matches = CanvasFontSet.GetSystemFontSet().GetMatchingFonts(
                format.FontFamily,
                format.FontWeight,
                FontStretch.Normal,
                format.FontStyle);
            if (matches.Fonts.Count == 0)
                return fallback;

            CanvasFontFace face = matches.Fonts[0];
            float em = UnitsPerEm(face);
            float underlineTop = BelowBaseline(face.UnderlinePosition, em, size, fallback.UnderlineTop);
            float underlineThickness = PositiveDesign(face.UnderlineThickness, em, size, fallbackThickness);
            float strikeTop = AboveBaseline(face.StrikethroughPosition, em, size, fallback.StrikeTop);
            float strikeThickness = PositiveDesign(face.StrikethroughThickness, em, size, fallbackThickness);
            float descent = PositiveDesign(Math.Abs(face.Descent), em, size, fallback.Descent);
            return new FontDecoration(underlineTop, underlineThickness, strikeTop, strikeThickness, descent);
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    internal static double UnderlineThicknessPixels(double percent, double fontSize, FontDecoration decoration) =>
        percent > 0 ? fontSize * percent / 100d : decoration.UnderlineThickness;

    internal static double UnderlineTopPixels(double percent, double fontSize, FontDecoration decoration) =>
        Math.Abs(percent) < 0.01 ? decoration.UnderlineTop : fontSize * percent / 100d;

    internal static double AutoOffsetPercent(FontDecoration decoration, double fontSize) =>
        fontSize <= 0 ? 0 : decoration.UnderlineTop / fontSize * 100d;

    internal static double AutoThicknessPercent(FontDecoration decoration, double fontSize) =>
        fontSize <= 0 ? AutoUnderlineThicknessPercent : decoration.UnderlineThickness / fontSize * 100d;

    private static float UnitsPerEm(CanvasFontFace face)
    {
        float probe = Math.Max(Math.Abs(face.Ascent), Math.Abs(face.CapHeight));
        if (probe <= 3f)
            return 1f;

        return probe > 1400f ? 2048f : 1000f;
    }

    private static float BelowBaseline(float designUnits, float em, float fontSize, float fallback)
    {
        if (Math.Abs(designUnits) < 0.01f)
            return fallback;

        float pixels = Math.Abs(designUnits) / em * fontSize;
        return pixels >= 0.5f ? pixels : fallback;
    }

    private static float AboveBaseline(float designUnits, float em, float fontSize, float fallback)
    {
        if (designUnits <= 0.01f)
            return fallback;

        float pixels = designUnits / em * fontSize;
        return pixels >= 0.5f ? pixels : fallback;
    }

    private static float PositiveDesign(float designUnits, float em, float fontSize, float fallback)
    {
        if (designUnits <= 0.01f)
            return fallback;

        float pixels = designUnits / em * fontSize;
        return pixels >= 0.5f ? pixels : fallback;
    }

    internal static TextTypeFormatting.PreparedText Prepare(
        SlideSceneNode node,
        string content,
        CanvasTextFormat format,
        ref Rect layoutBounds,
        ICanvasResourceCreator creator,
        bool wrap)
    {
        SceneTextTypeSettings type = TypeOf(node);
        AdjustBounds(node, format, ref layoutBounds);
        if (type.ParagraphIndent > 0)
            format.IncrementalTabStop = (float)type.ParagraphIndent;
        else if (type.HangingLists)
            format.IncrementalTabStop = format.FontSize;

        string capitalized = TextCapitalizationExtensions.Apply(
            content ?? string.Empty,
            TextCapitalizationExtensions.Parse(CapitalizationOf(node)));
        Func<string, double>? measure = null;
        if (wrap && type.WrapStyle is "balance" or "pretty")
        {
            CanvasTextFormat captured = format;
            measure = sample =>
            {
                if (string.IsNullOrEmpty(sample))
                    return 0;

                using var probe = new CanvasTextLayout(creator, sample, captured, 1_000_000f, 1_000_000f);
                return probe.LayoutBounds.Width;
            };
        }

        return TextTypeFormatting.Prepare(
            capitalized,
            type,
            wrap ? layoutBounds.Width : 1_000_000d,
            measure);
    }

    internal static void Apply(
        CanvasTextLayout layout,
        SceneTextTypeSettings type,
        string capitalization,
        IReadOnlyList<int> spacers,
        float fontSize)
    {
        int length = layout.LineMetrics.Sum(static line => line.CharacterCount);
        if (length <= 0)
            return;

        float spacerSize = (float)Math.Max(1, type.ParagraphSpacing);
        foreach (int index in spacers)
        {
            if (index >= 0 && index < length)
                layout.SetFontSize(index, 1, spacerSize);
        }

        if (type.TruncateText)
        {
            layout.TrimmingGranularity = CanvasTextTrimmingGranularity.Character;
            layout.TrimmingSign = CanvasTrimmingSign.Ellipsis;
        }

        using var typography = new CanvasTypography();
        AddFeature(typography, CanvasTypographyFeatureName.Kerning, type.Kerning);
        AddFeature(typography, CanvasTypographyFeatureName.StandardLigatures, type.Ligatures);
        AddFeature(typography, CanvasTypographyFeatureName.ContextualAlternates, type.ContextualAlternates);
        if (type.DiscretionaryLigatures)
            typography.AddFeature(CanvasTypographyFeatureName.DiscretionaryLigatures, 1);
        if (type.CaseSensitiveForms)
            typography.AddFeature(CanvasTypographyFeatureName.CaseSensitiveForms, 1);
        if (type.CapitalSpacing)
            typography.AddFeature(CanvasTypographyFeatureName.CapitalSpacing, 1);
        if (type.Fractions)
            typography.AddFeature(CanvasTypographyFeatureName.Fractions, 1);
        if (type.SlashedZero)
            typography.AddFeature(CanvasTypographyFeatureName.SlashedZero, 1);
        if (type.Ordinals)
            typography.AddFeature(CanvasTypographyFeatureName.Ordinals, 1);
        if (type.StylisticAlternates)
            typography.AddFeature(CanvasTypographyFeatureName.StylisticAlternates, 1);
        AddTag(typography, type.RequiredContextualAlternates, "rclt");
        AddTag(typography, type.TerminalForms, "fina");
        AddTag(typography, type.InitialForms, "init");
        AddTag(typography, type.IsolatedForms, "isol");
        AddTag(typography, type.MedialForms, "medi");

        switch (type.FigureStyle)
        {
            case "lining":
                typography.AddFeature(CanvasTypographyFeatureName.LiningFigures, 1);
                break;
            case "oldstyle":
                typography.AddFeature(CanvasTypographyFeatureName.OldStyleFigures, 1);
                break;
        }

        switch (type.FigureSpacing)
        {
            case "proportional":
                typography.AddFeature(CanvasTypographyFeatureName.ProportionalFigures, 1);
                break;
            case "tabular":
                typography.AddFeature(CanvasTypographyFeatureName.TabularFigures, 1);
                break;
        }

        switch (type.NumberPosition)
        {
            case "subscript":
                typography.AddFeature(CanvasTypographyFeatureName.Subscript, 1);
                break;
            case "superscript":
                typography.AddFeature(CanvasTypographyFeatureName.Superscript, 1);
                break;
        }

        string caps = TextCapitalizationExtensions.Parse(capitalization);
        if (caps is "smallCaps" or "smallCapsForced")
            typography.AddFeature(CanvasTypographyFeatureName.SmallCapitals, 1);
        if (caps == "smallCapsForced")
            typography.AddFeature(CanvasTypographyFeatureName.SmallCapitalsFromCapitals, 1);

        foreach (int set in ParseSets(type.StylisticSets))
        {
            if (set is >= 1 and <= 20 && Enum.TryParse($"StylisticSet{set}", out CanvasTypographyFeatureName name))
                typography.AddFeature(name, 1);
        }

        layout.SetTypography(0, length, typography);
    }

    internal static void DrawDecorations(
        CanvasDrawingSession session,
        CanvasTextLayout layout,
        Rect layoutBounds,
        SceneTextTypeSettings type,
        Color fallback,
        CanvasTextFormat format,
        ISceneImageSource? images = null,
        bool textFillPaints = true,
        SceneFill? textFill = null,
        IReadOnlyList<SceneStroke>? strokes = null,
        Rect strokeBounds = default)
    {
        if (!type.Underline && !type.Strikethrough)
            return;

        FontDecoration decoration = DecorationFor(format);
        float fontSize = format.FontSize;
        if (type.Strikethrough && textFillPaints)
            DrawStrikethrough(
                session,
                layout,
                layoutBounds,
                TextFillColor(fallback, textFill),
                decoration,
                textFill,
                images,
                strokes,
                strokeBounds);

        bool ownUnderline = type.UnderlineFill != null || !string.IsNullOrWhiteSpace(type.UnderlineColor);
        if (!type.Underline || (!ownUnderline && !textFillPaints))
            return;

        Color color = ownUnderline
            ? string.IsNullOrWhiteSpace(type.UnderlineColor)
                ? fallback
                : SceneColor.Parse(type.UnderlineColor, fallback)
            : TextFillColor(fallback, textFill);
        float thickness = (float)UnderlineThicknessPixels(type.UnderlineThickness, fontSize, decoration);
        float offset = (float)UnderlineTopPixels(type.UnderlineOffset, fontSize, decoration);
        bool wavy = string.Equals(type.UnderlineStyle, "wavy", StringComparison.OrdinalIgnoreCase);
        bool dotted = string.Equals(type.UnderlineStyle, "dotted", StringComparison.OrdinalIgnoreCase);
        SceneFill? fill = ownUnderline
            ? type.UnderlineFill
            : textFill is { Kind: not ObjectFillKind.Solid } ? textFill : null;

        using CanvasGeometry? glyphs = type.UnderlineSkipInk ? PlacedGlyphs(layout, layoutBounds) : null;
        float gap = Math.Max(1f, fontSize * 0.06f);
        float y = (float)layoutBounds.Y;
        int characterIndex = 0;
        foreach (CanvasLineMetrics line in layout.LineMetrics)
        {
            int glyphCount = Math.Max(0, line.CharacterCount - line.TrailingWhitespaceCount);
            if (glyphCount > 0
                && SceneTextPaint.TryMeasureGlyphSpan(layout, characterIndex, glyphCount, line, layoutBounds, out float x0, out float x1))
            {
                float baseline = y + line.Baseline + offset;
                float width = Math.Max(1f, x1 - x0);
                IReadOnlyList<SkipSpan> skips = glyphs is null
                    ? []
                    : ScanCrossings(glyphs, baseline, thickness, gap, x0, x1);
                DrawUnderlineLine(
                    session,
                    x0,
                    baseline,
                    width,
                    thickness,
                    color,
                    wavy,
                    dotted,
                    fill,
                    images,
                    skips,
                    strokes,
                    strokeBounds);
            }

            characterIndex += line.CharacterCount;
            y += line.Height;
        }
    }

    internal readonly record struct SkipSpan(float Start, float End);

    internal static IReadOnlyList<SkipSpan> SkipCrossings(
        CanvasTextLayout layout,
        float top,
        float thickness,
        float gap,
        float x0,
        float x1)
    {
        try
        {
            using CanvasGeometry geometry = CanvasGeometry.CreateText(layout);
            return ScanCrossings(geometry, top, thickness, gap, x0, x1);
        }
        catch (Exception)
        {
            return [];
        }
    }

    private static CanvasGeometry? PlacedGlyphs(CanvasTextLayout layout, Rect layoutBounds)
    {
        try
        {
            using CanvasGeometry textGeometry = CanvasGeometry.CreateText(layout);
            return textGeometry.Transform(Matrix3x2.CreateTranslation((float)layoutBounds.X, (float)layoutBounds.Y));
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static List<SkipSpan> ScanCrossings(
        CanvasGeometry glyphs,
        float top,
        float thickness,
        float gap,
        float x0,
        float x1)
    {
        float upper = top + (thickness * 0.25f);
        float lower = top + (thickness * 0.75f);
        float step = 1f;
        var raw = new List<SkipSpan>();
        bool inside = false;
        float runStart = x0;
        for (float x = x0; x <= x1; x += step)
        {
            var point = new Vector2(x, upper);
            bool hit = glyphs.FillContainsPoint(point) || glyphs.FillContainsPoint(new Vector2(x, lower));
            if (hit && !inside)
            {
                inside = true;
                runStart = x;
            }
            else if (!hit && inside)
            {
                inside = false;
                raw.Add(new SkipSpan(Math.Max(x0, runStart - gap), Math.Min(x1, x + gap)));
            }
        }

        if (inside)
            raw.Add(new SkipSpan(Math.Max(x0, runStart - gap), x1));

        return MergeSpans(raw);
    }

    private static List<SkipSpan> MergeSpans(List<SkipSpan> raw)
    {
        if (raw.Count == 0)
            return raw;

        raw.Sort(static (left, right) => left.Start.CompareTo(right.Start));
        var merged = new List<SkipSpan> { raw[0] };
        for (int i = 1; i < raw.Count; i++)
        {
            SkipSpan last = merged[^1];
            SkipSpan next = raw[i];
            if (next.Start <= last.End + 0.5f)
                merged[^1] = new SkipSpan(last.Start, Math.Max(last.End, next.End));
            else
                merged.Add(next);
        }

        return merged;
    }

    private static List<SkipSpan> KeptSegments(float x0, float x1, IReadOnlyList<SkipSpan> skips)
    {
        var kept = new List<SkipSpan>();
        float cursor = x0;
        foreach (SkipSpan skip in skips)
        {
            float start = Math.Max(x0, skip.Start);
            float end = Math.Min(x1, skip.End);
            if (end <= start)
                continue;

            if (start > cursor + 0.5f)
                kept.Add(new SkipSpan(cursor, start));

            cursor = Math.Max(cursor, end);
        }

        if (x1 > cursor + 0.5f)
            kept.Add(new SkipSpan(cursor, x1));

        return kept;
    }

    private static void DrawUnderlineLine(
        CanvasDrawingSession session,
        float x,
        float y,
        float width,
        float thickness,
        Color color,
        bool wavy,
        bool dotted,
        SceneFill? fill,
        ISceneImageSource? images,
        IReadOnlyList<SkipSpan> skips,
        IReadOnlyList<SceneStroke>? strokes,
        Rect strokeBounds)
    {
        List<SkipSpan> kept = KeptSegments(x, x + width, skips);
        if (kept.Count == 0)
            return;

        if (wavy)
        {
            foreach (SkipSpan piece in kept)
                DrawWavy(session, piece.Start, y, piece.End - piece.Start, thickness, color, x, strokes, strokeBounds);
            return;
        }

        if (dotted)
        {
            foreach (SkipSpan piece in kept)
                DrawDotted(session, piece.Start, y, piece.End - piece.Start, thickness, color, strokes, strokeBounds);
            return;
        }

        using CanvasGeometry bars = CreateBarGeometry(session, kept, y, thickness);
        Rect barBounds = new(x, y, width, thickness);
        if (fill is { Kind: not ObjectFillKind.Solid })
            PaintBar(session, bars, barBounds, color, fill, images);
        else
            session.FillGeometry(bars, color);

        StrokeDecoration(session, bars, strokes, strokeBounds.Width > 0 ? strokeBounds : barBounds);
    }

    private static Color TextFillColor(Color fallback, SceneFill? textFill) =>
        textFill is null
            ? fallback
            : SceneColor.WithOpacity(SceneColor.Parse(textFill.Color, fallback), textFill.Opacity);

    private static void DrawStrikethrough(
        CanvasDrawingSession session,
        CanvasTextLayout layout,
        Rect layoutBounds,
        Color color,
        FontDecoration decoration,
        SceneFill? textFill,
        ISceneImageSource? images,
        IReadOnlyList<SceneStroke>? strokes,
        Rect strokeBounds)
    {
        float y = (float)layoutBounds.Y;
        int characterIndex = 0;
        foreach (CanvasLineMetrics line in layout.LineMetrics)
        {
            int glyphCount = Math.Max(0, line.CharacterCount - line.TrailingWhitespaceCount);
            if (glyphCount > 0
                && SceneTextPaint.TryMeasureGlyphSpan(layout, characterIndex, glyphCount, line, layoutBounds, out float x0, out float x1))
            {
                float top = y + line.Baseline - decoration.StrikeTop;
                float width = Math.Max(1f, x1 - x0);
                var bar = new Rect(x0, top, width, decoration.StrikeThickness);
                using CanvasGeometry geometry = CanvasGeometry.CreateRectangle(
                    session,
                    x0,
                    top,
                    width,
                    decoration.StrikeThickness);
                if (textFill is { Kind: not ObjectFillKind.Solid })
                    PaintBar(session, geometry, bar, color, textFill, images);
                else
                    session.FillGeometry(geometry, color);

                StrokeDecoration(session, geometry, strokes, strokeBounds.Width > 0 ? strokeBounds : bar);
            }

            characterIndex += line.CharacterCount;
            y += line.Height;
        }
    }

    internal static SceneTextTypeSettings TypeOf(SlideSceneNode node) => node switch
    {
        TextSceneNode text => text.Type,
        DynamicTextSceneNode dynamic => dynamic.Type,
        _ => new SceneTextTypeSettings(),
    };

    internal static string CapitalizationOf(SlideSceneNode node) => node switch
    {
        TextSceneNode text => text.Capitalization,
        DynamicTextSceneNode dynamic => dynamic.Capitalization,
        _ => "none",
    };

    private static void AdjustBounds(SlideSceneNode node, CanvasTextFormat format, ref Rect layoutBounds)
    {
        SceneTextTypeSettings type = TypeOf(node);
        if (type.TruncateText && type.MaxLines > 0)
        {
            float multiple = format.LineSpacing > 0 ? format.LineSpacing : 1.2f;
            double capped = Math.Max(format.FontSize, format.FontSize * multiple * type.MaxLines);
            if (capped < layoutBounds.Height)
                layoutBounds = new Rect(layoutBounds.X, layoutBounds.Y, layoutBounds.Width, capped);
        }
    }

    internal static bool TryMeasureCapTrim(
        CanvasTextLayout layout,
        CanvasTextFormat format,
        out VerticalTrimPolicy.Edges edges)
    {
        edges = default;
        CanvasLineMetrics[] lines = layout.LineMetrics;
        if (lines.Length == 0 || !TryFontEdges(format, out float cap, out _))
            return false;

        float y = 0;
        float lastBaseline = lines[0].Baseline;
        for (int i = 0; i < lines.Length; i++)
        {
            if (i == lines.Length - 1)
                lastBaseline = y + lines[i].Baseline;

            y += lines[i].Height;
        }

        edges = VerticalTrimPolicy.CapHeight(lines[0].Baseline, cap, lastBaseline, y);
        return true;
    }

    internal static bool IsCapHeight(SlideSceneNode node) =>
        string.Equals(TypeOf(node).VerticalTrim, "capHeight", StringComparison.OrdinalIgnoreCase);

    private static bool TryFontEdges(CanvasTextFormat format, out float cap, out float descent)
    {
        cap = 0;
        descent = 0;
        try
        {
            using CanvasFontSet matches = CanvasFontSet.GetSystemFontSet().GetMatchingFonts(
                format.FontFamily,
                format.FontWeight,
                FontStretch.Normal,
                format.FontStyle);
            if (matches.Fonts.Count == 0)
                return false;

            CanvasFontFace face = matches.Fonts[0];
            cap = ToEm(face.CapHeight) * format.FontSize;
            descent = ToEm(face.Descent) * format.FontSize;
            return cap > 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static float ToEm(float value)
    {
        if (value <= 0)
            return 0;

        return value > 3f ? value / 2048f : value;
    }

    private static void AddFeature(CanvasTypography typography, CanvasTypographyFeatureName name, bool enabled) =>
        typography.AddFeature(name, enabled ? 1u : 0u);

    private static void AddTag(CanvasTypography typography, bool enabled, string tag)
    {
        if (!enabled || tag.Length != 4)
            return;

        uint value = tag[0] | ((uint)tag[1] << 8) | ((uint)tag[2] << 16) | ((uint)tag[3] << 24);
        typography.AddFeature((CanvasTypographyFeatureName)value, 1);
    }

    private static IEnumerable<int> ParseSets(string sets)
    {
        if (string.IsNullOrWhiteSpace(sets))
            yield break;

        foreach (string part in sets.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (int.TryParse(part, out int set))
                yield return set;
        }
    }

    private static void DrawDotted(
        CanvasDrawingSession session,
        float x,
        float y,
        float width,
        float thickness,
        Color color,
        IReadOnlyList<SceneStroke>? strokes,
        Rect strokeBounds)
    {
        if (!HasEnabledStroke(strokes))
        {
            using var dash = new CanvasStrokeStyle { DashStyle = CanvasDashStyle.Dot };
            session.DrawLine(x, y + (thickness / 2f), x + width, y + (thickness / 2f), color, thickness, dash);
            return;
        }

        using CanvasGeometry line = CreateOpenLine(session, x, y + (thickness / 2f), x + width, y + (thickness / 2f));
        using var dashStyle = new CanvasStrokeStyle { DashStyle = CanvasDashStyle.Dot };
        using CanvasGeometry dots = line.Stroke(Math.Max(0.5f, thickness), dashStyle);
        session.FillGeometry(dots, color);
        StrokeDecoration(session, dots, strokes, strokeBounds);
    }

    private static CanvasGeometry CreateBarGeometry(
        CanvasDrawingSession session,
        List<SkipSpan> kept,
        float y,
        float thickness)
    {
        CanvasGeometry? combined = null;
        foreach (SkipSpan piece in kept)
        {
            CanvasGeometry rect = CanvasGeometry.CreateRectangle(
                session,
                piece.Start,
                y,
                Math.Max(0.5f, piece.End - piece.Start),
                thickness);
            if (combined is null)
            {
                combined = rect;
                continue;
            }

            CanvasGeometry merged = combined.CombineWith(rect, Matrix3x2.Identity, CanvasGeometryCombine.Union);
            combined.Dispose();
            rect.Dispose();
            combined = merged;
        }

        return combined ?? CanvasGeometry.CreateRectangle(session, 0, y, 0.5f, thickness);
    }

    private static CanvasGeometry CreateOpenLine(CanvasDrawingSession session, float x0, float y0, float x1, float y1)
    {
        using var path = new CanvasPathBuilder(session);
        path.BeginFigure(x0, y0);
        path.AddLine(x1, y1);
        path.EndFigure(CanvasFigureLoop.Open);
        return CanvasGeometry.CreatePath(path);
    }

    private static bool HasEnabledStroke(IReadOnlyList<SceneStroke>? strokes) =>
        strokes is { Count: > 0 } && strokes.Any(static stroke => stroke.Enabled);

    private static void StrokeDecoration(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        IReadOnlyList<SceneStroke>? strokes,
        Rect strokeBounds)
    {
        if (!HasEnabledStroke(strokes) || strokes is null)
            return;

        SceneStrokeDrawing.DrawStrokes(session, geometry, strokes, strokeBounds);
    }

    private static void PaintBar(
        CanvasDrawingSession session,
        CanvasGeometry geometry,
        Rect bounds,
        Color color,
        SceneFill? fill,
        ISceneImageSource? images)
    {
        if (fill is { Kind: not ObjectFillKind.Solid })
        {
            SceneObjectPaint.FillGeometry(session, geometry, bounds, fill, images);
            return;
        }

        session.FillGeometry(geometry, color);
    }

    private static void DrawWavy(
        CanvasDrawingSession session,
        float x,
        float y,
        float width,
        float thickness,
        Color color,
        float phaseOrigin,
        IReadOnlyList<SceneStroke>? strokes,
        Rect strokeBounds)
    {
        const float step = 4f;
        using var path = new CanvasPathBuilder(session);
        path.BeginFigure(x, y + WaveAt(x - phaseOrigin, thickness));
        float end = x + width;
        float first = phaseOrigin + (MathF.Ceiling((x - phaseOrigin) / step) * step);
        if (first <= x)
            first += step;

        for (float cursor = first; cursor <= end; cursor += step)
            path.AddLine(cursor, y + WaveAt(cursor - phaseOrigin, thickness));

        if (Math.Abs(end - (first - step)) > 0.5f)
            path.AddLine(end, y + WaveAt(end - phaseOrigin, thickness));

        path.EndFigure(CanvasFigureLoop.Open);
        using CanvasGeometry geometry = CanvasGeometry.CreatePath(path);
        if (!HasEnabledStroke(strokes))
        {
            session.DrawGeometry(geometry, color, thickness);
            return;
        }

        using CanvasGeometry ribbon = geometry.Stroke(Math.Max(0.5f, thickness));
        session.FillGeometry(ribbon, color);
        StrokeDecoration(session, ribbon, strokes, strokeBounds);
    }

    private static float WaveAt(float along, float thickness)
    {
        const float step = 4f;
        int index = (int)Math.Round(along / step);
        if (index <= 0)
            return 0;

        return index % 2 == 0 ? thickness : -thickness;
    }
}
