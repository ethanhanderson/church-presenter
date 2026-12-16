using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Models.Output;

namespace ChurchPresenter.Backend.Pipeline.Routing;

/// <summary>
/// Pipeline live session snapshot wrapping backend render state and per-layer slots.
/// Only <c>CuePipelineRuntime</c> assigns the current snapshot (I11). A published instance never changes (I25).
/// </summary>
public sealed record LiveSessionSnapshot
{
    /// <summary>Underlying backend render session state.</summary>
    public LiveRenderSessionState SessionState { get; init; } = new();

    /// <summary>
    /// The stage cursor of the latest slide take, or null when no slide is live on stage.
    /// Only a slide take (audience or Stage only) and <c>EndLive</c> change it, under the gate (I10, I11, I17).
    /// <c>SessionState.StagePresentation</c> is its projection.
    /// </summary>
    public StageCursor? StageCursor { get; init; }

    /// <summary>Prepared cue slots keyed by layer id.</summary>
    public IReadOnlyDictionary<LayerId, LayerSlot> LayerSlots { get; init; } =
        CreateEmptyLayerSlots();

    /// <summary>Monotonic pipeline version.</summary>
    public long Version { get; init; }

    /// <summary>Active audience Look id.</summary>
    public string ActiveLookId { get; init; } = "default";

    /// <summary>
    /// The layer stack the frame composer plans with. Null means the default stack.
    /// The runtime sets it under the gate when it composes, so composing stays a pure function of the snapshot.
    /// </summary>
    public LayerStackDefinition? LayerStack { get; init; }

    /// <summary>
    /// The active Look's routing for each audience feed, keyed by feed id. The runtime sets it under the gate when it composes.
    /// A feed with no entry shows every layer that is visible by default.
    /// </summary>
    public IReadOnlyDictionary<string, OutputLookFeedRouting> FeedRoutings { get; init; } =
        new Dictionary<string, OutputLookFeedRouting>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates an empty snapshot with default layer slots.</summary>
    /// <remarks>Ensures: <c>LayerSlots.Keys</c> equals the built-in layer id of every <see cref="OutputLayerKind"/> value; <c>Version == 0</c>; no slot has a payload. A custom layer gets its slot on its first take.</remarks>
    public static LiveSessionSnapshot CreateEmpty()
    {
        return new LiveSessionSnapshot
        {
            SessionState = new LiveRenderSessionState
            {
                Layers = LiveRenderSessionState.CreateEmptyLayers(),
            },
            LayerSlots = CreateEmptyLayerSlots(),
            Version = 0,
            ActiveLookId = "default",
        };
    }

    private static IReadOnlyDictionary<LayerId, LayerSlot> CreateEmptyLayerSlots()
    {
        return Enum.GetValues<OutputLayerKind>()
            .Select(static kind => new LayerSlot
            {
                Layer = BuiltInLayerIds.For(kind),
                Role = kind,
                State = new LayerState { Layer = BuiltInLayerIds.For(kind), Role = kind },
            })
            .ToDictionary(static slot => slot.Layer);
    }
}
