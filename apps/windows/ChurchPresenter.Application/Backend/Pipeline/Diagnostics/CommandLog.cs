using ChurchPresenter.Backend.Commands;

namespace ChurchPresenter.Backend.Pipeline.Diagnostics;

/// <summary>
/// One command-log row for Diagnostics, audit, and replay (skeleton stub, REQ-AUT-062, REQ-RT-023, ADM diagnostics).
/// </summary>
/// <param name="SequenceId">Bus-stamped monotonic sequence.</param>
/// <param name="Kind">Command kind.</param>
/// <param name="Source">Command source metadata.</param>
/// <param name="CorrelationId">Non-empty correlation id.</param>
/// <param name="Accepted">Whether the executor applied the command.</param>
/// <param name="Error">Reason code; <see cref="LiveCommandErrorCode.None"/> when accepted.</param>
/// <param name="IntentTimestamp">When the source expressed the intent.</param>
public sealed record CommandLogEntry(
    long SequenceId,
    LiveCommandKind Kind,
    LiveCommandSource Source,
    string CorrelationId,
    bool Accepted,
    LiveCommandErrorCode Error,
    DateTimeOffset IntentTimestamp);

/// <summary>
/// In-memory command log fed by the executor for every accepted and rejected command (skeleton stub).
/// Not registered in DI. See CAVEATS C103.
/// </summary>
public interface ICommandLog
{
    /// <summary>Raised after an entry is appended.</summary>
    event EventHandler? Changed;

    /// <summary>Appends one entry.</summary>
    /// <remarks>
    /// Requires: <c>entry.CorrelationId</c> is not empty.
    /// Ensures: keeps at least the last 200 entries, rejected ones included; the oldest drop first; each command appears once.
    /// </remarks>
    void Append(CommandLogEntry entry);

    /// <summary>Returns the newest entries, newest last.</summary>
    /// <remarks>Requires: <paramref name="max"/> &gt; 0. Ensures: at most <paramref name="max"/> entries, in sequence order.</remarks>
    IReadOnlyList<CommandLogEntry> Recent(int max = 200);
}
