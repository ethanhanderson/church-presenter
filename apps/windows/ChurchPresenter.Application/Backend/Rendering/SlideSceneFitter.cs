namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Scales compiled slide scenes from presentation coordinates into a target output surface so
/// typography and vector geometry rasterize at the destination pixel density instead of being
/// bitmap-stretched after the fact.
/// </summary>
public static class SlideSceneFitter
{
    /// <summary>
    /// Uniformly scales a scene to fit inside <paramref name="surfaceSize"/> while preserving aspect
    /// ratio. Content is centered with letterboxing handled at draw time via <see cref="UniformFitMetrics"/>.
    /// Requires: <paramref name="surfaceSize"/> width and height &gt; 0.
    /// Ensures: scale = min(surface / scene) on each axis, applied once at the scene root; group children are scaled once, not twice (I38).
    /// Ensures: returned <c>RenderSize</c> = the uniform content size (<see cref="ResolveUniformContentSize"/>); metrics carry the surface size and centered offsets.
    /// Ensures: document-unit lengths scale (box, font size, padding, letter spacing, corner radii, stroke width); unitless <c>LineHeight</c> never scales (AC-RND-029).
    /// Ensures: a scene already at the surface size is returned unchanged; a scene with no size gets the surface size and identity metrics.
    /// Gap: C207 (text-node object strokes, text outline, shadows, feather, and effect radii do not scale).
    /// </summary>
    public static (SlideScene Scene, UniformFitMetrics Metrics) Uniform(SlideScene scene, PixelSize surfaceSize)
    {
        ArgumentNullException.ThrowIfNull(scene);

        if (scene.RenderSize.Width <= 0 || scene.RenderSize.Height <= 0)
            return (scene with { RenderSize = surfaceSize }, UniformFitMetrics.Identity(surfaceSize));

        if (scene.RenderSize.Width == surfaceSize.Width && scene.RenderSize.Height == surfaceSize.Height)
            return (scene, UniformFitMetrics.Identity(surfaceSize));

        double scaleX = surfaceSize.Width / (double)scene.RenderSize.Width;
        double scaleY = surfaceSize.Height / (double)scene.RenderSize.Height;
        double scale = Math.Min(scaleX, scaleY);

        int contentWidth = Math.Max(1, (int)Math.Round(scene.RenderSize.Width * scale));
        int contentHeight = Math.Max(1, (int)Math.Round(scene.RenderSize.Height * scale));
        double offsetX = (surfaceSize.Width - contentWidth) / 2.0;
        double offsetY = (surfaceSize.Height - contentHeight) / 2.0;

        SlideScene scaled = scene with
        {
            RenderSize = new PixelSize(contentWidth, contentHeight),
            Nodes = scene.Nodes.Select(ScaleNode).ToArray(),
        };

        var metrics = new UniformFitMetrics(surfaceSize, new PixelSize(contentWidth, contentHeight), offsetX, offsetY);
        return (scaled, metrics);

        // lineHeight is a unitless multiple (REQ-OBJ-024). Scaling it with the box
        // collapses thumbnail lines onto one row (AC-RND-029).
        SlideSceneNode ScaleNode(SlideSceneNode node) =>
            node switch
            {
                TextSceneNode text => text with
                {
                    Transform = ScaleTransform(text.Transform),
                    FontSize = text.FontSize * scale,
                    Padding = text.Padding * scale,
                    LetterSpacing = text.LetterSpacing * scale,
                    Type = text.Type.Scaled(scale),
                },
                DynamicTextSceneNode dynamic => dynamic with
                {
                    Transform = ScaleTransform(dynamic.Transform),
                    FontSize = dynamic.FontSize * scale,
                    Padding = dynamic.Padding * scale,
                    LetterSpacing = dynamic.LetterSpacing * scale,
                    Type = dynamic.Type.Scaled(scale),
                },
                ShapeSceneNode shape => shape with
                {
                    Transform = ScaleTransform(shape.Transform),
                    Roundness = shape.Roundness * scale,
                    Strokes = shape.Strokes
                        .Select(stroke => stroke with { Width = stroke.Width * scale })
                        .ToArray(),
                },
                VectorSceneNode vector => vector with
                {
                    Transform = ScaleTransform(vector.Transform),
                    Strokes = vector.Strokes
                        .Select(stroke => stroke with { Width = stroke.Width * scale })
                        .ToArray(),
                },
                GroupSceneNode group => group with
                {
                    Transform = ScaleTransform(group.Transform),
                    Children = group.Children.Select(ScaleNode).ToArray(),
                },
                _ => node with { Transform = ScaleTransform(node.Transform) },
            };

        SceneNodeTransform ScaleTransform(SceneNodeTransform transform) =>
            transform with
            {
                X = transform.X * scale,
                Y = transform.Y * scale,
                Width = transform.Width * scale,
                Height = transform.Height * scale,
                CornerRadius = transform.CornerRadius * scale,
                CornerRadiusTopLeft = transform.CornerRadiusTopLeft * scale,
                CornerRadiusTopRight = transform.CornerRadiusTopRight * scale,
                CornerRadiusBottomRight = transform.CornerRadiusBottomRight * scale,
                CornerRadiusBottomLeft = transform.CornerRadiusBottomLeft * scale,
            };
    }

    /// <summary>
    /// Uniform-fit content pixel size for <paramref name="sceneNativeSize"/> inside
    /// <paramref name="surfaceSize"/>, preserving aspect ratio.
    /// </summary>
    public static PixelSize ResolveUniformContentSize(PixelSize sceneNativeSize, PixelSize surfaceSize)
    {
        if (sceneNativeSize.Width <= 0 || sceneNativeSize.Height <= 0)
            return surfaceSize;

        if (sceneNativeSize.Width == surfaceSize.Width && sceneNativeSize.Height == surfaceSize.Height)
            return surfaceSize;

        double scale = Math.Min(
            surfaceSize.Width / (double)sceneNativeSize.Width,
            surfaceSize.Height / (double)sceneNativeSize.Height);

        return new PixelSize(
            Math.Max(1, (int)Math.Round(sceneNativeSize.Width * scale)),
            Math.Max(1, (int)Math.Round(sceneNativeSize.Height * scale)));
    }

    /// <summary>
    /// Scale and letterbox offsets that map <paramref name="sceneNativeSize"/> into
    /// <paramref name="surfaceSize"/> while preserving aspect ratio.
    /// </summary>
    public static (double Scale, double OffsetX, double OffsetY) ResolvePresentationFitTransform(
        PixelSize sceneNativeSize,
        PixelSize surfaceSize)
    {
        if (sceneNativeSize.Width <= 0 || sceneNativeSize.Height <= 0)
            return (1, 0, 0);

        PixelSize content = ResolveUniformContentSize(sceneNativeSize, surfaceSize);
        double scale = content.Width / (double)sceneNativeSize.Width;
        double offsetX = (surfaceSize.Width - content.Width) / 2.0;
        double offsetY = (surfaceSize.Height - content.Height) / 2.0;
        return (scale, offsetX, offsetY);
    }
}

/// <summary>Letterbox placement for a scene scaled with <see cref="SlideSceneFitter"/>.</summary>
public sealed record UniformFitMetrics(
    PixelSize SurfaceSize,
    PixelSize ContentSize,
    double OffsetX,
    double OffsetY)
{
    /// <summary>Creates a 1:1 fit when the scene already matches the surface.</summary>
    public static UniformFitMetrics Identity(PixelSize surfaceSize) =>
        new(surfaceSize, surfaceSize, 0, 0);

    /// <summary>True when content fills the surface without letterboxing.</summary>
    public bool IsFullBleed =>
        ContentSize.Width == SurfaceSize.Width && ContentSize.Height == SurfaceSize.Height;
}
