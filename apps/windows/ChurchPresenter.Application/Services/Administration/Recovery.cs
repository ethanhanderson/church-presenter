using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Services.Administration;

/// <summary>
/// Recovery command kinds (ADM §4 recovery kinds). Target replacement for the
/// <c>OperatorRecoveryAction.ActionType</c> strings. Gap: C652.
/// </summary>
public enum RecoveryActionKind
{
    /// <summary>Put a layer's prior payload back.</summary>
    RestorePriorPayload,

    /// <summary>Relink a missing media asset.</summary>
    RelinkMediaAsset,

    /// <summary>Map a logical screen to another endpoint.</summary>
    RemapEndpoint,

    /// <summary>Reconnect an NDI sender.</summary>
    ReconnectNdi,

    /// <summary>Reconnect an SDI output.</summary>
    ReconnectSdi,

    /// <summary>Reset a media player.</summary>
    ResetPlayer,

    /// <summary>Stop a capture session.</summary>
    StopCapture,

    /// <summary>Clear a stuck overlay.</summary>
    ClearStuckOverlay,
}

/// <summary>
/// Runs recovery as live commands with a Recovery source (REQ-ADM-030, REQ-ADM-073). Needs no debugger or log file
/// (REQ-ADM-031). Gap: C652.
/// </summary>
public interface IRecoveryCommandService
{
    /// <summary>
    /// Restores the prior payload of one layer of the stack, built-in or custom, by <paramref name="layer"/> id (C743).
    /// Ensures: the layer gets its <c>PriorPayload</c> back; playlist selection, slide cursor, and editor focus do not change (AC-ADM-007, See I122);
    /// a layer without a prior payload returns a failed receipt and changes nothing.
    /// </summary>
    Task<DispatchReceipt> RestorePriorPayloadAsync(LayerId layer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs another recovery kind against a target id.
    /// Ensures: dispatches through <c>ICueDispatcher</c> only; never disposes a player from XAML.
    /// </summary>
    Task<DispatchReceipt> RunAsync(RecoveryActionKind kind, string targetId, CancellationToken cancellationToken = default);
}

/// <summary>Skeleton stub for <see cref="IRecoveryCommandService"/>.</summary>
public sealed class RecoveryCommandService : IRecoveryCommandService
{
    /// <inheritdoc />
    public Task<DispatchReceipt> RestorePriorPayloadAsync(LayerId layer, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("Skeleton stub: restore prior payload recovery.");

    /// <inheritdoc />
    public Task<DispatchReceipt> RunAsync(RecoveryActionKind kind, string targetId, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("Skeleton stub: recovery command.");
}
