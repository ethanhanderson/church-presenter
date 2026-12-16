#nullable enable
using ChurchPresenter.Adapters.Media.Pipeline;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;
using Microsoft.Graphics.Canvas;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Controls;
using System.Numerics;
using Windows.Foundation;
using Windows.Media.Playback;
namespace ChurchPresenter.Controls.Rendering.Engine;
/// <summary>
/// Composites static Win2D batches, in-slide live surfaces, and dynamic glyph tick surfaces in z order
/// inside one Slide layer slot (REQ-RND-027, REQ-OBJ-052, REQ-OBJ-053).
/// </summary>
internal sealed class SlideLayerComposition : IDisposable
{
    private readonly Compositor _compositor;
    private readonly CompositionSurfacePool _surfacePool;
    private readonly SharedSurfaceCache _sharedSurfaces;
    private readonly Panel? _webAnchor;
    private readonly Func<Vector2, CanvasBitmap?>? _captureBelowSlide;
    private ContainerVisual? _root;
    private readonly List<StaticRunSlot> _staticRuns = [];
    private readonly List<LiveNodeSlot> _liveNodes = [];
    private readonly Dictionary<string, DynamicGlyphSurface> _glyphSurfaces = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, InSlideWebSurface> _webSurfaces = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;
    public SlideLayerComposition(
        Compositor compositor,
        CompositionSurfacePool surfacePool,
        SharedSurfaceCache sharedSurfaces,
        Panel? webAnchor = null,
        Func<Vector2, CanvasBitmap?>? captureBelowSlide = null)
    {
        _compositor = compositor ?? throw new ArgumentNullException(nameof(compositor));
        _surfacePool = surfacePool ?? throw new ArgumentNullException(nameof(surfacePool));
        _sharedSurfaces = sharedSurfaces ?? throw new ArgumentNullException(nameof(sharedSurfaces));
        _webAnchor = webAnchor;
        _captureBelowSlide = captureBelowSlide;
    }
    /// <summary>Root visual inserted into the layer slot for crossfades.</summary>
    public ContainerVisual Root => _root ?? throw new InvalidOperationException("SlideLayerComposition is not initialized.");
    /// <summary>Returns the sprite visual that receives one static z-run raster.</summary>
    public SpriteVisual GetStaticRunVisual(int runIndex)
    {
        _root ??= _compositor.CreateContainerVisual();
        while (_staticRuns.Count <= runIndex)
        {
            SpriteVisual visual = _compositor.CreateSpriteVisual();
            visual.Opacity = 1f;
            _staticRuns.Add(new StaticRunSlot(visual));
        }
        return _staticRuns[runIndex].Visual;
    }
    /// <summary>
    /// Draws one static z-run into a surface shared with the other screens (I159), and puts the brush on the run visual.
    /// Ensures: the run's earlier hold is released on a later turn, after the new brush replaced the old one.
    /// </summary>
    public void RenderStaticRun(
        SceneSurfaceRenderer renderer,
        LayerId layer,
        SceneRasterIdentity identity,
        int runIndex,
        SlideScene scene,
        Vector2 displaySize,
        RenderProfile profile,
        ISceneImageSource? images,
        SceneDrawOptions options)
    {
        SpriteVisual visual = GetStaticRunVisual(runIndex);
        SurfaceHold hold = _sharedSurfaces.Acquire(layer, identity, "run:" + runIndex, profile.TargetPixelSize);
        renderer.RenderLiveToSharedSurface(_sharedSurfaces, hold, scene, visual, displaySize, profile, images, options);
        _sharedSurfaces.ReleaseDeferred(_staticRuns[runIndex].ReplaceHold(hold));
    }

    /// <summary>Creates or reuses the composition tree for one slot size.</summary>
    public void EnsureStructure(Vector2 slotSize)
    {
        if (_root == null)
            _root = _compositor.CreateContainerVisual();
        _root.Size = slotSize;
        foreach (StaticRunSlot run in _staticRuns)
            run.Visual.Size = slotSize;
        foreach (LiveNodeSlot live in _liveNodes)
        {
            if (live.IsBackground)
                live.Visual.Size = slotSize;
        }
    }
    /// <summary>
    /// Reconciles static-run, live, and glyph visuals, then orders children back-to-front per
    /// <paramref name="segments"/>. Background live bindings stay back-most.
    /// </summary>
    public void ReconcileVisualOrder(IReadOnlyList<SlidePaintSegment> segments, Vector2 slotSize)
    {
        EnsureStructure(slotSize);
        int requiredStaticRuns = segments.Count(static s => s.Kind == SlidePaintSegmentKind.StaticRaster);
        while (_staticRuns.Count > requiredStaticRuns)
        {
            StaticRunSlot stale = _staticRuns[^1];
            stale.Visual.Brush = null;
            _sharedSurfaces.ReleaseDeferred(stale.TakeHold());
            _staticRuns.RemoveAt(_staticRuns.Count - 1);
        }
        for (int i = 0; i < requiredStaticRuns; i++)
            _ = GetStaticRunVisual(i);
        HashSet<string> activeGlyphIds = segments
            .Where(static s => s.Kind == SlidePaintSegmentKind.DynamicGlyphs && !string.IsNullOrWhiteSpace(s.DynamicNodeId))
            .Select(static s => s.DynamicNodeId!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string staleId in _glyphSurfaces.Keys.Where(id => !activeGlyphIds.Contains(id)).ToArray())
        {
            _glyphSurfaces[staleId].Dispose();
            _glyphSurfaces.Remove(staleId);
        }
        var ordered = new List<Visual>();
        foreach (LiveNodeSlot background in _liveNodes.Where(static slot => slot.IsBackground))
            ordered.Add(background.Visual);
        foreach (SlidePaintSegment segment in segments)
        {
            switch (segment.Kind)
            {
                case SlidePaintSegmentKind.StaticRaster:
                    ordered.Add(_staticRuns[segment.StaticRunIndex].Visual);
                    break;
                case SlidePaintSegmentKind.LiveVideo when !string.IsNullOrWhiteSpace(segment.LiveNodeId):
                {
                    LiveNodeSlot? live = _liveNodes.FirstOrDefault(slot =>
                        string.Equals(slot.NodeKey, segment.LiveNodeId, StringComparison.OrdinalIgnoreCase));
                    if (live != null)
                        ordered.Add(live.Visual);
                    break;
                }
                case SlidePaintSegmentKind.DynamicGlyphs when !string.IsNullOrWhiteSpace(segment.DynamicNodeId):
                {
                    if (_glyphSurfaces.TryGetValue(segment.DynamicNodeId, out DynamicGlyphSurface? glyph))
                        ordered.Add(glyph.EnsureVisual(_compositor, slotSize));
                    break;
                }
            }
        }
        _root!.Children.RemoveAll();
        foreach (Visual visual in ordered)
            _root.Children.InsertAtTop(visual);
    }
    /// <summary>
    /// Reconciles live node visuals with the current bindings. Removes stale nodes and creates
    /// renderers per binding kind without rebinding on glyph ticks.
    /// </summary>
    public async Task ApplyLiveSurfacesAsync(
        IReadOnlyList<InSlideLiveSurfaceBinding> bindings,
        Vector2 slotSize,
        SlideScene scene,
        PixelSize renderSize,
        IReadOnlyList<SlidePaintSegment> segments,
        WinUiMediaSlotRegistry mediaSlots,
        CancellationToken cancellationToken)
    {
        EnsureStructure(slotSize);
        HashSet<string> activeKeys = bindings.Select(static b => b.NodeKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (int i = _liveNodes.Count - 1; i >= 0; i--)
        {
            if (!activeKeys.Contains(_liveNodes[i].NodeKey))
            {
                _liveNodes[i].Dispose();
                _liveNodes.RemoveAt(i);
            }
        }
        foreach (InSlideLiveSurfaceBinding binding in bindings.OrderBy(static b => b.ZOrder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            LiveNodeSlot slot = GetOrCreateLiveSlot(binding.NodeKey, binding.IsBackground);
            CompositionSurfaceBrush? brush = await ResolveBrushAsync(binding, slot, mediaSlots, scene, renderSize, slotSize, cancellationToken)
                .ConfigureAwait(true);
            if (brush == null)
                continue;
            slot.Visual.Brush = brush;
            slot.Visual.Opacity = 0f;
            ApplyNodeClip(slot.Visual, binding, scene, renderSize, slotSize);
            await WaitForFirstFrameAsync(binding, slot, cancellationToken).ConfigureAwait(true);
            slot.Visual.Opacity = (float)Math.Clamp(binding.Transform.Opacity, 0d, 1d);
        }
        ReconcileVisualOrder(segments, slotSize);
    }
    /// <summary>
    /// Updates dynamic glyph surfaces from provider tokens without rebuilding static batches or
    /// rebinding live players (REQ-OBJ-054, AC-OBJ-008).
    /// </summary>
    public void ApplyDynamicGlyphs(
        IReadOnlyDictionary<string, string> tokens,
        SlideScene scene,
        PixelSize renderSize,
        Vector2 slotSize,
        IReadOnlyList<SlidePaintSegment> segments)
    {
        EnsureStructure(slotSize);
        foreach (SlidePaintSegment segment in segments)
        {
            if (segment.Kind != SlidePaintSegmentKind.DynamicGlyphs
                || string.IsNullOrWhiteSpace(segment.DynamicNodeId))
            {
                continue;
            }
            SlideSceneNode? node = ScenePaintClassification.FindNodeById(scene, segment.DynamicNodeId);
            if (node is not DynamicTextSceneNode dynamicText)
                continue;
            if (!tokens.TryGetValue(segment.DynamicNodeId, out string? resolved)
                && !tokens.TryGetValue(dynamicText.Binding.ProviderId, out resolved))
            {
                resolved = string.IsNullOrWhiteSpace(dynamicText.Binding.Fallback)
                    ? dynamicText.Binding.ProviderId
                    : dynamicText.Binding.Fallback;
            }
            if (!_glyphSurfaces.TryGetValue(segment.DynamicNodeId, out DynamicGlyphSurface? surface))
            {
                surface = new DynamicGlyphSurface(_surfacePool, segment.DynamicNodeId);
                _glyphSurfaces[segment.DynamicNodeId] = surface;
            }
            surface.ApplyTokens(_compositor, dynamicText, resolved ?? string.Empty, scene, renderSize, slotSize);
        }
        ReconcileVisualOrder(segments, slotSize);
    }
    /// <summary>Clears live overlays, glyph surfaces, and static brushes.</summary>
    public void Clear()
    {
        foreach (StaticRunSlot run in _staticRuns)
        {
            run.Visual.Brush = null;
            _sharedSurfaces.ReleaseDeferred(run.TakeHold());
        }
        foreach (LiveNodeSlot live in _liveNodes)
            live.Dispose();
        _liveNodes.Clear();
        foreach (DynamicGlyphSurface glyph in _glyphSurfaces.Values)
            glyph.Dispose();
        _glyphSurfaces.Clear();
        foreach (InSlideWebSurface web in _webSurfaces.Values)
            web.Dispose();
        _webSurfaces.Clear();
        _root?.Children.RemoveAll();
    }
    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        Clear();
        _staticRuns.Clear();
        _root = null;
    }
    private async Task<CompositionSurfaceBrush?> ResolveBrushAsync(
        InSlideLiveSurfaceBinding binding,
        LiveNodeSlot slot,
        WinUiMediaSlotRegistry mediaSlots,
        SlideScene scene,
        PixelSize renderSize,
        Vector2 slotSize,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(binding.SharedBrushNodeKey))
        {
            LiveNodeSlot? shared = _liveNodes.FirstOrDefault(n =>
                string.Equals(n.NodeKey, binding.SharedBrushNodeKey, StringComparison.OrdinalIgnoreCase));
            return shared?.Visual.Brush as CompositionSurfaceBrush;
        }
        switch (binding.Kind)
        {
            case InSlideLiveSurfaceKind.Video when binding.Player != null:
            {
                VideoSurfaceRenderer video = slot.EnsureVideo(_compositor);
                return video.CreateBrush(binding.Player, binding.Fit);
            }
            case InSlideLiveSurfaceKind.LiveInput:
            {
                if (string.IsNullOrWhiteSpace(binding.LiveInputSourceId))
                    return null;
                InSlideLiveInputBinding liveInput = mediaSlots.GetOrCreateInSlideLiveInput(
                    binding.LiveInputSourceId,
                    _compositor);
                if (!ReferenceEquals(slot.LiveInputBinding, liveInput))
                {
                    slot.LiveInputBinding?.ReleaseReference();
                    liveInput.AddReference();
                    slot.LiveInputBinding = liveInput;
                }
                return await liveInput.Renderer.ConnectAsync(binding.LiveInputSourceId, binding.Fit, cancellationToken)
                    .ConfigureAwait(true);
            }
            case InSlideLiveSurfaceKind.Web:
            {
                if (_webAnchor == null || string.IsNullOrWhiteSpace(binding.WebUrl))
                    return null;
                if (!_webSurfaces.TryGetValue(binding.NodeKey, out InSlideWebSurface? web))
                {
                    web = new InSlideWebSurface(_compositor, _webAnchor);
                    _webSurfaces[binding.NodeKey] = web;
                    slot.WebSurface = web;
                }
                return await web.ConnectAsync(binding.WebUrl, cancellationToken).ConfigureAwait(true);
            }
            case InSlideLiveSurfaceKind.BackgroundEffect:
            {
                BackgroundEffectFill effect = slot.EnsureBackgroundEffect(_surfacePool, binding.NodeKey);
                Rect clipBounds = ResolveNodeClipBounds(binding, scene, renderSize, slotSize);
                CanvasBitmap? sample = binding.BackgroundSampleSource == BackgroundEffectSampleSource.BelowSlide
                    ? _captureBelowSlide?.Invoke(slotSize)
                    : null;
                effect.Refresh(
                    _compositor,
                    sample,
                    binding.BackgroundSampleSource,
                    binding.BackgroundInvert,
                    binding.BackgroundBlurRadius,
                    clipBounds);
                return effect.Brush;
            }
            case InSlideLiveSurfaceKind.SharedBrush:
                return binding.Brush;
            default:
                return binding.Brush;
        }
    }
    private async Task WaitForFirstFrameAsync(
        InSlideLiveSurfaceBinding binding,
        LiveNodeSlot slot,
        CancellationToken cancellationToken)
    {
        switch (binding.Kind)
        {
            case InSlideLiveSurfaceKind.Video when slot.Video != null:
                await slot.Video.WaitForFirstFrameAsync(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(true);
                break;
            case InSlideLiveSurfaceKind.LiveInput when slot.LiveInputBinding != null:
                await slot.LiveInputBinding.Renderer.WaitForFirstFrameAsync(TimeSpan.FromSeconds(2), cancellationToken)
                    .ConfigureAwait(true);
                break;
            case InSlideLiveSurfaceKind.Web when slot.WebSurface != null:
                await slot.WebSurface.WaitForFirstFrameAsync(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(true);
                break;
        }
    }
    private LiveNodeSlot GetOrCreateLiveSlot(string nodeKey, bool isBackground)
    {
        LiveNodeSlot? existing = _liveNodes.FirstOrDefault(n => string.Equals(n.NodeKey, nodeKey, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            existing.IsBackground = isBackground;
            return existing;
        }
        SpriteVisual visual = _compositor.CreateSpriteVisual();
        visual.Size = _root!.Size;
        visual.Opacity = 0f;
        var slot = new LiveNodeSlot(nodeKey, visual) { IsBackground = isBackground };
        _liveNodes.Add(slot);
        return slot;
    }
    private static void ApplyNodeClip(
        SpriteVisual visual,
        InSlideLiveSurfaceBinding binding,
        SlideScene scene,
        PixelSize renderSize,
        Vector2 slotSize)
    {
        (double scale, double offsetX, double offsetY) =
            SlideSceneFitter.ResolvePresentationFitTransform(scene.RenderSize, renderSize);
        SceneNodeTransform transform = binding.Transform;
        double left = offsetX + (transform.X * scale);
        double top = offsetY + (transform.Y * scale);
        double width = Math.Max(1, transform.Width * scale);
        double height = Math.Max(1, transform.Height * scale);
        if (binding.IsBackground)
        {
            visual.Offset = Vector3.Zero;
            visual.Clip = null;
            visual.Size = slotSize;
            return;
        }
        visual.Offset = new Vector3((float)left, (float)top, 0);
        visual.Size = new Vector2((float)width, (float)height);
        double radius = (transform.CornerRadius ?? 0) * scale;
        if (transform.ClipContent)
        {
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
        else
        {
            visual.Clip = null;
        }
    }
    private static Rect ResolveNodeClipBounds(
        InSlideLiveSurfaceBinding binding,
        SlideScene scene,
        PixelSize renderSize,
        Vector2 slotSize)
    {
        (double scale, double offsetX, double offsetY) =
            SlideSceneFitter.ResolvePresentationFitTransform(scene.RenderSize, renderSize);
        SceneNodeTransform transform = binding.Transform;
        double left = offsetX + (transform.X * scale);
        double top = offsetY + (transform.Y * scale);
        double width = Math.Max(1, transform.Width * scale);
        double height = Math.Max(1, transform.Height * scale);
        _ = slotSize;
        return new Rect(left, top, width, height);
    }
    private sealed class StaticRunSlot(SpriteVisual visual)
    {
        private SurfaceHold? _hold;

        public SpriteVisual Visual { get; } = visual;

        public SurfaceHold? ReplaceHold(SurfaceHold? next)
        {
            SurfaceHold? previous = _hold;
            _hold = next;
            return previous;
        }

        public SurfaceHold? TakeHold() => ReplaceHold(null);
    }
    private sealed class LiveNodeSlot : IDisposable
    {
        public LiveNodeSlot(string nodeKey, SpriteVisual visual)
        {
            NodeKey = nodeKey;
            Visual = visual;
        }
        public string NodeKey { get; }
        public SpriteVisual Visual { get; }
        public bool IsBackground { get; set; }
        public VideoSurfaceRenderer? Video { get; private set; }
        public InSlideLiveInputBinding? LiveInputBinding { get; set; }
        public InSlideWebSurface? WebSurface { get; set; }
        public BackgroundEffectFill? BackgroundEffect { get; private set; }
        public VideoSurfaceRenderer EnsureVideo(Compositor compositor) => Video ??= new VideoSurfaceRenderer(compositor);
        public BackgroundEffectFill EnsureBackgroundEffect(CompositionSurfacePool pool, string nodeKey) =>
            BackgroundEffect ??= new BackgroundEffectFill(pool, nodeKey);
        public void Dispose()
        {
            Video?.Dispose();
            Video = null;
            LiveInputBinding?.ReleaseReference();
            LiveInputBinding = null;
            WebSurface?.Dispose();
            WebSurface = null;
            BackgroundEffect?.Dispose();
            BackgroundEffect = null;
        }
    }
}
