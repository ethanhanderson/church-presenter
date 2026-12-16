using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Pipeline.Routing;
using ChurchPresenter.Backend.Rendering;

using AudienceFrame = ChurchPresenter.Backend.Rendering.AudienceRenderFrame;
using StageFrame = ChurchPresenter.Backend.Rendering.StageRenderFrame;

namespace ChurchPresenter.Backend.Pipeline.Rendering;

/// <summary>
/// Composes audience and stage frames from a pipeline live session snapshot.
/// </summary>
public sealed class FrameComposer(IRenderFrameResolver frameResolver)
{
    private readonly IRenderFrameResolver _frameResolver = frameResolver ?? throw new ArgumentNullException(nameof(frameResolver));

    /// <summary>
    /// Documented background-vs-media policy note (ProPresenter 7.11): a slide's own background
    /// media composites above the dedicated Media layer.
    /// </summary>
    internal const string BackgroundAboveMediaNote =
        "Slide background media composited above the Media layer (PP 7.11).";

    /// <summary>
    /// Resolves render frames for the supplied live session snapshot.
    /// Requires: <paramref name="snapshot"/> non-null.
    /// Ensures (I156): each audience frame lists the layers of <c>ScreenLayerPlanner.Plan</c> for that feed, bottom to top: the stack
    /// in <c>snapshot.LayerStack</c> (the default stack when null) and the feed Look routing in <c>snapshot.FeedRoutings</c>. A layer that the
    /// Look hides on that feed is absent from its frame. Audio is not composited (REQ-RND-020).
    /// Ensures (C743): every drawn layer descriptor carries <c>MaskId</c>, the mask id of that layer's own route (null when none), whether the layer is built-in or custom.
    /// Ensures: a Look mask route with no mask payload still draws the route mask.
    /// Ensures: a cleared, routed slot with a prior payload stays in the frame as an invisible, suppressed layer so its clear transition can run.
    /// Ensures: <see cref="BackgroundAboveMediaNote"/> is added once to a screen when the live Slide background has an explicit opaque fill
    /// and the Media layer is active; no background fill gives no note (REQ-RND-014, AC-RND-009). Gap: C203.
    /// </summary>
    public RenderFrameSet Compose(LiveSessionSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        RenderFrameSet frames = PlanAudienceFrames(_frameResolver.Resolve(snapshot.SessionState), snapshot);
        return AnnotateBackgroundMediaPolicy(frames);
    }

    /// <summary>
    /// Target trigger for <see cref="BackgroundAboveMediaNote"/> (REQ-RND-014). Skeleton stub; see C203.
    /// Requires: <paramref name="background"/> is the live Slide payload background.
    /// Ensures: true only when the background has an explicit, opaque fill (solid color with alpha 1, gradient, image, or video)
    /// and <paramref name="mediaLayerActive"/> is true. A transparent or missing fill gives false.
    /// </summary>
    internal static bool BackgroundFillHidesMedia(SceneBackground background, bool mediaLayerActive) =>
        throw new NotImplementedException("Skeleton stub: REQ-RND-014 background fill hides media check.");

    private static RenderFrameSet AnnotateBackgroundMediaPolicy(RenderFrameSet frames)
    {
        Dictionary<string, AudienceFrame> audienceFrames = new(frames.AudienceFrames, StringComparer.OrdinalIgnoreCase);
        bool changed = false;

        foreach ((string screenId, AudienceFrame frame) in frames.AudienceFrames)
        {
            bool mediaActive = frame.Layers.Any(static layer =>
                layer.Role == OutputLayerKind.Media
                && layer.IsVisible
                && !layer.IsSuppressed
                && layer.Payload.Detail is MediaRenderPayload);

            bool slideBackgroundMedia = frame.Layers.Any(static layer =>
                layer.Role == OutputLayerKind.Slide
                && layer.IsVisible
                && !layer.IsSuppressed
                && layer.Payload.Detail is PresentationRenderPayload presentation
                && !string.IsNullOrWhiteSpace(presentation.Scene.Background.MediaId));

            if (!mediaActive || !slideBackgroundMedia || frame.Diagnostics.Notes.Contains(BackgroundAboveMediaNote))
                continue;

            audienceFrames[screenId] = frame with
            {
                Diagnostics = frame.Diagnostics with
                {
                    Notes = [.. frame.Diagnostics.Notes, BackgroundAboveMediaNote],
                },
            };
            changed = true;
        }

        return changed ? frames with { AudienceFrames = audienceFrames } : frames;
    }

    private static RenderFrameSet PlanAudienceFrames(RenderFrameSet frames, LiveSessionSnapshot snapshot)
    {
        LayerStackDefinition stack = snapshot.LayerStack ?? LayerStackDefaults.CreateDefault();
        Dictionary<string, AudienceFrame> audienceFrames = new(frames.AudienceFrames, StringComparer.OrdinalIgnoreCase);
        foreach ((string screenId, AudienceFrame frame) in frames.AudienceFrames)
        {
            OutputLookFeedRouting routing = snapshot.FeedRoutings.TryGetValue(screenId, out OutputLookFeedRouting? feed)
                ? feed
                : new OutputLookFeedRouting { FeedId = screenId };
            audienceFrames[screenId] = frame with { Layers = PlanScreenLayers(stack, routing, snapshot, screenId) };
        }

        return frames with { AudienceFrames = audienceFrames };
    }

    // Builds one screen's layer list from ScreenLayerPlanner: order, visibility, ThemeVariantId, and MaskId come from the plan (I156, I157).
    private static IReadOnlyList<RenderLayerDescriptor> PlanScreenLayers(
        LayerStackDefinition stack,
        OutputLookFeedRouting routing,
        LiveSessionSnapshot snapshot,
        string screenId)
    {
        HashSet<LayerId> live = LiveLayerIds(snapshot);
        LayerId mask = new(BuiltInLayerIds.Mask);
        if (!string.IsNullOrWhiteSpace(LookRouteResolver.MaskFor(routing, mask)))
            live.Add(mask);

        List<RenderLayerDescriptor> layers = [];
        foreach (PlannedLayer planned in ScreenLayerPlanner.Plan(stack, routing, live))
        {
            RenderLayerDescriptor? descriptor = Describe(planned, snapshot, screenId);
            if (descriptor is not null)
                layers.Add(descriptor);
        }

        AddAudioLane(layers, snapshot, screenId);
        return layers;
    }

    // The audio lane is not visual, so the planner skips it and no Look routes it (I101). It stays last in every frame
    // so the host can bind its player; one player serves all screens (I159).
    private static void AddAudioLane(List<RenderLayerDescriptor> layers, LiveSessionSnapshot snapshot, string screenId)
    {
        if (snapshot.SessionState.Layers.TryGetValue(new LayerId(BuiltInLayerIds.Audio), out LayerState? audio) && audio.Payload != null)
            layers.Add(BackendRenderFrameResolver.CreateLayerDescriptor(audio, screenId, audio.Payload.ThemeVariantId, routed: true));
    }

    // Layers that hold content, plus layers that are clearing: a cleared slot with a prior payload stays in the frame so its clear transition can run.
    private static HashSet<LayerId> LiveLayerIds(LiveSessionSnapshot snapshot)
    {
        HashSet<LayerId> live = snapshot.SessionState.Layers.Values
            .Where(static state => state.Payload != null)
            .Select(static state => state.Layer)
            .ToHashSet();
        foreach (LayerSlot slot in snapshot.LayerSlots.Values)
        {
            if (IsClearingSlot(slot, out _))
                live.Add(slot.Layer);
        }

        return live;
    }

    private static RenderLayerDescriptor? Describe(PlannedLayer planned, LiveSessionSnapshot snapshot, string screenId)
    {
        if (snapshot.SessionState.Layers.TryGetValue(planned.Layer, out LayerState? state) && state.Payload != null)
            return BackendRenderFrameResolver.CreateLayerDescriptor(state, screenId, planned.ThemeVariantId ?? state.Payload.ThemeVariantId, routed: true) with { MaskId = planned.MaskId };

        if (snapshot.LayerSlots.TryGetValue(planned.Layer, out LayerSlot? slot) && IsClearingSlot(slot, out RenderPayloadDescriptor? payload))
            return CreateClearingDescriptor(slot, payload);

        return string.IsNullOrWhiteSpace(planned.MaskId) ? null : BackendRenderFrameResolver.CreateRouteMaskDescriptor(planned.MaskId);
    }

    private static RenderLayerDescriptor CreateClearingDescriptor(LayerSlot slot, RenderPayloadDescriptor payload) => new()
    {
        Layer = slot.Layer,
        Role = slot.Role,
        Payload = payload,
        IsVisible = false,
        IsSuppressed = true,
        ClearState = slot.State.ClearState == LayerClearState.None
            ? LayerClearState.Cleared
            : slot.State.ClearState,
        SourceCommandId = slot.State.SourceCommandId,
        Provenance = slot.State.Provenance,
        Transition = slot.Transition,
        PlayerState = slot.State.PlayerState,
        RenderErrors = slot.State.RenderErrors,
        Diagnostics = slot.State.Diagnostics,
    };

    private static bool IsClearingSlot(LayerSlot slot, out RenderPayloadDescriptor payload)
    {
        payload = slot.PriorPayload ?? slot.PreparedCue?.Payload ?? slot.State.Payload ?? new RenderPayloadDescriptor();

        if (slot.Role is OutputLayerKind.Audio or OutputLayerKind.Mask)
            return false;

        bool isCleared = slot.ClearOverride
            || slot.State.IsCleared
            || slot.State.ClearState != LayerClearState.None;

        return isCleared && !string.IsNullOrWhiteSpace(payload.Id);
    }
}
