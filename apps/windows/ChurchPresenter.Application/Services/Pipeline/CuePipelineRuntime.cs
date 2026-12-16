using ChurchPresenter.Backend.Layers;
using System.Diagnostics;

using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Media;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Pipeline.Diagnostics;
using ChurchPresenter.Backend.Pipeline.HostAdapter;
using ChurchPresenter.Backend.Pipeline.Rendering;
using ChurchPresenter.Backend.Pipeline.Routing;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Models.Themes;
using ChurchPresenter.Services.Output;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.Services.Pipeline;

/// <summary>
/// Central orchestrator for the unified output pipeline runtime.
/// The single writer of <see cref="LiveSessionSnapshot"/> (I11): every mutation runs under one gate in arrival order (I28).
/// Hosts reach it only through <c>ICueDispatcher</c>; only <c>Hosting/</c> composes it.
/// Gap: C106 (serialization is a lock, not the command bus); C117 (public type; target is application-internal).
/// </summary>
public sealed class CuePipelineRuntime
{
    private readonly object _gate = new();
    private readonly ILiveCommandExecutor _commandExecutor;
    private readonly ILayerRouter _layerRouter;
    private readonly FrameComposer _frameComposer;
    private readonly ICuePreparationCoordinator _preparationCoordinator;
    private readonly IOutputRoutingService _routing;
    private readonly IOutputTopologyService _topology;
    private readonly IStageLayoutRegistryService _stageLayouts;
    private readonly IPipelineDiagnostics _diagnostics;
    private readonly ILogger<CuePipelineRuntime> _logger;
    private readonly ILayerStackService _layerStack;
    private readonly IStagePresentationProjector _stageProjector;
    private readonly List<IAudienceHostAdapter> _audienceAdapters = [];
    private readonly List<IStageHostAdapter> _stageAdapters = [];
    private LiveSessionSnapshot _snapshot = LiveSessionSnapshot.CreateEmpty();
    private readonly Dictionary<LayerId, Dictionary<LayerSlotId, IMediaSlotBinding>> _activeMediaBindings = new();
    private readonly Dictionary<IMediaSlotBinding, MediaBindingHandlers> _mediaBindingHandlers = new();
    // The take whose players _activeMediaBindings holds, for each layer (I159). Written only under the gate.
    private readonly Dictionary<LayerId, long> _activeMediaTakes = new();
    // Take order of the layers that hold a take, newest last (C737). Written only under the gate (I28).
    private readonly Dictionary<LayerId, long> _takeOrder = new();
    // One apply at a time, in compose-ticket order, so an older frame never lands after a newer one (I28).
    private readonly SemaphoreSlim _applyOrder = new(1, 1);
    private CancellationTokenSource? _applyCts;
    private long _takeCounter;
    private long _composeTicket;
    private long _lastAppliedTicket;
    private IMediaSlotBinding? _activeMediaBinding;
    private bool _audienceEnabled;
    private bool _stageEnabled;

    /// <summary>Creates the pipeline runtime.</summary>
    public CuePipelineRuntime(
        ILiveCommandExecutor commandExecutor,
        ILayerRouter layerRouter,
        FrameComposer frameComposer,
        ICuePreparationCoordinator preparationCoordinator,
        IOutputRoutingService routing,
        IOutputTopologyService topology,
        IStageLayoutRegistryService stageLayouts,
        IPipelineDiagnostics diagnostics,
        ILogger<CuePipelineRuntime> logger,
        ILayerStackService layerStack,
        IEnumerable<IAudienceHostAdapter>? audienceAdapters = null,
        IEnumerable<IStageHostAdapter>? stageAdapters = null,
        IStagePresentationProjector? stageProjector = null)
    {
        ArgumentNullException.ThrowIfNull(commandExecutor);
        ArgumentNullException.ThrowIfNull(layerRouter);
        ArgumentNullException.ThrowIfNull(frameComposer);
        ArgumentNullException.ThrowIfNull(preparationCoordinator);
        ArgumentNullException.ThrowIfNull(routing);
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(stageLayouts);
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(layerStack);
        _commandExecutor = commandExecutor;
        _layerRouter = layerRouter;
        _frameComposer = frameComposer;
        _preparationCoordinator = preparationCoordinator;
        _routing = routing;
        _topology = topology;
        _stageLayouts = stageLayouts;
        _diagnostics = diagnostics;
        _logger = logger;
        _layerStack = layerStack;
        _stageProjector = stageProjector ?? new StagePresentationProjector();

        _audienceAdapters.AddRange(audienceAdapters ?? []);
        _stageAdapters.AddRange(stageAdapters ?? []);

        _routing.Changed += HandleRoutingChanged;
        _topology.Changed += HandleTopologyChanged;
        _layerStack.Changed += HandleLayerStackChanged;
        _snapshot = InitializeSnapshot();
    }

    /// <summary>
    /// Raised whenever the live session snapshot or composed frames change.
    /// Ensures: the event can fire on any thread (a caller thread, a thread-pool thread after an apply, or a player thread after a media end).
    /// A subscriber that touches UI marshals to the UI thread itself.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>Current live session snapshot.</summary>
    /// <remarks>Ensures: the returned instance is never mutated after publication (I25).</remarks>
    public LiveSessionSnapshot Snapshot
    {
        get
        {
            lock (_gate)
                return _snapshot;
        }
    }

    /// <summary>The current layer stack. Read-only; a stack edit goes through <see cref="ILayerStackService"/>.</summary>
    public LayerStackDefinition LayerStack => _layerStack.Current;

    /// <summary>Whether audience output is enabled.</summary>
    public bool AudienceEnabled
    {
        get
        {
            lock (_gate)
                return _audienceEnabled;
        }
    }

    /// <summary>Whether stage output is enabled.</summary>
    public bool StageEnabled
    {
        get
        {
            lock (_gate)
                return _stageEnabled;
        }
    }

    /// <summary>Active media transport binding, when any.</summary>
    public IMediaSlotBinding? ActiveMediaBinding
    {
        get
        {
            lock (_gate)
                return _activeMediaBinding;
        }
    }

    /// <summary>Gets the active media transport binding for a media-capable output layer.</summary>
    public IMediaSlotBinding? GetActiveMediaBinding(LayerId layer)
    {
        lock (_gate)
            return _activeMediaBindings.TryGetValue(layer, out Dictionary<LayerSlotId, IMediaSlotBinding>? bindings)
                ? bindings.Values.FirstOrDefault()
                : null;
    }

    /// <summary>Gets active media transport bindings for a media-capable output layer. Each player appears once, because screens share one player for each layer (I159).</summary>
    public IReadOnlyList<IMediaSlotBinding> GetActiveMediaBindings(LayerId layer)
    {
        lock (_gate)
            return _activeMediaBindings.TryGetValue(layer, out Dictionary<LayerSlotId, IMediaSlotBinding>? bindings)
                ? bindings.Values.Distinct().ToArray()
                : Array.Empty<IMediaSlotBinding>();
    }

    /// <summary>One live media layer with its state, for the transport.</summary>
    public sealed record LiveMediaLayerState(LayerId Layer, LayerState State);

    /// <summary>One read of the transport: the live media layers, the active layer, and the state and players of the lane layer. All values come from one gate section.</summary>
    /// <param name="ActiveLayer">The layer the Media lane acts on, or null when no media layer is live.</param>
    /// <param name="LiveMediaLayers">The live playable media layers, the most recently taken first.</param>
    /// <param name="Stack">The stack of the same instant.</param>
    /// <param name="LaneLayer">The layer the requested lane reads.</param>
    /// <param name="LaneState">The state of <paramref name="LaneLayer"/>, or null.</param>
    /// <param name="LaneBindings">The players of <paramref name="LaneLayer"/>, each once.</param>
    public sealed record TransportRead(
        LayerId? ActiveLayer,
        IReadOnlyList<LiveMediaLayerState> LiveMediaLayers,
        LayerStackDefinition Stack,
        LayerId LaneLayer,
        LayerState? LaneState,
        IReadOnlyList<IMediaSlotBinding> LaneBindings);

    /// <summary>
    /// Reads the transport state in one gate section, so display and commands of one tick use the same layer.
    /// Ensures: the active layer is <paramref name="selectedMedia"/> when it is live, else the most recent live media layer; the lane layer is
    /// <paramref name="fixedLane"/> when given (the audio and announcements lanes), else the active layer, else the built-in media layer.
    /// </summary>
    public TransportRead ReadTransport(LayerId? selectedMedia, LayerId? fixedLane)
    {
        lock (_gate)
        {
            LiveMediaLayerState[] live = LiveMediaLayersLocked()
                .Select(layer => new LiveMediaLayerState(layer, _snapshot.SessionState.Layers[layer]))
                .ToArray();
            LayerId? active = selectedMedia is { } chosen && live.Any(item => item.Layer == chosen)
                ? chosen
                : live.Cast<LiveMediaLayerState?>().FirstOrDefault()?.Layer;
            LayerId lane = fixedLane ?? active ?? BuiltInLayerIds.For(OutputLayerKind.Media);
            return new TransportRead(
                active,
                live,
                _layerStack.Current,
                lane,
                _snapshot.SessionState.Layers.GetValueOrDefault(lane),
                _activeMediaBindings.TryGetValue(lane, out Dictionary<LayerSlotId, IMediaSlotBinding>? bindings)
                    ? bindings.Values.Distinct().ToArray()
                    : []);
        }
    }

    /// <summary>Gets the live playable media layers, the most recently taken first. Disabled and cleared layers are not listed.</summary>
    /// <remarks>
    /// Ensures: each id holds a visible, unsuppressed, uncleared video or audio payload whose slot role is Media. A still image never counts, so an image
    /// take cannot take the transport from a playing video and an image-only layer is not in the transport picker. The host transport picker lists these.
    /// </remarks>
    public IReadOnlyList<LayerId> GetLiveMediaLayers()
    {
        lock (_gate)
            return LiveMediaLayersLocked();
    }

    // Caller holds the gate.
    private LayerId[] LiveMediaLayersLocked() =>
        LiveLayersOfRoleLocked(OutputLayerKind.Media)
            .Where(layer => _snapshot.SessionState.Layers[layer].Payload is { Kind: RenderPayloadKind.Video or RenderPayloadKind.Audio })
            .ToArray();

    /// <summary>Gets the most recently taken live layer of a role, or null when none is live.</summary>
    public LayerId? GetMostRecentLiveLayer(OutputLayerKind role)
    {
        lock (_gate)
            return LiveLayersOfRoleLocked(role).Cast<LayerId?>().FirstOrDefault();
    }

    // Caller holds the gate. Newest take first; a live layer that has no take order (a raw command) comes last.
    private LayerId[] LiveLayersOfRoleLocked(OutputLayerKind role)
    {
        LayerStackDefinition stack = _layerStack.Current;
        return _snapshot.SessionState.Layers.Values
            .Where(state => state.Role == role && IsLive(state) && stack.Find(state.Layer) is { IsEnabled: true })
            .OrderByDescending(state => _takeOrder.GetValueOrDefault(state.Layer))
            .Select(static state => state.Layer)
            .ToArray();
    }

    private static bool IsLive(LayerState state) =>
        state.Payload != null && state.IsVisible && !state.IsSuppressed && !state.IsCleared;

    /// <summary>Sets audience output enabled state.</summary>
    public Task SetAudienceEnabledAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
            _audienceEnabled = enabled;
        Changed?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    /// <summary>Sets stage output enabled state.</summary>
    public Task SetStageEnabledAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
            _stageEnabled = enabled;
        Changed?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    /// <summary>Dispatches a prepared slide cue through the pipeline.</summary>
    public async Task<DispatchReceipt> DispatchSlideCueAsync(
        PreparedSlideCue cue,
        LiveCommandSource? source = null,
        LayerId? targetLayer = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cue);
        if (InvalidDestination(cue, targetLayer) is { } invalid)
            return Reject(Guid.NewGuid(), null, $"Take rejected: destinationLayerId '{invalid}' is not a valid layer id.");

        Stopwatch prepareWatch = Stopwatch.StartNew();
        PreparedCueRecord? prepared = await _preparationCoordinator.PrepareSlideAsync(cue, cancellationToken).ConfigureAwait(false);
        prepareWatch.Stop();

        if (prepared == null)
        {
            return new DispatchReceipt
            {
                Succeeded = false,
                Error = "Slide cue preparation failed.",
                Timing = new PipelineTiming { PrepareTimeMs = prepareWatch.Elapsed.TotalMilliseconds },
            };
        }

        TakeTarget take = new(SlideTargetRequest(cue, targetLayer), LayerContentKinds.Slide);

        // A take on a Slide-role layer moves the stage cursor in the same gate section. An Announcements take leaves it (I10, I17).
        StageUpdate? stage = cue.LayerKind == OutputLayerKind.Slide
            ? new StageUpdate(StageCursorFactory.Create(cue, isStageOnly: false))
            : null;
        return await ApplyPreparedCueAsync(prepared, take, source, prepareWatch.Elapsed.TotalMilliseconds, CacheHitTier.Hot, cancellationToken, stage).ConfigureAwait(false);
    }

    /// <summary>Dispatches a prepared slide cue to the stage cursor only.</summary>
    /// <remarks>
    /// Requires: <paramref name="cue"/> is not null.
    /// Ensures (I17): no audience layer slot, layer state, clear override, or take order changes; only <c>StageCursor</c>, <c>SessionState.StagePresentation</c>,
    /// and the version change. The cursor and its text freeze at this take (I10).
    /// Ensures: a cue whose slide is not in the arrangement of its presentation gives a failed receipt and changes nothing.
    /// Ensures: no cue preparation runs, because no audience payload is built.
    /// </remarks>
    public Task<DispatchReceipt> DispatchStageOnlySlideCueAsync(
        PreparedSlideCue cue,
        LiveCommandSource? source = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cue);
        cancellationToken.ThrowIfCancellationRequested();
        _ = source;

        StageCursor? cursor = StageCursorFactory.Create(cue, isStageOnly: true);
        if (cursor is null)
            return Task.FromResult(Reject(Guid.NewGuid(), null, "Stage take rejected: the slide is not in the arrangement of its presentation."));

        Stopwatch routeWatch = Stopwatch.StartNew();
        lock (_gate)
        {
            _snapshot = WithStageCursor(_snapshot, cursor, bumpVersion: true);
        }

        routeWatch.Stop();
        return ComposeAndApplyAsync(Guid.NewGuid(), correlationId: null, 0, routeWatch.Elapsed.TotalMilliseconds, CacheHitTier.Miss, cancellationToken);
    }

    /// <summary>The stage cursor a take sets in its gate section. A null cursor clears the stage presentation.</summary>
    private readonly record struct StageUpdate(StageCursor? Cursor);

    // Caller holds the gate. Sets the cursor and its projection together, so the text never disagrees with the cursor.
    private LiveSessionSnapshot WithStageCursor(LiveSessionSnapshot snapshot, StageCursor? cursor, bool bumpVersion = false)
    {
        StagePresentationSnapshot projected = cursor is null
            ? new StagePresentationSnapshot()
            : _stageProjector.Project(cursor.ToProjectionInput());
        LiveRenderSessionState state = snapshot.SessionState with
        {
            StagePresentation = projected,
            Version = bumpVersion ? snapshot.SessionState.Version + 1 : snapshot.SessionState.Version,
        };
        return snapshot with
        {
            StageCursor = cursor,
            SessionState = state,
            Version = bumpVersion ? state.Version : snapshot.Version,
        };
    }

    /// <summary>
    /// Gets the layer a slide cue goes to when the take targets <paramref name="targetLayer"/> (null means no explicit layer).
    /// Ensures: explicit layer, else for a cue prepared for the Slide layer the manifest <c>destinationLayerId</c>
    /// (read with <see cref="LayerId.TryNormalize"/>), else the built-in layer of the cue kind. Null means the resolver default (slide).
    /// </summary>
    public static LayerId? SlideTargetRequest(PreparedSlideCue cue, LayerId? targetLayer)
    {
        ArgumentNullException.ThrowIfNull(cue);

        if (targetLayer is not null)
            return targetLayer;

        if (cue.LayerKind != OutputLayerKind.Slide)
            return BuiltInLayerIds.For(cue.LayerKind);

        return LayerId.TryNormalize(cue.Presentation?.Manifest?.DestinationLayerId, out LayerId destination)
            ? destination
            : null;
    }

    /// <summary>
    /// Gets the manifest <c>destinationLayerId</c> text that decides a take but is not a valid layer id.
    /// Ensures (I153): null when an explicit layer is given, when the cue is not for the Slide layer kind, or when the manifest names no destination (null or white space);
    /// else the raw text when <see cref="LayerId.TryNormalize"/> rejects it. The take then fails with a receipt and never falls back to the default layer.
    /// </summary>
    public static string? InvalidDestination(PreparedSlideCue cue, LayerId? targetLayer)
    {
        ArgumentNullException.ThrowIfNull(cue);

        string? raw = cue.Presentation?.Manifest?.DestinationLayerId;
        return targetLayer is null
            && cue.LayerKind == OutputLayerKind.Slide
            && !string.IsNullOrWhiteSpace(raw)
            && !LayerId.TryNormalize(raw, out _)
                ? raw
                : null;
    }

    /// <summary>Dispatches a prepared media cue through the pipeline.</summary>
    public async Task<DispatchReceipt> DispatchMediaCueAsync(
        PreparedMediaCue cue,
        LayerId? targetLayer = null,
        LiveCommandSource? source = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cue);
        PreparedMediaCue dispatchCue = NormalizeMediaCueTarget(cue, targetLayer);
        Stopwatch prepareWatch = Stopwatch.StartNew();
        PreparedCueRecord? prepared = await _preparationCoordinator.PrepareMediaAsync(dispatchCue, cancellationToken).ConfigureAwait(false);
        prepareWatch.Stop();

        if (prepared == null)
        {
            return new DispatchReceipt
            {
                Succeeded = false,
                Error = "Media cue preparation failed.",
                Timing = new PipelineTiming { PrepareTimeMs = prepareWatch.Elapsed.TotalMilliseconds },
            };
        }

        LayerContentKinds content = MediaContentOf(dispatchCue);
        return await ApplyPreparedCueAsync(prepared, new TakeTarget(targetLayer, content), source, prepareWatch.Elapsed.TotalMilliseconds, CacheHitTier.Hot, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Takes a live input live on a layer that accepts LiveVideo.</summary>
    /// <remarks>
    /// Requires: <paramref name="inputId"/> is not null.
    /// Ensures (I153): the target is <paramref name="targetLayer"/>, else the default LiveVideo layer; <c>LayerTargetResolver.Resolve</c> checks that it exists, is enabled,
    /// and accepts LiveVideo. A rejection gives a failed receipt and changes no slot. An unknown input gives a failed receipt "Live input not found." and changes nothing.
    /// Ensures (I13): the receipt carries a command id.
    /// </remarks>
    public async Task<DispatchReceipt> DispatchLiveInputCueAsync(
        string inputId,
        LayerId? targetLayer = null,
        LiveCommandSource? source = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputId);
        Stopwatch prepareWatch = Stopwatch.StartNew();
        PreparedCueRecord? prepared = await _preparationCoordinator.PrepareAsync(
            new CueRequest
            {
                CueKind = CueKind.LiveVideo,
                Layer = OutputLayerKind.LiveVideo,
                ContentRef = new ContentRef { Kind = ContentRefKind.MediaAsset, Id = inputId },
            },
            cancellationToken).ConfigureAwait(false);
        prepareWatch.Stop();

        if (prepared == null)
            return Reject(Guid.NewGuid(), null, "Live input not found.", prepareWatch.Elapsed.TotalMilliseconds);

        return await ApplyPreparedCueAsync(prepared, new TakeTarget(targetLayer, LayerContentKinds.LiveVideo), source, prepareWatch.Elapsed.TotalMilliseconds, CacheHitTier.Hot, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Dispatches a normalized live command through the pipeline.</summary>
    /// <remarks>
    /// Requires: <paramref name="command"/> is not null.
    /// Ensures: applies atomically under the gate; <c>NextBuild</c> routes to <c>LayerRouter.ApplyNextBuild</c> (a null target layer means
    /// the most recently taken live slide layer; the target must accept Slide, else a rejection receipt, I153);
    /// a payload or overlay write checks that its layer exists, is enabled, and accepts the content (I153, I155);
    /// the session Look is rebuilt from the current stack and Look before the command reads clear groups (I158);
    /// composes once (I24); the receipt carries <c>command.Id</c> and <c>command.CorrelationId</c> (I13). Gap: C107.
    /// </remarks>
    public Task<DispatchReceipt> DispatchAsync(LiveCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        Stopwatch routeWatch = Stopwatch.StartNew();
        string? rejection;
        lock (_gate)
        {
            rejection = CommandRejection(command);
            if (rejection is null)
                ApplyCommandLocked(command);
        }

        routeWatch.Stop();
        if (rejection is not null)
            return Task.FromResult(Reject(command.Id, command.CorrelationId, rejection));

        return ComposeAndApplyAsync(command.Id, command.CorrelationId, routeWatch.Elapsed.TotalMilliseconds, 0, CacheHitTier.Miss);
    }

    // Caller holds the gate.
    private string? CommandRejection(LiveCommand command)
    {
        if (command.Kind != LiveCommandKind.NextBuild)
            return WriteRejection(_commandExecutor.Expand(command).Actions);

        LayerTargetResult target = ResolveNextBuildTargetLocked(command.Target.Layer);
        return target.Layer is null
            ? RejectionText(_layerStack.Current, command.Target.Layer ?? LayerTargetResolver.DefaultFor(_layerStack.Current, LayerContentKinds.Slide), LayerContentKinds.Slide, target.Error)
            : null;
    }

    // Caller holds the gate.
    private void ApplyCommandLocked(LiveCommand command)
    {
        if (command.Kind == LiveCommandKind.NextBuild)
        {
            LayerId target = ResolveNextBuildTargetLocked(command.Target.Layer).Layer ?? BuiltInLayerIds.For(OutputLayerKind.Slide);
            _snapshot = _layerRouter.ApplyNextBuild(_snapshot, target, command.Delta);
            return;
        }

        // The session Look follows the stack and the Look now, so a clear group never resolves against a stale copy (I158).
        _snapshot = _layerRouter.RefreshLook(_snapshot);

        if (command.Kind == LiveCommandKind.Clear && command.Clear is { } clear && TryApplyClearLocked(clear))
        {
            ReleaseDeadLayersLocked();
            return;
        }

        ActionResult result = _commandExecutor.Execute(_snapshot.SessionState, command);
        _snapshot = _snapshot with
        {
            SessionState = result.State,
            Version = result.State.Version,
            ActiveLookId = _routing.ActiveLookId,
        };

        if (command.Kind == LiveCommandKind.SetTimerState)
            _snapshot = _layerRouter.TickSlidePayloads(_snapshot);

        ReleaseDeadLayersLocked();
    }

    // Caller holds the gate. A clear by layers, by scopes, or of everything goes through the router like every clear (ClearOverride, clear transition, prune, I154);
    // the layer list is resolved from the stack that is current now (I158). A clear by group id uses the group of the active Look.
    private bool TryApplyClearLocked(ClearCommand clear)
    {
        LayerStackDefinition stack = _layerStack.Current;
        if (clear.ClearAll)
        {
            _snapshot = _layerRouter.ClearLayers(_snapshot, ClearGroupResolver.ClearAll(stack));
            return true;
        }

        if (clear.Scopes.Count > 0 || clear.Layers.Count > 0)
        {
            IEnumerable<LayerId> byScope = clear.Scopes.Count == 0
                ? []
                : ClearGroupResolver.Resolve(new OutputLookClearGroupDefinition { Scopes = clear.Scopes.ToList() }, stack);
            _snapshot = _layerRouter.ClearLayers(_snapshot, byScope.Concat(clear.Layers).Distinct().ToArray());
            return true;
        }

        if (clear.ClearGroupId is not { } groupId)
            return false;

        _snapshot = _layerRouter.ClearGroup(_snapshot, groupId);
        return true;
    }

    // Caller holds the gate. A null request means the most recently taken live Slide-role layer, else the built-in slide layer.
    private LayerTargetResult ResolveNextBuildTargetLocked(LayerId? requested) =>
        LayerTargetResolver.Resolve(
            _layerStack.Current,
            LayerContentKinds.Slide,
            requested ?? LiveLayersOfRoleLocked(OutputLayerKind.Slide).Cast<LayerId?>().FirstOrDefault());

    /// <summary>Clears the specified output layers.</summary>
    /// <remarks>Ensures (I154): an id that is not in the stack (a removed layer) still clears and leaves no slot or state behind. The clear runs under the gate (I28).</remarks>
    public Task<DispatchReceipt> ClearLayersAsync(IEnumerable<LayerId> layers, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(layers);
        cancellationToken.ThrowIfCancellationRequested();

        LayerId[] materializedLayers = layers.ToArray();
        return ClearUnderGateAsync(_ => materializedLayers);
    }

    // The layer list is chosen inside the gate, so a stack edit cannot change it between the choice and the clear (I28, I158).
    private Task<DispatchReceipt> ClearUnderGateAsync(
        Func<LayerStackDefinition, IEnumerable<LayerId>> chooseLayers,
        SlideTransition? transition = null,
        bool endStage = false)
    {
        Stopwatch routeWatch = Stopwatch.StartNew();
        lock (_gate)
        {
            _snapshot = _layerRouter.ClearLayers(_snapshot, chooseLayers(_layerStack.Current), transition);
            if (endStage)
                _snapshot = WithStageCursor(_snapshot, null);
            ReleaseDeadLayersLocked();
        }

        routeWatch.Stop();
        return ComposeAndApplyAsync(Guid.NewGuid(), correlationId: null, 0, routeWatch.Elapsed.TotalMilliseconds, CacheHitTier.Miss);
    }

    /// <summary>Clears a configured clear group.</summary>
    public Task<DispatchReceipt> ClearGroupAsync(string clearGroupId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clearGroupId);
        cancellationToken.ThrowIfCancellationRequested();

        Stopwatch routeWatch = Stopwatch.StartNew();
        lock (_gate)
        {
            _snapshot = _layerRouter.ClearGroup(_snapshot, clearGroupId);
            ReleaseDeadLayersLocked();
        }

        routeWatch.Stop();
        return ComposeAndApplyAsync(Guid.NewGuid(), correlationId: null, 0, routeWatch.Elapsed.TotalMilliseconds, CacheHitTier.Miss);
    }

    /// <summary>Releases runtime clear overrides for the specified layers.</summary>
    /// <remarks>
    /// Ensures: only a layer that is in the stack and enabled is released; the frames compose again so a layer that left the frame as a clearing descriptor is dropped.
    /// With no valid layer the receipt fails and names the first one that is not (I153, I155).
    /// </remarks>
    public Task<DispatchReceipt> ReleaseClearedLayersAsync(IEnumerable<LayerId> layers, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(layers);
        cancellationToken.ThrowIfCancellationRequested();

        LayerId[] requested = layers.ToArray();
        LayerId[] valid;
        lock (_gate)
        {
            LayerStackDefinition stack = _layerStack.Current;
            valid = requested.Where(layer => stack.Find(layer) is { IsEnabled: true }).ToArray();
            if (valid.Length > 0)
                _snapshot = _layerRouter.ReleaseClearedLayers(_snapshot, valid);
        }

        if (valid.Length == 0 && requested.Length > 0)
            return Task.FromResult(Reject(Guid.NewGuid(), null, $"Release rejected: layer '{requested[0]}' is not in the stack or is disabled."));

        return ComposeAndApplyAsync(Guid.NewGuid(), correlationId: null, 0, 0, CacheHitTier.Miss);
    }

    /// <summary>Activates a Look preset.</summary>
    public async Task<DispatchReceipt> SetLookAsync(string lookId, CancellationToken cancellationToken = default)
    {
        await _routing.SetActiveLookAsync(lookId, cancellationToken).ConfigureAwait(false);
        lock (_gate)
            _snapshot = RebuildTopologySnapshot(_snapshot);

        Changed?.Invoke(this, EventArgs.Empty);
        return await ComposeAndApplyAsync(Guid.NewGuid(), correlationId: null, 0, 0, CacheHitTier.Miss).ConfigureAwait(false);
    }

    /// <summary>Updates generated overlay state.</summary>
    public Task<DispatchReceipt> SetOverlayAsync(OverlayContentState overlay, CancellationToken cancellationToken = default)
    {
        LiveCommand command = LiveCommandExecutor.SetOverlay(overlay);
        return DispatchAsync(command, cancellationToken);
    }

    /// <summary>Updates timer state.</summary>
    public Task<DispatchReceipt> SetTimerAsync(TimerSnapshot timer, CancellationToken cancellationToken = default)
    {
        LiveCommand command = LiveCommandExecutor.SetTimer(timer);
        return DispatchAsync(command, cancellationToken);
    }

    /// <summary>Advances the build of a live slide.</summary>
    /// <remarks>
    /// Ensures: <paramref name="layer"/> null means the most recently taken live Slide-role layer (the built-in slide layer when none is live).
    /// The target is checked under the gate like a take (I153, I155); a missing, disabled, or non-Slide layer gives a rejection receipt and changes nothing.
    /// </remarks>
    public Task<DispatchReceipt> NextBuildAsync(
        LayerId? layer = null,
        int delta = 1,
        CancellationToken cancellationToken = default)
    {
        LiveCommand command = new()
        {
            Kind = LiveCommandKind.NextBuild,
            Source = new LiveCommandSource { Kind = LiveCommandSourceKind.Operator },
            Target = layer is { } named
                ? LiveCommandTarget.ForLayer(named, LayerRoles.RoleOf(_layerStack.Current, named) ?? OutputLayerKind.Slide)
                : new LiveCommandTarget(),
            Delta = delta,
        };
        return DispatchAsync(command, cancellationToken);
    }

    /// <summary>Updates capture-session state.</summary>
    public Task<DispatchReceipt> SetCaptureSessionAsync(CaptureSessionState captureSession, CancellationToken cancellationToken = default)
    {
        LiveCommand command = LiveCommandExecutor.SetCaptureSession(captureSession);
        return DispatchAsync(command, cancellationToken);
    }

    /// <summary>Assigns a stage layout to a stage screen.</summary>
    public Task<DispatchReceipt> SetStageLayoutAsync(
        string screenId,
        string stageLayoutId,
        StageAudienceCommandMode deliveryMode = StageAudienceCommandMode.StageAndAudience,
        CancellationToken cancellationToken = default)
    {
        LiveCommand command = LiveCommandExecutor.SetStageLayout(screenId, stageLayoutId, deliveryMode);
        return DispatchAsync(command, cancellationToken);
    }

    /// <summary>Executes a macro expansion through the pipeline.</summary>
    /// <remarks>
    /// Ensures: every command is checked first; one rejection rejects the whole batch and applies nothing. Then each command applies in
    /// order, under one gate section, exactly as <see cref="DispatchAsync(LiveCommand, CancellationToken)"/> applies it (the session Look
    /// is rebuilt first, I158; a clear goes through the router with its ClearOverride, I154), and the batch composes once (I24, I162).
    /// A NextBuild with a null target is checked against the pre-batch live slide layer; <c>SessionState.Version</c> rises once per applied command.
    /// Each command keeps its own Source; <paramref name="source"/> only names the batch ids.
    /// </remarks>
    public Task<DispatchReceipt> ExecuteMacroAsync(
        LiveMacroDefinition macro,
        LiveCommandSource? source = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(macro);
        // Used only for the batch ids (SourceCommandId, CorrelationId); the commands themselves are applied as given.
        ActionBatch batch = _commandExecutor.ExpandMacro(macro, source);

        Stopwatch routeWatch = Stopwatch.StartNew();
        lock (_gate)
        {
            if (FirstRejectionLocked(macro.Commands) is { } rejection)
                return Task.FromResult(Reject(batch.SourceCommandId, batch.CorrelationId, rejection));

            // A batch command applies like a dispatched one, so a macro clear sets the same router state as an operator clear.
            foreach (LiveCommand command in macro.Commands)
                ApplyCommandLocked(command);
        }

        routeWatch.Stop();
        return ComposeAndApplyAsync(batch.SourceCommandId, batch.CorrelationId, 0, routeWatch.Elapsed.TotalMilliseconds, CacheHitTier.Miss);
    }

    // Caller holds the gate.
    private string? FirstRejectionLocked(IEnumerable<LiveCommand> commands)
    {
        foreach (LiveCommand command in commands)
        {
            if (CommandRejection(command) is { } rejection)
                return rejection;
        }

        return null;
    }

    /// <summary>Clears all primary live output layers and ends the current live session.</summary>
    /// <remarks>Ensures (I158): the layer list is resolved from the stack under the gate, in the same step as the clear. The stage cursor and stage presentation clear in the same step.</remarks>
    public Task<DispatchReceipt> EndLiveAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ClearUnderGateAsync(ClearGroupResolver.ClearAll, endStage: true);
    }

    /// <summary>Re-composes the current live snapshot after global transition defaults change.</summary>
    public Task<DispatchReceipt> InvalidateTransitionDefaultsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ComposeAndApplyAsync(Guid.NewGuid(), correlationId: null, 0, 0, CacheHitTier.Miss, cancellationToken);
    }

    /// <summary>Replaces a live layer payload on an explicit retake, refresh, or recovery command.</summary>
    /// <remarks>
    /// Requires: an explicit operator or recovery command is the caller; a content change is never the caller (I10).
    /// Ensures: only slot <paramref name="layer"/> changes; <c>PriorPayload</c> keeps the replaced payload.
    /// The role comes from the content and the layer (<see cref="LayerRoles.RoleFor(LayerDefinition, LayerContentKinds)"/>).
    /// </remarks>
    public async Task<DispatchReceipt> ReplaceLayerPayloadAsync(
        LayerId layer,
        PreparedCueRecord preparedCue,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preparedCue);
        cancellationToken.ThrowIfCancellationRequested();

        Stopwatch routeWatch = Stopwatch.StartNew();
        lock (_gate)
        {
            LayerStackDefinition stack = _layerStack.Current;
            LayerContentKinds content = ContentOf(preparedCue.Role, preparedCue.Payload);
            LayerTargetResult target = LayerTargetResolver.Resolve(stack, content, layer);
            if (target.Layer is null)
                return Reject(Guid.NewGuid(), null, RejectionText(stack, layer, content, target.Error));

            // A replace is a refresh, a recovery, or a retake of the same content, not a new slide take, so it does not clear foreground media (I160).
            // It is a new take: the payload gets a new take id, so the host gives it a new player (I159).
            long takeId = NoteTakeLocked(layer);
            _snapshot = _layerRouter.ReplaceLayerPayload(
                _snapshot,
                layer,
                StampTake(preparedCue with { Role = LayerRoles.RoleFor(stack, layer, content) ?? preparedCue.Role }, takeId));
            ReleaseDeadLayersLocked();
        }

        routeWatch.Stop();

        return await ComposeAndApplyAsync(Guid.NewGuid(), correlationId: null, 0, routeWatch.Elapsed.TotalMilliseconds, CacheHitTier.Hot).ConfigureAwait(false);
    }

    /// <summary>Where a take goes: the requested layer (null means the content default) and the kind of content.</summary>
    private readonly record struct TakeTarget(LayerId? Requested, LayerContentKinds Content);

    private async Task<DispatchReceipt> ApplyPreparedCueAsync(
        PreparedCueRecord prepared,
        TakeTarget take,
        LiveCommandSource? source,
        double prepareTimeMs,
        CacheHitTier cacheHitTier,
        CancellationToken cancellationToken = default,
        StageUpdate? stage = null)
    {
        _ = source;
        Stopwatch routeWatch = Stopwatch.StartNew();
        lock (_gate)
        {
            // The target resolves under the gate, after the prepare await, so a stack edit during preparation is seen (I153, I155).
            LayerStackDefinition stack = _layerStack.Current;
            LayerTargetResult target = LayerTargetResolver.Resolve(stack, take.Content, take.Requested);
            if (target.Layer is not { } layer)
            {
                return Reject(
                    Guid.NewGuid(),
                    null,
                    RejectionText(stack, take.Requested ?? LayerTargetResolver.DefaultFor(stack, take.Content), take.Content, target.Error),
                    prepareTimeMs);
            }

            // The role comes from the content and the layer, so a Slide and Media layer plays a video as Media (player, media transitions).
            PreparedCueRecord resolved = prepared with
            {
                Target = layer,
                Role = LayerRoles.RoleFor(stack, layer, take.Content) ?? prepared.Role,
            };

            // Foreground media of the linked media layer clears in the same serial step as the slide take (I160, C737).
            ClearForegroundMediaLocked(stack, resolved);
            long takeId = NoteTakeLocked(layer);
            _snapshot = _layerRouter.ApplyPreparedCue(_snapshot, StampTake(resolved, takeId));
            if (stage is { } update)
                _snapshot = WithStageCursor(_snapshot, update.Cursor);
            ReleaseDeadLayersLocked();
        }

        routeWatch.Stop();

        return await ComposeAndApplyAsync(Guid.NewGuid(), correlationId: null, prepareTimeMs, routeWatch.Elapsed.TotalMilliseconds, cacheHitTier, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Everything one compose takes from the gate: the snapshot, the output flags, the apply ticket, and the token that a newer compose cancels.</summary>
    private sealed record ComposeInput(
        LiveSessionSnapshot Snapshot,
        bool AudienceEnabled,
        bool StageEnabled,
        long Ticket,
        IMediaSlotBinding? TimingBinding,
        CancellationTokenSource ApplyCts,
        CancellationToken CallerToken);

    // The ticket, the snapshot, and its frame sequence (the session Version) are taken in one gate section, so they agree (I28).
    // A newer compose cancels the apply token of the older one, so an older frame stops before it starts another bind or preload.
    private ComposeInput BeginCompose(CancellationToken cancellationToken)
    {
        CancellationTokenSource applyCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        CancellationTokenSource? previous;
        ComposeInput input;
        lock (_gate)
        {
            previous = _applyCts;
            _applyCts = applyCts;
            input = new ComposeInput(
                _snapshot with { LayerStack = _layerStack.Current, FeedRoutings = BuildFeedRoutings() },
                _audienceEnabled,
                _stageEnabled,
                ++_composeTicket,
                _activeMediaBinding,
                applyCts,
                cancellationToken);
        }

        CancelQuietly(previous);
        return input;
    }

    private static void CancelQuietly(CancellationTokenSource? source)
    {
        try
        {
            source?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The older apply finished and disposed its token.
        }
    }

    private async Task<DispatchReceipt> ComposeAndApplyAsync(
        Guid commandId,
        string? correlationId,
        double prepareTimeMs,
        double routeTimeMs,
        CacheHitTier cacheHitTier,
        CancellationToken cancellationToken = default)
    {
        Stopwatch composeWatch = Stopwatch.StartNew();
        ComposeInput input = BeginCompose(cancellationToken);
        RenderFrameSet frames = _frameComposer.Compose(input.Snapshot);
        composeWatch.Stop();

        Stopwatch applyWatch = Stopwatch.StartNew();
        (bool applied, Exception? error) = await TryApplyAsync(input, frames, cancellationToken).ConfigureAwait(false);
        applyWatch.Stop();

        PipelineTiming timing = new()
        {
            PrepareTimeMs = prepareTimeMs,
            RouteTimeMs = routeTimeMs,
            ComposeTimeMs = composeWatch.Elapsed.TotalMilliseconds,
            ApplyTimeMs = applyWatch.Elapsed.TotalMilliseconds,
            MediaReadyTimeMs = error is null && input.TimingBinding?.IsReady == true ? applyWatch.Elapsed.TotalMilliseconds : 0,
            LoopGapMs = error is null ? input.TimingBinding?.LoopGapMs ?? 0 : 0,
            CacheHitTier = cacheHitTier,
        };

        if (error is not null)
        {
            _logger.LogError(error, "Failed applying composed frames for command {CommandId}.", commandId);
            return new DispatchReceipt { Succeeded = false, CommandId = commandId, CorrelationId = correlationId, Error = error.Message, Timing = timing };
        }

        if (applied)
        {
            RecordAppliedFrameFeedback(
                frames, input.Snapshot, input.AudienceEnabled, input.StageEnabled, applyWatch.Elapsed, composeWatch.Elapsed);
        }

        _diagnostics.RecordTiming(timing);
        Changed?.Invoke(this, EventArgs.Empty);

        return new DispatchReceipt
        {
            Succeeded = true,
            CommandId = commandId,
            CorrelationId = correlationId,
            Timing = timing,
            Note = applied ? null : SupersededNote,
        };
    }

    /// <summary>The receipt note of a frame that a newer frame replaced before it applied.</summary>
    public const string SupersededNote = "A newer frame replaced this frame before it applied.";

    /// <summary>
    /// How long one frame apply may run before the runtime gives up, releases the apply queue, and fails the receipt.
    /// A host adapter that never completes would otherwise block every later take (I28).
    /// </summary>
    public TimeSpan ApplyTimeout { get; set; } = TimeSpan.FromSeconds(10);

    // Applies the frames and turns every outcome into a value: applied, superseded by a newer frame (applied false, no error), or failed.
    private async Task<(bool Applied, Exception? Error)> TryApplyAsync(ComposeInput input, RenderFrameSet frames, CancellationToken cancellationToken)
    {
        try
        {
            return (await ApplyFramesInOrderAsync(input, frames).ConfigureAwait(false), null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && input.ApplyCts.IsCancellationRequested)
        {
            return (false, null);
        }
        catch (Exception ex)
        {
            return (false, ex);
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_applyCts, input.ApplyCts))
                    _applyCts = null;
            }

            input.ApplyCts.Dispose();
        }
    }

    /// <summary>
    /// Applies one composed frame set to the adapters, one apply at a time in compose order (I28).
    /// Ensures: a frame set composed before a newer one or before the last applied one is skipped (returns false), so a stack, routing,
    /// or topology compose that finishes late never replaces a newer take and never runs its media preload in the queue;
    /// an apply that runs longer than <see cref="ApplyTimeout"/> throws <see cref="TimeoutException"/> and releases the queue.
    /// </summary>
    private async Task<bool> ApplyFramesInOrderAsync(ComposeInput input, RenderFrameSet frames)
    {
        // A newer compose cancels <superseded>. It is checked between steps only: a step that is running on the host (a frame apply, a bind) always finishes,
        // because stopping it halfway leaves closed surfaces in the visual tree (WinUI fail-fast 0xC000027B, RO_E_CLOSED).
        // The adapters get the caller's token only, and the wait for the apply is not shortened by a newer frame, so two applies never overlap (I28).
        CancellationToken superseded = input.ApplyCts.Token;
        CancellationToken caller = input.CallerToken;
        await _applyOrder.WaitAsync(superseded).ConfigureAwait(false);
        try
        {
            lock (_gate)
            {
                if (input.Ticket < _lastAppliedTicket || input.Ticket < _composeTicket)
                    return false;

                _lastAppliedTicket = input.Ticket;
            }

            // There is ONE canonical render per screen, owned by the app-lifetime render service and
            // always on (so the operator preview works even when an output window is off). Apply each
            // screen's frame to its canonical render exactly once; the audience/stage windows and the
            // operator preview are passive surface mirrors of these renders. The audienceEnabled/
            // stageEnabled flags now gate only whether the output WINDOWS are shown (OutputWindowService)
            // and how feedback visibility is reported — not whether the render runs.
            List<Task> applyTasks = [];

            foreach (OutputScreen screen in input.Snapshot.SessionState.Screens.Values.Where(static s => s.Kind == OutputScreenKind.Audience))
                applyTasks.Add(ApplyAudienceScreenAsync(screen, frames, superseded, caller));

            foreach (OutputScreen screen in input.Snapshot.SessionState.Screens.Values.Where(static s => s.Kind == OutputScreenKind.Stage))
                applyTasks.Add(ApplyStageScreenAsync(screen, frames, superseded, caller));

            await WaitForApplyAsync(Task.WhenAll(applyTasks), caller).ConfigureAwait(false);
            return true;
        }
        finally
        {
            _applyOrder.Release();
        }
    }

    private async Task WaitForApplyAsync(Task applying, CancellationToken cancellationToken)
    {
        try
        {
            await applying.WaitAsync(ApplyTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _logger.LogError("Applying a frame did not finish within {Timeout}. The apply queue was released.", ApplyTimeout);
            throw;
        }
    }

    private async Task ApplyAudienceScreenAsync(
        OutputScreen screen,
        RenderFrameSet frames,
        CancellationToken superseded,
        CancellationToken cancellationToken)
    {
        ScreenConfiguration configuration = new()
        {
            ScreenId = screen.Id,
            RenderSize = screen.RenderSize,
            IsStage = false,
        };
        frames.AudienceFrames.TryGetValue(screen.Id, out AudienceRenderFrame? audienceFrame);

        foreach (IAudienceHostAdapter adapter in _audienceAdapters)
        {
            superseded.ThrowIfCancellationRequested();
            await adapter.EnsureSurfacesAsync(configuration, cancellationToken).ConfigureAwait(false);
            if (audienceFrame != null)
            {
                await BindFramePlaybackLayersAsync(adapter, audienceFrame, superseded, cancellationToken).ConfigureAwait(false);
                superseded.ThrowIfCancellationRequested();
                await adapter.ApplyFrameAsync(audienceFrame, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task ApplyStageScreenAsync(
        OutputScreen screen,
        RenderFrameSet frames,
        CancellationToken superseded,
        CancellationToken cancellationToken)
    {
        ScreenConfiguration configuration = new()
        {
            ScreenId = screen.Id,
            RenderSize = screen.RenderSize,
            IsStage = true,
        };

        foreach (IStageHostAdapter adapter in _stageAdapters)
        {
            superseded.ThrowIfCancellationRequested();
            await adapter.EnsureSurfacesAsync(configuration, cancellationToken).ConfigureAwait(false);
            if (frames.StageFrames.TryGetValue(screen.Id, out StageRenderFrame? frame))
                await adapter.ApplyFrameAsync(frame, cancellationToken).ConfigureAwait(false);
        }
    }

    // The superseded token is checked before each bind, so a stale frame starts no further preload (C737). A bind that is running always finishes.
    private async Task BindFramePlaybackLayersAsync(
        IAudienceHostAdapter adapter,
        AudienceRenderFrame frame,
        CancellationToken superseded,
        CancellationToken cancellationToken)
    {
        foreach (RenderLayerDescriptor layer in frame.Layers)
        {
            superseded.ThrowIfCancellationRequested();
            if (!ShouldBindPlaybackLayer(layer))
                continue;

            LayerSlotId slotId = LayerSlotId.For(frame.ScreenId, layer.Layer);
            IMediaSlotBinding? binding = await adapter
                .BindMediaSlotAsync(slotId, layer.Payload, cancellationToken)
                .ConfigureAwait(false);
            if (binding == null)
                continue;

            lock (_gate)
                RegisterActiveMediaBinding(layer.Layer, layer.Payload.TakeId, binding);
        }
    }

    private static bool ShouldBindPlaybackLayer(RenderLayerDescriptor layer) =>
        layer.Role is OutputLayerKind.Media or OutputLayerKind.Audio or OutputLayerKind.Announcements
        && layer.Payload.Detail is MediaRenderPayload
        && layer.IsVisible
        && !layer.IsSuppressed
        && layer.ClearState == LayerClearState.None;

    /// <summary>
    /// Writes host frame-application feedback back into the live session for operator diagnostics.
    /// Each output screen reports the resolved/applied backend frame sequence, apply timing, and
    /// visibility so <see cref="PipelineOperatorQueryProjection"/> can surface stale or dropped
    /// frames. Applied sequence advances only when the screen's output is actually enabled, so a
    /// disabled audience/stage output reads as resolved-ahead-of-applied (stale) rather than current.
    /// </summary>
    private void RecordAppliedFrameFeedback(
        RenderFrameSet frames,
        LiveSessionSnapshot snapshot,
        bool audienceEnabled,
        bool stageEnabled,
        TimeSpan applyDuration,
        TimeSpan composeDuration)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        lock (_gate)
        {
            GeneratedStateSnapshot generated = _snapshot.SessionState.GeneratedState;
            Dictionary<string, OutputHostFrameFeedbackState> map =
                new(generated.HostFeedback, StringComparer.OrdinalIgnoreCase);

            foreach (OutputScreen screen in snapshot.SessionState.Screens.Values)
            {
                if (!TryResolveScreenFrame(screen, frames, audienceEnabled, stageEnabled, out long? resolvedSequence, out bool visible))
                    continue;

                map.TryGetValue(screen.Id, out OutputHostFrameFeedbackState? prior);
                map[screen.Id] = new OutputHostFrameFeedbackState
                {
                    ScreenId = screen.Id,
                    EndpointId = screen.Id,
                    LastResolvedFrameSequence = resolvedSequence,
                    LastAppliedFrameSequence = visible ? resolvedSequence : prior?.LastAppliedFrameSequence,
                    LastAppliedAt = visible ? now : prior?.LastAppliedAt,
                    LastRenderDuration = composeDuration,
                    LastApplyDuration = applyDuration,
                    DroppedFrameCount = DroppedFrameCount(prior, visible, resolvedSequence),
                    IsVisible = visible,
                    EndpointHealth = EndpointHealth.Connected,
                };
            }

            // Only HostFeedback changes, so Version stays. Frame sequences are the session Version of the snapshot of one compose, and
            // the query services read HostFeedback from the snapshot on the Changed event, not from a Version change.
            _snapshot = _snapshot with
            {
                SessionState = _snapshot.SessionState with
                {
                    GeneratedState = generated with { HostFeedback = map },
                },
            };
        }
    }

    // The frame sequence of a screen and whether its output is on. False when the frame set has no frame for the screen.
    private static bool TryResolveScreenFrame(
        OutputScreen screen,
        RenderFrameSet frames,
        bool audienceEnabled,
        bool stageEnabled,
        out long? sequence,
        out bool visible)
    {
        sequence = null;
        visible = false;
        if (screen.Kind == OutputScreenKind.Audience && frames.AudienceFrames.TryGetValue(screen.Id, out AudienceRenderFrame? audienceFrame))
        {
            sequence = audienceFrame.Sequence;
            visible = audienceEnabled;
            return true;
        }

        if (screen.Kind == OutputScreenKind.Stage && frames.StageFrames.TryGetValue(screen.Id, out StageRenderFrame? stageFrame))
        {
            sequence = stageFrame.Sequence;
            visible = stageEnabled;
            return true;
        }

        return false;
    }

    private static int DroppedFrameCount(OutputHostFrameFeedbackState? prior, bool visible, long? resolvedSequence)
    {
        int dropped = prior?.DroppedFrameCount ?? 0;
        if (visible
            && prior?.LastAppliedFrameSequence is { } previousApplied
            && resolvedSequence is { } current
            && current > previousApplied + 1)
        {
            dropped += (int)Math.Min(int.MaxValue, current - previousApplied - 1);
        }

        return dropped;
    }

    // Caller holds the gate. A binding for a layer that holds no live payload is not registered (a late apply of an older frame, C737).
    // A layer keeps the players of one take only (I159). The host names a shared player by the slot of the screen that bound it first,
    // so a newer take can arrive under another slot key; its older players are dropped here, and a late bind of an older take is ignored.
    private void RegisterActiveMediaBinding(LayerId layer, long takeId, IMediaSlotBinding binding)
    {
        if (!HoldsLivePayloadLocked(layer) || !AcceptTakeLocked(layer, takeId))
            return;

        if (!_activeMediaBindings.TryGetValue(layer, out Dictionary<LayerSlotId, IMediaSlotBinding>? bindings))
        {
            bindings = [];
            _activeMediaBindings[layer] = bindings;
        }

        bindings.TryGetValue(binding.SlotId, out IMediaSlotBinding? replaced);
        bindings[binding.SlotId] = binding;
        _activeMediaBinding = binding;
        DetachUnusedBindingLocked(replaced, binding);

        if (_mediaBindingHandlers.ContainsKey(binding))
            return;

        MediaBindingHandlers handlers = new(
            HandleMediaBindingStateChanged,
            (sender, args) => HandleMediaPlaybackEnded(binding, args));
        binding.StateChanged += handlers.StateChanged;
        binding.PlaybackEnded += handlers.PlaybackEnded;
        _mediaBindingHandlers[binding] = handlers;
    }

    // Caller holds the gate. Returns false for a take older than the one the layer holds; drops the players of an older take.
    private bool AcceptTakeLocked(LayerId layer, long takeId)
    {
        if (_activeMediaTakes.TryGetValue(layer, out long held))
        {
            if (takeId < held)
                return false;

            if (takeId > held)
                DropBindingsLocked(layer);
        }

        _activeMediaTakes[layer] = takeId;
        return true;
    }

    private sealed record MediaBindingHandlers(EventHandler StateChanged, EventHandler<MediaPlaybackEndedEventArgs> PlaybackEnded);

    // Caller holds the gate. A retake gives a layer a new player (I159), so the runtime stops listening to the player it replaced.
    // The host owns the old player and disposes it; a late end from it is ignored anyway (C737).
    private void DetachUnusedBindingLocked(IMediaSlotBinding? replaced, IMediaSlotBinding current)
    {
        if (replaced is null || ReferenceEquals(replaced, current))
            return;

        if (_activeMediaBindings.Values.Any(map => map.ContainsValue(replaced)))
            return;

        if (_mediaBindingHandlers.Remove(replaced, out MediaBindingHandlers? handlers))
        {
            replaced.StateChanged -= handlers.StateChanged;
            replaced.PlaybackEnded -= handlers.PlaybackEnded;
        }

        if (ReferenceEquals(_activeMediaBinding, replaced))
            _activeMediaBinding = current;
    }

    // Caller holds the gate.
    private bool HoldsLivePayloadLocked(LayerId layer) =>
        _snapshot.SessionState.Layers.TryGetValue(layer, out LayerState? state) && HoldsLivePayload(state);

    private static bool HoldsLivePayload(LayerState state) => state.Payload != null && !state.IsCleared;

    // Caller holds the gate. Drops the media bindings of every layer that holds no live media, and the take order of every layer
    // that holds no live payload, is not in the stack, or is disabled, so transport never acts on a cleared, removed, disabled,
    // or replaced layer (C737).
    private void ReleaseDeadLayersLocked()
    {
        LayerStackDefinition stack = _layerStack.Current;
        foreach (LayerId layer in _activeMediaBindings.Keys.ToArray())
        {
            if (!HoldsLiveMediaLocked(layer) || stack.Find(layer) is not { IsEnabled: true })
                DropBindingsLocked(layer);
        }

        foreach (LayerId layer in _takeOrder.Keys.ToArray())
        {
            if (!HoldsLivePayloadLocked(layer) || stack.Find(layer) is not { IsEnabled: true })
                _takeOrder.Remove(layer);
        }
    }

    // Caller holds the gate.
    private bool HoldsLiveMediaLocked(LayerId layer) =>
        HoldsLivePayloadLocked(layer) && _snapshot.SessionState.Layers[layer].Payload?.Detail is MediaRenderPayload;

    // Caller holds the gate.
    private void DropBindingsLocked(LayerId layer)
    {
        _activeMediaTakes.Remove(layer);
        if (!_activeMediaBindings.Remove(layer, out Dictionary<LayerSlotId, IMediaSlotBinding>? bindings))
            return;

        foreach (IMediaSlotBinding binding in bindings.Values.Distinct())
        {
            if (_mediaBindingHandlers.Remove(binding, out MediaBindingHandlers? handlers))
            {
                binding.StateChanged -= handlers.StateChanged;
                binding.PlaybackEnded -= handlers.PlaybackEnded;
            }

            if (ReferenceEquals(_activeMediaBinding, binding))
                _activeMediaBinding = null;
        }

        _activeMediaBinding ??= _activeMediaBindings.Values.SelectMany(static map => map.Values).LastOrDefault();
    }

    // Caller holds the gate.
    // Returns the take id: one counter for the session, so each take has an id higher than every earlier take (I10, I159).
    private long NoteTakeLocked(LayerId layer) => _takeOrder[layer] = ++_takeCounter;

    // The take id is frozen into the payload with the rest of the payload at take-live (I10). The prepared cue itself, which the cue cache shares, is not changed.
    private static PreparedCueRecord StampTake(PreparedCueRecord cue, long takeId) =>
        cue with { Payload = cue.Payload with { TakeId = takeId } };

    private void HandleMediaBindingStateChanged(object? sender, EventArgs args)
    {
        _ = sender;
        _ = args;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // The player raises the end on its own thread. The decision runs under the gate, in order with takes (I28).
    // The layer is read from the binding when the event arrives (I159: one shared player for each layer take).
    private void HandleMediaPlaybackEnded(IMediaSlotBinding binding, MediaPlaybackEndedEventArgs args) =>
        _ = RunMediaEndAsync(binding.SlotId.Layer, binding, args);

    // Two gate sections: the first finds the media that ended, then the PlayNext request runs outside the gate (a handler dispatches the next take
    // and must not run inside it), and the second decides again, because a take can land in between (C737).
    private async Task RunMediaEndAsync(LayerId layer, IMediaSlotBinding binding, MediaPlaybackEndedEventArgs ended)
    {
        try
        {
            OutputLayerMedia? media;
            long takeId;
            bool found;
            lock (_gate)
                found = TryGetEndingMedia(layer, binding, ended, out media, out takeId);

            if (!found || media is null)
                return;

            bool hasNext = RequestPlayNext(layer, takeId, media);
            MediaEndAction action;
            lock (_gate)
                action = ApplyMediaEndLocked(layer, binding, ended, hasNext);

            if (action is MediaEndAction.Clear or MediaEndAction.FadeToClear)
                await ComposeAndApplyAsync(Guid.NewGuid(), correlationId: null, 0, 0, CacheHitTier.Miss).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Handling the end of media on layer {Layer} failed.", layer);
        }
    }

    /// <summary>
    /// Raised outside the gate when non-looping media with <c>PlayNext</c> ends on its live take.
    /// Ensures: a handler that has a next item sets <see cref="MediaPlayNextRequestedEventArgs.Handled"/> and takes that item through <c>ICueDispatcher</c> (I9);
    /// the runtime then keeps the layer. With no handler or no next item, the media takes its Stop mapping. The event can fire on any thread.
    /// </summary>
    public event EventHandler<MediaPlayNextRequestedEventArgs>? MediaPlayNextRequested;

    private bool RequestPlayNext(LayerId layer, long takeId, OutputLayerMedia media)
    {
        if (!media.PlayNext || media.Loop)
            return false;

        MediaPlayNextRequestedEventArgs args = new(layer, takeId, media);
        try
        {
            MediaPlayNextRequested?.Invoke(this, args);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "A PlayNext handler for layer {Layer} failed.", layer);
            return false;
        }

        return args.Handled;
    }

    /// <summary>The fade of a FadeToClear media end, in milliseconds.</summary>
    private const int FadeToClearMilliseconds = 800;

    // Caller holds the gate. Ensures (C737): an end event of a binding that is no longer the layer's player, of an older take, or of a layer that is not live, does nothing.
    private MediaEndAction ApplyMediaEndLocked(LayerId layer, IMediaSlotBinding binding, MediaPlaybackEndedEventArgs ended, bool hasNext)
    {
        if (!TryGetEndingMedia(layer, binding, ended, out OutputLayerMedia? media, out _))
            return MediaEndAction.Hold;

        MediaPlaybackMode mode = media.Loop ? MediaPlaybackMode.Loop : media.PlayNext ? MediaPlaybackMode.PlayNext : MediaPlaybackMode.Stop;
        MediaEndAction action = MediaEndPolicy.Decide(mode, media.EndBehavior, hasNext);
        if (action is not (MediaEndAction.Clear or MediaEndAction.FadeToClear))
            return action;

        SlideTransition? fade = action == MediaEndAction.FadeToClear
            ? TransitionCatalog.Find("fade")?.CreateDefault(FadeToClearMilliseconds)
            : null;
        _snapshot = _layerRouter.ClearLayers(_snapshot, [layer], fade);
        ReleaseDeadLayersLocked();
        return action;
    }

    // The ended media must be the live take of the layer: the take id must match when the player knows it, and the source must match.
    // A late end of take 1 after a retake (take 2) of the same file or of another file names take 1, so take 2 stays (I159, C737).
    private bool TryGetEndingMedia(
        LayerId layer,
        IMediaSlotBinding binding,
        MediaPlaybackEndedEventArgs ended,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out OutputLayerMedia? media,
        out long takeId)
    {
        media = null;
        takeId = 0;
        if (!TryGetLivePayload(layer, binding, out RenderPayloadDescriptor? payload)
            || (ended.TakeId is { } endedTake && endedTake != payload.TakeId)
            || (payload.Detail as MediaRenderPayload)?.Media is not { } live
            || ended.SourcePath is null
            || !string.Equals(live.ResolvedSourcePath ?? live.MediaId, ended.SourcePath, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        media = live;
        takeId = payload.TakeId;
        return true;
    }

    // Caller holds the gate. The live payload of the layer, when the binding is still one of its players.
    private bool TryGetLivePayload(LayerId layer, IMediaSlotBinding binding, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out RenderPayloadDescriptor? payload)
    {
        payload = null;
        if (!_activeMediaBindings.TryGetValue(layer, out Dictionary<LayerSlotId, IMediaSlotBinding>? bindings)
            || !bindings.ContainsValue(binding)
            || !_snapshot.SessionState.Layers.TryGetValue(layer, out LayerState? state)
            || state.IsCleared)
        {
            return false;
        }

        payload = state.Payload;
        return payload is not null;
    }
    // Caller holds the gate.
    private void ClearForegroundMediaLocked(LayerStackDefinition stack, PreparedCueRecord take)
    {
        if (take.Role != OutputLayerKind.Slide)
            return;

        IReadOnlyList<LayerId> foreground = ForegroundMediaRule.LayersToClearOnSlideTake(stack, take.Target, LiveMediaRoleLocked);
        if (foreground.Count > 0)
            _snapshot = _layerRouter.ClearLayers(_snapshot, foreground);
    }

    // Caller holds the gate. The role of the media that is live on a layer, or null when the layer holds no live media.
    private MediaCueRole? LiveMediaRoleLocked(LayerId layer) =>
        _snapshot.SessionState.Layers.TryGetValue(layer, out LayerState? state) && !state.IsCleared
            ? (state.Payload?.Detail as MediaRenderPayload)?.Media.Role
            : null;

    /// <summary>Re-reads the screens when the topology changes, then re-applies the live frames at the new render size.</summary>
    /// <remarks>Ensures: a screen resize reaches the canonical render at the new canvas size; live payloads stay unchanged (I10, I18). A late compose never replaces a newer frame (I28).</remarks>
    private void HandleTopologyChanged(object? sender, EventArgs args)
    {
        lock (_gate)
            _snapshot = RebuildTopologySnapshot(_snapshot);
        Changed?.Invoke(this, EventArgs.Empty);
        _ = ReapplyAfterTopologyChangeAsync();
    }

    private async Task ReapplyAfterTopologyChangeAsync()
    {
        try
        {
            await ComposeAndApplyAsync(Guid.NewGuid(), correlationId: null, 0, 0, CacheHitTier.Miss).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Re-applying frames after a topology change failed.");
        }
    }

    private void HandleRoutingChanged(object? sender, EventArgs args)
    {
        lock (_gate)
            _snapshot = RebuildTopologySnapshot(_snapshot);
        Changed?.Invoke(this, EventArgs.Empty);
        _ = InvalidateTransitionDefaultsAsync();
    }

    // A take aimed at the audio lane is an audio cue; otherwise the cue's own Target name decides between media and audio.
    private static PreparedMediaCue NormalizeMediaCueTarget(PreparedMediaCue cue, LayerId? targetLayer)
    {
        MediaPlaybackLayerTarget layerTarget = targetLayer?.Value == BuiltInLayerIds.Audio
            ? MediaPlaybackLayerTarget.Audio
            : MediaPlaybackLayerTargetNames.FromLayerName(cue.Target);
        OutputLayerKind layerKind = layerTarget == MediaPlaybackLayerTarget.Audio
            ? OutputLayerKind.Audio
            : OutputLayerKind.Media;

        return cue with
        {
            Target = MediaPlaybackLayerTargetNames.ToLayerName(layerTarget),
            LayerKind = layerKind,
        };
    }

    // The content kind of a media take: Audio for the audio lane, Image for a still, else Media (I153).
    private static LayerContentKinds MediaContentOf(PreparedMediaCue cue)
    {
        if (cue.LayerKind == OutputLayerKind.Audio)
            return LayerContentKinds.Audio;

        return string.Equals(cue.Media.MediaType, "image", StringComparison.OrdinalIgnoreCase)
            ? LayerContentKinds.Image
            : LayerContentKinds.Media;
    }

    // The content kind of a payload write: the payload kind decides, and the role decides when the payload kind has no content of its own.
    private static LayerContentKinds ContentOf(OutputLayerKind role, RenderPayloadDescriptor? payload) =>
        ContentOfPayloadKind(payload?.Kind) ?? ContentOfRole(role);

    private static LayerContentKinds? ContentOfPayloadKind(RenderPayloadKind? kind) => kind switch
    {
        RenderPayloadKind.Presentation => LayerContentKinds.Slide,
        RenderPayloadKind.Image => LayerContentKinds.Image,
        RenderPayloadKind.Video => LayerContentKinds.Media,
        RenderPayloadKind.Audio => LayerContentKinds.Audio,
        RenderPayloadKind.LiveVideo => LayerContentKinds.LiveVideo,
        RenderPayloadKind.Mask => LayerContentKinds.Mask,
        _ => null,
    };

    private static LayerContentKinds ContentOfRole(OutputLayerKind role) => role switch
    {
        OutputLayerKind.Audio => LayerContentKinds.Audio,
        OutputLayerKind.Media => LayerContentKinds.Media,
        OutputLayerKind.LiveVideo => LayerContentKinds.LiveVideo,
        OutputLayerKind.Props => LayerContentKinds.Prop,
        OutputLayerKind.Messages => LayerContentKinds.Message,
        OutputLayerKind.Mask => LayerContentKinds.Mask,
        _ => LayerContentKinds.Slide,
    };

    private static string RejectionText(LayerStackDefinition stack, LayerId layer, LayerContentKinds content, LayerTargetErrorCode? error) =>
        LayerRejectionText.For(stack, layer, content, error);

    private static DispatchReceipt Reject(Guid commandId, string? correlationId, string error, double prepareTimeMs = 0) => new()
    {
        Succeeded = false,
        CommandId = commandId,
        CorrelationId = correlationId,
        Error = error,
        Timing = new PipelineTiming { PrepareTimeMs = prepareTimeMs },
    };

    /// <summary>
    /// Finds a write that targets a layer that is missing, disabled, or does not accept the content (I153, I155). Caller holds the gate.
    /// Ensures: a payload write and a visible overlay each resolve through <see cref="LayerTargetResolver"/>; a failure gives a reason, else null.
    /// </summary>
    private string? WriteRejection(IEnumerable<LiveAction> actions)
    {
        LayerStackDefinition stack = _layerStack.Current;
        foreach (LiveAction action in actions)
        {
            if (WrittenLayer(action) is not { } write)
                continue;

            LayerTargetResult result = LayerTargetResolver.Resolve(stack, write.Content, write.Layer);
            if (result.Layer is null)
                return RejectionText(stack, write.Layer, write.Content, result.Error);
        }

        return null;
    }

    /// <summary>A write to one layer with the content it carries.</summary>
    private readonly record struct LayerWrite(LayerId Layer, LayerContentKinds Content);

    private static LayerWrite? WrittenLayer(LiveAction action)
    {
        if (action is { Kind: LiveActionKind.SetLayerPayload, Target.Layer: { } layer })
            return new LayerWrite(layer, ContentOf(action.Target.Role ?? OutputLayerKind.Slide, action.Payload));

        if (action is not { Kind: LiveActionKind.SetOverlayState, Overlay: { IsVisible: true } overlay }
            || !OverlayLayerIdentity.TryGetAudienceLayer(overlay.Kind, out OutputLayerKind kind))
        {
            return null;
        }

        return new LayerWrite(BuiltInLayerIds.For(kind), ContentOf(kind, payload: null));
    }

    private IReadOnlyDictionary<string, OutputLookFeedRouting> BuildFeedRoutings()
    {
        Dictionary<string, OutputLookFeedRouting> routings = new(StringComparer.OrdinalIgnoreCase);
        foreach (OutputLookFeedRouting route in _routing.ActiveLook.Routes ?? [])
            routings.TryAdd(route.FeedId, route);

        return routings;
    }

    /// <summary>
    /// Turns a stack edit into clear commands through the normal serial path (I154).
    /// Ensures: the layers of the diff that hold content clear, and the session Look is rebuilt, in ONE gate section before the method returns its first await;
    /// the frames then compose once. A reorder or other edit with nothing to clear still re-composes.
    /// </summary>
    private void HandleLayerStackChanged(object? sender, LayerStackChangedEventArgs args)
    {
        _ = sender;
        _ = RunStackChangeAsync(args);
    }

    private async Task RunStackChangeAsync(LayerStackChangedEventArgs args)
    {
        try
        {
            lock (_gate)
                ApplyStackChangeLocked(args);

            await ComposeAndApplyAsync(Guid.NewGuid(), correlationId: null, 0, 0, CacheHitTier.Miss).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Applying a layer stack change failed.");
        }
    }

    // Caller holds the gate. The diff is taken against the stack that is current now, so a layer that one edit removed and a later edit
    // put back is not wiped, and a take that landed on it before this handler ran stays live (I154, I28).
    private void ApplyStackChangeLocked(LayerStackChangedEventArgs args)
    {
        LayerId[] toClear = LayerStackDiff.Compute(args.Before, _layerStack.Current).LayersToClear.Where(HoldsContent).ToArray();
        if (toClear.Length > 0)
            _snapshot = _layerRouter.ClearLayers(_snapshot, toClear);

        _snapshot = _layerRouter.RefreshLook(_snapshot);
        ReleaseDeadLayersLocked();
    }

    // Caller holds the gate.
    private bool HoldsContent(LayerId layer) =>
        _snapshot.SessionState.Layers.TryGetValue(layer, out LayerState? state) && state.Payload != null
        || _snapshot.LayerSlots.TryGetValue(layer, out LayerSlot? slot) && slot.PreparedCue != null;

    private LiveSessionSnapshot InitializeSnapshot()
    {
        // The constructor reads the screens only. The session Look is read at the first command, so DI construction does not read the Look.
        return WithTopology(LiveSessionSnapshot.CreateEmpty());
    }

    // The session Look follows the Look and the stack (I158).
    private LiveSessionSnapshot RebuildTopologySnapshot(LiveSessionSnapshot snapshot) =>
        _layerRouter.RefreshLook(WithTopology(snapshot));

    private LiveSessionSnapshot WithTopology(LiveSessionSnapshot snapshot)
    {
        OutputTopologySnapshot topology = _topology.GetSnapshot();
        IReadOnlyDictionary<string, StageLayout> stageLayoutCatalog = _stageLayouts.GetLayouts();
        IReadOnlyDictionary<string, string> stageAssignments = _stageLayouts.GetDefaultLayoutIdsByScreenId();

        return snapshot with
        {
            SessionState = snapshot.SessionState with
            {
                Screens = topology.Screens,
                Endpoints = topology.Endpoints,
                ScreenMappings = topology.ScreenMappings,
                StageLayouts = stageLayoutCatalog,
                StageLayoutIdsByScreenId = stageAssignments,
            },
            ActiveLookId = _routing.ActiveLookId,
        };
    }
}
