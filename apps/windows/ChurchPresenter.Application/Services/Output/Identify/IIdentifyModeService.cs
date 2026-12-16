namespace ChurchPresenter.Services.Output.Identify;

/// <summary>Label shown on one endpoint while Identify runs (skeleton stub, REQ-OUT-006, REQ-OUT-016).</summary>
/// <param name="ScreenId">Logical screen id.</param>
/// <param name="ScreenName">Logical screen name.</param>
/// <param name="EndpointId">Endpoint id.</param>
/// <param name="EndpointName">Endpoint name.</param>
/// <param name="Index">One-based index among mapped endpoints.</param>
public sealed record IdentifyLabel(string ScreenId, string ScreenName, string EndpointId, string EndpointName, int Index);

/// <summary>
/// Identify mode for audience and stage screens (skeleton stub). Not registered in DI.
/// Ensures (all members): no Look, slot, or selection change; the snapshot version is unchanged;
/// the overlay is host chrome and is never part of a screen surface or a captured frame.
/// </summary>
public interface IIdentifyModeService
{
    /// <summary>Whether Identify labels are visible.</summary>
    bool IsActive { get; }

    /// <summary>Computes the labels for every mapped, connected endpoint.</summary>
    /// <remarks>Ensures: one label per mapped endpoint; Missing endpoints are skipped; pure.</remarks>
    IReadOnlyList<IdentifyLabel> BuildLabels();

    /// <summary>Shows labels until <paramref name="duration"/> passes or <see cref="StopAsync"/> runs.</summary>
    /// <remarks>Requires: <paramref name="duration"/> &gt; 0.</remarks>
    Task StartAsync(TimeSpan duration, CancellationToken cancellationToken = default);

    /// <summary>Hides all labels.</summary>
    /// <remarks>Ensures: idempotent.</remarks>
    Task StopAsync();
}
