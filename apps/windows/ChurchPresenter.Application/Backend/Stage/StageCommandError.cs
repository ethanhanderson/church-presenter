namespace ChurchPresenter.Backend.Stage;

/// <summary>
/// Typed failure codes for stage, timer, message, prop, and clear-group commands (REQ-STG-078).
/// Gap: C612 (services return <c>bool</c> today).
/// </summary>
public enum StageCommandError
{
    /// <summary>The command succeeded.</summary>
    None,

    /// <summary>No stage layout has the requested id.</summary>
    UnknownLayoutId,

    /// <summary>No timer definition has the requested id.</summary>
    UnknownTimerId,

    /// <summary>No prop has the requested id.</summary>
    UnknownPropId,

    /// <summary>No message template has the requested id.</summary>
    UnknownMessageTemplate,

    /// <summary>The clear group has no members, so the clear does nothing.</summary>
    ClearGroupEmpty,

    /// <summary>A provider needs a source (timer, screen, occurrence) that does not exist.</summary>
    ProviderSourceMissing,
}

/// <summary>
/// Result of a stage or Show Controls command.
/// Ensures: <see cref="Succeeded"/> is true iff <see cref="Error"/> is <see cref="StageCommandError.None"/>.
/// </summary>
/// <param name="Error">Failure code, or <see cref="StageCommandError.None"/>.</param>
/// <param name="TargetId">The id the command addressed.</param>
public sealed record StageCommandResult(StageCommandError Error, string? TargetId = null)
{
    /// <summary>Whether the command succeeded.</summary>
    public bool Succeeded => Error == StageCommandError.None;

    /// <summary>A successful result for <paramref name="targetId"/>.</summary>
    public static StageCommandResult Ok(string? targetId = null) => new(StageCommandError.None, targetId);
}
