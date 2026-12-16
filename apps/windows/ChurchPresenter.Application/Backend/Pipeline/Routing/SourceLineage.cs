using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Pipeline.Cues;

namespace ChurchPresenter.Backend.Pipeline.Routing;

/// <summary>
/// Where a live slot payload came from (skeleton stub, REQ-RT-008, REQ-AUT-003). Target field <c>LayerSlot.SourceLineage</c>
/// (see CAVEATS C111).
/// </summary>
/// <param name="ContentRef">Source content identity.</param>
/// <param name="DisplayName">Operator-facing name.</param>
/// <param name="SourceKind">Source of the command that wrote the slot.</param>
/// <param name="CorrelationId">Correlation id of the command that wrote the slot.</param>
public sealed record SourceLineage(
    ContentRef ContentRef,
    string DisplayName,
    LiveCommandSourceKind SourceKind,
    string CorrelationId);

/// <summary>
/// Rules for comparing a frozen live payload with its source (skeleton stub).
/// </summary>
public static class SourceLineageRules
{
    /// <summary>Returns whether the source cache holds a newer preparation than the live slot.</summary>
    /// <remarks>
    /// Ensures: true iff the two stamps give different cache keys; never changes either value; never triggers a take (I10).
    /// </remarks>
    public static bool IsSourceNewerThanLive(ResourceStamp liveStamp, ResourceStamp sourceStamp) =>
        throw new NotImplementedException("Skeleton stub: source-newer-than-live comparison.");
}
