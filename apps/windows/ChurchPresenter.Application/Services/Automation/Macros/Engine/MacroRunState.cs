namespace ChurchPresenter.Services.Automation.Macros;

/// <summary>
/// The registry entry of one run: identity, the cancellation source, and the current position. The engine owns it.
/// <see cref="Ended"/> is read by <see cref="MacroRunContext.HoldsActive"/> from other flows.
/// </summary>
internal sealed class MacroRunState(
    Guid runId,
    string macroId,
    string correlationId,
    MacroRunRequest request,
    DateTimeOffset startedAt,
    CancellationTokenSource cancellation)
{
    private MacroRunStatus _status = new(runId, macroId, request.Trigger, startedAt, null, null, null);
    private volatile bool _ended;

    /// <summary>Run id.</summary>
    public Guid RunId { get; } = runId;

    /// <summary>The top-level macro id.</summary>
    public string MacroId { get; } = macroId;

    /// <summary>The run correlation id.</summary>
    public string CorrelationId { get; } = correlationId;

    /// <summary>The request that started the run.</summary>
    public MacroRunRequest Request { get; } = request;

    /// <summary>When the run started.</summary>
    public DateTimeOffset StartedAt { get; } = startedAt;

    /// <summary>The run token: cancelled by Cancel, CancelAll, Restart, StopMacro of another run, or the caller's token.</summary>
    public CancellationToken Token { get; } = cancellation.Token;

    /// <summary>Set under the engine gate when the engine decides to cancel this run, so it no longer counts toward the run cap.</summary>
    public bool CancelMarked { get; set; }

    /// <summary>True once the run has ended. Set before the run leaves the registry.</summary>
    public bool Ended
    {
        get => _ended;
        private set => _ended = value;
    }

    /// <summary>The status of the run now.</summary>
    public MacroRunStatus Status => Volatile.Read(ref _status);

    /// <summary>Records the action the run is on (or null between actions).</summary>
    public MacroRunStatus MoveTo(string? actionId, string? holderMacroId)
    {
        MacroRunStatus next = Status with { CurrentActionId = actionId, CurrentMacroId = holderMacroId };
        Volatile.Write(ref _status, next);
        return next;
    }

    /// <summary>Marks the run ended.</summary>
    public void End() => Ended = true;

    /// <summary>Cancels the run token. Safe after the run ended.</summary>
    public void Cancel()
    {
        try
        {
            cancellation.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The run ended and released its source; nothing is left to cancel.
        }
    }

    /// <summary>Releases the cancellation source.</summary>
    public void Dispose() => cancellation.Dispose();
}
