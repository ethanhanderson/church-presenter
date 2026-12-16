using ChurchPresenter.Backend.Commands;

namespace ChurchPresenter.Services.Administration;

/// <summary>
/// One command log row (ADM §4 command log item): <c>{sequenceId, kind, source{type,detail}, correlationId, result, intentTimestamp}</c>.
/// </summary>
/// <param name="SequenceId">Bus sequence id.</param>
/// <param name="Kind">Command kind.</param>
/// <param name="Source">Source with detail.</param>
/// <param name="CorrelationId">Correlation id. Never empty.</param>
/// <param name="Accepted">Whether the executor applied it.</param>
/// <param name="ErrorCode">Reason code when rejected, else null.</param>
/// <param name="IntentTimestamp">When the caller acted.</param>
public sealed record CommandLogEntry(
    long SequenceId,
    LiveCommandKind Kind,
    LiveCommandSource Source,
    string CorrelationId,
    bool Accepted,
    string? ErrorCode,
    DateTimeOffset IntentTimestamp);

/// <summary>
/// In-memory command log with an optional ring file (REQ-AUT-062). No log exists today. Gap: C650.
/// </summary>
public interface ICommandLog
{
    /// <summary>Minimum number of entries the log keeps.</summary>
    const int MinimumCapacity = 200;

    /// <summary>
    /// Appends an entry.
    /// Requires: <c>entry.CorrelationId</c> is not empty.
    /// Ensures: rejected commands are kept with their reason code; when full, the oldest entry drops first (See I123).
    /// </summary>
    void Append(CommandLogEntry entry);

    /// <summary>Ensures: newest first, at most <paramref name="max"/> entries.</summary>
    IReadOnlyList<CommandLogEntry> Recent(int max = MinimumCapacity);

    /// <summary>Raised after each append.</summary>
    event EventHandler? Changed;
}

/// <summary>Skeleton stub for <see cref="ICommandLog"/>.</summary>
public sealed class CommandLog : ICommandLog
{
    /// <inheritdoc />
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public void Append(CommandLogEntry entry) =>
        throw new NotImplementedException("Skeleton stub: command log append.");

    /// <inheritdoc />
    public IReadOnlyList<CommandLogEntry> Recent(int max = ICommandLog.MinimumCapacity) =>
        throw new NotImplementedException("Skeleton stub: command log query.");
}
