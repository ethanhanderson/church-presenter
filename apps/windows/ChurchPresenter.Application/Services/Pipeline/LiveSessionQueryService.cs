using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Pipeline.Routing;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Services.Output;

using BackendOutputLayerKind = ChurchPresenter.Backend.Rendering.OutputLayerKind;

namespace ChurchPresenter.Services.Pipeline;

/// <summary>
/// Projects the pipeline live session snapshot into operator query DTOs.
/// </summary>
public sealed class LiveSessionQueryService : ILiveSessionQueryService
{
    private readonly CuePipelineRuntime _runtime;
    private readonly IOutputRoutingService _routing;
    private readonly ILayerStackService _layerStack;

    /// <summary>Creates the query service and begins tracking pipeline changes.</summary>
    public LiveSessionQueryService(CuePipelineRuntime runtime, IOutputRoutingService routing, ILayerStackService layerStack)
    {
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _routing = routing ?? throw new ArgumentNullException(nameof(routing));
        _layerStack = layerStack ?? throw new ArgumentNullException(nameof(layerStack));

        _runtime.Changed += HandleChanged;
        _routing.Changed += HandleRoutingChanged;
        _layerStack.Changed += HandleRoutingChanged;
        Current = BuildSnapshot(_runtime.Snapshot, _routing, _layerStack.Current);
    }

    /// <inheritdoc />
    public event EventHandler<LiveSessionQueryChangedEventArgs>? Changed;

    /// <inheritdoc />
    public LiveSessionQuerySnapshot Current { get; private set; }

    private void HandleChanged(object? sender, EventArgs args)
    {
        LiveSessionQuerySnapshot next = BuildSnapshot(_runtime.Snapshot, _routing, _layerStack.Current);
        if (AreEquivalent(Current, next))
            return;

        Current = next;
        Changed?.Invoke(this, new LiveSessionQueryChangedEventArgs { Snapshot = Current });
    }

    private void HandleRoutingChanged(object? sender, EventArgs args)
    {
        _ = sender;
        _ = args;
        LiveSessionQuerySnapshot next = BuildSnapshot(_runtime.Snapshot, _routing, _layerStack.Current);
        if (AreEquivalent(Current, next))
            return;

        Current = next;
        Changed?.Invoke(this, new LiveSessionQueryChangedEventArgs { Snapshot = Current });
    }

    internal static bool AreEquivalent(LiveSessionQuerySnapshot left, LiveSessionQuerySnapshot right)
    {
        return AreHeadersEquivalent(left, right)
            && left.Looks.SequenceEqual(right.Looks)
            && AreTimersEquivalent(left.Timers, right.Timers)
            && AreLayerSlotsEquivalent(left.LayerSlots, right.LayerSlots)
            && left.ActiveLayers.SequenceEqual(right.ActiveLayers)
            && AreClearGroupsEquivalent(left.ClearGroups, right.ClearGroups);
    }

    private static bool AreHeadersEquivalent(LiveSessionQuerySnapshot left, LiveSessionQuerySnapshot right)
    {
        return left.Version == right.Version
            && string.Equals(left.ActiveLookId, right.ActiveLookId, StringComparison.Ordinal)
            && string.Equals(left.LivePresentationPath, right.LivePresentationPath, StringComparison.Ordinal)
            && string.Equals(left.LiveSlideId, right.LiveSlideId, StringComparison.Ordinal)
            && ReferenceEquals(left.LayerStack, right.LayerStack)
            && ReferenceEquals(left.StageCursor, right.StageCursor);
    }

    private static bool AreTimersEquivalent(
        IReadOnlyDictionary<string, TimerSnapshot> left,
        IReadOnlyDictionary<string, TimerSnapshot> right)
    {
        if (left.Count != right.Count)
            return false;

        foreach (KeyValuePair<string, TimerSnapshot> pair in left)
        {
            if (!right.TryGetValue(pair.Key, out TimerSnapshot? other) || pair.Value != other)
                return false;
        }

        return true;
    }

    private static bool AreLayerSlotsEquivalent(
        IReadOnlyDictionary<LayerId, LiveLayerSlotQuery> left,
        IReadOnlyDictionary<LayerId, LiveLayerSlotQuery> right)
    {
        if (left.Count != right.Count)
            return false;

        foreach (KeyValuePair<LayerId, LiveLayerSlotQuery> pair in left)
        {
            if (!right.TryGetValue(pair.Key, out LiveLayerSlotQuery? other)
                || pair.Value != other)
            {
                return false;
            }
        }

        return true;
    }

    private static bool AreClearGroupsEquivalent(
        IReadOnlyList<LiveClearGroupQuery> left,
        IReadOnlyList<LiveClearGroupQuery> right)
    {
        if (left.Count != right.Count)
            return false;

        for (int i = 0; i < left.Count; i++)
        {
            LiveClearGroupQuery current = left[i];
            LiveClearGroupQuery next = right[i];
            if (!string.Equals(current.Id, next.Id, StringComparison.Ordinal)
                || !string.Equals(current.Name, next.Name, StringComparison.Ordinal)
                || !string.Equals(current.Icon, next.Icon, StringComparison.Ordinal)
                || current.TintEnabled != next.TintEnabled
                || !string.Equals(current.TintColor, next.TintColor, StringComparison.Ordinal)
                || !current.Scopes.SequenceEqual(next.Scopes)
                || !current.Layers.SequenceEqual(next.Layers)
                || current.StopPresentationTimeline != next.StopPresentationTimeline
                || current.StopAnnouncementTimeline != next.StopAnnouncementTimeline)
            {
                return false;
            }
        }

        return true;
    }

    internal static LiveSessionQuerySnapshot BuildSnapshot(
        LiveSessionSnapshot snapshot,
        IOutputRoutingService routing,
        LayerStackDefinition stack)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(routing);
        ArgumentNullException.ThrowIfNull(stack);

        LiveRenderSessionState sessionState = snapshot.SessionState;
        LayerSlot? slideSlot = MostRecentLiveSlideSlot(snapshot);
        PresentationRenderPayload? slidePayload = slideSlot?.PreparedCue?.Payload.Detail as PresentationRenderPayload
            ?? slideSlot?.State.Payload?.Detail as PresentationRenderPayload;

        return new LiveSessionQuerySnapshot
        {
            Version = snapshot.Version,
            LayerStack = stack,
            ActiveLookId = routing.ActiveLookId,
            LivePresentationPath = slidePayload?.PresentationPath,
            LiveSlideId = slidePayload?.SlideId,
            StageCursor = snapshot.StageCursor,
            Timers = new Dictionary<string, TimerSnapshot>(sessionState.GeneratedState.Timers, StringComparer.OrdinalIgnoreCase),
            Looks = routing.Looks
                .Select(look => new LiveLookQueryOption
                {
                    Id = look.Id,
                    Name = look.Name,
                    IsActive = string.Equals(look.Id, routing.ActiveLookId, StringComparison.OrdinalIgnoreCase),
                })
                .ToArray(),
            LayerSlots = snapshot.LayerSlots
                .ToDictionary(
                    static pair => pair.Key,
                    static pair => new LiveLayerSlotQuery
                    {
                        Layer = pair.Key,
                        Role = pair.Value.Role,
                        ClearOverride = pair.Value.ClearOverride,
                        PreparedContentId = pair.Value.PreparedCue?.ContentRef.Id,
                        PayloadId = pair.Value.State.Payload?.Id,
                        EnterTimestamp = pair.Value.EnterTimestamp,
                        PresentationPath = SlotPresentation(pair.Value)?.PresentationPath,
                        SlideId = SlotPresentation(pair.Value)?.SlideId,
                    }),
            ActiveLayers = BuildActiveLayerQueries(sessionState, stack).ToArray(),
            ClearGroups = routing.ActiveLook.ClearGroups
                .Select(clearGroup => new LiveClearGroupQuery
                {
                    Id = clearGroup.Id,
                    Name = clearGroup.Name,
                    Icon = clearGroup.Icon,
                    TintEnabled = clearGroup.TintEnabled,
                    TintColor = clearGroup.TintColor,
                    Scopes = clearGroup.Scopes.ToArray(),
                    Layers = ClearGroupResolver.Resolve(clearGroup, stack),
                    StopPresentationTimeline = clearGroup.StopPresentationTimeline,
                    StopAnnouncementTimeline = clearGroup.StopAnnouncementTimeline,
                })
                .Where(static clearGroup => clearGroup.Layers.Count > 0)
                .OrderBy(static clearGroup => clearGroup.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray(),
        };
    }

    // What a slot shows now: the live state payload only, not PreparedCue (which MostRecentLiveSlideSlot prefers for the live slide identity). A cleared slot keeps its PreparedCue but shows nothing, so a macro LayerShows reads false after a clear (C815, I165).
    private static PresentationRenderPayload? SlotPresentation(LayerSlot slot) =>
        slot.State is { IsCleared: false, Payload: not null }
            ? slot.State.Payload.Detail as PresentationRenderPayload
            : null;

    // The live slide is the one on the most recently entered live Slide-role layer, built-in or custom (C743).
    // A tie goes to the built-in layer. With no live slide layer, the built-in slide slot is used, so a cleared slide keeps its last identity.
    private static LayerSlot? MostRecentLiveSlideSlot(LiveSessionSnapshot snapshot)
    {
        LayerSlot? live = snapshot.LayerSlots.Values
            .Where(static slot => slot.Role == BackendOutputLayerKind.Slide
                && slot.PreparedCue != null
                && slot.State is { IsCleared: false, Payload: not null })
            .OrderByDescending(static slot => slot.EnterTimestamp)
            .ThenBy(static slot => slot.Layer.IsBuiltIn ? 0 : 1)
            .FirstOrDefault();

        return live ?? (snapshot.LayerSlots.TryGetValue(new LayerId(BuiltInLayerIds.Slide), out LayerSlot? builtIn) ? builtIn : null);
    }

    // A built-in layer keeps its portable id and display name; a custom layer uses its id and its stack name.
    private static (string Id, string DisplayName) LayerLabel(LayerState layerState, LayerStackDefinition stack)
    {
        if (layerState.Layer.IsBuiltIn)
        {
            OutputLayerDefinition definition = OutputRoutingDefaults.GetLayerDefinition(layerState.Role);
            return (definition.Id, definition.DisplayName);
        }

        return (layerState.Layer.Value, stack.Find(layerState.Layer)?.Name ?? layerState.Layer.Value);
    }

    private static IEnumerable<LiveLayerStateQuery> BuildActiveLayerQueries(LiveRenderSessionState state, LayerStackDefinition stack)
    {
        foreach (LayerState layerState in state.Layers.Values
                     .OrderBy(static layer => layer.Layer.IsBuiltIn ? 0 : 1) // built-in layers first, so a first-match reader finds the built-in layer of a role
                     .ThenBy(static layer => layer.Role)
                     .ThenBy(static layer => layer.Layer.Value, StringComparer.Ordinal)
                     .Where(static layer => layer.Payload != null || layer.IsSuppressed || layer.IsCleared || !string.IsNullOrWhiteSpace(layer.Diagnostics)))
        {
            (string id, string displayName) = LayerLabel(layerState, stack);
            PresentationRenderPayload? presentationPayload = layerState.Payload?.Detail as PresentationRenderPayload;
            yield return new LiveLayerStateQuery
            {
                Layer = layerState.Layer,
                Role = layerState.Role,
                Id = id,
                DisplayName = displayName,
                IsLive = layerState.Payload != null && layerState.IsVisible && !layerState.IsSuppressed && !layerState.IsCleared,
                IsSuppressed = layerState.IsSuppressed,
                IsCleared = layerState.IsCleared,
                PayloadId = layerState.Payload?.Id,
                PayloadName = layerState.Payload?.DisplayName,
                SourceReference = layerState.Payload?.SourceReference,
                PayloadPresentationPath = presentationPayload?.PresentationPath,
                PayloadSlideId = presentationPayload?.SlideId,
                PayloadInstanceKey = presentationPayload?.ArrangementInstanceKey,
                SourceCommandId = layerState.SourceCommandId,
                Diagnostics = layerState.Diagnostics,
            };
        }
    }
}
