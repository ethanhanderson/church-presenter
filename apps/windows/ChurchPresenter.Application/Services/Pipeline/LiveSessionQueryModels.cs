using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Overlays;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Backend.Stage;
using ChurchPresenter.Models.Output;

using BackendOutputLayerKind = ChurchPresenter.Backend.Rendering.OutputLayerKind;

namespace ChurchPresenter.Services.Pipeline;

/// <summary>
/// Query DTOs projected from the unified output pipeline live session snapshot.
/// </summary>
public sealed record LiveSessionQuerySnapshot
{
    /// <summary>An empty snapshot.</summary>
    public static readonly LiveSessionQuerySnapshot Empty = new();

    /// <summary>Current pipeline session version.</summary>
    public long Version { get; init; }

    /// <summary>Active Look id.</summary>
    public string ActiveLookId { get; init; } = string.Empty;

    /// <summary>Live presentation path from the slide layer payload, when any.</summary>
    public string? LivePresentationPath { get; init; }

    /// <summary>Live slide id from the slide layer payload, when any.</summary>
    public string? LiveSlideId { get; init; }

    /// <summary>The stage cursor of the latest slide take, or null. A Stage only take sets it without changing the live slide fields above (I17).</summary>
    public StageCursor? StageCursor { get; init; }

    /// <summary>Available Looks with active-state decoration.</summary>
    public IReadOnlyList<LiveLookQueryOption> Looks { get; init; } = Array.Empty<LiveLookQueryOption>();

    /// <summary>Pipeline layer slots keyed by layer id.</summary>
    public IReadOnlyDictionary<LayerId, LiveLayerSlotQuery> LayerSlots { get; init; } =
        new Dictionary<LayerId, LiveLayerSlotQuery>();

    /// <summary>Current active backend layers.</summary>
    public IReadOnlyList<LiveLayerStateQuery> ActiveLayers { get; init; } = Array.Empty<LiveLayerStateQuery>();

    /// <summary>The layer stack the snapshot was built against. Custom layers and their roles come from it.</summary>
    public LayerStackDefinition LayerStack { get; init; } = LayerStackDefaults.CreateDefault();

    /// <summary>Configured clear groups from the active Look.</summary>
    public IReadOnlyList<LiveClearGroupQuery> ClearGroups { get; init; } = Array.Empty<LiveClearGroupQuery>();

    /// <summary>
    /// Timer states from the live session (<c>LiveRenderSessionState.Timers</c>), keyed by timer id, case-insensitive. A configured timer
    /// that has never run has no entry. Read by macro conditions (I165).
    /// </summary>
    public IReadOnlyDictionary<string, TimerSnapshot> Timers { get; init; } =
        new Dictionary<string, TimerSnapshot>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// One pipeline layer slot projected for operator queries.
/// </summary>
public sealed record LiveLayerSlotQuery
{
    /// <summary>Layer identity.</summary>
    public LayerId Layer { get; init; }

    /// <summary>Behavior role of the layer (the built-in kind, or the role derived from a custom layer).</summary>
    public BackendOutputLayerKind Role { get; init; }

    /// <summary>Whether a runtime clear override is active.</summary>
    public bool ClearOverride { get; init; }

    /// <summary>Prepared cue content reference id, when any.</summary>
    public string? PreparedContentId { get; init; }

    /// <summary>Active payload id from backend layer state.</summary>
    public string? PayloadId { get; init; }

    /// <summary>UTC timestamp when the slot last received a prepared cue.</summary>
    public DateTimeOffset EnterTimestamp { get; init; }

    /// <summary>Stable stamp for the currently live payload in this slot.</summary>
    public string? LivePayloadStampKey { get; init; }

    /// <summary>Content-relative path of the presentation whose slide is live in this slot, or null. Read by macro conditions (I165).</summary>
    public string? PresentationPath { get; init; }

    /// <summary>Id of the slide live in this slot, or null. Read by macro conditions (I165).</summary>
    public string? SlideId { get; init; }
}
