#nullable enable

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls.Rendering.Engine;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Editor;

using Microsoft.Graphics.Canvas;

using Windows.Foundation;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Host-only text hover metrics. Uses the same Win2D layout as scene text paint so underlines
/// sit on laid-out baselines inside the text box (REQ-SEL-034).
/// </summary>
internal static class EditorTextHoverMetrics
{
    private static string? _cacheKey;
    private static IReadOnlyList<EditorHoverUnderline> _cache = [];

    public static IReadOnlyList<EditorHoverUnderline> MeasureUnrotatedBaselines(TextLayer layer)
    {
        ArgumentNullException.ThrowIfNull(layer);

        string key = BuildCacheKey(layer);
        if (string.Equals(_cacheKey, key, StringComparison.Ordinal) && _cache.Count > 0)
            return _cache;

        TextStyleModel style = layer.Style ?? new TextStyleModel();
        string capitalization = TextCapitalizationExtensions.Parse(style.Capitalization);
        var node = new TextSceneNode
        {
            Text = TextCapitalizationExtensions.Apply(layer.Content ?? string.Empty, capitalization),
            FontFamily = string.IsNullOrWhiteSpace(style.Font.Family) ? "Segoe UI" : style.Font.Family,
            FontSize = style.Font.Size,
            FontWeight = style.Font.Weight,
            IsItalic = style.Font.Italic,
            Alignment = style.Alignment,
            VerticalAlignment = style.VerticalAlignment,
            LineHeight = style.Font.LineHeight,
            LetterSpacing = style.Font.LetterSpacing,
            Padding = layer.Padding ?? 0,
            ScaleBehavior = TextScaleBehaviorExtensions.Parse(layer.TextFit),
            Capitalization = capitalization,
            Type = SceneTextTypeSettings.From(style),
        };

        var bounds = new Rect(
            layer.Transform.X,
            layer.Transform.Y,
            Math.Max(1, layer.Transform.Width),
            Math.Max(1, layer.Transform.Height));

        IReadOnlyList<TextBaselineSegment> segments;
        try
        {
            segments = SceneTextPaint.MeasureBaselineUnderlines(
                CanvasDevice.GetSharedDevice(),
                node,
                bounds);
        }
        catch (Exception)
        {
            double pad = Math.Max(0, layer.Padding ?? 0);
            double y = layer.Transform.Y + pad + Math.Max(1, style.Font.Size) * 0.8;
            var fallback = new EditorHoverUnderline[]
            {
                new((layer.Transform.X + pad, y), (layer.Transform.X + Math.Max(1, layer.Transform.Width) - pad, y)),
            };
            _cacheKey = key;
            _cache = fallback;
            return fallback;
        }

        var mapped = new EditorHoverUnderline[segments.Count];
        for (int i = 0; i < segments.Count; i++)
        {
            TextBaselineSegment segment = segments[i];
            mapped[i] = new EditorHoverUnderline((segment.X1, segment.Y1), (segment.X2, segment.Y2));
        }

        _cacheKey = key;
        _cache = mapped;
        return mapped;
    }

    private static string BuildCacheKey(TextLayer layer)
    {
        TextStyleModel style = layer.Style ?? new TextStyleModel();
        return string.Join(
            '|',
            layer.Id,
            layer.Content,
            layer.Padding,
            layer.TextFit,
            style.Font.Family,
            style.Font.Size.ToString("G17"),
            style.Font.Weight,
            style.Font.Italic,
            style.Font.LineHeight,
            style.Font.LetterSpacing.ToString("G17"),
            style.Alignment,
            style.VerticalAlignment,
            style.Capitalization,
            SceneTextTypeSettings.From(style).CacheKey(),
            layer.Transform.X.ToString("G17"),
            layer.Transform.Y.ToString("G17"),
            layer.Transform.Width.ToString("G17"),
            layer.Transform.Height.ToString("G17"));
    }
}
