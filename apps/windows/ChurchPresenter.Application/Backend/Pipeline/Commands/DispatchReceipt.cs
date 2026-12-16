namespace ChurchPresenter.Backend.Pipeline.Commands;

/// <summary>
/// Result of dispatching one live command through the unified pipeline.
/// Ensures: <see cref="CommandId"/> and <see cref="CorrelationId"/> equal the dispatched command's values. See I13.
/// Ensures: a rejected command states a reason and its CorrelationId; an accepted or rejected command goes to the command log.
/// Gap: C103 (<see cref="Error"/> is free text, no <c>LiveCommandErrorCode</c>, no <c>Source</c>; no command log).
/// </summary>
public sealed record DispatchReceipt
{
    /// <summary>Whether the command completed successfully.</summary>
    public bool Succeeded { get; init; }

    /// <summary>Command id that was dispatched.</summary>
    public Guid CommandId { get; init; }

    /// <summary>Correlation id supplied by the caller, when any.</summary>
    public string? CorrelationId { get; init; }

    /// <summary>Pipeline stage timings for diagnostics.</summary>
    public PipelineTiming Timing { get; init; } = new();

    /// <summary>Error message when <see cref="Succeeded"/> is false.</summary>
    public string? Error { get; init; }

    /// <summary>A note on a successful receipt, for example that a newer frame replaced this one before it applied. Null when there is nothing to note.</summary>
    public string? Note { get; init; }
}
