namespace ChurchPresenter.Services.Media;

/// <summary>One device the operator can pick. The id is the Windows device id and is machine-local (I144).</summary>
/// <param name="Id">Windows device id; never written to a portable document.</param>
/// <param name="Name">Operator-facing device name.</param>
/// <param name="IsSystemDefault">True for the device Windows uses by default; at most one option in a list has it.</param>
public sealed record DeviceOption(string Id, string Name, bool IsSystemDefault);

/// <summary>
/// Lists audio render (output) devices on this computer. The interface lives in Application (plain net11.0);
/// the Windows implementation lives in the host.
/// </summary>
public interface IAudioOutputDeviceCatalog
{
    /// <summary>
    /// Requires: <paramref name="ct"/> is the caller's cancellation token.
    /// Ensures: returns enabled render devices only; an unplugged or disabled device is not listed.
    /// Ensures: no devices gives an empty list and never throws; the catalog never chooses a device for the operator.
    /// Ensures: ids are machine-local and are stored only in DeviceBindings (I144).
    /// </summary>
    Task<IReadOnlyList<DeviceOption>> GetOutputDevicesAsync(CancellationToken ct);
}

/// <summary>
/// Lists video capture devices (USB cameras and capture cards) on this computer. NDI and SDI discovery is out of scope
/// (<c>NetworkVideoInputCatalog</c> stays a separate stub).
/// </summary>
public interface IVideoCaptureDeviceCatalog
{
    /// <summary>
    /// Requires: <paramref name="ct"/> is the caller's cancellation token.
    /// Ensures: returns enabled capture devices only; no devices gives an empty list and never throws.
    /// Ensures: <see cref="DeviceOption.IsSystemDefault"/> is false for every option; capture has no default device in this app.
    /// </summary>
    Task<IReadOnlyList<DeviceOption>> GetCaptureDevicesAsync(CancellationToken ct);
}
