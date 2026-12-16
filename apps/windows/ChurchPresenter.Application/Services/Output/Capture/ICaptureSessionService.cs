using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Overlays;

namespace ChurchPresenter.Services.Output.Capture;

/// <summary>
/// The one capture session (disk or RTMP/RTMPS) fed by the canonical screen frames (skeleton stub, REQ-OUT-070..074, I22).
/// Not registered in DI. Start and stop reach live state as <c>SetCaptureSessionState</c> LiveCommands.
/// </summary>
public interface ICaptureSessionService
{
    /// <summary>Current capture state.</summary>
    CaptureSessionState Current { get; }

    /// <summary>Latest health report.</summary>
    CaptureHealthReport Health { get; }

    /// <summary>Starts capture of one logical screen.</summary>
    /// <remarks>
    /// Requires: <c>request.ScreenId</c> is a known screen.
    /// Ensures: while a session is active, returns <see cref="OutputCommandError.CaptureAlreadyRunning"/> with the active
    /// screen id in Detail and changes nothing; reads published screen frames only; creates no player or layer router;
    /// never encodes the Identify overlay or the FPS overlay.
    /// </remarks>
    Task<OutputCommandResult> StartAsync(CaptureRequest request, CancellationToken cancellationToken = default);

    /// <summary>Stops the active session.</summary>
    /// <remarks>Ensures: no-op when idle; a Look change never stops or restarts a session.</remarks>
    Task StopAsync(CancellationToken cancellationToken = default);
}
