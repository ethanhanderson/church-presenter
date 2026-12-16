using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Models.Themes;
using ChurchPresenter.Services.Output;
using ChurchPresenter.Services.Pipeline;

namespace ChurchPresenter.Backend.Pipeline.Routing;

/// <summary>
/// Applies prepared cues and clear actions to the live session snapshot.
/// </summary>
public interface ILayerRouter
{
    /// <summary>Applies a prepared cue to its target layer slot.</summary>
    /// <remarks>
    /// Requires: the prepared cue targets one layer: <c>Target</c> is resolved against the stack and <c>Role</c> is its role (I153).
    /// Ensures: only that slot changes (I16); transition = cue, then presentation/asset, then Show default;
    /// <c>EnterTimestamp</c> is set; a retake of the same identity is a normal replacement.
    /// Gap: C105 (the command it builds always has source Operator and no correlation id).
    /// </remarks>
    LiveSessionSnapshot ApplyPreparedCue(LiveSessionSnapshot snapshot, PreparedCueRecord preparedCue, LayerTransitionState? transition = null);

    /// <summary>Clears the specified layers.</summary>
    /// <remarks>
    /// Ensures: each target slot gets <c>ClearOverride = true</c> and keeps its prior payload for recovery;
    /// Mask is never cleared; non-target slots are unchanged; an empty layer set returns the same snapshot.
    /// <paramref name="transition"/>, when set, replaces the clear transition of every target slot (a fade-to-clear at media end, C737).
    /// After the clear, the slot and the layer state of every id that is not in the stack and is not built-in are removed, so a removed layer leaves no state behind (I154).
    /// </remarks>
    LiveSessionSnapshot ClearLayers(LiveSessionSnapshot snapshot, IEnumerable<LayerId> layers, SlideTransition? transition = null);

    /// <summary>Rebuilds the session Look (routes from the stack, clear groups resolved against the stack) from the routing service.</summary>
    /// <remarks>Ensures: only <c>SessionState.ActiveLook</c> changes; the runtime calls it under its gate before it executes a command that reads clear groups (I158).</remarks>
    LiveSessionSnapshot RefreshLook(LiveSessionSnapshot snapshot);

    /// <summary>Clears a configured clear group from the active Look.</summary>
    /// <remarks>Ensures (I158): clears exactly the layers of <c>ClearGroupResolver.Resolve</c> against the current stack; non-member slots are unchanged.</remarks>
    LiveSessionSnapshot ClearGroup(LiveSessionSnapshot snapshot, string clearGroupId);

    /// <summary>Replaces the payload on a layer slot, retaining prior payload for recovery.</summary>
    /// <remarks>
    /// Requires: the caller is an explicit retake, refresh, or recovery command; never a content-change handler (I10).
    /// Ensures: only <paramref name="layer"/> changes; <c>PriorPayload</c> holds the replaced payload; the clear override is released.
    /// </remarks>
    LiveSessionSnapshot ReplaceLayerPayload(LiveSessionSnapshot snapshot, LayerId layer, PreparedCueRecord preparedCue, LayerTransitionState? transition = null);

    /// <summary>Releases runtime clear overrides for the specified layers.</summary>
    LiveSessionSnapshot ReleaseClearedLayers(LiveSessionSnapshot snapshot, IEnumerable<LayerId> layers);

    /// <summary>Advances build index on a frozen slide or announcements payload.</summary>
    /// <remarks>
    /// Ensures: the payload id is unchanged; no document change; no other slot or player restarts;
    /// returns the same snapshot when no build is left or the slot holds no presentation payload (REQ-RT-024).
    /// </remarks>
    LiveSessionSnapshot ApplyNextBuild(LiveSessionSnapshot snapshot, LayerId layer, int delta = 1);

    /// <summary>Re-evaluates provider-driven visibility on frozen slide payloads.</summary>
    LiveSessionSnapshot TickSlidePayloads(LiveSessionSnapshot snapshot);
}

/// <summary>
/// Converts prepared cue records into backend live commands and mutates the session snapshot.
/// </summary>
public sealed class LayerRouter(
    IBackendRenderEngine renderEngine,
    ILiveCommandExecutor commandExecutor,
    IOutputRoutingService routingService,
    IShowTransitionDefaults transitionDefaults,
    ILayerStackService layerStack) : ILayerRouter
{
    private readonly ILayerStackService _layerStack = layerStack ?? throw new ArgumentNullException(nameof(layerStack));
    private readonly IBackendRenderEngine _renderEngine = renderEngine ?? throw new ArgumentNullException(nameof(renderEngine));
    private readonly ILiveCommandExecutor _commandExecutor = commandExecutor ?? throw new ArgumentNullException(nameof(commandExecutor));
    private readonly IOutputRoutingService _routingService = routingService ?? throw new ArgumentNullException(nameof(routingService));
    private readonly IShowTransitionDefaults _transitionDefaults = transitionDefaults ?? throw new ArgumentNullException(nameof(transitionDefaults));

    /// <inheritdoc />
    public LiveSessionSnapshot ApplyPreparedCue(
        LiveSessionSnapshot snapshot,
        PreparedCueRecord preparedCue,
        LayerTransitionState? transition = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(preparedCue);

        LiveCommand command = LiveCommandExecutor.SetLayerPayload(
            preparedCue.Target,
            preparedCue.Role,
            preparedCue.Payload,
            source: new LiveCommandSource { Kind = LiveCommandSourceKind.Operator },
            transition: ResolveLayerTransition(preparedCue, transition));

        return ApplyCommand(snapshot, command, preparedCue, clearOverride: false);
    }

    /// <inheritdoc />
    public LiveSessionSnapshot ClearLayers(LiveSessionSnapshot snapshot, IEnumerable<LayerId> layers, SlideTransition? transition = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(layers);

        HashSet<LayerId> layerSet = layers.Where(static layer => layer.Value != BuiltInLayerIds.Mask).ToHashSet();
        if (layerSet.Count == 0)
            return snapshot;

        LiveCommand command = LiveCommandExecutor.ClearLayers(layerSet);
        LiveSessionSnapshot cleared = ApplyCommand(snapshot, command, preparedCue: null, clearOverride: true, clearedLayers: layerSet, clearTransition: transition);
        return PruneRemovedLayers(cleared);
    }

    /// <inheritdoc />
    public LiveSessionSnapshot RefreshLook(LiveSessionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        return snapshot with { SessionState = EnsureActiveLook(snapshot.SessionState) };
    }

    // A cleared layer that left the stack keeps no slot and no layer state (I154). Built-in layers always stay.
    private LiveSessionSnapshot PruneRemovedLayers(LiveSessionSnapshot snapshot)
    {
        LayerStackDefinition stack = _layerStack.Current;
        LayerId[] gone = snapshot.SessionState.Layers.Keys
            .Concat(snapshot.LayerSlots.Keys)
            .Where(id => !id.IsBuiltIn && stack.Find(id) is null)
            .Distinct()
            .ToArray();
        if (gone.Length == 0)
            return snapshot;

        Dictionary<LayerId, LayerSlot> slots = new(snapshot.LayerSlots);
        Dictionary<LayerId, LayerState> layers = new(snapshot.SessionState.Layers);
        foreach (LayerId id in gone)
        {
            slots.Remove(id);
            layers.Remove(id);
        }

        return snapshot with
        {
            LayerSlots = slots,
            SessionState = snapshot.SessionState with { Layers = layers },
        };
    }

    /// <inheritdoc />
    public LiveSessionSnapshot ClearGroup(LiveSessionSnapshot snapshot, string clearGroupId)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentException.ThrowIfNullOrWhiteSpace(clearGroupId);

        HashSet<LayerId> clearedLayers = ResolveClearGroupLayers(clearGroupId);
        if (clearedLayers.Count == 0)
            return ApplyCommand(snapshot, LiveCommandExecutor.ClearGroup(clearGroupId), preparedCue: null, clearOverride: true);

        return PruneRemovedLayers(ApplyCommand(
            snapshot,
            LiveCommandExecutor.ClearLayers(clearedLayers),
            preparedCue: null,
            clearOverride: true,
            clearedLayers: clearedLayers));
    }

    /// <inheritdoc />
    public LiveSessionSnapshot ReplaceLayerPayload(
        LiveSessionSnapshot snapshot,
        LayerId layer,
        PreparedCueRecord preparedCue,
        LayerTransitionState? transition = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(preparedCue);

        RenderPayloadDescriptor? priorPayload = snapshot.SessionState.Layers.TryGetValue(layer, out LayerState? current)
            ? current.Payload
            : null;

        LiveSessionSnapshot updated = ApplyPreparedCue(snapshot, preparedCue with { Target = layer }, transition);
        Dictionary<LayerId, LayerSlot> slots = new(updated.LayerSlots);
        if (slots.TryGetValue(layer, out LayerSlot? slot))
        {
            slots[layer] = slot with
            {
                PriorPayload = priorPayload,
                ClearOverride = false,
            };
        }

        return updated with { LayerSlots = slots };
    }

    /// <inheritdoc />
    public LiveSessionSnapshot ReleaseClearedLayers(LiveSessionSnapshot snapshot, IEnumerable<LayerId> layers)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(layers);

        Dictionary<LayerId, LayerSlot> slots = new(snapshot.LayerSlots);
        foreach (LayerId layer in layers)
        {
            if (slots.TryGetValue(layer, out LayerSlot? slot))
                slots[layer] = slot with { ClearOverride = false };
        }

        return snapshot with { LayerSlots = slots };
    }

    /// <inheritdoc />
    public LiveSessionSnapshot ApplyNextBuild(LiveSessionSnapshot snapshot, LayerId layer, int delta = 1)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        if (!snapshot.LayerSlots.TryGetValue(layer, out LayerSlot? slot)
            || slot.PreparedCue?.Payload.Detail is not PresentationRenderPayload presentation)
        {
            return snapshot;
        }

        if (!FrozenSlidePayloadMutation.TryAdvanceBuild(presentation, delta, out PresentationRenderPayload updatedPresentation))
            return snapshot;

        RenderPayloadDescriptor updatedPayload = slot.PreparedCue.Payload with { Detail = updatedPresentation };
        return ApplyUpdatedPresentationPayload(snapshot, layer, slot, updatedPayload);
    }

    /// <inheritdoc />
    public LiveSessionSnapshot TickSlidePayloads(LiveSessionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        LiveSessionSnapshot current = snapshot;
        foreach ((LayerId layer, LayerSlot slot) in snapshot.LayerSlots.Where(static pair => pair.Value.Role is OutputLayerKind.Slide or OutputLayerKind.Announcements).ToArray())
        {
            if (slot.PreparedCue?.Payload.Detail is not PresentationRenderPayload presentation)
                continue;

            if (!presentation.HasVisibilityLinks && !presentation.HasDynamicGlyphs)
                continue;

            if (!FrozenSlidePayloadMutation.TryApplyProviderTicks(
                    presentation,
                    current.SessionState.GeneratedState,
                    out PresentationRenderPayload updatedPresentation))
            {
                continue;
            }

            RenderPayloadDescriptor updatedPayload = slot.PreparedCue.Payload with { Detail = updatedPresentation };
            current = ApplyUpdatedPresentationPayload(current, layer, current.LayerSlots[layer], updatedPayload);
        }

        return current;
    }

    private LiveSessionSnapshot ApplyUpdatedPresentationPayload(
        LiveSessionSnapshot snapshot,
        LayerId layer,
        LayerSlot slot,
        RenderPayloadDescriptor updatedPayload)
    {
        PreparedCueRecord updatedPreparedCue = slot.PreparedCue! with { Payload = updatedPayload };
        Dictionary<LayerId, LayerSlot> slots = new(snapshot.LayerSlots)
        {
            [layer] = slot with { PreparedCue = updatedPreparedCue },
        };

        Dictionary<LayerId, LayerState> layers = new(snapshot.SessionState.Layers);
        if (layers.TryGetValue(layer, out LayerState? layerState))
            layers[layer] = layerState with { Payload = updatedPayload };

        LiveRenderSessionState sessionState = snapshot.SessionState with
        {
            Layers = layers,
            Version = snapshot.SessionState.Version + 1,
        };

        return snapshot with
        {
            SessionState = sessionState,
            LayerSlots = slots,
            Version = sessionState.Version,
        };
    }

    private LiveSessionSnapshot ApplyCommand(
        LiveSessionSnapshot snapshot,
        LiveCommand command,
        PreparedCueRecord? preparedCue,
        bool clearOverride,
        IReadOnlySet<LayerId>? clearedLayers = null,
        SlideTransition? clearTransition = null)
    {
        LiveRenderSessionState sessionState = EnsureActiveLook(snapshot.SessionState);
        ActionResult result = _commandExecutor.Execute(sessionState, command);
        Dictionary<LayerId, LayerSlot> slots = new(snapshot.LayerSlots);

        if (preparedCue != null)
            SetPreparedSlot(slots, result.State, preparedCue);
        else if (clearedLayers != null)
            SetClearedSlots(slots, result.State, clearedLayers, clearOverride, clearTransition);

        return snapshot with
        {
            SessionState = result.State,
            LayerSlots = slots,
            Version = result.State.Version,
            ActiveLookId = _routingService.ActiveLookId,
        };
    }

    private static void SetPreparedSlot(
        Dictionary<LayerId, LayerSlot> slots,
        LiveRenderSessionState state,
        PreparedCueRecord preparedCue)
    {
        LayerId layer = preparedCue.Target;
        LayerState layerState = state.Layers.TryGetValue(layer, out LayerState? updatedLayer)
            ? updatedLayer
            : new LayerState { Layer = layer, Role = preparedCue.Role };

        slots[layer] = new LayerSlot
        {
            Layer = layer,
            Role = preparedCue.Role,
            PreparedCue = preparedCue,
            State = layerState,
            EnterTimestamp = DateTimeOffset.UtcNow,
            Transition = layerState.Transition,
            ClearOverride = false,
            PriorPayload = slots.TryGetValue(layer, out LayerSlot? existing) ? existing.PriorPayload : null,
        };
    }

    private void SetClearedSlots(
        Dictionary<LayerId, LayerSlot> slots,
        LiveRenderSessionState state,
        IReadOnlySet<LayerId> clearedLayers,
        bool clearOverride,
        SlideTransition? clearTransition)
    {
        foreach (LayerId layer in clearedLayers)
        {
            slots.TryGetValue(layer, out LayerSlot? existing);
            OutputLayerKind role = existing?.Role ?? RoleOfId(layer);
            LayerState layerState = state.Layers.TryGetValue(layer, out LayerState? updatedLayer)
                ? updatedLayer
                : new LayerState { Layer = layer, Role = role };

            slots[layer] = new LayerSlot
            {
                Layer = layer,
                Role = role,
                PreparedCue = null,
                State = layerState,
                EnterTimestamp = existing?.EnterTimestamp ?? default,
                Transition = ResolveClearTransition(layer, role, existing, clearTransition),
                ClearOverride = clearOverride,
                PriorPayload = existing?.PreparedCue?.Payload ?? existing?.State.Payload,
            };
        }
    }

    private OutputLayerKind RoleOfId(LayerId layer) =>
        LayerRoles.RoleOf(_layerStack.Current, layer) ?? OutputLayerKind.Slide;

    private LiveRenderSessionState EnsureActiveLook(LiveRenderSessionState sessionState)
    {
        LookPreset look = ConvertLook(_routingService.ActiveLook, _routingService.Feeds);
        return sessionState with { ActiveLook = look };
    }

    private LookPreset ConvertLook(OutputLookDefinition look, IReadOnlyList<OutputFeedDefinition> feeds)
    {
        LayerStackDefinition stack = _layerStack.Current;
        ArgumentNullException.ThrowIfNull(look);
        ArgumentNullException.ThrowIfNull(feeds);

        HashSet<string> audienceScreenIds = feeds
            .Select(feed => feed.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return new LookPreset
        {
            Id = string.IsNullOrWhiteSpace(look.Id) ? "default" : look.Id,
            Name = string.IsNullOrWhiteSpace(look.Name) ? "Default" : look.Name,
            ScreenRoutes = look.Routes
                .Where(route => audienceScreenIds.Contains(route.FeedId))
                .Select(route => new ScreenLayerRouting
                {
                    ScreenId = route.FeedId,
                    Layers = BuildRoutes(route, stack),
                })
                .ToArray(),
            ClearGroups = look.ClearGroups
                .Select(clearGroup => new ClearGroup
                {
                    Id = clearGroup.Id,
                    Name = clearGroup.Name,
                    Layers = ClearGroupResolver.Resolve(clearGroup, stack).ToHashSet(),
                })
                .Where(static clearGroup => clearGroup.Layers.Count > 0)
                .ToArray(),
        };
    }

    // One route per visual layer of the stack, custom layers included, keyed by layer id (I157). Every layer carries its own route mask (C743).
    private static LayerRoute[] BuildRoutes(OutputLookFeedRouting route, LayerStackDefinition stack) =>
        stack.VisualBottomToTop
            .Select(layer => new LayerRoute
            {
                Layer = layer.Id,
                IsEnabled = LookRouteResolver.IsVisible(route, layer),
                ThemeVariantId = LookRouteResolver.ThemeVariantFor(route, layer.Id),
                MaskId = LookRouteResolver.MaskFor(route, layer.Id),
            })
            .ToArray();

    private HashSet<LayerId> ResolveClearGroupLayers(string clearGroupId)
    {
        OutputLookClearGroupDefinition? clearGroup = _routingService.ActiveLook.ClearGroups.FirstOrDefault(group =>
            string.Equals(group.Id, clearGroupId, StringComparison.OrdinalIgnoreCase));

        return clearGroup == null
            ? new HashSet<LayerId>()
            : ClearGroupResolver.Resolve(clearGroup, _layerStack.Current).ToHashSet();
    }

    private LayerTransitionState ResolveLayerTransition(
        PreparedCueRecord preparedCue,
        LayerTransitionState? explicitTransition)
    {
        if (explicitTransition != null && explicitTransition.Phase != LayerTransitionPhase.None)
            return explicitTransition;

        return TransitionResolver.ToLayerTransition(ResolveTransition(preparedCue.Target, preparedCue.Role, preparedCue.Transition));
    }

    // Precedence: cue or presentation, then the layer default, then the Show default of the role. Audio and Mask have no transition.
    private SlideTransition? ResolveTransition(LayerId layer, OutputLayerKind role, SlideTransition? cueTransition) =>
        role is OutputLayerKind.Audio or OutputLayerKind.Mask
            ? null
            : cueTransition ?? LayerDefaultTransition(layer) ?? GlobalFallbackOf(role);

    // A layer DefaultTransitionId names a TransitionCatalog entry; an unknown id gives no default.
    private SlideTransition? LayerDefaultTransition(LayerId layer) =>
        TransitionCatalog.Find(_layerStack.Current.Find(layer)?.DefaultTransitionId)?.CreateDefault();

    private SlideTransition? GlobalFallbackOf(OutputLayerKind role) => role switch
    {
        OutputLayerKind.Slide or OutputLayerKind.Announcements => _transitionDefaults.GlobalSlideFallback,
        OutputLayerKind.Media => _transitionDefaults.GlobalMediaFallback,
        _ => null,
    };

    private LayerTransitionState ResolveClearTransition(LayerId layer, OutputLayerKind role, LayerSlot? existing, SlideTransition? overrideTransition)
    {
        return TransitionResolver.ToLayerTransition(overrideTransition ?? ResolveTransition(layer, role, existing?.PreparedCue?.Transition));
    }
}
