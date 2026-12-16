using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

using ChurchPresenter.Services.Editor;


namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Compiles typed presentation slides into host-neutral scene snapshots.
/// The one scene compiler for every intent (editor, thumbnail, preview, audience, stage, export).
/// The intent changes the profile and the omission rules, not the compiler. See I30.
/// </summary>
public interface ISlideSceneCompiler
{
    /// <summary>
    /// Compiles the supplied request into an immutable slide scene.
    /// Requires: <c>request</c> non-null. A null <c>request.Slide</c> gives <see cref="SlideScene.Empty"/> and one error, not a throw.
    /// Ensures: the scene is at document slide size; intent, zoom, and DPI never change node coordinates (I39). Fitting is the caller's job (<see cref="SlideSceneFitter"/>).
    /// Ensures: theme layers compile first (back), then slide layers; <c>ZOrder</c> is the compiled order, 0 = back.
    /// Ensures: every stored fill, stroke, effect, shadow, feather, blend, text outline, text shadow, and scale behavior is on the node (REQ-RND-029).
    /// Ensures: <c>editorHidden</c> never omits a node; <c>outputVisibility</c> and off-artboard bounds omit only for AudienceOutput, StagePreview, Export (I43).
    /// Ensures: a <see cref="DynamicTextSceneNode"/> only for a runtime text binding, never for theme-resolved text (REQ-OBJ-002).
    /// Ensures: missing media gives a placeholder node and <c>SceneDependency.IsResolved == false</c> (REQ-OBJ-062). Gap: C228 (fonts, devices).
    /// Ensures: a group compiles its <c>childIds</c> in order into one <see cref="GroupSceneNode"/>; a layer listed as a child compiles once, inside the group (REQ-OBJ-032). Gap: C234.
    /// Ensures: unchanged inputs give the same <c>Version</c>.
    /// Ensures: terminates on any input; an objectRef cycle adds one warning and falls back to solid (SEC-OBJ-001, I42). Gap: C200.
    /// Ensures: an unknown blend mode paints Normal and an unknown shape type paints a rectangle, each with one warning (REQ-OBJ-016, REQ-OBJ-030). Gap: C201, C202.
    /// </summary>
    SceneCompileResult Compile(SceneCompileRequest request);
}

/// <summary>
/// Default host-neutral compiler for typed presentation slides.
/// </summary>
public sealed partial class SlideSceneCompiler : ISlideSceneCompiler
{
    /// <inheritdoc />
    public SceneCompileResult Compile(SceneCompileRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        Stopwatch stopwatch = Stopwatch.StartNew();
        List<string> warnings = [];
        List<string> errors = [];
        List<SceneDependency> dependencies = [];
        AddPresentationDependency(request, dependencies);

        if (request.Slide == null)
        {
            errors.Add("No slide was supplied for scene compilation.");
            stopwatch.Stop();
            SceneCompileDiagnostics diagnostics = CreateDiagnostics(stopwatch.Elapsed, 0, 0, dependencies, warnings, errors);
            return new SceneCompileResult
            {
                Scene = SlideScene.Empty with { Diagnostics = diagnostics },
                Diagnostics = diagnostics,
            };
        }

        SlideSizeDto size = PresentationModelUtilities.GetBaseSlideSize(
            request.Project?.Manifest.AspectRatio,
            request.Project?.Manifest.SlideSize);
        PixelSize renderSize = new(size.Width, size.Height);
        SceneBackground background = CompileBackground(ResolveSceneBackground(request), dependencies);
        IReadOnlySet<string>? buildVisibleIds = ResolveBuildVisibleLayerIds(request.Slide, request.BuildIndex);
        List<SlideLayer> sourceLayers = CollectSourceLayers(request);
        List<SlideSceneNode> nodes = [];

        foreach (CompiledLayerSource layerSource in EnumerateLayers(request))
        {
            if (ShouldOmitForDestination(layerSource.Layer, request, renderSize))
                continue;

            SlideSceneNode? node = CompileLayer(
                layerSource.Layer,
                layerSource.SourceReference,
                request,
                sourceLayers,
                nodes.Count,
                buildVisibleIds,
                dependencies,
                warnings);
            if (node != null)
                nodes.Add(node);
        }

        stopwatch.Stop();
        string version = CreateVersion(request, background, nodes);
        SceneCompileDiagnostics sceneDiagnostics = CreateDiagnostics(
            stopwatch.Elapsed,
            nodes.Count,
            nodes.Count(static node => node.IsVisible),
            dependencies,
            warnings,
            errors);

        SlideScene scene = new()
        {
            Id = CreateSceneId(request),
            Version = version,
            PresentationId = request.Project?.Manifest.PresentationId,
            PresentationPath = request.Project?.SourcePath,
            SlideId = request.Slide.Id,
            ArrangementInstanceKey = request.ArrangementInstanceKey,
            RenderSize = renderSize,
            Background = background,
            Nodes = nodes,
            Dependencies = dependencies,
            Diagnostics = sceneDiagnostics,
        };

        return new SceneCompileResult
        {
            Scene = scene,
            Diagnostics = sceneDiagnostics,
        };
    }

    private static List<SlideLayer> CollectSourceLayers(SceneCompileRequest request)
    {
        List<SlideLayer> layers = [];
        if (request.ThemeSlide?.Layers != null)
            layers.AddRange(request.ThemeSlide.Layers);
        if (request.Slide?.Layers != null)
            layers.AddRange(request.Slide.Layers);
        return layers;
    }

    private static IEnumerable<CompiledLayerSource> EnumerateLayers(SceneCompileRequest request)
    {
        if (request.ThemeSlide?.Layers != null)
        {
            foreach (SlideLayer layer in request.ThemeSlide.Layers)
            {
                // Editor paints the slide text layer the operator selects. Other intents keep the theme text node.
                if (request.Intent == RenderIntent.Editor
                    && layer is TextLayer themeText
                    && SlideOwnsThemeText(request.Slide, themeText))
                {
                    continue;
                }

                SlideLayer resolvedLayer = ResolveThemeLayerContent(layer, request.Slide);
                yield return new CompiledLayerSource(resolvedLayer, $"themeLayer:{layer.Id}");
            }
        }

        if (request.Slide?.Layers != null)
        {
            foreach (SlideLayer layer in request.Slide.Layers)
            {
                if (request.Intent != RenderIntent.Editor
                    && request.ThemeSlide != null
                    && layer is TextLayer textLayer
                    && textLayer.TextBinding != null)
                {
                    continue;
                }

                yield return new CompiledLayerSource(layer, $"slideLayer:{layer.Id}");
            }
        }
    }

    /// <summary>
    /// True when a slide text layer resolves the same text block as this theme text layer (REQ-SEL-066).
    /// </summary>
    private static bool SlideOwnsThemeText(PresentationSlide? slide, TextLayer themeText)
    {
        if (slide == null || themeText.TextBinding == null)
            return false;

        foreach (TextLayer slideText in slide.Layers.OfType<TextLayer>())
        {
            if (slideText.TextBinding == null)
                continue;

            if (SameTextBlock(slide, themeText, slideText))
                return true;
        }

        return false;
    }

    private static bool SameTextBlock(PresentationSlide slide, TextLayer themeText, TextLayer slideText)
    {
        ThemeTextBinding? themeBinding = themeText.TextBinding;
        ThemeTextBinding? slideBinding = slideText.TextBinding;
        if (themeBinding == null || slideBinding == null)
            return false;

        if (!string.IsNullOrWhiteSpace(themeBinding.TextBlockId)
            && string.Equals(themeBinding.TextBlockId, slideBinding.TextBlockId, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(themeBinding.Role)
            && string.Equals(
                PresentationModelUtilities.NormalizeRole(themeBinding.Role),
                PresentationModelUtilities.NormalizeRole(slideBinding.Role),
                StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        SlideTextBlock? themeBlock = PresentationModelUtilities.ResolveTextBlock(
            slide,
            themeBinding,
            themeBinding.FallbackIndex ?? 0);
        SlideTextBlock? slideBlock = PresentationModelUtilities.ResolveTextBlock(
            slide,
            slideBinding,
            slideBinding.FallbackIndex ?? 0);
        return themeBlock != null
            && slideBlock != null
            && string.Equals(themeBlock.Id, slideBlock.Id, StringComparison.OrdinalIgnoreCase);
    }

    private static SlideLayer ResolveThemeLayerContent(SlideLayer layer, PresentationSlide? slide)
    {
        if (layer is not TextLayer textLayer || slide == null)
            return layer;

        TextLayer resolvedText = PresentationModelUtilities.DeepClone(textLayer) ?? new TextLayer();
        SlideTextBlock? textBlock = PresentationModelUtilities.ResolveTextBlock(
            slide,
            textLayer.TextBinding,
            textLayer.TextBinding?.FallbackIndex ?? 0);
        resolvedText.Content = textBlock?.Text
            ?? textLayer.TextBinding?.PlaceholderText
            ?? textLayer.Content;
        return resolvedText;
    }

    /// <summary>
    /// Ensures: false for Editor, Thumbnail, Preview, and Benchmark (Preview: C220). For AudienceOutput, StagePreview, and Export,
    /// true only when the layer is fully off the artboard or denied by <c>outputVisibility</c>. <c>editorHidden</c> never counts (I43).
    /// </summary>
    private static bool ShouldOmitForDestination(SlideLayer layer, SceneCompileRequest request, PixelSize renderSize)
    {
        if (request.Intent is RenderIntent.Editor or RenderIntent.Thumbnail)
            return false;

        if (request.Intent is RenderIntent.AudienceOutput or RenderIntent.StagePreview or RenderIntent.Export)
        {
            if (IsOffArtboard(layer.Transform, renderSize))
                return true;

            if (IsDeniedByOutputVisibility(layer.OutputVisibility, request))
                return true;
        }

        return false;
    }

    private static bool IsOffArtboard(LayerTransformModel transform, PixelSize renderSize)
    {
        if (transform.Width <= 0 || transform.Height <= 0)
            return false;

        double right = transform.X + transform.Width;
        double bottom = transform.Y + transform.Height;
        return right <= 0
            || bottom <= 0
            || transform.X >= renderSize.Width
            || transform.Y >= renderSize.Height;
    }

    private static bool IsDeniedByOutputVisibility(OutputVisibilityModel? visibility, SceneCompileRequest request)
    {
        if (visibility == null)
            return false;

        if (visibility.DenyScreens is { Count: > 0 } denyScreens
            && denyScreens.Any(screen => MatchesScreen(screen, request)))
        {
            return true;
        }

        if (visibility.AllowScreens is { Count: > 0 } allowScreens
            && !allowScreens.Any(screen => MatchesScreen(screen, request)))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(request.LookId))
        {
            if (visibility.DenyLooks is { Count: > 0 } denyLooks
                && denyLooks.Contains(request.LookId, StringComparer.OrdinalIgnoreCase))
            {
                return true;
            }

            if (visibility.AllowLooks is { Count: > 0 } allowLooks
                && !allowLooks.Contains(request.LookId, StringComparer.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool MatchesScreen(string screenToken, SceneCompileRequest request)
    {
        if (string.IsNullOrWhiteSpace(screenToken))
            return false;

        return string.Equals(screenToken, request.DestinationScreenClass, StringComparison.OrdinalIgnoreCase)
            || string.Equals(screenToken, request.DestinationScreenId, StringComparison.OrdinalIgnoreCase);
    }

    private static SlideSceneNode? CompileLayer(
        SlideLayer layer,
        string sourceReference,
        SceneCompileRequest request,
        IReadOnlyList<SlideLayer> sourceLayers,
        int zOrder,
        IReadOnlySet<string>? buildVisibleIds,
        ICollection<SceneDependency> dependencies,
        ICollection<string> warnings)
    {
        if (request.VisibleLayerIds is { Count: > 0 } && !request.VisibleLayerIds.Contains(layer.Id))
            return null;

        bool isVisible = layer.Visible && (buildVisibleIds == null || buildVisibleIds.Contains(layer.Id));
        SceneNodeTransform transform = CompileTransform(layer.Transform);
        CompiledPaintStack paint = CompilePaintStack(layer, request, sourceLayers, dependencies, warnings);
        SceneVisibilityLink? visibilityLink = CompileVisibilityLink(layer.VisibilityLink);

        SlideSceneNode? node = layer switch
        {
            TextLayer textLayer => CompileTextLayer(
                textLayer,
                request,
                zOrder,
                transform,
                sourceReference,
                isVisible,
                paint,
                visibilityLink,
                dependencies),
            ShapeLayer shapeLayer => CompileShapeLayer(
                shapeLayer,
                zOrder,
                transform,
                sourceReference,
                isVisible,
                paint,
                visibilityLink,
                sourceLayers),
            MediaLayer mediaLayer => CompileMediaLayer(
                mediaLayer,
                request,
                zOrder,
                transform,
                sourceReference,
                isVisible,
                paint,
                visibilityLink,
                dependencies,
                warnings),
            WebLayer webLayer => CompileWebLayer(
                webLayer,
                zOrder,
                transform,
                sourceReference,
                isVisible,
                paint,
                visibilityLink),
            VectorLayer vectorLayer => CompileVectorLayer(
                vectorLayer,
                zOrder,
                transform,
                sourceReference,
                isVisible,
                paint,
                visibilityLink,
                warnings),
            LiveInputLayer liveInputLayer => CompileLiveInputLayer(
                liveInputLayer,
                zOrder,
                transform,
                sourceReference,
                isVisible,
                paint,
                visibilityLink,
                dependencies),
            GroupLayer groupLayer => CompileGroupLayer(
                groupLayer,
                request,
                sourceLayers,
                zOrder,
                transform,
                sourceReference,
                isVisible,
                paint,
                visibilityLink,
                buildVisibleIds,
                dependencies,
                warnings),
            _ => null,
        };

        return node;
    }

    private static SlideSceneNode CompileTextLayer(
        TextLayer layer,
        SceneCompileRequest request,
        int zOrder,
        SceneNodeTransform transform,
        string sourceReference,
        bool isVisible,
        CompiledPaintStack paint,
        SceneVisibilityLink? visibilityLink,
        ICollection<SceneDependency> dependencies)
    {
        TextStyleModel style = layer.Style ?? PresentationModelUtilities.CreateDefaultTextStyle();
        TextPaintFields textPaint = CompileTextPaintFields(layer, style, paint);
        RuntimeTextBinding? runtimeBinding = ResolveRuntimeTextBinding(layer);
        string content = layer.Content ?? string.Empty;
        if (runtimeBinding == null && layer.TextBinding != null && request.Slide != null)
        {
            SlideTextBlock? textBlock = PresentationModelUtilities.ResolveTextBlock(
                request.Slide,
                layer.TextBinding,
                layer.TextBinding.FallbackIndex ?? 0);
            content = textBlock?.Text ?? layer.TextBinding.PlaceholderText ?? content;
        }

        if (runtimeBinding != null)
        {
            dependencies.Add(new SceneDependency
            {
                Kind = SceneDependencyKind.Token,
                Id = runtimeBinding.ProviderId ?? string.Empty,
                NodeId = layer.Id,
                IsResolved = !string.IsNullOrWhiteSpace(runtimeBinding.ProviderId),
                Message = string.IsNullOrWhiteSpace(runtimeBinding.ProviderId)
                    ? "Dynamic text binding is missing providerId."
                    : null,
            });

            return new DynamicTextSceneNode
            {
                Id = layer.Id,
                Name = string.IsNullOrWhiteSpace(layer.Name) ? "Dynamic Text" : layer.Name,
                SourceReference = sourceReference,
                ZOrder = zOrder,
                Transform = transform,
                IsVisible = isVisible,
                IsLocked = layer.Locked,
                EditorHidden = layer.EditorHidden,
                PaintClass = ScenePaintClass.DynamicGlyphs,
                Fills = paint.Fills,
                Strokes = paint.Strokes,
                Shadows = paint.Shadows,
                Shadow = paint.Shadow,
                Effects = paint.Effects,
                Feather = paint.Feather,
                Blend = paint.Blend,
                BlendMode = layer.BlendMode,
                VisibilityLink = visibilityLink,
                Binding = new DynamicTextBinding
                {
                    ProviderId = runtimeBinding.ProviderId ?? string.Empty,
                    Kind = runtimeBinding.Kind,
                    Format = runtimeBinding.Format,
                    Fallback = runtimeBinding.Fallback,
                },
                FontFamily = style.Font.Family,
                FontSize = style.Font.Size,
                FontWeight = ResolvedFontWeight(style.Font),
                FontAxes = FormatFontAxes(style.Font),
                IsItalic = style.Font.Italic,
                Alignment = style.Alignment,
                VerticalAlignment = style.VerticalAlignment,
                LineHeight = style.Font.LineHeight,
                LetterSpacing = style.Font.LetterSpacing,
                Color = textPaint.Color,
                Padding = layer.Padding ?? 0,
                ScaleBehavior = textPaint.ScaleBehavior,
                Capitalization = textPaint.Capitalization,
                GlyphFill = textPaint.GlyphFill,
                Outline = textPaint.Outline,
                TextShadow = textPaint.TextShadow,
                LineFillMask = textPaint.LineFillMask,
                Type = SceneTextTypeSettings.From(style),
            };
        }

        IReadOnlyList<string> tokenKeys = TokenPattern()
            .Matches(content)
            .Select(static match => match.Groups["key"].Value)
            .Where(static key => !string.IsNullOrWhiteSpace(key))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        string resolvedText = ResolveTokens(content, request.RuntimeTokens, tokenKeys, dependencies, layer.Id);
        resolvedText = TextCapitalizationExtensions.Apply(resolvedText, textPaint.Capitalization);

        if (!string.IsNullOrWhiteSpace(style.Font.Family))
        {
            dependencies.Add(new SceneDependency
            {
                Kind = SceneDependencyKind.Font,
                Id = style.Font.Family,
                NodeId = layer.Id,
            });
        }

        ScenePaintClass paintClass = ClassifyTextPaintClass(textPaint.GlyphFill);

        return new TextSceneNode
        {
            Id = layer.Id,
            Name = string.IsNullOrWhiteSpace(layer.Name) ? "Text" : layer.Name,
            SourceReference = sourceReference,
            ZOrder = zOrder,
            Transform = transform,
            IsVisible = isVisible,
            IsLocked = layer.Locked,
            EditorHidden = layer.EditorHidden,
            PaintClass = paintClass,
            Fills = paint.Fills,
            Strokes = paint.Strokes,
            Shadows = paint.Shadows,
            Shadow = paint.Shadow,
            Effects = paint.Effects,
            Feather = paint.Feather,
            Blend = paint.Blend,
            BlendMode = layer.BlendMode,
            VisibilityLink = visibilityLink,
            Text = resolvedText,
            FontFamily = style.Font.Family,
            FontSize = style.Font.Size,
            FontWeight = ResolvedFontWeight(style.Font),
            FontAxes = FormatFontAxes(style.Font),
            IsItalic = style.Font.Italic,
            Alignment = style.Alignment,
            VerticalAlignment = style.VerticalAlignment,
            LineHeight = style.Font.LineHeight,
            LetterSpacing = style.Font.LetterSpacing,
            Color = textPaint.Color,
            Padding = layer.Padding ?? 0,
            TokenKeys = tokenKeys,
            ScaleBehavior = textPaint.ScaleBehavior,
            Capitalization = textPaint.Capitalization,
            GlyphFill = textPaint.GlyphFill,
            Outline = textPaint.Outline,
            TextShadow = textPaint.TextShadow,
            LineFillMask = textPaint.LineFillMask,
            Type = SceneTextTypeSettings.From(style),
        };
    }

    private static ShapeSceneNode CompileShapeLayer(
        ShapeLayer layer,
        int zOrder,
        SceneNodeTransform transform,
        string sourceReference,
        bool isVisible,
        CompiledPaintStack paint,
        SceneVisibilityLink? visibilityLink,
        IReadOnlyList<SlideLayer> sourceLayers)
    {
        ScenePaintClass paintClass = ClassifyPaintClass(paint.Fills, ScenePaintClass.StaticVector, sourceLayers);

        return new ShapeSceneNode
        {
            Id = layer.Id,
            Name = string.IsNullOrWhiteSpace(layer.Name) ? "Shape" : layer.Name,
            SourceReference = sourceReference,
            ZOrder = zOrder,
            Transform = transform,
            IsVisible = isVisible,
            IsLocked = layer.Locked,
            EditorHidden = layer.EditorHidden,
            PaintClass = paintClass,
            Fills = paint.Fills,
            Strokes = paint.Strokes,
            Shadows = paint.Shadows,
            Shadow = paint.Shadow,
            Effects = paint.Effects,
            Feather = paint.Feather,
            Blend = paint.Blend,
            BlendMode = layer.BlendMode,
            VisibilityLink = visibilityLink,
            ShapeType = layer.ShapeType,
            Roundness = layer.Roundness,
            PointCount = layer.PointCount,
            InnerRadius = layer.InnerRadius,
            SideCount = layer.SideCount,
            ArrowControl = layer.ArrowControl == null
                ? null
                : new SceneArrowControl
                {
                    StartStyle = layer.ArrowControl.StartStyle,
                    EndStyle = layer.ArrowControl.EndStyle,
                },
        };
    }

    private static SlideSceneNode CompileMediaLayer(
        MediaLayer layer,
        SceneCompileRequest request,
        int zOrder,
        SceneNodeTransform transform,
        string sourceReference,
        bool isVisible,
        CompiledPaintStack paint,
        SceneVisibilityLink? visibilityLink,
        ICollection<SceneDependency> dependencies,
        ICollection<string> warnings)
    {
        bool isResolved = !string.IsNullOrWhiteSpace(layer.MediaId)
            && (!request.DependencyStamps.TryGetValue(layer.MediaId, out ContentResourceStamp? mediaStamp)
                || (mediaStamp.Exists && mediaStamp.Failure == null));
        request.DependencyStamps.TryGetValue(layer.MediaId, out ContentResourceStamp? resolvedStamp);
        mediaStamp = resolvedStamp;
        dependencies.Add(new SceneDependency
        {
            Kind = SceneDependencyKind.Media,
            Id = layer.MediaId,
            NodeId = layer.Id,
            IsResolved = isResolved,
            Message = string.IsNullOrWhiteSpace(layer.MediaId) ? "Media layer has no media id." : mediaStamp?.Failure?.Message,
            Stamp = mediaStamp,
            FailureKind = mediaStamp?.Failure?.Kind,
        });

        if (!isResolved)
        {
            warnings.Add($"Media layer '{layer.Id}' references missing media '{layer.MediaId}'.");
            return CreatePlaceholderNode(
                layer.Id,
                string.IsNullOrWhiteSpace(layer.Name) ? "Missing Media" : layer.Name,
                sourceReference,
                zOrder,
                transform,
                isVisible,
                layer.Locked,
                layer.EditorHidden,
                paint,
                visibilityLink);
        }

        bool isVideo = IsVideoMediaType(layer.MediaType);
        ScenePaintClass paintClass = isVideo ? ScenePaintClass.LiveSurface : ScenePaintClass.CachedRaster;

        if (isVideo)
        {
            return new MediaSceneNode
            {
                Id = layer.Id,
                Name = string.IsNullOrWhiteSpace(layer.Name) ? "Media" : layer.Name,
                SourceReference = sourceReference,
                ZOrder = zOrder,
                Transform = transform,
                IsVisible = isVisible,
                IsLocked = layer.Locked,
                EditorHidden = layer.EditorHidden,
                PaintClass = paintClass,
                Fills = paint.Fills,
                Strokes = paint.Strokes,
                Shadows = paint.Shadows,
                Shadow = paint.Shadow,
                Effects = paint.Effects,
                Feather = paint.Feather,
                Blend = paint.Blend,
                BlendMode = layer.BlendMode,
                VisibilityLink = visibilityLink,
                MediaId = layer.MediaId,
                MediaType = layer.MediaType,
                Fit = layer.Fit,
                Loop = layer.Loop ?? false,
                Muted = layer.Muted ?? false,
                Autoplay = layer.Autoplay ?? false,
            };
        }

        return new RasterImageSceneNode
        {
            Id = layer.Id,
            Name = string.IsNullOrWhiteSpace(layer.Name) ? "Image" : layer.Name,
            SourceReference = sourceReference,
            ZOrder = zOrder,
            Transform = transform,
            IsVisible = isVisible,
            IsLocked = layer.Locked,
            EditorHidden = layer.EditorHidden,
            PaintClass = paintClass,
            Fills = paint.Fills,
            Strokes = paint.Strokes,
            Shadows = paint.Shadows,
            Shadow = paint.Shadow,
            Effects = paint.Effects,
            Feather = paint.Feather,
            Blend = paint.Blend,
            BlendMode = layer.BlendMode,
            VisibilityLink = visibilityLink,
            MediaId = layer.MediaId,
            Fit = layer.Fit,
        };
    }

    private static LiveVideoSceneNode CompileLiveInputLayer(
        LiveInputLayer layer,
        int zOrder,
        SceneNodeTransform transform,
        string sourceReference,
        bool isVisible,
        CompiledPaintStack paint,
        SceneVisibilityLink? visibilityLink,
        ICollection<SceneDependency> dependencies)
    {
        dependencies.Add(new SceneDependency
        {
            Kind = SceneDependencyKind.Device,
            Id = layer.SourceId,
            NodeId = layer.Id,
            IsResolved = !string.IsNullOrWhiteSpace(layer.SourceId),
            Message = string.IsNullOrWhiteSpace(layer.SourceId) ? "Live input layer has no source id." : null,
        });

        return new LiveVideoSceneNode
        {
            Id = layer.Id,
            Name = string.IsNullOrWhiteSpace(layer.Name) ? "Live Input" : layer.Name,
            SourceReference = sourceReference,
            ZOrder = zOrder,
            Transform = transform,
            IsVisible = isVisible,
            IsLocked = layer.Locked,
            EditorHidden = layer.EditorHidden,
            PaintClass = ScenePaintClass.LiveSurface,
            Fills = paint.Fills,
            Strokes = paint.Strokes,
            Shadows = paint.Shadows,
            Shadow = paint.Shadow,
            Effects = paint.Effects,
            Feather = paint.Feather,
            Blend = paint.Blend,
            BlendMode = layer.BlendMode,
            VisibilityLink = visibilityLink,
            SourceId = layer.SourceId,
            Fit = layer.Fit,
        };
    }

    private static WebSceneNode CompileWebLayer(
        WebLayer layer,
        int zOrder,
        SceneNodeTransform transform,
        string sourceReference,
        bool isVisible,
        CompiledPaintStack paint,
        SceneVisibilityLink? visibilityLink)
    {
        return new WebSceneNode
        {
            Id = layer.Id,
            Name = string.IsNullOrWhiteSpace(layer.Name) ? "Web" : layer.Name,
            SourceReference = sourceReference,
            ZOrder = zOrder,
            Transform = transform,
            IsVisible = isVisible,
            IsLocked = layer.Locked,
            EditorHidden = layer.EditorHidden,
            PaintClass = ScenePaintClass.LiveSurface,
            Fills = paint.Fills,
            Strokes = paint.Strokes,
            Shadows = paint.Shadows,
            Shadow = paint.Shadow,
            Effects = paint.Effects,
            Feather = paint.Feather,
            Blend = paint.Blend,
            BlendMode = layer.BlendMode,
            VisibilityLink = visibilityLink,
            Url = layer.Url,
            Zoom = layer.Zoom,
            Interactive = layer.Interactive,
            RefreshInterval = layer.RefreshInterval,
        };
    }

    private static VectorSceneNode CompileVectorLayer(
        VectorLayer layer,
        int zOrder,
        SceneNodeTransform transform,
        string sourceReference,
        bool isVisible,
        CompiledPaintStack paint,
        SceneVisibilityLink? visibilityLink,
        ICollection<string> warnings)
    {
        if (string.IsNullOrWhiteSpace(layer.Path))
            warnings.Add($"Vector layer '{layer.Id}' has no path data.");

        return new VectorSceneNode
        {
            Id = layer.Id,
            Name = string.IsNullOrWhiteSpace(layer.Name) ? "Vector" : layer.Name,
            SourceReference = sourceReference,
            ZOrder = zOrder,
            Transform = transform,
            IsVisible = isVisible,
            IsLocked = layer.Locked,
            EditorHidden = layer.EditorHidden,
            PaintClass = ClassifyPaintClass(paint.Fills, ScenePaintClass.StaticVector),
            Fills = paint.Fills,
            Strokes = paint.Strokes,
            Shadows = paint.Shadows,
            Shadow = paint.Shadow,
            Effects = paint.Effects,
            Feather = paint.Feather,
            Blend = paint.Blend,
            BlendMode = layer.BlendMode,
            VisibilityLink = visibilityLink,
            Path = layer.Path,
            ViewBox = layer.ViewBox,
            FillRule = layer.FillRule,
        };
    }

    private static GroupSceneNode CompileGroupLayer(
        GroupLayer layer,
        SceneCompileRequest request,
        IReadOnlyList<SlideLayer> sourceLayers,
        int zOrder,
        SceneNodeTransform transform,
        string sourceReference,
        bool isVisible,
        CompiledPaintStack paint,
        SceneVisibilityLink? visibilityLink,
        IReadOnlySet<string>? buildVisibleIds,
        ICollection<SceneDependency> dependencies,
        ICollection<string> warnings)
    {
        List<SlideSceneNode> children = [];
        int childZ = 0;
        foreach (string childId in layer.ChildIds)
        {
            SlideLayer? childLayer = sourceLayers.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, childId, StringComparison.OrdinalIgnoreCase));
            if (childLayer == null)
                continue;

            if (ShouldOmitForDestination(childLayer, request, GetRenderSize(request)))
                continue;

            SlideSceneNode? childNode = CompileLayer(
                childLayer,
                $"{sourceReference}/child:{childLayer.Id}",
                request,
                sourceLayers,
                childZ++,
                buildVisibleIds,
                dependencies,
                warnings);
            if (childNode != null)
                children.Add(childNode);
        }

        return new GroupSceneNode
        {
            Id = layer.Id,
            Name = string.IsNullOrWhiteSpace(layer.Name) ? "Group" : layer.Name,
            SourceReference = sourceReference,
            ZOrder = zOrder,
            Transform = transform,
            IsVisible = isVisible,
            IsLocked = layer.Locked,
            EditorHidden = layer.EditorHidden,
            PaintClass = ClassifyPaintClass(paint.Fills, ScenePaintClass.StaticVector),
            Fills = paint.Fills,
            Strokes = paint.Strokes,
            Shadows = paint.Shadows,
            Shadow = paint.Shadow,
            Effects = paint.Effects,
            Feather = paint.Feather,
            Blend = paint.Blend,
            BlendMode = layer.BlendMode,
            VisibilityLink = visibilityLink,
            Children = children,
        };
    }

    private static ShapeSceneNode CreatePlaceholderNode(
        string id,
        string name,
        string sourceReference,
        int zOrder,
        SceneNodeTransform transform,
        bool isVisible,
        bool isLocked,
        bool editorHidden,
        CompiledPaintStack paint,
        SceneVisibilityLink? visibilityLink)
    {
        return new ShapeSceneNode
        {
            Id = id,
            Name = name,
            SourceReference = sourceReference,
            ZOrder = zOrder,
            Transform = transform,
            IsVisible = isVisible,
            IsLocked = isLocked,
            EditorHidden = editorHidden,
            IsPlaceholder = true,
            PaintClass = ScenePaintClass.StaticVector,
            Fills =
            [
                new SceneFill
                {
                    Id = "placeholder-fill",
                    Kind = ObjectFillKind.Solid,
                    Color = "#4B5563",
                    Opacity = 0.65,
                },
            ],
            Strokes = paint.Strokes,
            Shadows = paint.Shadows,
            Shadow = paint.Shadow,
            Effects = paint.Effects,
            Feather = paint.Feather,
            Blend = paint.Blend,
            VisibilityLink = visibilityLink,
            ShapeType = "rectangle",
        };
    }

    private static CompiledPaintStack CompilePaintStack(
        SlideLayer layer,
        SceneCompileRequest request,
        IReadOnlyList<SlideLayer> sourceLayers,
        ICollection<SceneDependency> dependencies,
        ICollection<string> warnings)
    {
        ShapeStyleModel? shapeStyle = layer is ShapeLayer shapeLayer ? shapeLayer.Style : null;
        IReadOnlyList<SceneFill> fills = CompileFills(layer.Fills, shapeStyle, request, sourceLayers, dependencies, warnings, layer.Id);
        IReadOnlyList<SceneStroke> strokes = CompileStrokes(
            layer.Strokes,
            shapeStyle?.Stroke,
            shapeStyle?.StrokeOpacity ?? 1,
            shapeStyle?.StrokeWidth ?? 0);
        IReadOnlyList<SceneLayerEffect> effects = CompileEffects(layer);
        IReadOnlyList<SceneShadow> shadows = CompileShadowsFromEffects(effects);
        SceneFeather feather = CompileFeather(layer.Feather);
        BlendModeKind blend = BlendModeKindExtensions.Parse(layer.BlendMode);

        return new CompiledPaintStack(fills, strokes, shadows, FirstEnabledShadow(shadows), effects, feather, blend);
    }

    private static IReadOnlyList<SceneFill> CompileFills(
        IReadOnlyList<LayerFillModel>? fills,
        ShapeStyleModel? shapeStyle,
        SceneCompileRequest request,
        IReadOnlyList<SlideLayer> sourceLayers,
        ICollection<SceneDependency> dependencies,
        ICollection<string> warnings,
        string nodeId)
    {
        if (fills != null)
        {
            return fills
                .Select(fill => CompileFill(fill, request, sourceLayers, dependencies, warnings, nodeId))
                .ToArray();
        }

        if (shapeStyle == null)
            return [];

        return
        [
            new SceneFill
            {
                Id = "default-fill",
                Kind = ObjectFillKind.Solid,
                Color = shapeStyle.Fill,
                Opacity = shapeStyle.FillOpacity,
            },
        ];
    }

    private static SceneFill CompileFill(
        LayerFillModel fill,
        SceneCompileRequest request,
        IReadOnlyList<SlideLayer> sourceLayers,
        ICollection<SceneDependency> dependencies,
        ICollection<string> warnings,
        string nodeId)
    {
        ObjectFillKind kind = ObjectFillKindExtensions.Parse(fill.Kind);
        SceneFill compiled = new()
        {
            Id = fill.Id,
            Kind = kind,
            Enabled = fill.Enabled is not false,
            Color = fill.Color,
            Opacity = fill.Opacity,
            Gradient = CompileGradient(fill.Gradient),
            MediaId = fill.MediaId,
            Fit = fill.Fit,
            Url = fill.Url,
            SourceId = fill.SourceId,
            ObjectId = fill.ObjectId,
        };

        if (kind == ObjectFillKind.ObjectRef && !string.IsNullOrWhiteSpace(fill.ObjectId))
        {
            ScenePaintClass referencedClass = ResolveObjectRefPaint(fill.ObjectId, sourceLayers);
            if (referencedClass == ScenePaintClass.LiveSurface)
                compiled = compiled with { Kind = ObjectFillKind.ObjectRef };
        }

        if (kind is ObjectFillKind.Image or ObjectFillKind.Video && !string.IsNullOrWhiteSpace(fill.MediaId))
        {
            bool resolved = !request.DependencyStamps.TryGetValue(fill.MediaId, out ContentResourceStamp? stamp)
                || (stamp.Exists && stamp.Failure == null);
            dependencies.Add(new SceneDependency
            {
                Kind = SceneDependencyKind.Media,
                Id = fill.MediaId,
                NodeId = nodeId,
                IsResolved = resolved,
                Message = resolved ? null : $"Fill media '{fill.MediaId}' is missing.",
                Stamp = stamp,
                FailureKind = stamp?.Failure?.Kind,
            });

            if (!resolved)
                warnings.Add($"Fill on layer '{nodeId}' references missing media '{fill.MediaId}'.");
        }

        return compiled;
    }

    /// <summary>
    /// Snapshots the paint class of the object that an objectRef fill points at (REQ-OBJ-011).
    /// Requires (target, C200): the caller passes the set of ids already on the current resolution path.
    /// Ensures: a video, live-input, or web target gives LiveSurface (shared frame server, no second player); a missing target gives StaticVector.
    /// Ensures: an id already on the path (A to B to A, or A to A) adds one cycle warning and gives StaticVector; depth never exceeds the layer count (I42).
    /// Gap: C200. HIGH PRIORITY DEFECT: no visited set exists, so a self or mutual objectRef recurses through
    /// <see cref="ClassifyPaintClass"/> without bound and overflows the stack (the process stops; no catch is possible).
    /// </summary>
    private static ScenePaintClass ResolveObjectRefPaint(string objectId, IReadOnlyList<SlideLayer> sourceLayers)
    {
        SlideLayer? referenced = sourceLayers.FirstOrDefault(layer =>
            string.Equals(layer.Id, objectId, StringComparison.OrdinalIgnoreCase));
        if (referenced == null)
            return ScenePaintClass.StaticVector;

        return referenced switch
        {
            MediaLayer media when IsVideoMediaType(media.MediaType) => ScenePaintClass.LiveSurface,
            LiveInputLayer => ScenePaintClass.LiveSurface,
            WebLayer => ScenePaintClass.LiveSurface,
            ShapeLayer shape => ClassifyPaintClass(
                CompileFills(shape.Fills, shape.Style, new SceneCompileRequest(), sourceLayers, [], [], shape.Id),
                ScenePaintClass.StaticVector,
                sourceLayers),
            VectorLayer vector => ClassifyPaintClass(
                CompileFills(vector.Fills, null, new SceneCompileRequest(), sourceLayers, [], [], vector.Id),
                ScenePaintClass.StaticVector,
                sourceLayers),
            _ => ScenePaintClass.StaticVector,
        };
    }

    private static PixelSize GetRenderSize(SceneCompileRequest request)
    {
        SlideSizeDto size = PresentationModelUtilities.GetBaseSlideSize(
            request.Project?.Manifest.AspectRatio,
            request.Project?.Manifest.SlideSize);
        return new PixelSize(size.Width, size.Height);
    }

    private static IReadOnlyList<SceneStroke> CompileStrokes(
        IReadOnlyList<LayerStrokeModel>? strokes,
        string? fallbackColor,
        double fallbackOpacity,
        double fallbackWidth)
    {
        if (strokes != null)
        {
            return strokes
                .Where(static stroke => stroke.Enabled is not false)
                .Select(stroke => new SceneStroke
                {
                    Id = stroke.Id,
                    Enabled = stroke.Enabled is not false,
                    Color = stroke.Color,
                    Opacity = stroke.Opacity,
                    Width = stroke.Width,
                    Style = stroke.Style,
                    Position = stroke.Position,
                    Join = StrokePaintOptions.NormalizeJoin(stroke.Join),
                    MiterAngle = StrokePaintOptions.NormalizeMiterAngle(stroke.MiterAngle),
                    WidthProfile = StrokePaintOptions.NormalizeWidthProfile(stroke.WidthProfile),
                    WidthProfileReversed = stroke.WidthProfileReversed is true,
                    DashPattern = stroke.DashPattern?.ToArray() ?? Array.Empty<double>(),
                    Kind = ObjectFillKindExtensions.ParseStrokePaint(stroke.Kind),
                    Gradient = CompileGradient(stroke.Gradient),
                })
                .ToArray();
        }

        if (fallbackWidth <= 0)
            return [];

        return
        [
            new SceneStroke
            {
                Id = "default-stroke",
                Color = fallbackColor ?? "#000000",
                Opacity = fallbackOpacity,
                Width = fallbackWidth,
            },
        ];
    }

    private static SceneGradient? CompileGradient(FillGradientModel? gradient)
    {
        if (gradient == null)
            return null;

        return new SceneGradient
        {
            Angle = gradient.Angle,
            Stops = gradient.Stops
                .OrderBy(static stop => stop.Position)
                .Select(CompileGradientStop)
                .ToArray(),
        };
    }

    private static SceneGradientStop CompileGradientStop(GradientStop stop) =>
        new()
        {
            Color = stop.Color,
            Position = stop.Position,
            Opacity = Math.Clamp(stop.Opacity, 0d, 1d),
        };

    private static IReadOnlyList<SceneLayerEffect> CompileEffects(SlideLayer layer)
    {
        var source = new List<LayerEffectModel>();
        if (layer.Effects is { Count: > 0 })
            source.AddRange(layer.Effects);

        if (!source.Exists(static effect => effect is DropShadowEffectModel))
        {
            IReadOnlyList<LayerShadowModel> legacy = layer.Shadows is { Count: > 0 }
                ? layer.Shadows
                : layer.Shadow is { } one ? [one] : [];
            foreach (LayerShadowModel shadow in legacy)
                source.Add(LayerEffectStack.FromLegacyShadow(shadow));
        }

        if (source.Count == 0)
            return [];

        var compiled = new SceneLayerEffect[source.Count];
        for (int i = 0; i < source.Count; i++)
            compiled[i] = CompileEffect(source[i]);
        return compiled;
    }

    private static SceneLayerEffect CompileEffect(LayerEffectModel effect)
    {
        bool enabled = effect.Enabled ?? true;
        return effect switch
        {
            DropShadowEffectModel drop => CompileShadowEffect(SceneEffectKind.DropShadow, drop, enabled),
            InnerShadowEffectModel inner => CompileShadowEffect(SceneEffectKind.InnerShadow, inner, enabled),
            BlurEffectModel blur => new SceneLayerEffect
            {
                Kind = blur is BackgroundBlurEffectModel ? SceneEffectKind.BackgroundBlur : SceneEffectKind.LayerBlur,
                Enabled = enabled,
                BlurStyle = string.Equals(blur.BlurType, "progressive", StringComparison.OrdinalIgnoreCase)
                    ? SceneBlurStyle.Progressive
                    : SceneBlurStyle.Uniform,
                EndBlur = Math.Max(0, blur.Radius),
                StartBlur = Math.Max(0, blur.StartRadius),
                Blur = Math.Max(0, blur.Radius),
            },
            NoiseEffectModel noise => new SceneLayerEffect
            {
                Kind = SceneEffectKind.Noise,
                Enabled = enabled,
                NoiseStyle = noise.NoiseType?.ToLowerInvariant() switch
                {
                    "duo" => SceneNoiseStyle.Duo,
                    "multi" => SceneNoiseStyle.Multi,
                    _ => SceneNoiseStyle.Mono,
                },
                SizeX = Math.Max(0.05, noise.SizeX),
                SizeY = Math.Max(0.05, noise.SizeY),
                Density = Math.Clamp(noise.Density, 0, 1),
                Color = noise.Color,
                Opacity = Math.Clamp(noise.Opacity, 0, 1),
                SecondaryColor = noise.SecondaryColor,
                SecondaryOpacity = Math.Clamp(noise.SecondaryOpacity, 0, 1),
            },
            TextureEffectModel texture => new SceneLayerEffect
            {
                Kind = SceneEffectKind.Texture,
                Enabled = enabled,
                SizeX = Math.Max(0.05, texture.SizeX),
                SizeY = Math.Max(0.05, texture.SizeY),
                Radius = Math.Max(0, texture.Radius),
                ClipToShape = texture.ClipToShape,
            },
            GlassEffectModel glass => new SceneLayerEffect
            {
                Kind = SceneEffectKind.Glass,
                Enabled = enabled,
                LightAngle = glass.LightAngle,
                LightIntensity = Math.Clamp(glass.LightIntensity, 0, 1),
                Refraction = Math.Clamp(glass.Refraction, 0, 100),
                Depth = Math.Clamp(glass.Depth, 0, 100),
                Dispersion = Math.Clamp(glass.Dispersion, 0, 100),
                Frost = Math.Clamp(glass.Frost, 0, 100),
                Splay = Math.Clamp(glass.Splay, 0, 100),
            },
            _ => new SceneLayerEffect { Enabled = false },
        };
    }

    private static SceneLayerEffect CompileShadowEffect(SceneEffectKind kind, ILayerShadowEffect shadow, bool enabled) =>
        new()
        {
            Kind = kind,
            Enabled = enabled,
            Color = shadow.Color,
            Opacity = Math.Clamp(shadow.Opacity, 0, 1),
            OffsetX = shadow.OffsetX,
            OffsetY = shadow.OffsetY,
            Blur = Math.Max(0, shadow.Blur),
            Spread = shadow.Spread,
        };

    private static IReadOnlyList<SceneShadow> CompileShadowsFromEffects(IReadOnlyList<SceneLayerEffect> effects)
    {
        var shadows = new List<SceneShadow>();
        foreach (SceneLayerEffect effect in effects)
        {
            if (effect.Kind != SceneEffectKind.DropShadow)
                continue;

            double offset = Math.Sqrt((effect.OffsetX * effect.OffsetX) + (effect.OffsetY * effect.OffsetY));
            double angle = offset <= double.Epsilon
                ? 0
                : Math.Atan2(effect.OffsetY, effect.OffsetX) * 180d / Math.PI;
            shadows.Add(new SceneShadow
            {
                Enabled = effect.Enabled,
                Color = effect.Color,
                Opacity = effect.Opacity,
                Angle = angle,
                Offset = offset,
                Radius = effect.Blur,
            });
        }

        return shadows;
    }

    private static IReadOnlyList<SceneShadow> CompileShadows(SlideLayer layer)
    {
        IReadOnlyList<LayerShadowModel> source = layer.Shadows is { Count: > 0 }
            ? layer.Shadows
            : layer.Shadow is { } one ? [one] : [];

        if (source.Count == 0)
            return [];

        var compiled = new SceneShadow[source.Count];
        for (int i = 0; i < source.Count; i++)
            compiled[i] = CompileShadow(source[i]);
        return compiled;
    }

    private static SceneShadow FirstEnabledShadow(IReadOnlyList<SceneShadow> shadows)
    {
        foreach (SceneShadow shadow in shadows)
        {
            if (shadow.Enabled)
                return shadow;
        }

        return new SceneShadow();
    }

    private static SceneShadow CompileShadow(LayerShadowModel? shadow)
    {
        if (shadow == null)
            return new SceneShadow();

        return new SceneShadow
        {
            Enabled = shadow.Enabled,
            Color = shadow.Color,
            Opacity = shadow.Opacity,
            Angle = shadow.Angle,
            Offset = shadow.Offset,
            Radius = shadow.Radius,
        };
    }

    private static SceneFeather CompileFeather(LayerFeatherModel? feather)
    {
        if (feather == null || !feather.Enabled)
            return new SceneFeather();

        return new SceneFeather
        {
            Enabled = true,
            Radius = feather.Radius,
            Style = feather.Style,
        };
    }

    private static TextPaintFields CompileTextPaintFields(TextLayer layer, TextStyleModel style, CompiledPaintStack paint)
    {
        string color = layer.Fills?.FirstOrDefault(static fill => fill.Enabled is not false)?.Color ?? style.Color;
        return new TextPaintFields(
            color,
            TextBoxSizingPolicy.Parse(layer.TextBoxSizing) == TextBoxSizing.Fixed
                ? ResolveTextScaleBehavior(layer.TextFit)
                : TextScaleBehavior.None,
            TextCapitalizationExtensions.Parse(style.Capitalization),
            CompileGlyphFill(style.GlyphFill),
            new SceneTextOutline
            {
                Enabled = style.Outline.Enabled,
                Color = style.Outline.Color,
                Width = style.Outline.Width,
            },
            new SceneShadow
            {
                Enabled = style.Shadow.Enabled,
                Color = style.Shadow.Color,
                Opacity = 1,
                Offset = Math.Sqrt(style.Shadow.OffsetX * style.Shadow.OffsetX + style.Shadow.OffsetY * style.Shadow.OffsetY),
                Angle = Math.Atan2(style.Shadow.OffsetY, style.Shadow.OffsetX) * 180 / Math.PI,
                Radius = style.Shadow.Blur,
            },
            layer.LineFillMask == null
                ? null
                : new SceneLineFillMask
                {
                    Enabled = layer.LineFillMask.Enabled,
                    OffsetX = layer.LineFillMask.OffsetX,
                    OffsetY = layer.LineFillMask.OffsetY,
                    Style = layer.LineFillMask.Style,
                });
    }

    private static SceneGlyphFill? CompileGlyphFill(TextGlyphFillModel? glyphFill)
    {
        if (glyphFill == null)
            return null;

        return new SceneGlyphFill
        {
            Kind = GlyphFillKindExtensions.Parse(glyphFill.Kind),
            Color = glyphFill.Color,
            Opacity = glyphFill.Opacity,
            Gradient = glyphFill.Gradient == null
                ? null
                : new SceneGradient
                {
                    Angle = glyphFill.Gradient.Angle,
                    Stops = glyphFill.Gradient.Stops
                        .OrderBy(static stop => stop.Position)
                        .Select(CompileGradientStop)
                        .ToArray(),
                },
            MediaId = glyphFill.MediaId,
            Fit = glyphFill.Fit,
        };
    }

    private static TextScaleBehavior ResolveTextScaleBehavior(string? textFit) =>
        TextScaleBehaviorExtensions.Parse(textFit);

    private static ScenePaintClass ClassifyTextPaintClass(SceneGlyphFill? glyphFill)
    {
        if (glyphFill == null)
            return ScenePaintClass.StaticVector;

        return glyphFill.Kind switch
        {
            GlyphFillKind.Media or GlyphFillKind.CutOut => ScenePaintClass.LiveSurface,
            _ => ScenePaintClass.StaticVector,
        };
    }

    /// <summary>
    /// Paint class of a node from its fill stack (REQ-OBJ-050).
    /// Ensures: the first enabled live or image fill, from index 0 (top), decides: video, liveInput, web, backgroundBlur,
    /// backgroundInvert give LiveSurface; image gives CachedRaster; objectRef inherits its target (C217).
    /// Ensures: with no enabled live or image fill, returns <paramref name="fallback"/>. Gap: C200 (objectRef cycle recursion).
    /// </summary>
    private static ScenePaintClass ClassifyPaintClass(
        IReadOnlyList<SceneFill> fills,
        ScenePaintClass fallback,
        IReadOnlyList<SlideLayer>? sourceLayers = null)
    {
        foreach (SceneFill fill in fills.Where(static candidate => candidate.Enabled))
        {
            switch (fill.Kind)
            {
                case ObjectFillKind.Video:
                case ObjectFillKind.LiveInput:
                case ObjectFillKind.Web:
                case ObjectFillKind.BackgroundBlur:
                case ObjectFillKind.BackgroundInvert:
                    return ScenePaintClass.LiveSurface;
                case ObjectFillKind.Image:
                    return ScenePaintClass.CachedRaster;
                case ObjectFillKind.ObjectRef when !string.IsNullOrWhiteSpace(fill.ObjectId) && sourceLayers != null:
                    return ResolveObjectRefPaint(fill.ObjectId, sourceLayers);
            }
        }

        return fallback;
    }

    private static SceneVisibilityLink? CompileVisibilityLink(VisibilityLinkModel? link)
    {
        if (link == null || string.IsNullOrWhiteSpace(link.ProviderId))
            return null;

        return new SceneVisibilityLink
        {
            ProviderId = link.ProviderId,
            Invert = link.Invert == true,
        };
    }

    private static RuntimeTextBinding? ResolveRuntimeTextBinding(TextLayer layer)
    {
        if (layer.RuntimeTextBinding is { ProviderId: var providerId } && !string.IsNullOrWhiteSpace(providerId))
            return layer.RuntimeTextBinding;

        return null;
    }

    private static void AddPresentationDependency(SceneCompileRequest request, ICollection<SceneDependency> dependencies)
    {
        string? presentationPath = request.Project?.SourcePath;
        if (!string.IsNullOrWhiteSpace(presentationPath))
        {
            request.DependencyStamps.TryGetValue(presentationPath, out ContentResourceStamp? stamp);
            dependencies.Add(new SceneDependency
            {
                Kind = SceneDependencyKind.Presentation,
                Id = presentationPath,
                IsResolved = stamp?.Exists != false,
                Stamp = stamp,
                FailureKind = stamp?.Failure?.Kind,
                Message = stamp?.Failure?.Message,
            });
        }

        string? themeId = request.ThemeSlide?.Id
            ?? request.Project?.Manifest.ThemeBinding?.ThemeId
            ?? request.Project?.Manifest.ThemeId;
        if (!string.IsNullOrWhiteSpace(themeId))
        {
            dependencies.Add(new SceneDependency
            {
                Kind = SceneDependencyKind.Theme,
                Id = themeId,
                IsResolved = request.ThemeSlide != null,
                Message = request.ThemeSlide == null ? "Theme binding did not resolve to a theme slide." : null,
            });
        }
    }

    /// <summary>
    /// AUTH-019: only this slide's background fill paints. Unset is transparent.
    /// </summary>
    private static SlideBackground? ResolveSceneBackground(SceneCompileRequest request) =>
        request.Slide?.Background;

    private static SceneBackground CompileBackground(SlideBackground? background, ICollection<SceneDependency> dependencies)
    {
        return background switch
        {
            null or TransparentSlideBackground => SceneBackground.Transparent,
            SolidSlideBackground solid => new SceneBackground
            {
                Color = solid.Color,
                AlphaMode = IsTransparentColor(solid.Color) ? RenderAlphaMode.StraightAlpha : RenderAlphaMode.Opaque,
            },
            GradientSlideBackground gradient => new SceneBackground
            {
                Color = "gradient",
                GradientAngle = gradient.Angle,
                GradientStops = gradient.Stops
                    .OrderBy(static stop => stop.Position)
                    .Select(CompileGradientStop)
                    .ToArray(),
                AlphaMode = RenderAlphaMode.Opaque,
            },
            ImageSlideBackground image => AddBackgroundDependency(
                dependencies,
                image.MediaId,
                new SceneBackground
                {
                    MediaId = image.MediaId,
                    MediaType = "image",
                    Fit = image.Fit,
                    Opacity = image.Opacity,
                    AlphaMode = RenderAlphaMode.Opaque,
                }),
            VideoSlideBackground video => AddBackgroundDependency(
                dependencies,
                video.MediaId,
                new SceneBackground
                {
                    MediaId = video.MediaId,
                    MediaType = "video",
                    Fit = video.Fit,
                    Opacity = video.Opacity,
                    AlphaMode = RenderAlphaMode.Opaque,
                }),
            _ => SceneBackground.Transparent,
        };
    }

    private static SceneBackground AddBackgroundDependency(
        ICollection<SceneDependency> dependencies,
        string mediaId,
        SceneBackground background)
    {
        dependencies.Add(new SceneDependency
        {
            Kind = SceneDependencyKind.Media,
            Id = mediaId,
            NodeId = "background",
            IsResolved = !string.IsNullOrWhiteSpace(mediaId),
            Message = string.IsNullOrWhiteSpace(mediaId) ? "Background media has no media id." : null,
        });
        return background;
    }

    private static SceneNodeTransform CompileTransform(LayerTransformModel transform)
    {
        return new SceneNodeTransform
        {
            X = transform.X,
            Y = transform.Y,
            Width = transform.Width,
            Height = transform.Height,
            Rotation = transform.Rotation,
            Opacity = Math.Clamp(transform.Opacity, 0, 1),
            FlipX = transform.FlipX == true,
            FlipY = transform.FlipY == true,
            ClipContent = transform.ClipContent == true,
            CornerRadius = transform.CornerRadius,
            CornerRadiusTopLeft = transform.CornerRadiusTopLeft,
            CornerRadiusTopRight = transform.CornerRadiusTopRight,
            CornerRadiusBottomRight = transform.CornerRadiusBottomRight,
            CornerRadiusBottomLeft = transform.CornerRadiusBottomLeft,
        };
    }

    private static IReadOnlySet<string>? ResolveBuildVisibleLayerIds(PresentationSlide slide, int buildIndex)
    {
        List<SlideBuildStep> steps = slide.BuildSteps.Count > 0
            ? slide.BuildSteps
            : LegacyAnimationSteps(slide);

        steps = steps
            .Where(static step => !string.IsNullOrWhiteSpace(step.LayerId))
            .ToList();

        if (buildIndex < 0 || steps.Count == 0)
            return null;

        HashSet<string> initiallyVisible = slide.Layers
            .Where(static layer => layer.Visible)
            .Select(static layer => layer.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return BuildStepVisibility.VisibleLayerIds(
            initiallyVisible,
            steps.Select(static step => step.LayerId).ToArray(),
            buildIndex,
            steps.Select(static step => string.IsNullOrWhiteSpace(step.Direction) ? "in" : step.Direction).ToArray());
    }

    private static List<SlideBuildStep> LegacyAnimationSteps(PresentationSlide slide)
    {
        List<SlideBuildStep> steps = [];
        if (slide.Animations == null)
            return steps;

        foreach (BuildStep step in slide.Animations.BuildIn ?? [])
            steps.Add(new SlideBuildStep { LayerId = step.LayerId, Direction = "in" });

        foreach (BuildStep step in slide.Animations.BuildOut ?? [])
            steps.Add(new SlideBuildStep { LayerId = step.LayerId, Direction = "out" });

        return steps;
    }

    private static string ResolveTokens(
        string text,
        IReadOnlyDictionary<string, string> runtimeTokens,
        IEnumerable<string> tokenKeys,
        ICollection<SceneDependency> dependencies,
        string nodeId)
    {
        foreach (string key in tokenKeys)
        {
            bool resolved = runtimeTokens.ContainsKey(key);
            dependencies.Add(new SceneDependency
            {
                Kind = SceneDependencyKind.Token,
                Id = key,
                NodeId = nodeId,
                IsResolved = resolved,
                Message = resolved ? null : $"Runtime token '{key}' was not resolved.",
            });
        }

        return TokenPattern().Replace(text, match =>
        {
            string key = match.Groups["key"].Value;
            return runtimeTokens.TryGetValue(key, out string? value) ? value : match.Value;
        });
    }

    private static SceneCompileDiagnostics CreateDiagnostics(
        TimeSpan elapsed,
        int nodeCount,
        int visibleNodeCount,
        IReadOnlyCollection<SceneDependency> dependencies,
        IReadOnlyList<string> warnings,
        IReadOnlyList<string> errors)
    {
        return new SceneCompileDiagnostics
        {
            CompileDuration = elapsed,
            NodeCount = nodeCount,
            VisibleNodeCount = visibleNodeCount,
            DependencyCount = dependencies.Count,
            Warnings = warnings.ToArray(),
            Errors = errors.ToArray(),
            Performance = new ScenePerformanceMetrics
            {
                CompileTime = elapsed,
                NodeCount = nodeCount,
                VisibleNodeCount = visibleNodeCount,
                MediaNodeCount = dependencies.Count(static dependency => dependency.Kind == SceneDependencyKind.Media),
            },
        };
    }

    private static string CreateSceneId(SceneCompileRequest request)
    {
        string presentationId = request.Project?.Manifest.PresentationId ?? "presentation";
        string slideId = request.Slide?.Id ?? "slide";
        string instanceKey = string.IsNullOrWhiteSpace(request.ArrangementInstanceKey)
            ? "default"
            : request.ArrangementInstanceKey;
        return $"scene:{presentationId}:{slideId}:{instanceKey}";
    }

    private static string CreateVersion(SceneCompileRequest request, SceneBackground background, IReadOnlyList<SlideSceneNode> nodes)
    {
        StringBuilder builder = new();
        builder.Append(request.Project?.Manifest.UpdatedAt).Append('|')
            .Append(request.Slide?.UpdatedAt).Append('|')
            .Append(request.Project?.Manifest.ThemeBinding?.ThemeId).Append('|')
            .Append(request.Slide?.ThemeBinding?.ThemeId).Append('|')
            .Append(request.ThemeSlide?.Id).Append('|')
            .Append(request.ThemeVariantId).Append('|')
            .Append(request.DestinationScreenClass).Append('|')
            .Append(request.DestinationScreenId).Append('|')
            .Append(request.LookId).Append('|')
            .Append(request.BuildIndex).Append('|')
            .Append(background.Color).Append('|')
            .Append(background.GradientAngle).Append('|')
            .Append(string.Join(
                ",",
                background.GradientStops.Select(static stop => $"{stop.Position}:{stop.Color}"))).Append('|')
            .Append(background.MediaId).Append('|')
            .Append(nodes.Count);

        foreach (SlideSceneNode node in nodes)
        {
            builder.Append('|')
                .Append(node.Id)
                .Append(':')
                .Append(node.Kind)
                .Append(':')
                .Append(node.IsVisible)
                .Append(':')
                .Append(node.Transform.X)
                .Append(',')
                .Append(node.Transform.Y)
                .Append(',')
                .Append(node.Transform.Width)
                .Append(',')
                .Append(node.Transform.Height);
            AppendPaintStamp(builder, node);
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()));
        return Convert.ToHexString(hash);
    }

    private static void AppendPaintStamp(StringBuilder builder, SlideSceneNode node)
    {
        foreach (SceneStroke stroke in node.Strokes)
        {
            builder.Append('|')
                .Append(stroke.Enabled)
                .Append(':')
                .Append(stroke.Width)
                .Append(':')
                .Append(stroke.Opacity)
                .Append(':')
                .Append(stroke.Color)
                .Append(':')
                .Append(stroke.Position)
                .Append(':')
                .Append(stroke.Style)
                .Append(':')
                .Append(stroke.Join)
                .Append(':')
                .Append(stroke.Kind);
        }

        SceneTextTypeSettings? type = node switch
        {
            TextSceneNode text => text.Type,
            DynamicTextSceneNode dynamic => dynamic.Type,
            _ => null,
        };
        if (type is null)
            return;

        builder.Append('|')
            .Append(type.Underline)
            .Append(type.Strikethrough)
            .Append(type.UnderlineStyle);
    }

    private static bool IsVideoMediaType(string? mediaType) =>
        string.Equals(mediaType, "video", StringComparison.OrdinalIgnoreCase);

    private static bool IsTransparentColor(string? color)
    {
        if (string.IsNullOrWhiteSpace(color))
            return false;

        string normalized = color.Trim();
        return string.Equals(normalized, "transparent", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "#00000000", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "#00FFFFFF", StringComparison.OrdinalIgnoreCase);
    }

    private sealed record CompiledLayerSource(SlideLayer Layer, string SourceReference);

    private sealed record CompiledPaintStack(
        IReadOnlyList<SceneFill> Fills,
        IReadOnlyList<SceneStroke> Strokes,
        IReadOnlyList<SceneShadow> Shadows,
        SceneShadow Shadow,
        IReadOnlyList<SceneLayerEffect> Effects,
        SceneFeather Feather,
        BlendModeKind Blend);

    private sealed record TextPaintFields(
        string Color,
        TextScaleBehavior ScaleBehavior,
        string Capitalization,
        SceneGlyphFill? GlyphFill,
        SceneTextOutline Outline,
        SceneShadow TextShadow,
        SceneLineFillMask? LineFillMask);

    [GeneratedRegex(@"\{\{(?<key>[A-Za-z0-9_.:-]+)\}\}", RegexOptions.Compiled)]
    private static partial Regex TokenPattern();
}
