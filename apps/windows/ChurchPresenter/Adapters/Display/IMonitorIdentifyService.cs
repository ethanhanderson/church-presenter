namespace ChurchPresenter.Adapters.Display;

/// <summary>
/// Shows temporary on-screen labels so operators can map picker rows to physical monitors.
/// Ensures: never changes a Look, live slot, or selection; the label is never part of a screen surface.
/// Gap: C121 (per-monitor toggle by index; target is timed Identify of every mapped endpoint by logical
/// screen name, see <c>ChurchPresenter.Services.Output.Identify.IIdentifyModeService</c>).
/// </summary>
public interface IMonitorIdentifyService
{
    /// <summary>
    /// Gets whether an identify overlay is currently visible.
    /// </summary>
    bool IsIdentificationActive { get; }

    /// <summary>
    /// Toggles the identify overlay for one monitor.
    /// </summary>
    void ToggleIdentifier(int monitorIndex);

    /// <summary>
    /// Hides any visible identify overlays.
    /// </summary>
    void HideIdentifiers();
}