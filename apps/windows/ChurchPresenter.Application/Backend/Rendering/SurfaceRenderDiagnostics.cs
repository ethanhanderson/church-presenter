namespace ChurchPresenter.Backend.Rendering;

/// <summary>
/// Per-surface render diagnostics (GUD-RND-003). Skeleton stub (C212): today the values are in different places
/// (<c>SceneDrawOptions.MediaDecodeMaxEdge</c>, <c>PipelineTiming</c>).
/// </summary>
/// <param name="SurfaceId">Screen id, preview slot id, or thumbnail key.</param>
/// <param name="Intent">Intent of the profile used.</param>
/// <param name="TargetPixelSize">Physical surface pixels.</param>
/// <param name="ContentPixelSize">Uniform-fit content pixels.</param>
/// <param name="MediaDecodeMaxEdge">Decode edge from <see cref="MediaDecodePolicy.ResolveMaxEdge"/>.</param>
/// <param name="VectorSupersampleFactor">Factor of the profile used.</param>
/// <param name="PrepareTimeMs">Cue preparation time.</param>
/// <param name="ApplyTimeMs">Host apply time.</param>
public sealed record SurfaceRenderDiagnostics(
    string SurfaceId,
    RenderIntent Intent,
    PixelSize TargetPixelSize,
    PixelSize ContentPixelSize,
    int MediaDecodeMaxEdge,
    int VectorSupersampleFactor,
    double PrepareTimeMs,
    double ApplyTimeMs)
{
    /// <summary>
    /// Requires: the profile is the one actually used for the surface.
    /// Ensures: intent, sizes, and factor are copied from the profile; one record per surface per apply.
    /// </summary>
    public static SurfaceRenderDiagnostics From(
        string surfaceId,
        RenderProfile profile,
        int mediaDecodeMaxEdge,
        double prepareTimeMs,
        double applyTimeMs) =>
        throw new NotImplementedException("Skeleton stub: per-surface render diagnostics (GUD-RND-003).");
}
