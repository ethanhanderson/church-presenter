using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Backend.Stage;

/// <summary>
/// Stage-only message with its origin (REQ-STG-042). Target replacement for
/// <c>GeneratedStateSnapshot.StageMessageText</c>. Gap: C619.
/// </summary>
/// <param name="Text">Message text.</param>
/// <param name="Source">Who sent it (operator, remote, macro).</param>
/// <param name="Timestamp">When it was sent.</param>
/// <param name="Active">Whether it is shown.</param>
/// <param name="TargetScreenIds">Stage screens that show it; empty means every stage screen with a StageMessage element.</param>
public sealed record StageMessageState(
    string Text,
    string Source,
    DateTimeOffset Timestamp,
    bool Active,
    IReadOnlyList<string> TargetScreenIds);

/// <summary>
/// Time-to-marker value for the PlaybackMarkerName / PlaybackMarkerEta providers (REQ-STG-002).
/// </summary>
/// <param name="CueId">Video or audio file cue id.</param>
/// <param name="MarkerName">Name of the next marker.</param>
/// <param name="TimeToMarker">Time left until the marker.</param>
public sealed record StagePlaybackMarkerValue(string CueId, string MarkerName, TimeSpan TimeToMarker);

/// <summary>
/// Reads values for providers that are not built yet: chord chart and playback markers. Gap: C624.
/// </summary>
public interface IStageExtendedSources
{
    /// <summary>
    /// Returns chord text for a slide.
    /// Ensures: reads only local or imported slide chord fields; returns null when the slide has none; never calls an external API (CON-STG-001).
    /// </summary>
    string? GetChordChart(StageSlideEntry slide);

    /// <summary>
    /// Returns the next marker of the live media cue.
    /// Ensures: null when no video or audio file cue with markers is live.
    /// </summary>
    StagePlaybackMarkerValue? GetNextMarker(LiveRenderSessionState state);
}

/// <summary>
/// Per-preview render cost report (REQ-STG-062). Gap: C623.
/// </summary>
/// <param name="ScreenId">Mirrored logical screen.</param>
/// <param name="PixelWidth">Preview surface width in pixels.</param>
/// <param name="PixelHeight">Preview surface height in pixels.</param>
/// <param name="FramesPerSecond">Mirror rate.</param>
public sealed record StagePreviewCost(string ScreenId, int PixelWidth, int PixelHeight, double FramesPerSecond);

/// <summary>
/// Collects preview cost and warns when many full-resolution previews run.
/// </summary>
public interface IStagePreviewCostMonitor
{
    /// <summary>Records the cost of one preview subscription.</summary>
    void Report(StagePreviewCost cost);

    /// <summary>
    /// Returns a warning when the full-resolution previews exceed the budget.
    /// Ensures: null when within budget; never changes a preview.
    /// </summary>
    string? GetWarning();
}

/// <summary>Skeleton stub for <see cref="IStageExtendedSources"/>.</summary>
public sealed class StageExtendedSources : IStageExtendedSources
{
    /// <inheritdoc />
    public string? GetChordChart(StageSlideEntry slide) =>
        throw new NotImplementedException("Skeleton stub: chord chart provider.");

    /// <inheritdoc />
    public StagePlaybackMarkerValue? GetNextMarker(LiveRenderSessionState state) =>
        throw new NotImplementedException("Skeleton stub: playback marker provider.");
}
