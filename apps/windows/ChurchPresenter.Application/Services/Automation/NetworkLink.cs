using ChurchPresenter.Backend.Pipeline.Commands;

namespace ChurchPresenter.Services.Automation;

/// <summary>Network Link hello and heartbeat (REQ-AUT-052). Gap: C635.</summary>
/// <param name="InstanceId">Stable instance id.</param>
/// <param name="GroupId">Link group id. There is no master.</param>
/// <param name="ProtocolVersion">Wire protocol version.</param>
/// <param name="Health">Peer health text.</param>
public sealed record NetworkLinkHello(string InstanceId, string GroupId, int ProtocolVersion, string Health);

/// <summary>
/// One replicated command. Targets are stable string ids, never a list index or a Show Controls position (See I119).
/// </summary>
/// <param name="InstanceId">Sender instance id.</param>
/// <param name="SequenceId">Sender sequence id, for tie-breaks.</param>
/// <param name="IntentTimestamp">When the operator acted.</param>
/// <param name="Kind">Command kind.</param>
/// <param name="TargetId">Stable target id (macro, Look, prop, timer, layout, item).</param>
public sealed record NetworkLinkCommand(string InstanceId, long SequenceId, DateTimeOffset IntentTimestamp, string Kind, string TargetId);

/// <summary>Network Link (REQ-AUT-050..054). Gap: C635.</summary>
public interface INetworkLinkService
{
    /// <summary>
    /// Whether a timer-driven next is replicated. Default false.
    /// </summary>
    bool ReplicateTimerAdvance { get; set; }

    /// <summary>
    /// Applies a peer command.
    /// Requires: <c>command.TargetId</c> is a stable id.
    /// Ensures: unknown id fails with <c>NetworkLinkUnknownId</c> and a peer health warning; a conflict on the same slot is
    /// last-writer-wins by (<c>IntentTimestamp</c>, <c>SequenceId</c>) with a diagnostic; applies through <c>ICueDispatcher</c> only.
    /// </summary>
    Task<DispatchReceipt> ApplyPeerCommandAsync(NetworkLinkCommand command, CancellationToken cancellationToken = default);

    /// <summary>Connects to peers by LAN discovery or a manual address. Ensures: network off marks Link unhealthy; the local show continues.</summary>
    Task ConnectAsync(string? manualAddress, int? port, CancellationToken cancellationToken = default);
}
