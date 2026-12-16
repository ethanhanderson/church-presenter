namespace ChurchPresenter.Backend.Output;

/// <summary>
/// Typed reason for a rejected output configuration or transport command (skeleton stub, REQ-OUT-099).
/// </summary>
public enum OutputCommandError
{
    /// <summary>The command succeeded.</summary>
    None,

    /// <summary>The change would make more than <see cref="OutputCapacity.MaxUniqueOutputs"/> unique outputs.</summary>
    OutputCapacityExceeded,

    /// <summary>The endpoint is not connected.</summary>
    EndpointMissing,

    /// <summary>A required driver (for example Blackmagic Desktop Video) is not installed.</summary>
    DriverMissing,

    /// <summary>No usable network for NDI or RTMP.</summary>
    NetworkUnavailable,

    /// <summary>The endpoint does not declare transparency or key/fill.</summary>
    AlphaNotSupported,

    /// <summary>A capture session is already active.</summary>
    CaptureAlreadyRunning,

    /// <summary>A Look cell is not valid for its layer or screen.</summary>
    InvalidLookCell,

    /// <summary>The screen type is stored but not rendered yet.</summary>
    ScreenTypeNotImplemented,
}

/// <summary>
/// Result of an output configuration or transport command (skeleton stub).
/// Ensures: <see cref="Succeeded"/> is true iff <see cref="Error"/> is <see cref="OutputCommandError.None"/>.
/// </summary>
/// <param name="Error">Reason code.</param>
/// <param name="Detail">Operator-facing detail, such as the active capture screen id.</param>
public sealed record OutputCommandResult(OutputCommandError Error, string? Detail = null)
{
    /// <summary>Whether the command succeeded.</summary>
    public bool Succeeded => Error == OutputCommandError.None;
}
