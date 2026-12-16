#nullable enable

using System.Numerics;

using ChurchPresenter.Adapters.FileSystem;
using ChurchPresenter.Adapters.Media.Pipeline;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Pipeline.HostAdapter;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Services.Output;
using ChurchPresenter.Controls.Rendering.Engine;

using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Adapters.Rendering.Pipeline;

/// <summary>
/// The single canonical-render host for every logical output screen. Implements both the audience and
/// stage host-adapter contracts: the unified pipeline applies each screen's frame here exactly once, and
    /// every consumer (audience window, stage window, operator preview) is a passive
    /// <see cref="CompositionVisualSurface"/> mirror obtained via <see cref="GetScreenSurface"/>.
/// Ensures: at most one screen binding and one <see cref="LayerStackHost"/> per screen id, at the configured <c>RenderSize</c> (REQ-RND-008, I34).
/// Ensures: the only place in the host that creates a <see cref="LayerStackHost"/> (verifier: <c>RenderingStructureTests.I34_*</c>).
/// </summary>
public sealed class ProgramRenderService : IProgramRenderService, IAudienceHostAdapter, IStageHostAdapter
{
    private readonly object _gate = new();
    private readonly Dictionary<string, ScreenBinding> _screens = new(StringComparer.OrdinalIgnoreCase);
    private readonly WinUiMediaSlotRegistry _mediaSlots;
    private readonly IBundleAssetCacheService _assetCache;
    private readonly IOutputTopologyService _topology;
    private readonly IMaskAssetCatalog _maskAssets;
    private WinUiPlaybackClockSurfaceHost? _clockSurfaces;

    private Panel? _anchor;
    private DispatcherQueue? _dispatcher;

    /// <summary>Initializes the render service with the shared media slot registry.</summary>
    public ProgramRenderService(WinUiMediaSlotRegistry mediaSlots, IBundleAssetCacheService assetCache, IOutputTopologyService topology, IMaskAssetCatalog maskAssets)
    {
        _maskAssets = maskAssets ?? throw new ArgumentNullException(nameof(maskAssets));
        _mediaSlots = mediaSlots ?? throw new ArgumentNullException(nameof(mediaSlots));
        _assetCache = assetCache ?? throw new ArgumentNullException(nameof(assetCache));
        _topology = topology ?? throw new ArgumentNullException(nameof(topology));
        _topology.Changed += OnTopologyChanged;
    }

    /// <inheritdoc />
    public event EventHandler? ScreensChanged;

    /// <inheritdoc />
    public event EventHandler<string>? ScreenContentChanged;

    /// <inheritdoc />
    public event EventHandler<HostHealthEvent>? HostHealthRaised;

    /// <inheritdoc />
    public void Initialize(Panel anchor)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        _anchor = anchor;
        _dispatcher = anchor.DispatcherQueue ?? App.MainWindow?.DispatcherQueue;
        _clockSurfaces ??= new WinUiPlaybackClockSurfaceHost(anchor);
    }

    /// <inheritdoc />
    public CompositionVisualSurface? GetScreenSurface(string screenId)
    {
        if (string.IsNullOrWhiteSpace(screenId))
            return null;

        lock (_gate)
            return _screens.TryGetValue(screenId, out ScreenBinding? binding) ? binding.Surface : null;
    }

    /// <inheritdoc />
    public PixelSize GetScreenRenderSize(string screenId)
    {
        ScreenBinding? binding = Resolve(screenId);
        return binding?.Configuration?.RenderSize is { IsConfigured: true } size
            ? size
            : PixelSize.FullHd;
    }

    /// <inheritdoc />
    public bool TryGetVisibleSlideScene(string screenId, out SlideScene scene, out ISceneImageSource? images)
    {
        ScreenBinding? binding = Resolve(screenId);
        if (binding?.Host.TryGetVisibleSlideScene(out scene, out images) == true)
            return true;

        scene = SlideScene.Empty;
        images = null;
        return false;
    }

    /// <inheritdoc />
    public bool HasActiveNonSlideVisualLayer(string screenId)
    {
        ScreenBinding? binding = Resolve(screenId);
        return binding?.Host.HasActiveNonSlideVisualLayer() == true;
    }

    /// <inheritdoc />
    public void Subscribe(string screenId, RenderProfile profile, Action<CompositionVisualSurface> callback)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(screenId);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(callback);
        // Stub for future Stream/Lobby/NDI transports; passive mirrors use GetScreenSurface.
    }

    /// <inheritdoc />
    public Task ApplyFrameAsync(AudienceRenderFrame frame, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ScreenBinding? binding = Resolve(frame.ScreenId);
        if (binding is null || !binding.Host.IsAttached)
            return Task.CompletedTask;

        return RunOnHostAsync(binding, async () =>
        {
            if (!binding.Host.IsAttached)
                return;

            // The frame lists layers bottom to top; the host draws that order, keyed by LayerId (C734, I156).
            binding.Host.SynchronizeLayers(frame.Layers);
            HashSet<LayerId> present = [];
            foreach (RenderLayerDescriptor layer in frame.Layers)
            {
                if (layer.Role == OutputLayerKind.Audio)
                    continue;
                present.Add(layer.Layer);
                await ApplyLayerSafeAsync(binding, frame.ScreenId, layer, cancellationToken).ConfigureAwait(true);
            }

            ClearAbsentLayers(binding, present);
            RaiseHealth(HostHealthSeverity.Healthy, $"Applied frame to {frame.ScreenId}.");
            ScheduleScreenContentChanged(binding, frame.ScreenId);
        }, cancellationToken);
    }

    /// <inheritdoc />
    public Task ApplyFrameAsync(StageRenderFrame frame, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ScreenBinding? binding = Resolve(frame.ScreenId);
        if (binding is null || !binding.Host.IsAttached)
            return Task.CompletedTask;

        return RunOnHostAsync(binding, async () =>
        {
            if (!binding.Host.IsAttached)
                return;

            // A stage frame carries payloads only; each maps to its built-in layer and stacks in canonical role order.
            List<RenderLayerDescriptor> stageLayers = OutputLayerStack
                .OrderByStack(
                    frame.Payloads.Select(static payload => new RenderLayerDescriptor
                    {
                        Layer = BuiltInLayerIds.For(MapPayloadKind(payload)),
                        Role = MapPayloadKind(payload),
                        Payload = payload,
                        IsVisible = true,
                    }),
                    static descriptor => descriptor.Role)
                .ToList();
            binding.Host.SynchronizeLayers(stageLayers);
            HashSet<LayerId> present = [];
            foreach (RenderLayerDescriptor layer in stageLayers)
            {
                if (layer.Role == OutputLayerKind.Audio)
                    continue;
                present.Add(layer.Layer);
                await ApplyLayerSafeAsync(binding, frame.ScreenId, layer, cancellationToken).ConfigureAwait(true);
            }

            ClearAbsentLayers(binding, present);
            RaiseHealth(HostHealthSeverity.Healthy, $"Applied stage frame to {frame.ScreenId}.");
            ScheduleScreenContentChanged(binding, frame.ScreenId);
        }, cancellationToken);
    }

    /// <inheritdoc />
    public Task EnsureSurfacesAsync(ScreenConfiguration configuration, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        cancellationToken.ThrowIfCancellationRequested();

        if (!configuration.RenderSize.IsConfigured)
            return Task.CompletedTask;

        DispatcherQueue? dispatcher = _dispatcher;
        if (_anchor is null || dispatcher is null)
            return Task.CompletedTask;

        return RunOnDispatcherAsync(dispatcher, () =>
        {
            EnsureScreenHost(configuration);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <inheritdoc />
    public async Task ShutdownAsync(string reason, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ScreenBinding[] bindings;
        lock (_gate)
        {
            bindings = _screens.Values.ToArray();
            _screens.Clear();
        }

        foreach (ScreenBinding binding in bindings)
        {
            await RunOnHostAsync(binding, () =>
            {
                if (binding.Element is not null && _anchor is not null)
                    _anchor.Children.Remove(binding.Element);
                binding.Host.Detach();
                return Task.CompletedTask;
            }, cancellationToken).ConfigureAwait(false);
        }

        if (_dispatcher is not null)
        {
            await RunOnDispatcherAsync(_dispatcher, () =>
            {
                _clockSurfaces?.Clear();
                return Task.CompletedTask;
            }, cancellationToken).ConfigureAwait(false);
        }

        await _mediaSlots.ClearAsync().ConfigureAwait(false);

        RaiseScreensChanged();
        RaiseHealth(HostHealthSeverity.Healthy, string.IsNullOrWhiteSpace(reason) ? "Render service shutdown." : reason);
    }

    /// <inheritdoc />
    public async Task<IMediaSlotBinding?> BindMediaSlotAsync(
        LayerSlotId slotId,
        RenderPayloadDescriptor payload,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (payload.Detail is not MediaRenderPayload media
            || string.IsNullOrWhiteSpace(media.Media.ResolvedSourcePath))
        {
            return null;
        }

        // One player for each (layer, take): a retake gets a new player (I159).
        WinUiMediaSlotAdapter binding = _mediaSlots.GetOrCreate(
            slotId, payload.TakeId, payload.Id, media.Media.ResolvedSourcePath, media.Media.Loop);

        bool videoFrames = IsVideoMedia(media.Media);
        if (!(binding.IsBoundTo(media.Media.ResolvedSourcePath, media.Media.Loop) && binding.IsReady))
        {
            double volume = media.Media.Muted ? 0 : 1;
            if (videoFrames)
            {
                await binding.PreloadAsync(
                    media.Media.ResolvedSourcePath,
                    media.Media.Loop,
                    volume,
                    VideoPrebindReadyTimeout,
                    cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await binding.BindAsync(
                    media.Media.ResolvedSourcePath,
                    loop: media.Media.Loop,
                    volume: volume,
                    startPlayback: true,
                    enableVideoFrameServer: false,
                    cancellationToken).ConfigureAwait(false);
            }
        }

        await AttachPlaybackClockSurfaceAsync(slotId, binding, videoFrames, cancellationToken).ConfigureAwait(false);

        // A player without video frames has no outgoing transition to wait for, so the older takes go now. A video layer releases them after the crossfade (ApplyLayerAsync).
        if (!videoFrames)
            await _mediaSlots.ReleaseBeforeAsync(slotId, payload.TakeId).ConfigureAwait(false);

        return binding;
    }

    /// <inheritdoc />
    public Task UnbindMediaSlotAsync(LayerSlotId slotId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ScreenBinding? binding = Resolve(slotId.ScreenId);
        if (binding is null)
        {
            DetachClockSurface(slotId);
            return _mediaSlots.ReleaseBeforeAsync(slotId, long.MaxValue);
        }

        return RunOnHostAsync(binding, async () =>
        {
            binding.LastPayloadKeys.Remove(slotId.Layer);
            binding.AppliedLayers.Remove(slotId.Layer);
            _clockSurfaces?.Detach(slotId);
            await _mediaSlots.ReleaseBeforeAsync(slotId, long.MaxValue).ConfigureAwait(true);
        }, cancellationToken);
    }

    // ── Screen host lifecycle ─────────────────────────────────────────────────

    private void EnsureScreenHost(ScreenConfiguration configuration)
    {
        if (_anchor is null || !configuration.RenderSize.IsConfigured)
            return;

        ScreenBinding? existing = Resolve(configuration.ScreenId);
        if (existing is not null)
        {
            PixelSize previousSize = existing.Configuration?.RenderSize ?? PixelSize.FullHd;
            existing.Configuration = configuration;
            bool resized = !previousSize.Equals(configuration.RenderSize);
            if (resized)
                existing.ClearLayerCache();
            existing.Host.EnsureSurfaces(configuration);
            existing.Host.SynchronizeMirrorSurface(existing.Surface);
            if (resized)
                RaiseScreensChanged();
            return;
        }

        // The per-screen host element is a full-size, always-laid-out child of the (opacity-0) anchor.
        // It is present and composing so the canonical render ticks continuously; a collapsed/0x0/
        // off-screen element would not render and the mirror surface would be blank.
        // The per-screen host is a compositor donor on the (opacity-0) anchor. Composition
        // tree size is RenderSize (see LayerStackHost), independent of this XAML element's layout.
        var element = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            IsHitTestVisible = false,
        };
        _anchor.Children.Add(element);

        var host = new LayerStackHost();
        host.EnsureSurfaces(configuration);
        host.Attach(element);
        host.EnsureSurfaces(configuration);
        CompositionVisualSurface? surface = host.CreateMirrorSurface();

        DispatcherQueue dispatcher = _dispatcher ?? element.DispatcherQueue;
        var binding = new ScreenBinding(configuration.ScreenId, host, dispatcher)
        {
            Configuration = configuration,
            Surface = surface,
            Element = element,
        };

        lock (_gate)
            _screens[configuration.ScreenId] = binding;

        RaiseScreensChanged();
    }

    private void RaiseScreensChanged() => ScreensChanged?.Invoke(this, EventArgs.Empty);

    // ── Topology re-sync (screens created, removed, or resized live) ──────────

    private void OnTopologyChanged(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;
        DispatcherQueue? dispatcher = _dispatcher;
        if (_anchor is null || dispatcher is null)
            return;

        dispatcher.TryEnqueue(SyncScreensFromTopology);
    }

    private void SyncScreensFromTopology()
    {
        IReadOnlyCollection<OutputScreen> screens = _topology.GetSnapshot().Screens.Values.ToArray();
        foreach (OutputScreen screen in screens)
        {
            EnsureScreenHost(new ScreenConfiguration
            {
                ScreenId = screen.Id,
                RenderSize = screen.RenderSize,
                IsStage = screen.Kind == OutputScreenKind.Stage,
            });
        }

        HashSet<string> configured = screens.Select(static screen => screen.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        ScreenBinding[] stale;
        lock (_gate)
            stale = _screens.Values.Where(binding => !configured.Contains(binding.ScreenId)).ToArray();

        foreach (ScreenBinding binding in stale)
            RemoveScreenHost(binding);
    }

    private void RemoveScreenHost(ScreenBinding binding)
    {
        lock (_gate)
            _screens.Remove(binding.ScreenId);

        if (binding.Element is not null)
            _anchor?.Children.Remove(binding.Element);
        binding.Host.Detach();
        _ = ReleaseScreenPlayersAsync(binding.ScreenId);
        RaiseScreensChanged();
    }

    // The screen left the topology: it no longer holds the shared layer or in-slide players (I159). A player is disposed only when its last screen left.
    private async Task ReleaseScreenPlayersAsync(string screenId)
    {
        try
        {
            await _mediaSlots.ReleaseScreenAsync(screenId).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            RaiseHealth(HostHealthSeverity.Degraded, $"Releasing the players of screen {screenId} failed: {ex.Message}");
        }
    }

    private void RaiseScreenContentChanged(string screenId)
    {
        if (!string.IsNullOrWhiteSpace(screenId))
            ScreenContentChanged?.Invoke(this, screenId);
    }

    private void ScheduleScreenContentChanged(ScreenBinding binding, string screenId)
    {
        if (string.IsNullOrWhiteSpace(screenId))
            return;

        if (!binding.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Normal, () =>
                RaiseScreenContentChanged(screenId)))
        {
            RaiseScreenContentChanged(screenId);
        }
    }

    // ── Layer apply (shared by audience and stage frames) ─────────────────────

    // A layer that left the frame (a Look hides it, the stack drops it) fades out over the transition it entered with, then the host removes its slot (C734).
    // The fade does not hold up the frame apply. A frame that lists the layer again cancels the exit in LayerStackHost.SynchronizeLayers.
    private void ClearAbsentLayers(ScreenBinding binding, HashSet<LayerId> present)
    {
        if (!binding.Host.IsAttached)
            return;

        foreach (LayerId layer in binding.Host.LayersNotIn(present))
        {
            binding.AppliedLayers.Remove(layer);
            binding.LastPayloadKeys.Remove(layer);
            _ = ExitAbsentLayerAsync(binding, layer);
        }
    }

    private async Task ExitAbsentLayerAsync(ScreenBinding binding, LayerId layer)
    {
        try
        {
            // True means the slot is gone. After a cancelled exit the layer is back, so its players stay.
            if (await binding.Host.ExitLayerAsync(layer).ConfigureAwait(true))
                await _mediaSlots.ReleaseBeforeAsync(LayerSlotId.For(binding.ScreenId, layer), long.MaxValue).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            RaiseHealth(HostHealthSeverity.Degraded, $"Exiting the {layer} layer on {binding.ScreenId} failed: {ex.Message}");
        }
    }

    private async Task ApplyLayerSafeAsync(
        ScreenBinding binding,
        string screenId,
        RenderLayerDescriptor layer,
        CancellationToken cancellationToken)
    {
        try
        {
            await ApplyLayerAsync(binding, screenId, layer, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            binding.AppliedLayers.Remove(layer.Layer);
            binding.LastPayloadKeys.Remove(layer.Layer);
            RaiseHealth(HostHealthSeverity.Degraded, $"Failed applying {layer.Layer} layer to {screenId}: {ex.Message}");
        }
    }

    private async Task ApplyLayerAsync(
        ScreenBinding binding,
        string screenId,
        RenderLayerDescriptor layer,
        CancellationToken cancellationToken)
    {
        if (layer.Role == OutputLayerKind.Mask)
        {
            ApplyMaskLayer(binding, layer);
            return;
        }

        bool cleared = layer.ClearState != LayerClearState.None || layer.IsSuppressed || !layer.IsVisible;
        if (cleared)
        {
            await ClearAppliedLayerAsync(binding, layer, cancellationToken).ConfigureAwait(true);
            return;
        }

        string stateKey = RenderLayerStateKey.Build(layer, binding.Configuration?.RenderSize);
        if (binding.LastPayloadKeys.TryGetValue(layer.Layer, out string? previous)
            && string.Equals(previous, stateKey, StringComparison.Ordinal))
        {
            TryApplyCachedGlyphTokens(screenId, layer);
            return;
        }

        if (await TryApplyPayloadAsync(binding, screenId, layer, cancellationToken).ConfigureAwait(true))
        {
            binding.AppliedLayers.Add(layer.Layer);
            binding.LastPayloadKeys[layer.Layer] = stateKey;
            ApplyLayerMask(binding, layer);

            // The new content is on screen, so the players of older takes are no longer needed (I159). A media payload keeps the player of its own take.
            long keepTake = layer.Payload.Detail is MediaRenderPayload ? layer.Payload.TakeId : long.MaxValue;

            // A slide keeps the in-slide players of its own take (shared by the screens, I159); every older take of the layer is released.
            long keepInSlide = TryResolveScene(layer.Payload.Detail, out _) ? layer.Payload.TakeId : long.MaxValue;
            await _mediaSlots.ReleaseBeforeAsync(LayerSlotId.For(screenId, layer.Layer), keepTake, keepInSlide).ConfigureAwait(true);
            return;
        }

        await ClearAppliedLayerAsync(binding, layer, cancellationToken).ConfigureAwait(true);
    }

    // The layer's own route mask masks this layer's slot only (C743). No mask id removes the mask. Only vector (scene) masks draw; an image mask draws nothing, like the Mask layer.
    private void ApplyLayerMask(ScreenBinding binding, RenderLayerDescriptor layer)
    {
        SlideScene? scene = string.IsNullOrWhiteSpace(layer.MaskId) ? null : _maskAssets.Resolve(layer.MaskId)?.Scene;
        binding.Host.ApplyLayerMaskScene(layer.Layer, scene);
    }

    private static void ApplyMaskLayer(ScreenBinding binding, RenderLayerDescriptor layer)
    {
        SlideScene? maskScene = null;
        bool hasMask = layer.IsVisible && !layer.IsSuppressed
            && TryResolveScene(layer.Payload.Detail, out SlideScene resolvedMask) && (maskScene = resolvedMask) is not null;
        binding.Host.ApplyMaskScene(maskScene);
        if (hasMask)
            binding.AppliedLayers.Add(layer.Layer);
        else
            binding.AppliedLayers.Remove(layer.Layer);
    }

    private async Task ClearAppliedLayerAsync(
        ScreenBinding binding,
        RenderLayerDescriptor layer,
        CancellationToken cancellationToken)
    {
        await binding.Host.ClearLayerAsync(layer.Layer, layer.Transition, cancellationToken).ConfigureAwait(true);
        binding.AppliedLayers.Remove(layer.Layer);
        binding.LastPayloadKeys.Remove(layer.Layer);

        // A cleared layer shows nothing, so it holds no player. A retake gets a new one (I159).
        await _mediaSlots.ReleaseBeforeAsync(LayerSlotId.For(binding.ScreenId, layer.Layer), long.MaxValue).ConfigureAwait(true);
    }

    // Draws the layer's payload into its own slot. Returns false when the payload has nothing to draw.
    private async Task<bool> TryApplyPayloadAsync(
        ScreenBinding binding,
        string screenId,
        RenderLayerDescriptor layer,
        CancellationToken cancellationToken)
    {
        if (layer.Payload.Detail is MediaRenderPayload media
            && !string.IsNullOrWhiteSpace(media.Media.ResolvedSourcePath))
        {
            await ApplyMediaLayerAsync(binding, screenId, layer, media, cancellationToken).ConfigureAwait(true);
            return true;
        }

        if (layer.Payload.Detail is LiveVideoRenderPayload live)
        {
            await binding.Host.ApplyLiveVideoLayerAsync(
                layer.Layer, live.SourceId, live.Fit, layer.Transition, cancellationToken).ConfigureAwait(true);
            return true;
        }

        if (TryResolveScene(layer.Payload.Detail, out SlideScene scene))
        {
            await ApplySceneAsync(binding, layer, scene, cancellationToken).ConfigureAwait(true);
            return true;
        }

        return false;
    }

    private async Task ApplyMediaLayerAsync(
        ScreenBinding binding,
        string screenId,
        RenderLayerDescriptor layer,
        MediaRenderPayload media,
        CancellationToken cancellationToken)
    {
        // The player lease key is (LayerId, take id): one player per live media layer take across all screens (I159).
        LayerSlotId slotId = LayerSlotId.For(screenId, layer.Layer);
        if (IsStillMedia(media.Media))
        {
            await binding.Host.ApplyImageLayerAsync(
                layer.Layer, media.Media.ResolvedSourcePath, media.Media.Fit, layer.Transition, cancellationToken)
                .ConfigureAwait(true);
            return;
        }

        if (!IsVideoMedia(media.Media))
            return;

        WinUiMediaSlotAdapter mediaBinding = _mediaSlots.GetOrCreate(
            slotId, layer.Payload.TakeId, layer.Payload.Id, media.Media.ResolvedSourcePath, media.Media.Loop);

        if (!mediaBinding.IsBoundTo(media.Media.ResolvedSourcePath, media.Media.Loop))
        {
            await mediaBinding.BindAsync(
                media.Media.ResolvedSourcePath,
                loop: media.Media.Loop,
                volume: media.Media.Muted ? 0 : 1,
                startPlayback: false,
                enableVideoFrameServer: true,
                cancellationToken).ConfigureAwait(true);
        }

        await binding.Host.ApplyVideoLayerAsync(
            layer.Layer,
            mediaBinding.Player,
            media.Media.Fit,
            layer.Transition,
            startPlayback: async ct =>
            {
                if (!mediaBinding.IsPlaying)
                    await mediaBinding.SeekAsync(TimeSpan.Zero, ct).ConfigureAwait(true);
                await mediaBinding.PlayAsync(ct).ConfigureAwait(true);
            },
            cancellationToken).ConfigureAwait(true);
    }

    // Static slide surfaces render once per layer take and size: every LayerStackHost on the compositor shares one device and one surface cache (I159).
    private async Task ApplySceneAsync(
        ScreenBinding binding,
        RenderLayerDescriptor layer,
        SlideScene scene,
        CancellationToken cancellationToken)
    {
        PixelSize renderSize = binding.Configuration?.RenderSize ?? PixelSize.FullHd;
        RenderProfile profile = RenderProfileResolver.ForLiveOutput(
            renderSize,
            scene.RenderSize,
            RenderProfileResolver.StampFromScene(scene));
        int decodeEdge = MediaDecodePolicy.ResolveMaxEdge(profile, scene.RenderSize);
        IReadOnlyList<SlidePaintSegment> segments = ScenePaintClassification.BuildPaintSegments(scene);
        bool hasDynamicGlyphs = segments.Any(static segment => segment.Kind == SlidePaintSegmentKind.DynamicGlyphs);
        bool wantsLayered = ScenePaintClassification.SceneRequiresLayeredComposition(scene);
        IReadOnlyList<InSlideLiveSurfaceBinding> liveSurfaces = wantsLayered
            ? await ResolveInSlideLiveSurfacesAsync(
                binding.ScreenId,
                new LayerTake(layer.Layer, layer.Payload.TakeId),
                scene,
                cancellationToken).ConfigureAwait(true)
            : [];
        bool layered = liveSurfaces.Count > 0 || hasDynamicGlyphs;
        PreloadedSceneImageSource images = await LoadSceneImagesAsync(
                scene,
                _assetCache,
                decodeEdge,
                includeLiveVideoStills: !layered,
                cancellationToken)
            .ConfigureAwait(true);
        await binding.Host.ApplySceneLayerAsync(
                layer.Layer,
                scene,
                new SceneRasterIdentity(layer.Payload.TakeId, RenderLayerStateKey.BuildContentStamp(layer)),
                layer.Transition,
                images,
                layered ? liveSurfaces : null,
                _mediaSlots,
                _anchor,
                dynamicTokens: ResolveGlyphTokens(layer.Payload.Detail),
                cancellationToken)
            .ConfigureAwait(true);
    }

    /// <summary>
    /// Applies runtime token values to dynamic glyph surfaces on one screen/layer without rebuilding static
    /// batches or rebinding in-slide players (REQ-OBJ-054). Runtime command wiring calls this on provider ticks.
    /// </summary>
    public void ApplyDynamicGlyphs(string screenId, LayerId layer, IReadOnlyDictionary<string, string> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        ScreenBinding? binding = Resolve(screenId);
        if (binding is null || !binding.Host.IsAttached)
            return;

        if (binding.DispatcherQueue.HasThreadAccess)
        {
            binding.Host.ApplyDynamicGlyphs(layer, tokens);
            return;
        }

        _ = binding.DispatcherQueue.TryEnqueue(() => binding.Host.ApplyDynamicGlyphs(layer, tokens));
    }

    private ScreenBinding? Resolve(string screenId)
    {
        lock (_gate)
            return _screens.TryGetValue(screenId, out ScreenBinding? binding) ? binding : null;
    }

    private void RaiseHealth(HostHealthSeverity severity, string message) =>
        HostHealthRaised?.Invoke(this, new HostHealthEvent { Severity = severity, Message = message });

    private static readonly TimeSpan VideoPrebindReadyTimeout = TimeSpan.FromSeconds(3);

    private static OutputLayerKind MapPayloadKind(RenderPayloadDescriptor payload) =>
        payload.Detail switch
        {
            MediaRenderPayload => OutputLayerKind.Media,
            LiveVideoRenderPayload => OutputLayerKind.LiveVideo,
            MaskRenderPayload => OutputLayerKind.Mask,
            _ => OutputLayerKind.Slide,
        };

    private static bool TryResolveScene(RenderPayloadDetail? detail, out SlideScene scene)
    {
        switch (detail)
        {
            case PresentationRenderPayload presentation:
                scene = presentation.Scene;
                return true;
            case OverlayRenderPayload { Scene: { } overlayScene }:
                scene = overlayScene;
                return true;
            case MaskRenderPayload { Scene: { } maskScene }:
                scene = maskScene;
                return true;
            default:
                scene = SlideScene.Empty;
                return false;
        }
    }

    private static IReadOnlyDictionary<string, string>? ResolveGlyphTokens(RenderPayloadDetail? detail) =>
        detail is PresentationRenderPayload { GlyphTokens.Count: > 0 } presentation
            ? presentation.GlyphTokens
            : null;

    private void TryApplyCachedGlyphTokens(string screenId, RenderLayerDescriptor layer)
    {
        IReadOnlyDictionary<string, string>? tokens = ResolveGlyphTokens(layer.Payload.Detail);
        if (tokens is null)
            return;

        ApplyDynamicGlyphs(screenId, layer.Layer, tokens);
    }

    private Task AttachPlaybackClockSurfaceAsync(
        LayerSlotId slotId,
        WinUiMediaSlotAdapter binding,
        bool videoFrames,
        CancellationToken cancellationToken)
    {
        DispatcherQueue? dispatcher = _dispatcher ?? _anchor?.DispatcherQueue ?? App.MainWindow?.DispatcherQueue;
        if (dispatcher is null)
            return Task.CompletedTask;

        return RunOnDispatcherAsync(dispatcher, () =>
        {
            EnsureClockSurfaceHost();
            if (videoFrames)
                _clockSurfaces?.Detach(slotId);
            else
                _clockSurfaces?.Attach(slotId, binding.Player);

            return Task.CompletedTask;
        }, cancellationToken);
    }

    private void DetachClockSurface(LayerSlotId slotId)
    {
        DispatcherQueue? dispatcher = _dispatcher ?? _anchor?.DispatcherQueue ?? App.MainWindow?.DispatcherQueue;
        if (dispatcher is null)
            return;

        if (dispatcher.HasThreadAccess)
        {
            _clockSurfaces?.Detach(slotId);
            return;
        }

        _ = dispatcher.TryEnqueue(() => _clockSurfaces?.Detach(slotId));
    }

    private void EnsureClockSurfaceHost()
    {
        if (_clockSurfaces is not null || _anchor is null)
            return;

        _clockSurfaces = new WinUiPlaybackClockSurfaceHost(_anchor);
    }

    private static bool IsStillMedia(OutputLayerMedia media)
    {
        if (string.Equals(media.MediaType, "image", StringComparison.OrdinalIgnoreCase))
            return true;
        string? extension = Path.GetExtension(media.ResolvedSourcePath);
        return extension is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".webp";
    }

    private static bool IsVideoMedia(OutputLayerMedia media)
    {
        if (string.Equals(media.MediaType, "video", StringComparison.OrdinalIgnoreCase))
            return true;
        string? extension = Path.GetExtension(media.ResolvedSourcePath);
        return extension is ".mp4" or ".mov" or ".m4v" or ".avi" or ".mkv" or ".webm" or ".wmv";
    }

    private static async Task<PreloadedSceneImageSource> LoadSceneImagesAsync(
        SlideScene scene,
        IBundleAssetCacheService assetCache,
        int decodeEdge,
        bool includeLiveVideoStills,
        CancellationToken cancellationToken) =>
        await Task.Run(
            async () => await SceneImageSourceFactory
                .CreateAsync(scene, assetCache, project: null, decodeEdge, includeLiveVideoStills, cancellationToken)
                .ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

    private async Task<IReadOnlyList<InSlideLiveSurfaceBinding>> ResolveInSlideLiveSurfacesAsync(
        string screenId,
        LayerTake layerTake,
        SlideScene scene,
        CancellationToken cancellationToken)
    {
        List<InSlideLiveSurfaceBinding> bindings = [];
        LayerSlotId slotId = LayerSlotId.For(screenId, layerTake.Layer);
        long takeId = layerTake.TakeId;

        if (ScenePaintClassification.IsLiveVideoBackground(scene.Background)
            && !string.IsNullOrWhiteSpace(scene.Background.MediaId))
        {
            InSlideLiveSurfaceBinding? background = await TryBindInSlideVideoAsync(
                slotId,
                takeId,
                "background",
                scene.Background.MediaId!,
                zOrder: int.MinValue,
                new SceneNodeTransform
                {
                    X = 0,
                    Y = 0,
                    Width = scene.RenderSize.Width,
                    Height = scene.RenderSize.Height,
                },
                scene.Background.Fit,
                loop: true,
                isBackground: true,
                cancellationToken).ConfigureAwait(true);
            if (background != null)
                bindings.Add(background);
        }

        foreach (SlideSceneNode node in ScenePaintClassification.EnumeratePaintableNodes(scene))
        {
            if (!node.IsVisible)
                continue;

            if (ScenePaintClassification.IsDynamicGlyphNode(node))
                continue;

            if (node is MediaSceneNode media && IsVideoMediaType(media.MediaType))
            {
                InSlideLiveSurfaceBinding? binding = await TryBindInSlideVideoAsync(
                    slotId,
                    takeId,
                    node.Id,
                    media.MediaId,
                    node.ZOrder,
                    node.Transform,
                    media.Fit,
                    media.Loop,
                    isBackground: false,
                    cancellationToken).ConfigureAwait(true);
                if (binding != null)
                    bindings.Add(binding);
                continue;
            }

            if (node is LiveVideoSceneNode liveVideo)
            {
                InSlideLiveSurfaceBinding? binding = await TryBindInSlideLiveInputAsync(
                    slotId,
                    node.Id,
                    liveVideo.SourceId,
                    node.ZOrder,
                    node.Transform,
                    liveVideo.Fit,
                    cancellationToken).ConfigureAwait(true);
                if (binding != null)
                    bindings.Add(binding);
                continue;
            }

            if (node is WebSceneNode web)
            {
                bindings.Add(CreateWebBinding(node.Id, node.ZOrder, node.Transform, web.Url, web.Fit));
                continue;
            }

            await TryCreateFillBindingsAsync(node, scene, new TakeSlot(slotId, takeId), bindings, cancellationToken).ConfigureAwait(true);
        }

        return bindings
            .OrderBy(static binding => binding.Kind == InSlideLiveSurfaceKind.SharedBrush ? 1 : 0)
            .ThenBy(static binding => binding.ZOrder)
            .ToArray();
    }

    private async Task TryCreateFillBindingsAsync(
        SlideSceneNode node,
        SlideScene scene,
        TakeSlot owner,
        List<InSlideLiveSurfaceBinding> bindings,
        CancellationToken cancellationToken)
    {
        LayerSlotId slotId = owner.Slot;
        long takeId = owner.TakeId;
        foreach (SceneFill fill in node.Fills.Where(static candidate => candidate.Enabled))
        {
            if (!ScenePaintClassification.TryDescribeLiveFillBinding(node, fill, scene, out InSlideLiveSurfaceKind kind))
                continue;

            switch (kind)
            {
                case InSlideLiveSurfaceKind.Video:
                {
                    InSlideLiveSurfaceBinding? binding = await TryBindInSlideVideoAsync(
                        slotId,
                        takeId,
                        node.Id,
                        fill.MediaId ?? string.Empty,
                        node.ZOrder,
                        node.Transform,
                        fill.Fit,
                        loop: true,
                        isBackground: false,
                        cancellationToken).ConfigureAwait(true);
                    if (binding != null)
                        bindings.Add(binding);
                    break;
                }
                case InSlideLiveSurfaceKind.LiveInput:
                {
                    InSlideLiveSurfaceBinding? binding = await TryBindInSlideLiveInputAsync(
                        slotId,
                        node.Id,
                        fill.SourceId,
                        node.ZOrder,
                        node.Transform,
                        fill.Fit,
                        cancellationToken).ConfigureAwait(true);
                    if (binding != null)
                        bindings.Add(binding);
                    break;
                }
                case InSlideLiveSurfaceKind.Web:
                    bindings.Add(CreateWebBinding(node.Id, node.ZOrder, node.Transform, fill.Url, fill.Fit));
                    break;
                case InSlideLiveSurfaceKind.BackgroundEffect:
                    bindings.Add(new InSlideLiveSurfaceBinding
                    {
                        NodeKey = node.Id,
                        ZOrder = node.ZOrder,
                        Transform = node.Transform,
                        Kind = InSlideLiveSurfaceKind.BackgroundEffect,
                        BackgroundSampleSource = BackgroundEffectSampleSource.BelowSlide,
                        BackgroundInvert = fill.Kind == ObjectFillKind.BackgroundInvert,
                        BackgroundBlurRadius = 24,
                        Fit = fill.Fit,
                    });
                    break;
                case InSlideLiveSurfaceKind.SharedBrush when !string.IsNullOrWhiteSpace(fill.ObjectId):
                    bindings.Add(new InSlideLiveSurfaceBinding
                    {
                        NodeKey = node.Id,
                        ZOrder = node.ZOrder,
                        Transform = node.Transform,
                        Kind = InSlideLiveSurfaceKind.SharedBrush,
                        SharedBrushNodeKey = fill.ObjectId,
                        Fit = fill.Fit,
                    });
                    break;
            }
        }
    }

    private static InSlideLiveSurfaceBinding CreateWebBinding(
        string nodeKey,
        int zOrder,
        SceneNodeTransform transform,
        string? url,
        string? fit) =>
        new()
        {
            NodeKey = nodeKey,
            ZOrder = zOrder,
            Transform = transform,
            Kind = InSlideLiveSurfaceKind.Web,
            WebUrl = url,
            Fit = fit,
        };

    private Task<InSlideLiveSurfaceBinding?> TryBindInSlideLiveInputAsync(
        LayerSlotId slotId,
        string nodeKey,
        string? sourceId,
        int zOrder,
        SceneNodeTransform transform,
        string? fit,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(sourceId))
            return Task.FromResult<InSlideLiveSurfaceBinding?>(null);

        _ = slotId;
        return Task.FromResult<InSlideLiveSurfaceBinding?>(new InSlideLiveSurfaceBinding
        {
            NodeKey = nodeKey,
            ZOrder = zOrder,
            Transform = transform,
            Kind = InSlideLiveSurfaceKind.LiveInput,
            LiveInputSourceId = sourceId,
            Fit = fit,
        });
    }

    private async Task<InSlideLiveSurfaceBinding?> TryBindInSlideVideoAsync(
        LayerSlotId slotId,
        long takeId,
        string nodeKey,
        string mediaId,
        int zOrder,
        SceneNodeTransform transform,
        string? fit,
        bool loop,
        bool isBackground,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(mediaId))
            return null;

        string? path = _assetCache.ResolveMediaPath(project: null, mediaId);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        WinUiMediaSlotAdapter adapter = _mediaSlots.GetOrCreateInSlide(
            slotId,
            takeId,
            nodeKey,
            playerId: $"in-slide:{nodeKey}",
            sourcePath: path,
            loop: loop);

        if (!adapter.IsBoundTo(path, loop))
        {
            await adapter.BindAsync(
                path,
                loop: loop,
                volume: 0,
                startPlayback: true,
                enableVideoFrameServer: true,
                cancellationToken).ConfigureAwait(false);
        }
        else if (!adapter.IsPlaying)
        {
            await adapter.PlayAsync(cancellationToken).ConfigureAwait(false);
        }

        return new InSlideLiveSurfaceBinding
        {
            NodeKey = nodeKey,
            ZOrder = zOrder,
            Transform = transform,
            Kind = InSlideLiveSurfaceKind.Video,
            Player = adapter.Player,
            Fit = fit,
            IsBackground = isBackground,
        };
    }

    private static bool IsVideoMediaType(string? mediaType) =>
        string.Equals(mediaType, "video", StringComparison.OrdinalIgnoreCase);

    private static async Task RunOnHostAsync(ScreenBinding binding, Func<Task> action, CancellationToken cancellationToken) =>
        await RunOnDispatcherAsync(binding.DispatcherQueue, action, cancellationToken).ConfigureAwait(false);

    private static async Task RunOnDispatcherAsync(DispatcherQueue dispatcher, Func<Task> action, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (dispatcher.HasThreadAccess)
        {
            await action().ConfigureAwait(true);
            return;
        }

        var completion = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenRegistration registration = cancellationToken.Register(
            static state => ((TaskCompletionSource<object?>)state!).TrySetCanceled(), completion);

        // A dispatcher that shuts down drops queued work, so the completion would never finish and the runtime apply queue would wait for it.
        void OnShutdown(DispatcherQueue sender, DispatcherQueueShutdownStartingEventArgs args) =>
            completion.TrySetCanceled();

        dispatcher.ShutdownStarting += OnShutdown;
        try
        {
            await EnqueueAndAwaitAsync(dispatcher, action, completion, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            dispatcher.ShutdownStarting -= OnShutdown;
        }
    }

    private static async Task EnqueueAndAwaitAsync(
        DispatcherQueue dispatcher,
        Func<Task> action,
        TaskCompletionSource<object?> completion,
        CancellationToken cancellationToken)
    {

        if (!dispatcher.TryEnqueue(async () =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                await action().ConfigureAwait(true);
                completion.TrySetResult(null);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                completion.TrySetCanceled(cancellationToken);
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
            }
        }))
        {
            // The queue does not accept work (shutdown). Cancel, so the caller does not wait for work that never runs.
            throw new OperationCanceledException("The dispatcher queue is not accepting work.");
        }

        await completion.Task.ConfigureAwait(false);
    }

    private readonly record struct LayerTake(LayerId Layer, long TakeId);

    private readonly record struct TakeSlot(LayerSlotId Slot, long TakeId);

    private sealed class ScreenBinding(string screenId, LayerStackHost host, DispatcherQueue dispatcherQueue)
    {
        public string ScreenId { get; } = screenId;

        public LayerStackHost Host { get; } = host;

        public DispatcherQueue DispatcherQueue { get; } = dispatcherQueue;

        public ScreenConfiguration? Configuration { get; set; }

        public CompositionVisualSurface? Surface { get; set; }

        public FrameworkElement? Element { get; set; }

        public HashSet<LayerId> AppliedLayers { get; } = [];

        public Dictionary<LayerId, string> LastPayloadKeys { get; } = new();

        public void ClearLayerCache()
        {
            AppliedLayers.Clear();
            LastPayloadKeys.Clear();
        }
    }
}
