#nullable enable

using ChurchPresenter.Adapters.Media.Pipeline;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.HostAdapter;
using ChurchPresenter.Backend.Rendering;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Composition;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;

using System.Numerics;

using Windows.Foundation;
using Windows.Media.Playback;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Composition-only per-screen output host built on the rendering core. Owns one
/// composition tree with one slot per <see cref="LayerId"/> the frames name (created on demand, ordered by the
/// frame's layer order, bottom to top), each slot a front/back <see cref="SpriteVisual"/>
/// pair for crossfades. A custom layer and the built-in layer of the same role are two slots (C734). Scenes rasterize via <see cref="SceneSurfaceRenderer"/>, video via
/// <see cref="VideoSurfaceRenderer"/> (MediaPlayer composition surface), still images via
/// Win2D bitmaps, and the mask layer via <see cref="LayerMaskCompositor"/>. Replaces the
/// XAML/Win2D split of the old CompositionScreenHost.
/// </summary>
public sealed class LayerStackHost : IDisposable
{
    private readonly Dictionary<LayerId, LayerSlot> _slots = new();

    // Layer ids of the last frame's content layers, bottom to top; the visual child order of _contentRoot follows it.
    private readonly List<LayerId> _stackOrder = [];
    private FrameworkElement? _hostElement;
    private GpuDeviceContext? _device;
    private SharedSurfaceCache? _surfaces;
    private SurfaceHold? _maskHold;
    private SceneSurfaceRenderer? _sceneRenderer;
    private ContainerVisual? _rootVisual;
    private ContainerVisual? _contentRoot;
    private LayerMaskCompositor? _mask;
    private CompositionSurfacePool? _surfacePool;
    private ScreenConfiguration? _configuration;
    private bool _isDetached;
    private Vector2? _lastResolvedSize;
    private RectangleClip? _rootBoundsClip;
    private RectangleClip? _contentBoundsClip;

    /// <summary>Compositor backing this host, when attached.</summary>
    public Compositor? Compositor { get; private set; }

    /// <summary>Whether the host is attached to a XAML element.</summary>
    public bool IsAttached => _rootVisual != null && !_isDetached;

    /// <summary>
    /// True once <see cref="Detach"/> has begun and the slot visuals are (being) disposed. Every
    /// async continuation that resumes on the UI thread must re-check this before touching a slot's
    /// <see cref="CompositionObject"/>, because a closed visual fail-fasts the process (0xC000027B).
    /// </summary>
    private bool IsTornDown => _isDetached || _rootVisual == null;

    /// <summary>Active screen configuration.</summary>
    public ScreenConfiguration? Configuration => _configuration;

    /// <summary>The root composition visual for this screen's canonical render, when attached.</summary>
    public ContainerVisual? RootVisual => _rootVisual;

    /// <summary>
    /// Returns the slide scene when a slide-role slot is visible with cached content. The built-in slide layer is
    /// preferred; otherwise the topmost custom layer with the slide role answers.
    /// </summary>
    public bool TryGetVisibleSlideScene(out SlideScene scene, out ISceneImageSource? images)
    {
        if (_slots.TryGetValue(new LayerId(BuiltInLayerIds.Slide), out LayerSlot? builtIn)
            && TryReadVisibleScene(builtIn, out scene, out images))
        {
            return true;
        }

        for (int index = _stackOrder.Count - 1; index >= 0; index--)
        {
            if (_slots.TryGetValue(_stackOrder[index], out LayerSlot? slot)
                && slot.Role == OutputLayerKind.Slide
                && TryReadVisibleScene(slot, out scene, out images))
            {
                return true;
            }
        }

        scene = SlideScene.Empty;
        images = null;
        return false;
    }

    private static bool TryReadVisibleScene(LayerSlot slot, out SlideScene scene, out ISceneImageSource? images)
    {
        if (slot.LastContent?.Scene is SlideScene slideScene && slot.Active.Opacity > 0.01f)
        {
            scene = slideScene;
            images = slot.LastContent.Images;
            return true;
        }

        scene = SlideScene.Empty;
        images = null;
        return false;
    }

    /// <summary>Whether a non-slide-role visual layer (media, live video, still image) is visible.</summary>
    public bool HasActiveNonSlideVisualLayer()
    {
        foreach (LayerSlot slot in _slots.Values)
        {
            if (slot.Role != OutputLayerKind.Slide
                && slot.LastContent is not null
                && slot.Active.Opacity > 0.01f)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Creates the slot of every content layer in <paramref name="layers"/> that has none, and orders the slot visuals
    /// bottom to top as the frame lists them. Mask and Audio layers have no slot. When the order is unchanged nothing
    /// is allocated and no visual moves.
    /// Requires: the host is attached.
    /// </summary>
    public void SynchronizeLayers(IReadOnlyList<RenderLayerDescriptor> layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (Compositor == null || _contentRoot == null || IsTornDown)
            return;

        foreach (RenderLayerDescriptor layer in layers)
        {
            if (HasSlot(layer.Role))
                EnsureSlot(layer.Layer, layer.Role);
        }

        if (!StackOrderMatches(layers))
            ReorderSlots(layers);
    }

    private static bool HasSlot(OutputLayerKind role) => role is not (OutputLayerKind.Mask or OutputLayerKind.Audio);

    private void EnsureSlot(LayerId id, OutputLayerKind role)
    {
        if (_slots.TryGetValue(id, out LayerSlot? existing))
        {
            existing.Role = role;
            CancelExit(existing);
            return;
        }

        Vector2 size = _rootVisual?.Size ?? ResolveSize(_configuration?.RenderSize);
        LayerSlot slot = LayerSlot.Create(Compositor!, _surfaces!, id, role, size);
        _contentRoot!.Children.InsertAtTop(slot.Root);
        _slots[id] = slot;
    }

    private bool StackOrderMatches(IReadOnlyList<RenderLayerDescriptor> layers)
    {
        int position = 0;
        foreach (RenderLayerDescriptor layer in layers)
        {
            if (!HasSlot(layer.Role))
                continue;

            if (position >= _stackOrder.Count || _stackOrder[position] != layer.Layer)
                return false;

            position++;
        }

        return position == _stackOrder.Count;
    }

    // Slots a frame does not list stay empty at the bottom; listed slots follow in frame order.
    // A slot that left the frame but still holds content is about to fade out (C734), so it keeps its place above its old lower neighbor.
    private void ReorderSlots(IReadOnlyList<RenderLayerDescriptor> layers)
    {
        List<LayerId> previous = [.. _stackOrder];
        _stackOrder.Clear();
        foreach (RenderLayerDescriptor layer in layers)
        {
            if (HasSlot(layer.Role) && !_stackOrder.Contains(layer.Layer))
                _stackOrder.Add(layer.Layer);
        }

        KeepLeavingSlots(previous);

        ContainerVisual contentRoot = _contentRoot!;
        contentRoot.Children.RemoveAll();
        foreach (KeyValuePair<LayerId, LayerSlot> pair in _slots)
        {
            if (!_stackOrder.Contains(pair.Key))
                contentRoot.Children.InsertAtTop(pair.Value.Root);
        }

        foreach (LayerId id in _stackOrder)
            contentRoot.Children.InsertAtTop(_slots[id].Root);
    }

    private void KeepLeavingSlots(List<LayerId> previous)
    {
        for (int index = 0; index < previous.Count; index++)
        {
            LayerId id = previous[index];
            if (!_stackOrder.Contains(id) && _slots.TryGetValue(id, out LayerSlot? leaving) && leaving.LastContent is not null)
                _stackOrder.Insert(PositionAboveLowerNeighbor(previous, index), id);
        }
    }

    // The index in _stackOrder just above the nearest layer below previous[index] that is still listed; 0 when none is.
    private int PositionAboveLowerNeighbor(List<LayerId> previous, int index)
    {
        for (int lower = index - 1; lower >= 0; lower--)
        {
            int position = _stackOrder.IndexOf(previous[lower]);
            if (position >= 0)
                return position + 1;
        }

        return 0;
    }

    /// <summary>Gets the layer ids that have a slot and are not in <paramref name="present"/>: the layers that left the frame.</summary>
    public IReadOnlyList<LayerId> LayersNotIn(IReadOnlySet<LayerId> present) =>
        _slots.Keys.Where(id => !present.Contains(id)).ToArray();

    /// <summary>
    /// Updates dynamic glyph tick surfaces on a visible slide slot without rebuilding static batches or
    /// rebinding in-slide players (REQ-OBJ-054). Runtime wiring calls this via
    /// <see cref="ChurchPresenter.Adapters.Rendering.Pipeline.ProgramRenderService.ApplyDynamicGlyphs"/>.
    /// </summary>
    public void ApplyDynamicGlyphs(
        LayerId layer,
        IReadOnlyDictionary<string, string> tokens)
    {
        if (!_slots.TryGetValue(layer, out LayerSlot? slot)
            || slot.SlideComposition == null
            || slot.LastContent?.Scene is not SlideScene scene
            || slot.LastContent.PaintSegments is not { Count: > 0 } segments)
        {
            return;
        }

        Vector2 displaySize = slot.Root.Size;
        PixelSize renderSize = _configuration?.RenderSize ?? new PixelSize(
            Math.Max(1, (int)Math.Round(displaySize.X)),
            Math.Max(1, (int)Math.Round(displaySize.Y)));
        slot.SlideComposition.ApplyDynamicGlyphs(tokens, scene, renderSize, displaySize, segments);
    }

    /// <summary>
    /// Creates a <see cref="CompositionVisualSurface"/> that captures this host's full canonical render
    /// tree, so audience/stage windows and the operator preview can paint it as a
    /// <see cref="CompositionSurfaceBrush"/> mirror (one compositor per UI thread makes the surface
    /// usable in any window on that thread). The source is this host's persistent root visual, so the
    /// surface always reflects the live render — video, crossfades, and mask included — with no second
    /// render. Returns <c>null</c> until the host is attached.
    /// </summary>
    public CompositionVisualSurface? CreateMirrorSurface()
    {
        if (Compositor == null || _rootVisual == null)
            return null;

        CompositionVisualSurface surface = Compositor.CreateVisualSurface();
        ConfigureMirrorSurface(surface);
        return surface;
    }

    /// <summary>Updates the capture size on an existing mirror surface after the root visual resizes.</summary>
    public void SynchronizeMirrorSurface(CompositionVisualSurface? surface)
    {
        if (surface == null || _rootVisual == null)
            return;

        ConfigureMirrorSurface(surface);
    }

    private void ConfigureMirrorSurface(CompositionVisualSurface surface)
    {
        if (_rootVisual == null)
            return;

        Vector2 size = _rootVisual.Size;
        surface.SourceVisual = _rootVisual;
        surface.SourceOffset = Vector2.Zero;
        surface.SourceSize = size;
    }

    /// <summary>Attaches the composition tree to a XAML host element.</summary>
    public void Attach(FrameworkElement hostElement)
    {
        ArgumentNullException.ThrowIfNull(hostElement);
        _isDetached = false;

        // Re-attach path: the composition tree was already built and is simply being re-parented onto a
        // (possibly new) host element on the same UI thread. The compositor is per-UI-thread, so visuals
        // created earlier remain valid children of any element on that thread. Re-parenting closes nothing,
        // so it cannot race the shared compositor's render walk (RoFailFast 0xC000027B).
        if (_rootVisual != null)
        {
            _hostElement = hostElement;
            ElementCompositionPreview.SetElementChildVisual(hostElement, _rootVisual);
            return;
        }

        _hostElement = hostElement;
        Compositor = ElementCompositionPreview.GetElementVisual(hostElement).Compositor;
        SharedGpuDevice shared = SharedGpuDevices.Acquire(Compositor);
        _device = shared.Device;
        _surfaces = shared.Surfaces;
        _surfacePool = new CompositionSurfacePool(_device);
        _sceneRenderer = new SceneSurfaceRenderer(_device);
        _device.RenderingDeviceReplaced += OnRenderingDeviceReplaced;

        Vector2 size = ResolveSize(_configuration?.RenderSize);
        _rootVisual = Compositor.CreateContainerVisual();
        _rootVisual.Size = size;
        _contentRoot = Compositor.CreateContainerVisual();
        _contentRoot.Size = size;
        _rootVisual.Children.InsertAtBottom(_contentRoot);
        _mask = new LayerMaskCompositor(Compositor, _contentRoot, size);
        _rootVisual.Children.InsertAtTop(_mask.MaskedPresentation);
        ApplyFrameBoundsClip();

        ElementCompositionPreview.SetElementChildVisual(hostElement, _rootVisual);

        if (_configuration != null)
            EnsureSurfaces(_configuration);
    }

    /// <summary>Detaches and disposes the composition tree.</summary>
    public void Detach()
    {
        // Signal all in-flight async continuations (CrossfadeAsync, FadeAsync, ClearLayerAsync)
        // to abandon visual access before we dispose the slots.
        _isDetached = true;

        // Unroot the composition tree synchronously so the compositor stops presenting these visuals and
        // IsAttached/IsTornDown immediately report detached.
        if (_hostElement != null)
            ElementCompositionPreview.SetElementChildVisual(_hostElement, null);
        _contentRoot?.Children.RemoveAll();
        _rootVisual?.Children.RemoveAll();

        // Capture the resources, then null all host fields up front so the host is fully detached even
        // before the deferred release runs (a stale Attach must build a fresh tree, not reuse these).
        List<LayerSlot> slots = _slots.Values.ToList();
        _slots.Clear();
        _stackOrder.Clear();
        GpuDeviceContext? device = _device;
        Compositor? compositor = Compositor;
        CompositionSurfacePool? surfacePool = _surfacePool;
        SharedSurfaceCache? surfaces = _surfaces;
        SurfaceHold? maskHold = _maskHold;
        if (device != null)
            device.RenderingDeviceReplaced -= OnRenderingDeviceReplaced;

        _mask = null;
        _contentRoot = null;
        _rootVisual = null;
        _device = null;
        _surfaces = null;
        _surfacePool = null;
        _maskHold = null;
        _sceneRenderer = null;
        Compositor = null;
        _hostElement = null;

        // Defer the native GPU/surface release until AFTER the compositor commits the unroot above.
        // Releasing slot sprite brushes and disposing the graphics device (which CLOSES their drawing
        // surfaces) in the same compositor frame as the unroot races the in-flight frame and fail-fasts
        // (RoFailFast 0xC000027B) - this is what crashed when navigating away from a Show preview with a
        // live slide. On the next Low-priority turn the unroot is committed and the render thread no longer
        // references these objects, so we can release brushes first, then dispose the device that owns
        // their surfaces.
        void ReleaseResources()
        {
            foreach (LayerSlot slot in slots)
                slot.Dispose();
            surfaces?.ReleaseDeferred(maskHold);
            surfacePool?.Clear();

            // The device is shared by every screen on the compositor (I159): this host only leaves it. The last host to leave closes it.
            if (device != null && compositor != null)
                SharedGpuDevices.Release(compositor);
        }

        DispatcherQueue? dispatcherQueue = DispatcherQueue.GetForCurrentThread() ?? App.MainWindow?.DispatcherQueue;
        if (dispatcherQueue != null)
            dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, ReleaseResources);
        else
            ReleaseResources();

        // NOTE: _isDetached intentionally stays true after Detach. Clearing it here would let an
        // in-flight animation/fade continuation (CompleteCrossfadeAsync, ClearLayerAsync) resume and
        // touch the just-disposed slot visuals, fail-fasting the process. Only Attach re-arms the host.
    }

    /// <summary>Creates or reconciles per-layer slot visuals for one screen.</summary>
    public void EnsureSurfaces(ScreenConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _configuration = configuration;
        if (Compositor == null || _contentRoot == null || _rootVisual == null)
            return;

        Vector2 size = ResolveSize(configuration.RenderSize);
        bool sizeChanged = _lastResolvedSize is { } previous && previous != size;
        _lastResolvedSize = size;
        _rootVisual.Size = size;
        _contentRoot.Size = size;
        _mask?.Resize(size);
        ApplyFrameBoundsClip();

        foreach (LayerSlot slot in _slots.Values)
            slot.Resize(size);

        if (sizeChanged)
            ReRasterizeAllLayers();
    }

    /// <summary>Re-draws every layer that still has cached content after the render size changed.</summary>
    private void ReRasterizeAllLayers()
    {
        if (IsTornDown)
            return;

        _sceneRenderer?.ClearDeviceCaches();
        _surfacePool?.Clear();
        foreach (LayerSlot slot in _slots.Values)
        {
            if (slot.LastContent is { } content)
                ReapplyContent(slot.Layer, content);
            if (slot.MaskScene is { } maskScene)
                ApplyLayerMaskScene(slot.Layer, maskScene);
        }
    }

    /// <summary>Renders a scene into a layer slot and transitions it in.</summary>
    public Task ApplySceneLayerAsync(
        LayerId layer,
        SlideScene scene,
        SceneRasterIdentity identity,
        LayerTransitionState transition,
        ISceneImageSource? images,
        IReadOnlyList<InSlideLiveSurfaceBinding>? liveSurfaces = null,
        WinUiMediaSlotRegistry? mediaSlots = null,
        Panel? webAnchor = null,
        IReadOnlyDictionary<string, string>? dynamicTokens = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scene);
        cancellationToken.ThrowIfCancellationRequested();
        if (_sceneRenderer == null || _surfaces == null || Compositor == null || !_slots.TryGetValue(layer, out LayerSlot? slot))
            return Task.CompletedTask;

        IReadOnlyList<SlidePaintSegment> segments = ScenePaintClassification.BuildPaintSegments(scene);
        bool hasDynamicGlyphs = segments.Any(static segment => segment.Kind == SlidePaintSegmentKind.DynamicGlyphs);
        bool layered = liveSurfaces is { Count: > 0 } || hasDynamicGlyphs;
        if (layered)
        {
            return ApplyLayeredSceneLayerAsync(
                slot,
                scene,
                identity,
                transition,
                images,
                liveSurfaces ?? [],
                segments,
                mediaSlots,
                webAnchor,
                dynamicTokens,
                cancellationToken);
        }

        slot.SettleTransition();
        slot.SetVideo(null);
        slot.SetLiveInput(null);
        slot.ClearSlideComposition();
        slot.LastContent = new SlotContent(scene, images, null, null) { Identity = identity };
        Vector2 displaySize = slot.Root.Size;
        PixelSize renderSize = _configuration?.RenderSize ?? new PixelSize(
            Math.Max(1, (int)Math.Round(displaySize.X)),
            Math.Max(1, (int)Math.Round(displaySize.Y)));
        RenderProfile profile = RenderProfileResolver.ForLiveOutput(
            renderSize,
            scene.RenderSize,
            RenderProfileResolver.StampFromScene(scene));
        SceneDrawOptions options = SceneDrawOptionsFactory.ForLiveOutput(profile, scene.RenderSize);
        SurfaceHold hold = _surfaces.Acquire(layer, identity, "scene", profile.TargetPixelSize);
        _sceneRenderer.RenderLiveToSharedSurface(_surfaces, hold, scene, slot.Inactive, displaySize, profile, images, options);
        _surfaces.ReleaseDeferred(slot.ReplaceHold(slot.Inactive, hold));
        return CrossfadeAsync(slot, transition, cancellationToken);
    }

    private async Task ApplyLayeredSceneLayerAsync(
        LayerSlot slot,
        SlideScene scene,
        SceneRasterIdentity identity,
        LayerTransitionState transition,
        ISceneImageSource? images,
        IReadOnlyList<InSlideLiveSurfaceBinding> liveSurfaces,
        IReadOnlyList<SlidePaintSegment> segments,
        WinUiMediaSlotRegistry? mediaSlots,
        Panel? webAnchor,
        IReadOnlyDictionary<string, string>? dynamicTokens,
        CancellationToken cancellationToken)
    {
        slot.SettleTransition();
        slot.SetVideo(null);
        slot.SetLiveInput(null);
        slot.LastContent = new SlotContent(scene, images, null, null)
        {
            Identity = identity,
            LiveSurfaces = liveSurfaces,
            PaintSegments = segments,
            MediaSlots = mediaSlots,
            WebAnchor = webAnchor,
            DynamicTokens = dynamicTokens,
        };

        Vector2 displaySize = slot.Root.Size;
        PixelSize renderSize = _configuration?.RenderSize ?? new PixelSize(
            Math.Max(1, (int)Math.Round(displaySize.X)),
            Math.Max(1, (int)Math.Round(displaySize.Y)));
        RenderProfile profile = RenderProfileResolver.ForLiveOutput(
            renderSize,
            scene.RenderSize,
            RenderProfileResolver.StampFromScene(scene));
        SceneDrawOptions baseOptions = SceneDrawOptionsFactory.ForLiveOutput(profile, scene.RenderSize, omitLiveNodes: true);

        SlideLayerComposition composition = slot.EnsureSlideComposition(
            Compositor!,
            _surfacePool!,
            webAnchor,
            CaptureBelowSlideSample);
        foreach (SlidePaintSegment segment in segments)
        {
            if (segment.Kind != SlidePaintSegmentKind.StaticRaster)
                continue;

            SceneDrawOptions runOptions = baseOptions
                .WithIncludeNodeIds(segment.NodeIds)
                .WithDrawSlideBackground(segment.DrawSlideBackground);
            composition.RenderStaticRun(
                _sceneRenderer!,
                slot.Layer,
                identity,
                segment.StaticRunIndex,
                scene,
                displaySize,
                profile,
                images,
                runOptions);
        }

        composition.ReconcileVisualOrder(segments, displaySize);
        slot.AttachSlideComposition(composition);
        slot.Front.Opacity = 0f;
        slot.Back.Opacity = 0f;
        slot.ReleaseSprites();
        slot.EnterFade = FadeOf(transition);

        if (mediaSlots != null && liveSurfaces.Count > 0)
        {
            await composition.ApplyLiveSurfacesAsync(
                    liveSurfaces,
                    displaySize,
                    scene,
                    renderSize,
                    segments,
                    mediaSlots,
                    cancellationToken)
                .ConfigureAwait(true);
        }

        if (dynamicTokens is { Count: > 0 })
        {
            composition.ApplyDynamicGlyphs(dynamicTokens, scene, renderSize, displaySize, segments);
        }
        else if (segments.Any(static segment => segment.Kind == SlidePaintSegmentKind.DynamicGlyphs))
        {
            composition.ApplyDynamicGlyphs(
                BuildFallbackDynamicTokens(scene, segments),
                scene,
                renderSize,
                displaySize,
                segments);
        }

        if (IsTornDown)
            return;

        if (IsAnimated(transition))
            await FadeAsync(composition.Root, 1f, transition.Duration, cancellationToken).ConfigureAwait(true);
        else
            composition.Root.Opacity = 1f;
    }

    private static Dictionary<string, string> BuildFallbackDynamicTokens(
        SlideScene scene,
        IReadOnlyList<SlidePaintSegment> segments)
    {
        Dictionary<string, string> tokens = new(StringComparer.OrdinalIgnoreCase);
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

            string fallback = string.IsNullOrWhiteSpace(dynamicText.Binding.Fallback)
                ? dynamicText.Binding.ProviderId
                : dynamicText.Binding.Fallback;
            tokens[segment.DynamicNodeId] = fallback;
            tokens.TryAdd(dynamicText.Binding.ProviderId, fallback);
        }

        return tokens;
    }

    private CanvasBitmap? CaptureBelowSlideSample(Vector2 slotSize)
    {
        // GPU readback of Media/Live Video into a CanvasBitmap is not wired yet.
        // Do not reparent slot visuals into a throwaway capture root: InsertAtBottom/InsertAtTop
        // would steal Live Video and Media off the output stack.
        _ = slotSize;
        return null;
    }

    /// <summary>Binds a media player surface into a layer slot and transitions it in.</summary>
    /// <param name="layer">Layer slot to bind the video surface into.</param>
    /// <param name="player">Media player whose frame-server output is composited.</param>
    /// <param name="fit">How the video frame is fitted within the slot.</param>
    /// <param name="transition">Enter transition applied once the first frame is ready.</param>
    /// <param name="startPlayback">
    /// Invoked after the frame-server surface is wired but before the enter transition, so
    /// playback can begin and produce a first frame while we wait, preventing an empty fade-in.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task ApplyVideoLayerAsync(
        LayerId layer,
        MediaPlayer player,
        string? fit,
        LayerTransitionState transition,
        Func<CancellationToken, Task>? startPlayback = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(player);
        cancellationToken.ThrowIfCancellationRequested();
        if (Compositor == null || !_slots.TryGetValue(layer, out LayerSlot? slot))
            return;

        slot.SettleTransition();
        slot.SetLiveInput(null);
        VideoSurfaceRenderer video = slot.EnsureVideo(Compositor);
        CompositionSurfaceBrush? brush = video.CreateBrush(player, fit);
        if (brush == null)
            return;

        slot.LastContent = new SlotContent(null, null, null, player) { Fit = fit };
        slot.Inactive.Brush = brush;

        if (startPlayback != null)
            await startPlayback(cancellationToken).ConfigureAwait(true);

        await video.WaitForFirstFrameAsync(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(true);

        // Guard: the host can be detached (and the slot disposed) while we awaited playback/first-frame.
        if (IsTornDown)
            return;

        await CrossfadeAsync(slot, transition, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Connects a live camera input into a layer slot and transitions it in.</summary>
    /// <param name="layer">Layer slot to bind the live input into.</param>
    /// <param name="sourceId">Live-input source id; null selects the first available color camera.</param>
    /// <param name="fit">How the live frame is fitted within the slot.</param>
    /// <param name="transition">Enter transition applied once the first frame is ready.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task ApplyLiveVideoLayerAsync(
        LayerId layer,
        string? sourceId,
        string? fit,
        LayerTransitionState transition,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Compositor == null || !_slots.TryGetValue(layer, out LayerSlot? slot))
            return;

        LiveInputSurfaceRenderer live = slot.EnsureLiveInput(Compositor);
        CompositionSurfaceBrush? brush = await live.ConnectAsync(sourceId, fit, cancellationToken).ConfigureAwait(true);
        if (brush == null)
            return;

        // Guard: the host can be detached (and the slot disposed) while we awaited the camera connect.
        if (IsTornDown)
            return;

        slot.SettleTransition();
        slot.SetVideo(null);
        slot.LastContent = new SlotContent(null, null, null, null) { Fit = fit, LiveSourceId = sourceId };
        slot.Inactive.Brush = brush;

        await live.WaitForFirstFrameAsync(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(true);

        if (IsTornDown)
            return;

        await CrossfadeAsync(slot, transition, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Loads a still image into a layer slot and transitions it in.</summary>
    public async Task ApplyImageLayerAsync(
        LayerId layer,
        string sourcePath,
        string? fit,
        LayerTransitionState transition,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        cancellationToken.ThrowIfCancellationRequested();
        if (_device == null || Compositor == null || !_slots.TryGetValue(layer, out LayerSlot? slot))
            return;

        SurfaceHold? hold = await CreateImageHoldAsync(sourcePath, fit, cancellationToken).ConfigureAwait(true);
        if (hold == null)
            return;

        // Guard: the host can be detached (and the slot disposed) while we awaited the bitmap load.
        if (IsTornDown)
        {
            slot.Surfaces.ReleaseDeferred(hold);
            return;
        }

        slot.SettleTransition();
        slot.SetVideo(null);
        slot.SetLiveInput(null);
        slot.LastContent = new SlotContent(null, null, sourcePath, null) { Fit = fit };
        slot.Inactive.Brush = hold.Brush;
        slot.Surfaces.ReleaseDeferred(slot.ReplaceHold(slot.Inactive, hold));
        await CrossfadeAsync(slot, transition, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Clears a layer slot, optionally fading it out first.</summary>
    public async Task ClearLayerAsync(
        LayerId layer,
        LayerTransitionState transition,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (layer.Value == BuiltInLayerIds.Mask)
        {
            _mask?.ApplyMask(null);
            return;
        }

        if (Compositor == null || !_slots.TryGetValue(layer, out LayerSlot? slot))
            return;

        if (IsAnimated(transition))
            await FadeAsync(slot.Active, 0f, transition.Duration, cancellationToken).ConfigureAwait(true);

        // Guard: if the host was detached while the fade ran the slot visuals are disposed.
        if (IsTornDown)
            return;

        slot.ClearContent();
    }

    /// <summary>
    /// Fades out a layer that left the frame, then removes its slot (C734). Returns true when the slot was removed, false when the exit was cancelled
    /// (the layer came back in a frame), or the layer has no slot.
    /// Requires: the layer is not in the current frame; the caller does not wait for the fade (the apply of the frame must not stall for it).
    /// Ensures: the fade uses the duration of the transition the layer entered with (its cue, layer default, or Show default transition); a cut, or an empty slot, removes the slot at once.
    /// Ensures: after the fade the slot visuals leave the tree and release their surfaces on a later turn, like <see cref="Detach"/>, so slots do not accumulate.
    /// Ensures: <see cref="SynchronizeLayers"/> with the layer in the frame cancels the exit: the old content is dropped and the layer starts again from empty. No second slot is created.
    /// </summary>
    public Task<bool> ExitLayerAsync(LayerId layer)
    {
        if (Compositor == null || IsTornDown || !_slots.TryGetValue(layer, out LayerSlot? slot) || slot.IsExiting)
            return Task.FromResult(false);

        TimeSpan fade = slot.LastContent is null ? TimeSpan.Zero : slot.EnterFade;
        if (fade <= TimeSpan.Zero)
        {
            RemoveSlot(slot);
            return Task.FromResult(true);
        }

        return RunExitAsync(slot, slot.BeginExit(), fade);
    }

    private async Task<bool> RunExitAsync(LayerSlot slot, int generation, TimeSpan fade)
    {
        // The whole slot fades (Root), so a crossfade that is still running does not leave one of the two sprites at full opacity.
        await FadeAsync(slot.Root, 0f, fade, CancellationToken.None).ConfigureAwait(true);

        // Guard: the host can be detached while the fade ran, and a frame can cancel the exit.
        if (IsTornDown || !slot.IsExitCurrent(generation))
            return false;

        RemoveSlot(slot);
        return true;
    }

    // Re-entry during the exit: stop the fade, drop the old content (it was on its way out), and show the slot at full opacity for the new content.
    private void CancelExit(LayerSlot slot)
    {
        if (!slot.IsExiting)
            return;

        slot.CancelExit();
        slot.Root.StopAnimation("Opacity");
        slot.ClearContent();
        slot.Root.Opacity = 1f;
    }

    // Takes the slot out of the tree at once and releases its surfaces on a later turn, after the compositor committed the removal.
    private void RemoveSlot(LayerSlot slot)
    {
        _slots.Remove(slot.Layer);
        _stackOrder.Remove(slot.Layer);
        _contentRoot?.Children.Remove(slot.Root);
        slot.ClearContent();

        DispatcherQueue? dispatcherQueue = DispatcherQueue.GetForCurrentThread() ?? App.MainWindow?.DispatcherQueue;
        if (dispatcherQueue != null)
            dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, slot.Dispose);
        else
            slot.Dispose();
    }

    /// <summary>
    /// Masks one layer's slot with an alpha scene, or removes its mask when <paramref name="maskScene"/> is null (C743).
    /// Ensures: only that slot is masked; the other slots and the stack mask of the Mask layer are unchanged.
    /// </summary>
    public void ApplyLayerMaskScene(LayerId layer, SlideScene? maskScene)
    {
        if (Compositor == null || IsTornDown || !_slots.TryGetValue(layer, out LayerSlot? slot))
            return;

        slot.MaskScene = maskScene;
        if (maskScene == null)
        {
            slot.Mask?.ApplyMask(null);
            slot.Surfaces.ReleaseDeferred(slot.ReplaceMaskHold(null));
            return;
        }

        SurfaceHold? hold = CreateMaskHold(maskScene, out CompositionSurfaceBrush? brush);
        if (hold != null && brush != null)
        {
            slot.EnsureMask(Compositor).ApplyMask(brush);
            slot.Surfaces.ReleaseDeferred(slot.ReplaceMaskHold(hold));
        }
    }

    /// <summary>Applies (or clears, when null) the mask layer from a compiled alpha scene.</summary>
    public void ApplyMaskScene(SlideScene? maskScene)
    {
        if (_mask == null || _sceneRenderer == null || Compositor == null)
            return;

        if (maskScene == null)
        {
            _mask.ApplyMask(null);
            _surfaces?.ReleaseDeferred(ExchangeMaskHold(null));
            return;
        }

        SurfaceHold? hold = CreateMaskHold(maskScene, out CompositionSurfaceBrush? maskBrush);
        if (hold != null && maskBrush != null)
        {
            _mask.ApplyMask(maskBrush);
            _surfaces?.ReleaseDeferred(ExchangeMaskHold(hold));
        }
    }

    private SurfaceHold? ExchangeMaskHold(SurfaceHold? next)
    {
        SurfaceHold? previous = _maskHold;
        _maskHold = next;
        return previous;
    }

    // Draws an alpha scene into a private surface and a stretch-to-fill brush the size of the host. The mask compositor owns the brush (it is not disposed with the hold).
    private SurfaceHold? CreateMaskHold(SlideScene maskScene, out CompositionSurfaceBrush? maskBrush)
    {
        maskBrush = null;
        if (_device == null || _surfaces == null || Compositor == null)
            return null;

        Vector2 size = _rootVisual?.Size ?? ResolveSize(_configuration?.RenderSize);
        var surfaceSize = new PixelSize(Math.Max(1, (int)size.X), Math.Max(1, (int)size.Y));
        (SlideScene fittedMask, UniformFitMetrics fit) = SlideSceneFitter.Uniform(maskScene, surfaceSize);
        SurfaceHold hold = _surfaces.AcquirePrivate(surfaceSize);
        CompositionDrawingSurface surface = hold.Surface;
        using (CanvasDrawingSession session = CanvasComposition.CreateDrawingSession(surface))
        {
            SceneSurfaceRenderer.ConfigureOutputDrawingSession(session);
            session.Clear(SceneColor.Transparent);
            if (fit.IsFullBleed)
                SceneSurfaceRenderer.Draw(session, fittedMask, options: SceneDrawOptions.Output);
            else
            {
                session.Clear(SceneColor.Transparent);
                Matrix3x2 previous = session.Transform;
                session.Transform = Matrix3x2.CreateTranslation((float)fit.OffsetX, (float)fit.OffsetY) * previous;
                try
                {
                    SceneSurfaceRenderer.Draw(session, fittedMask, options: SceneDrawOptions.Output);
                }
                finally
                {
                    session.Transform = previous;
                }
            }
        }

        maskBrush = Compositor.CreateSurfaceBrush(surface);
        maskBrush.Stretch = CompositionStretch.Fill;
        return hold;
    }

    // Loads a still image into a private surface; the hold carries the brush (disposed with the hold).
    private async Task<SurfaceHold?> CreateImageHoldAsync(
        string sourcePath,
        string? fit,
        CancellationToken cancellationToken)
    {
        SharedSurfaceCache? surfaces = _surfaces;
        if (_device == null || surfaces == null || Compositor == null)
            return null;

        PixelSize renderSize = _configuration?.RenderSize ?? PixelSize.FullHd;
        RenderProfile profile = RenderProfileResolver.ForLiveOutput(renderSize, renderSize);
        int decodeEdge = MediaDecodePolicy.ResolveMaxEdge(profile, renderSize);

        CanvasBitmap? bitmap = await SceneImageSourceFactory
            .LoadStillImageAtMaxEdgeAsync(_device.CanvasDevice, sourcePath, decodeEdge, cancellationToken)
            .ConfigureAwait(true);
        if (bitmap is null)
            return null;

        using (bitmap)
        {
            SurfaceHold hold = surfaces.AcquirePrivate(new PixelSize((int)Math.Ceiling(bitmap.Size.Width), (int)Math.Ceiling(bitmap.Size.Height)));
            CompositionDrawingSurface surface = hold.Surface;
            using (CanvasDrawingSession session = CanvasComposition.CreateDrawingSession(surface))
            {
                session.Clear(SceneColor.Transparent);
                session.DrawImage(bitmap);
            }

            CompositionSurfaceBrush brush = Compositor.CreateSurfaceBrush(surface);
            brush.Stretch = ResolveStretch(fit);
            brush.HorizontalAlignmentRatio = 0.5f;
            brush.VerticalAlignmentRatio = 0.5f;
            hold.Brush = brush;
            return hold;
        }
    }

    private Task CrossfadeAsync(LayerSlot slot, LayerTransitionState transition, CancellationToken cancellationToken)
    {
        if (Compositor == null || IsTornDown)
            return Task.CompletedTask;

        slot.EnterFade = FadeOf(transition);

        if (!IsAnimated(transition))
        {
            if (IsTornDown)
                return Task.CompletedTask;

            slot.Active.Opacity = 0f;
            slot.Inactive.Clip = null;
            slot.Inactive.Offset = Vector3.Zero;
            slot.Inactive.Scale = Vector3.One;
            slot.Inactive.Opacity = 1f;
            slot.SwapFrontBack();
            slot.ReleaseBack();
            return Task.CompletedTask;
        }

        int token = slot.Gate.Begin();
        Task animation = LayerTransitionAnimator.AnimateAsync(
            Compositor, slot.Inactive, slot.Active, slot.Root.Size, transition);
        return CompleteCrossfadeAsync(this, slot, animation, token);
    }

    private static async Task CompleteCrossfadeAsync(LayerStackHost host, LayerSlot slot, Task animation, int token)
    {
        await animation.ConfigureAwait(true);
        // Guard: if the host was detached while the animation ran the slot visuals are disposed.
        if (host.IsTornDown)
            return;

        // A newer take settled this crossfade (or the slot was cleared) while it ran: it already swapped front and back, so a second swap would fade out the new slide.
        if (!slot.Gate.Complete(token))
            return;

        slot.Active.Opacity = 0f;
        slot.SwapFrontBack();

        // The faded-out sprite no longer needs its surface: drop the brush now, and give the surface back on a later turn (C738).
        slot.ReleaseBack();
    }

    private Task FadeAsync(Visual visual, float toOpacity, TimeSpan duration, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Compositor == null || duration <= TimeSpan.Zero)
        {
            visual.Opacity = toOpacity;
            return Task.CompletedTask;
        }

        float seconds = (float)Math.Max(0.001, duration.TotalSeconds);
        TaskCompletionSource<object?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        CompositionScopedBatch batch = Compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        batch.Completed += (_, _) => completion.TrySetResult(null);
        visual.StartAnimation("Opacity", CreateFade(Compositor, toOpacity, seconds));
        batch.End();

        // The Completed event can fail to fire when the visual is detached or the compositor is
        // paused (hidden output window / suspended app); fall back to a timeout so a clear/fade can
        // never permanently stall the apply pipeline and freeze the UI.
        return CompleteFadeWithTimeoutAsync(completion.Task, duration + TimeSpan.FromSeconds(2));
    }

    private static async Task CompleteFadeWithTimeoutAsync(Task completion, TimeSpan timeout)
    {
        if (completion.IsCompleted)
        {
            await completion.ConfigureAwait(true);
            return;
        }

        Task winner = await Task.WhenAny(completion, Task.Delay(timeout)).ConfigureAwait(true);
        if (ReferenceEquals(winner, completion))
            await completion.ConfigureAwait(true);
    }

    private static ScalarKeyFrameAnimation CreateFade(Compositor compositor, float to, float seconds)
    {
        ScalarKeyFrameAnimation animation = compositor.CreateScalarKeyFrameAnimation();
        animation.InsertKeyFrame(1f, to);
        animation.Duration = TimeSpan.FromSeconds(seconds);
        return animation;
    }

    // The duration a layer fades out over when it leaves the frame: the duration of the transition it entered with, or zero (a cut) (C734).
    private static TimeSpan FadeOf(LayerTransitionState transition) => IsAnimated(transition) ? transition.Duration : TimeSpan.Zero;

    private static bool IsAnimated(LayerTransitionState transition) =>
        transition.Duration > TimeSpan.Zero
        && transition.Phase != LayerTransitionPhase.None
        && !string.Equals(transition.Type, "cut", StringComparison.OrdinalIgnoreCase);

    private static CompositionStretch ResolveStretch(string? fit) =>
        fit?.ToLowerInvariant() switch
        {
            "contain" or "uniform" => CompositionStretch.Uniform,
            "fill" or "stretch" => CompositionStretch.Fill,
            "none" => CompositionStretch.None,
            _ => CompositionStretch.UniformToFill,
        };

    private void OnRenderingDeviceReplaced(object? sender, EventArgs e)
    {
        FrameworkElement? hostElement = _hostElement;
        if (hostElement == null || IsTornDown)
            return;

        _ = hostElement.DispatcherQueue.TryEnqueue(() =>
        {
            // The device-replaced event can be raised on a background thread and the re-enqueued work
            // can run after Detach; re-check before re-rasterizing into the (now disposed) slots.
            if (IsTornDown)
                return;

            _sceneRenderer?.ClearDeviceCaches();
            foreach (LayerSlot slot in _slots.Values)
            {
                if (slot.LastContent is { } content)
                    ReapplyContent(slot.Layer, content);
                if (slot.MaskScene is { } maskScene)
                    ApplyLayerMaskScene(slot.Layer, maskScene);
            }
        });
    }

    private void ReapplyContent(LayerId layer, SlotContent content)
    {
        LayerTransitionState cut = LayerTransitionState.None;
        if (content.Scene != null)
            _ = ApplySceneLayerAsync(
                layer,
                content.Scene,
                content.Identity!.Value,
                cut,
                content.Images,
                content.LiveSurfaces,
                content.MediaSlots,
                content.WebAnchor,
                content.DynamicTokens);
        else if (content.Player != null)
            _ = ApplyVideoLayerAsync(layer, content.Player, content.Fit, cut);
        else if (content.ImagePath != null)
            _ = ApplyImageLayerAsync(layer, content.ImagePath, content.Fit, cut);
        else if (content.LiveSourceId != null)
            _ = ApplyLiveVideoLayerAsync(layer, content.LiveSourceId, content.Fit, cut);
    }

    /// <inheritdoc />
    public void Dispose() => Detach();

    private void ApplyFrameBoundsClip()
    {
        if (Compositor == null || _rootVisual == null || _contentRoot == null)
            return;

        float width = _rootVisual.Size.X;
        float height = _rootVisual.Size.Y;
        if (width <= 0 || height <= 0)
            return;

        RectangleClip rootClip = _rootBoundsClip ??= Compositor.CreateRectangleClip();
        rootClip.Left = 0;
        rootClip.Top = 0;
        rootClip.Right = width;
        rootClip.Bottom = height;
        _rootVisual.Clip = rootClip;

        RectangleClip contentClip = _contentBoundsClip ??= Compositor.CreateRectangleClip();
        contentClip.Left = 0;
        contentClip.Top = 0;
        contentClip.Right = width;
        contentClip.Bottom = height;
        _contentRoot.Clip = contentClip;
    }

    private static Vector2 ResolveSize(PixelSize? renderSize) =>
        renderSize == null
            ? new Vector2(1920, 1080)
            : new Vector2(Math.Max(1, renderSize.Width), Math.Max(1, renderSize.Height));

    private sealed record SlotContent(SlideScene? Scene, ISceneImageSource? Images, string? ImagePath, MediaPlayer? Player)
    {
        public SceneRasterIdentity? Identity { get; init; }

        public string? Fit { get; init; }

        public string? LiveSourceId { get; init; }

        public IReadOnlyList<InSlideLiveSurfaceBinding>? LiveSurfaces { get; init; }

        public IReadOnlyList<SlidePaintSegment>? PaintSegments { get; init; }

        public WinUiMediaSlotRegistry? MediaSlots { get; init; }

        public Panel? WebAnchor { get; init; }

        public IReadOnlyDictionary<string, string>? DynamicTokens { get; init; }
    }

    private sealed class LayerSlot : IDisposable
    {
        private bool _frontActive = true;

        private SurfaceHold? _frontHold;

        private SurfaceHold? _backHold;

        private SurfaceHold? _maskHold;

        private int _exitGeneration;

        /// <summary>Tells a finished crossfade whether it is still the slot's transition.</summary>
        public TransitionGate Gate { get; } = new();

        /// <summary>Ends a running crossfade at once, before the next take draws into the back sprite: the incoming slide becomes the front, the outgoing sprite drops its brush and surface.</summary>
        public void SettleTransition()
        {
            if (!Gate.Settle())
                return;

            StopAnimations(Front);
            StopAnimations(Back);
            SpriteVisual outgoing = Active;
            SpriteVisual incoming = Inactive;
            outgoing.Opacity = 0f;
            outgoing.Clip = null;
            outgoing.Offset = Vector3.Zero;
            outgoing.Scale = Vector3.One;
            incoming.Clip = null;
            incoming.Offset = Vector3.Zero;
            incoming.Scale = Vector3.One;
            incoming.Opacity = 1f;
            SwapFrontBack();
            ReleaseBack();
        }

        private LayerSlot(LayerId layer, OutputLayerKind role, ContainerVisual root, ContainerVisual content, SpriteVisual front, SpriteVisual back, SharedSurfaceCache surfaces)
        {
            Surfaces = surfaces;
            Layer = layer;
            Role = role;
            Root = root;
            Content = content;
            Front = front;
            Back = back;
        }

        public LayerId Layer { get; }

        /// <summary>The shared surface cache that holds the slot's surfaces.</summary>
        public SharedSurfaceCache Surfaces { get; }

        /// <summary>Makes <paramref name="next"/> the hold of <paramref name="visual"/> (Front or Back) and returns the hold it replaced. The caller sets the visual's brush first and gives the old hold to <see cref="SharedSurfaceCache.ReleaseDeferred"/>.</summary>
        public SurfaceHold? ReplaceHold(SpriteVisual visual, SurfaceHold? next)
        {
            ref SurfaceHold? field = ref (ReferenceEquals(visual, Front) ? ref _frontHold : ref _backHold);
            SurfaceHold? previous = field;
            field = next;
            return previous;
        }

        /// <summary>Makes <paramref name="next"/> the hold of the slot's own mask surface and returns the one it replaced.</summary>
        public SurfaceHold? ReplaceMaskHold(SurfaceHold? next)
        {
            SurfaceHold? previous = _maskHold;
            _maskHold = next;
            return previous;
        }

        /// <summary>Both sprites drop their brushes and surface holds (a layered slide draws through its own composition, so the plain sprites are idle).</summary>
        public void ReleaseSprites()
        {
            Front.Brush = null;
            Back.Brush = null;
            Surfaces.ReleaseDeferred(ReplaceHold(Front, null));
            Surfaces.ReleaseDeferred(ReplaceHold(Back, null));
        }

        /// <summary>After a transition: the sprite that is no longer shown drops its brush and its surface hold. The surface goes back to the shared cache on a later turn (C738).</summary>
        public void ReleaseBack()
        {
            SpriteVisual back = Inactive;
            back.Brush = null;
            Surfaces.ReleaseDeferred(ReplaceHold(back, null));
        }

        /// <summary>Behavior role of the layer, refreshed from each frame.</summary>
        public OutputLayerKind Role { get; set; }

        /// <summary>The slot's outer visual: the content, and the masked presentation while the layer has its own mask. It is what the host orders and fades out.</summary>
        public ContainerVisual Root { get; }

        /// <summary>Holds the front and back sprites and the slide composition. A per-layer mask flattens this visual (C743).</summary>
        public ContainerVisual Content { get; }

        public SpriteVisual Front { get; }

        public SpriteVisual Back { get; }

        public SpriteVisual Active => _frontActive ? Front : Back;

        public SpriteVisual Inactive => _frontActive ? Back : Front;

        public VideoSurfaceRenderer? Video { get; private set; }

        public LiveInputSurfaceRenderer? LiveInput { get; private set; }

        public SlotContent? LastContent { get; set; }

        /// <summary>Per-layer mask compositor, created on the first mask (C743).</summary>
        public LayerMaskCompositor? Mask { get; private set; }

        /// <summary>The alpha scene of the layer's own mask, kept to redraw it after a device loss. Null when the layer has no mask.</summary>
        public SlideScene? MaskScene { get; set; }

        /// <summary>The duration of the transition the layer last entered with. A layer that leaves the frame fades out over it (C734). Zero is a cut.</summary>
        public TimeSpan EnterFade { get; set; }

        /// <summary>True while the slot fades out after its layer left the frame.</summary>
        public bool IsExiting { get; private set; }

        public int BeginExit()
        {
            IsExiting = true;
            return ++_exitGeneration;
        }

        public void CancelExit()
        {
            IsExiting = false;
            _exitGeneration++;
        }

        public bool IsExitCurrent(int generation) => IsExiting && _exitGeneration == generation;

        public LayerMaskCompositor EnsureMask(Compositor compositor)
        {
            if (Mask != null)
                return Mask;

            Mask = new LayerMaskCompositor(compositor, Content, Root.Size);
            Root.Children.InsertAtTop(Mask.MaskedPresentation);
            return Mask;
        }

        /// <summary>Empties the slot: no brush, no video, no live input, no slide composition, no mask. Safe to call on an empty slot.</summary>
        public void ClearContent()
        {
            Gate.Reset();
            Active.Opacity = 0f;
            Inactive.Opacity = 0f;
            Active.Brush = null;
            Inactive.Brush = null;
            Surfaces.ReleaseDeferred(ReplaceHold(Front, null));
            Surfaces.ReleaseDeferred(ReplaceHold(Back, null));
            Surfaces.ReleaseDeferred(ReplaceMaskHold(null));
            SetVideo(null);
            SetLiveInput(null);
            ClearSlideComposition();
            Mask?.ApplyMask(null);
            MaskScene = null;
            LastContent = null;
        }

        public SlideLayerComposition? SlideComposition { get; private set; }

        public static LayerSlot Create(Compositor compositor, SharedSurfaceCache surfaces, LayerId layer, OutputLayerKind role, Vector2 size)
        {
            ContainerVisual root = compositor.CreateContainerVisual();
            root.Size = size;
            ContainerVisual content = compositor.CreateContainerVisual();
            content.Size = size;
            root.Children.InsertAtBottom(content);
            SpriteVisual front = compositor.CreateSpriteVisual();
            front.Size = size;
            front.Opacity = 1f;
            SpriteVisual back = compositor.CreateSpriteVisual();
            back.Size = size;
            back.Opacity = 0f;
            content.Children.InsertAtBottom(back);
            content.Children.InsertAtTop(front);
            return new LayerSlot(layer, role, root, content, front, back, surfaces);
        }

        public void Resize(Vector2 size)
        {
            Root.Size = size;
            Content.Size = size;
            Front.Size = size;
            Back.Size = size;
            Mask?.Resize(size);
        }

        public VideoSurfaceRenderer EnsureVideo(Compositor compositor) => Video ??= new VideoSurfaceRenderer(compositor);

        public LiveInputSurfaceRenderer EnsureLiveInput(Compositor compositor) =>
            LiveInput ??= new LiveInputSurfaceRenderer(compositor);

        public void SetVideo(VideoSurfaceRenderer? video)
        {
            if (ReferenceEquals(Video, video))
                return;

            Video?.Dispose();
            Video = video;
        }

        public void SetLiveInput(LiveInputSurfaceRenderer? liveInput)
        {
            if (ReferenceEquals(LiveInput, liveInput))
                return;

            LiveInput?.Dispose();
            LiveInput = liveInput;
        }

        public SlideLayerComposition EnsureSlideComposition(
            Compositor compositor,
            CompositionSurfacePool surfacePool,
            Panel? webAnchor,
            Func<Vector2, CanvasBitmap?>? captureBelowSlide)
        {
            SlideComposition ??= new SlideLayerComposition(compositor, surfacePool, Surfaces, webAnchor, captureBelowSlide);
            return SlideComposition;
        }

        public void AttachSlideComposition(SlideLayerComposition composition)
        {
            if (Content.Children.Contains(composition.Root))
                return;

            Content.Children.InsertAtTop(composition.Root);
            composition.Root.Size = Root.Size;
        }

        public void ClearSlideComposition()
        {
            if (SlideComposition == null)
                return;

            if (Content.Children.Contains(SlideComposition.Root))
                Content.Children.Remove(SlideComposition.Root);

            SlideComposition.Dispose();
            SlideComposition = null;
        }

        public void SwapFrontBack() => _frontActive = !_frontActive;

        public void Dispose()
        {
            // IMPORTANT: this runs from LayerStackHost.Detach's DEFERRED release, on a Low-priority turn
            // AFTER the host's visual tree has been unrooted and that unroot committed by the compositor.
            // At that point the render thread no longer references these visuals, so it is safe to stop
            // animations and release the surface brush references. Releasing the brushes here (before the
            // owning graphics device is disposed) prevents a live brush from referencing a closed drawing
            // surface, which is what fail-fasts (RoFailFast / 0xC000027B). Do NOT call this while the host
            // is still attached/rooted - that synchronous brush release is what the older code crashed on.
            StopAnimations(Front);
            StopAnimations(Back);
            Front.Brush = null;
            Back.Brush = null;
            Surfaces.ReleaseDeferred(ReplaceHold(Front, null));
            Surfaces.ReleaseDeferred(ReplaceHold(Back, null));
            Surfaces.ReleaseDeferred(ReplaceMaskHold(null));

            Video?.Dispose();
            LiveInput?.Dispose();
            ClearSlideComposition();
            Mask?.Dispose();
        }

        private static void StopAnimations(SpriteVisual visual)
        {
            visual.StopAnimation("Opacity");
            visual.StopAnimation("Offset");
            visual.StopAnimation("Scale");
        }
    }
}
