#nullable enable

using ChurchPresenter.Backend.Rendering;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Caches <see cref="CanvasTextLayout"/> instances keyed by text content, format, layout box,
/// and session DPI (REQ-RND-030, REQ-RND-038). Cleared on device-lost recovery.
/// </summary>
public sealed class SceneTextLayoutCache : IDisposable
{
    private readonly Dictionary<LayoutCacheKey, CanvasTextLayout> _layouts = new();
    private readonly Dictionary<CanvasTextLayout, CanvasGeometry> _glyphOutlines = new();
    private bool _disposed;

    /// <summary>
    /// Gets or creates a text layout for the given text paint descriptor.
    /// Ensures: unchanged text, format, box, and DPI return the same layout instance; no layout is rebuilt per draw call (REQ-RND-030).
    /// </summary>
    public CanvasTextLayout GetOrCreate(CanvasTextLayoutSource source)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        LayoutCacheKey key = LayoutCacheKey.From(source);
        if (_layouts.TryGetValue(key, out CanvasTextLayout? existing))
            return existing;

        var layout = new CanvasTextLayout(
            source.ResourceCreator,
            source.Text,
            source.Format,
            source.LayoutWidth,
            source.LayoutHeight);
        SceneTextPaint.ApplyLetterSpacing(layout, source.Text, source.LetterSpacing);
        SceneTextTypePaint.Apply(
            layout,
            source.Type ?? new SceneTextTypeSettings(),
            source.Capitalization ?? "none",
            source.Spacers ?? Array.Empty<int>(),
            source.Format.FontSize);

        _layouts[key] = layout;
        return layout;
    }

    /// <summary>
    /// Glyph outlines for <paramref name="layout"/>, reused while that layout stays cached.
    /// Stroke width and color are applied at draw time, so a weight scrub does not rebuild the outlines.
    /// </summary>
    public CanvasGeometry GetGlyphOutline(CanvasTextLayout layout)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_glyphOutlines.TryGetValue(layout, out CanvasGeometry? existing))
            return existing;

        CanvasGeometry geometry = CanvasGeometry.CreateText(layout);
        _glyphOutlines[layout] = geometry;
        return geometry;
    }

    /// <summary>Clears cached layouts after GPU device replacement.</summary>
    public void Clear()
    {
        foreach (CanvasGeometry geometry in _glyphOutlines.Values)
            geometry.Dispose();
        _glyphOutlines.Clear();
        foreach (CanvasTextLayout layout in _layouts.Values)
            layout.Dispose();
        _layouts.Clear();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Clear();
    }

    /// <summary>Inputs required to build or cache a <see cref="CanvasTextLayout"/>.</summary>
    public readonly record struct CanvasTextLayoutSource
    {
        public required ICanvasResourceCreator ResourceCreator { get; init; }

        public required string Text { get; init; }

        public required CanvasTextFormat Format { get; init; }

        public required float LayoutWidth { get; init; }

        public required float LayoutHeight { get; init; }

        public float LetterSpacing { get; init; }

        public TextScaleBehavior ScaleBehavior { get; init; }

        public float Dpi { get; init; }

        public SceneTextTypeSettings? Type { get; init; }

        public string? Capitalization { get; init; }

        public IReadOnlyList<int>? Spacers { get; init; }

        public string? ExtraKey { get; init; }
    }

    private readonly record struct LayoutCacheKey(
        string Text,
        string FontFamily,
        float FontSize,
        int FontWeight,
        bool IsItalic,
        string HorizontalAlignment,
        string VerticalAlignment,
        float LineSpacing,
        float LetterSpacing,
        float LayoutWidth,
        float LayoutHeight,
        TextScaleBehavior ScaleBehavior,
        int DpiHundredths,
        string ExtraKey)
    {
        public static LayoutCacheKey From(CanvasTextLayoutSource source) =>
            new(
                source.Text,
                source.Format.FontFamily,
                source.Format.FontSize,
                source.Format.FontWeight.Weight,
                source.Format.FontStyle == Windows.UI.Text.FontStyle.Italic,
                source.Format.HorizontalAlignment.ToString(),
                source.Format.VerticalAlignment.ToString(),
                source.Format.LineSpacing,
                source.LetterSpacing,
                source.LayoutWidth,
                source.LayoutHeight,
                source.ScaleBehavior,
                (int)Math.Round(source.Dpi * 100),
                source.ExtraKey ?? "");
    }
}
