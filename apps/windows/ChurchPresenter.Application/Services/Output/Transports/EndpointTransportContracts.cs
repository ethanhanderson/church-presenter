using ChurchPresenter.Backend.Output;

namespace ChurchPresenter.Services.Output.Transports;

/// <summary>Health report for one broadcast endpoint (skeleton stub, REQ-OUT-080/081).</summary>
/// <param name="EndpointId">Endpoint id.</param>
/// <param name="Health">Endpoint health.</param>
/// <param name="Error">Reason code when not healthy.</param>
/// <param name="Detail">Operator-facing detail (driver version, NDI hints, loopback warning).</param>
public sealed record EndpointHealthReport(
    string EndpointId,
    EndpointHealth Health,
    OutputCommandError Error = OutputCommandError.None,
    string? Detail = null);

/// <summary>
/// Sends one logical screen's canonical frames to a broadcast endpoint (NDI, SDI, capture) (skeleton stub, REQ-OUT-013/019).
/// Host adapters under <c>ChurchPresenter/Adapters/Output</c> implement it. Not registered in DI.
/// Ensures (all implementations): consume the one published frame per screen; never create a second layer stack,
/// layer router, or player; never throw to the caller on device or network loss (report health instead).
/// </summary>
public interface IEndpointTransport
{
    /// <summary>Endpoint kind this transport serves.</summary>
    OutputEndpointKind Kind { get; }

    /// <summary>Raised when an endpoint health changes.</summary>
    event EventHandler<EndpointHealthReport>? HealthChanged;

    /// <summary>Starts sending a screen to an endpoint.</summary>
    /// <remarks>
    /// Requires: <c>endpoint.Kind == Kind</c>.
    /// Ensures: missing driver gives <see cref="OutputCommandError.DriverMissing"/>; no network gives
    /// <see cref="OutputCommandError.NetworkUnavailable"/>; local displays keep running in both cases.
    /// </remarks>
    Task<EndpointHealthReport> StartAsync(OutputScreen screen, OutputEndpoint endpoint, CancellationToken cancellationToken = default);

    /// <summary>Stops sending to an endpoint.</summary>
    /// <remarks>Ensures: no-op for an unknown endpoint; the screen and its live slots are unchanged.</remarks>
    Task StopAsync(string endpointId, CancellationToken cancellationToken = default);
}

/// <summary>NDI send options (skeleton stub, REQ-OUT-062). NDI v6; same subnet; wired preferred, Wi-Fi allowed.</summary>
/// <param name="SourceName">Advertised NDI source name.</param>
/// <param name="Groups">Machine-local NDI groups; never in portable packages.</param>
/// <param name="SendAlpha">Send with alpha when the screen is keyed.</param>
public sealed record NdiSendOptions(string SourceName, string? Groups = null, bool SendAlpha = false);

/// <summary>Blackmagic Desktop Video discovery result (skeleton stub, REQ-OUT-061).</summary>
/// <param name="DriverInstalled">Whether Desktop Video is installed.</param>
/// <param name="DriverVersion">Driver version when installed.</param>
/// <param name="DeviceNames">Discovered SDI outputs, by stable device name.</param>
public sealed record SdiDiscoveryResult(bool DriverInstalled, string? DriverVersion, IReadOnlyList<string> DeviceNames);
