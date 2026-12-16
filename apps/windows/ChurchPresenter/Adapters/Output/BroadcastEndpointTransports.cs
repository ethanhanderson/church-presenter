using ChurchPresenter.Backend.Output;
using ChurchPresenter.Services.Output.Transports;

namespace ChurchPresenter.Adapters.Output;

/// <summary>
/// Shared stub body for broadcast transports that are not built yet. Each transport reads the screen's one
/// published surface (<c>IScreenFramePublisher.GetScreenSurface</c>) and never builds a second layer stack (I23).
/// </summary>
internal abstract class UnbuiltEndpointTransport(OutputEndpointKind kind, string capability) : IEndpointTransport
{
    /// <inheritdoc />
    public OutputEndpointKind Kind { get; } = kind;

    /// <inheritdoc />
    public event EventHandler<EndpointHealthReport>? HealthChanged
    {
        add => throw new NotImplementedException($"Skeleton stub: {capability}.");
        remove => throw new NotImplementedException($"Skeleton stub: {capability}.");
    }

    /// <inheritdoc />
    public Task<EndpointHealthReport> StartAsync(OutputScreen screen, OutputEndpoint endpoint, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException($"Skeleton stub: {capability}.");

    /// <inheritdoc />
    public Task StopAsync(string endpointId, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException($"Skeleton stub: {capability}.");
}

/// <summary>
/// NDI v6 sender (skeleton stub, REQ-OUT-062). Ensures: no network reports <c>NetworkUnavailable</c>; local displays continue.
/// Not registered in DI.
/// </summary>
internal sealed class NdiEndpointTransport() : UnbuiltEndpointTransport(OutputEndpointKind.Ndi, "NDI send");

/// <summary>
/// Blackmagic Desktop Video SDI output (skeleton stub, REQ-OUT-061). Ensures: a missing driver reports
/// <c>DriverMissing</c>, never a crash. Not registered in DI.
/// </summary>
internal sealed class SdiEndpointTransport() : UnbuiltEndpointTransport(OutputEndpointKind.Sdi, "SDI output");

/// <summary>
/// Capture encoder to disk or RTMP/RTMPS (skeleton stub, REQ-OUT-071..075). H.264 opaque, HAP Alpha with alpha.
/// Ensures: never encodes Identify or FPS overlays; does not restart on a Look change (I22). Not registered in DI.
/// </summary>
internal sealed class CaptureEncoderTransport() : UnbuiltEndpointTransport(OutputEndpointKind.Capture, "capture encoder");
