using ChurchPresenter.Backend.Rendering;

namespace ChurchPresenter.Services.Administration;

/// <summary>Health categories for diagnostics rows (REQ-ADM-021). Gap: C651.</summary>
public enum DiagnosticsHealthCategory
{
    /// <summary>Compositor or scene render.</summary>
    Render,

    /// <summary>Display, NDI, or SDI endpoint.</summary>
    Endpoint,

    /// <summary>LAN, API, or Link.</summary>
    Network,

    /// <summary>Missing driver (for example Desktop Video).</summary>
    Driver,

    /// <summary>Missing or failed media.</summary>
    Media,

    /// <summary>The executor rejected a command.</summary>
    CommandRejected,
}

/// <summary>One per-layer diagnostics row (ADM §4 diagnostics snapshot).</summary>
/// <param name="Layer">Layer.</param>
/// <param name="IsLive">Live or cleared.</param>
/// <param name="PayloadId">Live payload id.</param>
/// <param name="SourceNewerThanLive">True when the source document changed after take-live (same slide id, newer stamp).</param>
/// <param name="SourceCommandId">Command that set the layer.</param>
/// <param name="CorrelationId">Correlation id of that command.</param>
public sealed record DiagnosticsLayerRow(
    OutputLayerKind Layer,
    bool IsLive,
    string? PayloadId,
    bool SourceNewerThanLive,
    Guid? SourceCommandId,
    string? CorrelationId);

/// <summary>One diagnostics issue with an operator next action (REQ-ADM-021).</summary>
/// <param name="Category">Category.</param>
/// <param name="Message">What is wrong.</param>
/// <param name="NextAction">What the operator can do; maps to a <see cref="RecoveryActionKind"/> when one applies.</param>
/// <param name="Recovery">Recovery kind, or null.</param>
public sealed record DiagnosticsIssue(DiagnosticsHealthCategory Category, string Message, string NextAction, RecoveryActionKind? Recovery);

/// <summary>
/// Target diagnostics surface data (REQ-ADM-020). Target extension of <c>LiveDiagnosticsRecoverySnapshot</c>. Gap: C651.
/// </summary>
public sealed record DiagnosticsSnapshot
{
    /// <summary>Per-layer rows.</summary>
    public IReadOnlyList<DiagnosticsLayerRow> Layers { get; init; } = Array.Empty<DiagnosticsLayerRow>();

    /// <summary>Selected (operator) item versus live item, as display text.</summary>
    public string? SelectedVersusLive { get; init; }

    /// <summary>Active Look id and routing summary.</summary>
    public string? ActiveLook { get; init; }

    /// <summary>Active stage layout per stage screen id.</summary>
    public IReadOnlyDictionary<string, string> StageLayoutByScreenId { get; init; } = new Dictionary<string, string>();

    /// <summary>Issues with categories and next actions.</summary>
    public IReadOnlyList<DiagnosticsIssue> Issues { get; init; } = Array.Empty<DiagnosticsIssue>();

    /// <summary>Recent command log rows.</summary>
    public IReadOnlyList<CommandLogEntry> RecentCommands { get; init; } = Array.Empty<CommandLogEntry>();
}

/// <summary>
/// Builds <see cref="DiagnosticsSnapshot"/> from the live snapshot, the command log, and generated state.
/// The surface (Show overlay on <c>Ctrl+,</c> or a Settings page) binds to this query, never to compositor fields (REQ-ADM-072).
/// </summary>
public interface IDiagnosticsSnapshotQuery
{
    /// <summary>Ensures: pure read; never changes live state.</summary>
    DiagnosticsSnapshot Current { get; }

    /// <summary>Raised when <see cref="Current"/> changes.</summary>
    event EventHandler? Changed;
}

/// <summary>Features in the Offline Sunday matrix (REQ-ADM-061, REQ-ADM-062).</summary>
public enum OfflineFeature
{
    /// <summary>Local take-live, clears, Looks, stage, timers, macros.</summary>
    LocalShow,

    /// <summary>HTTP and TCP API on loopback.</summary>
    LocalhostApi,

    /// <summary>NDI output.</summary>
    Ndi,

    /// <summary>RTMP capture.</summary>
    Rtmp,

    /// <summary>LAN HTTP, TCP, and Control.</summary>
    LanControl,

    /// <summary>Network Link.</summary>
    NetworkLink,
}

/// <summary>Offline Sunday matrix (REQ-ADM-061, REQ-ADM-062). Gap: C655.</summary>
public static class OfflineFeatureMatrix
{
    /// <summary>
    /// Ensures: without a network, <see cref="OfflineFeature.LocalShow"/> and <see cref="OfflineFeature.LocalhostApi"/> work;
    /// every other feature reports Unhealthy (<c>OfflineNetworkFeature</c>) and never blocks the local show.
    /// </summary>
    public static bool WorksWithoutNetwork(OfflineFeature feature) =>
        throw new NotImplementedException("Skeleton stub: Offline Sunday matrix.");
}
