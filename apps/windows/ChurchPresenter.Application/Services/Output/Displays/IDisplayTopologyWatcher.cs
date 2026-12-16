namespace ChurchPresenter.Services.Output.Displays;

/// <summary>One debounced display hot-plug change (skeleton stub, REQ-OUT-044).</summary>
/// <param name="AddedDisplayAreaIds">Machine-local display-area ids that appeared.</param>
/// <param name="RemovedDisplayAreaIds">Machine-local display-area ids that disappeared.</param>
/// <param name="ChangedDisplayAreaIds">Display areas whose bounds or mode changed.</param>
public sealed record DisplayTopologyChange(
    IReadOnlyList<string> AddedDisplayAreaIds,
    IReadOnlyList<string> RemovedDisplayAreaIds,
    IReadOnlyList<string> ChangedDisplayAreaIds);

/// <summary>
/// Display hot-plug source. One host display adapter implements it with <c>DisplayAreaWatcher</c>
/// (see <c>ChurchPresenter/Adapters/Display/DisplayAreaTopologyWatcher.cs</c>). Not registered in DI.
/// Ensures: changes are debounced to at most one <see cref="Changed"/> per 500 ms; a change updates endpoint bindings, bounds, and health only; screen ids never change (I20);
/// an unplugged endpoint becomes Missing with its live slots kept; the same display-area id reattaches.
/// </summary>
public interface IDisplayTopologyWatcher
{
    /// <summary>Raised once per debounced change.</summary>
    event EventHandler<DisplayTopologyChange>? Changed;

    /// <summary>Starts watching.</summary>
    /// <remarks>
    /// Requires: called on the UI thread (<c>DisplayArea.CreateWatcher()</c> needs one).
    /// Ensures: idempotent. The subscriber is <c>IOutputTopologyService</c>, which raises its own <c>Changed</c> (I148); no consumer polls.
    /// </remarks>
    void Start();

    /// <summary>Stops watching.</summary>
    /// <remarks>Ensures: idempotent; no event after return.</remarks>
    void Stop();
}
