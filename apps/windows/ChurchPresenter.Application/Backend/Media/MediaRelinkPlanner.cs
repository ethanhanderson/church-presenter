namespace ChurchPresenter.Backend.Media;

/// <summary>How a relink candidate matched the missing file (MED-050). Lower value = stronger match.</summary>
public enum MediaRelinkMatchKind
{
    ExactFileName,
    CaseInsensitiveFileName,
    ContentHash,
}

/// <summary>One candidate shown in the Media Cue Inspector relink list.</summary>
public sealed record MediaRelinkCandidate(string FullPath, string SearchRootId, MediaRelinkMatchKind MatchKind, long? SizeBytes);

/// <summary>Planner outcome. <see cref="AutoPick"/> is set only when exactly one candidate has the strongest match kind.</summary>
public sealed record MediaRelinkPlan(MediaRelinkCandidate? AutoPick, IReadOnlyList<MediaRelinkCandidate> Candidates, bool IsAmbiguous);

/// <summary>
/// Target relink rules (MED-035, MED-050, MED-SEC-001). Replaces the auto-pick in <see cref="MediaRelinker.TryRelink"/> (C507).
/// </summary>
public static class MediaRelinkPlanner
{
    /// <summary>
    /// Requires: <paramref name="discovered"/> lists files from enabled search roots or operator-picked paths.
    /// Ensures: candidates are under one root after normalization; no <c>..</c> escape (MED-SEC-001).
    /// Ensures: order is exact file name, then case-insensitive name, then size + hash match (MED-035, MED-050).
    /// Ensures: two or more candidates of the strongest kind give <see cref="MediaRelinkPlan.IsAmbiguous"/> and no auto-pick.
    /// Ensures: no candidate gives an empty plan; the asset stays Missing and relinkable (MED-034).
    /// </summary>
    public static MediaRelinkPlan Plan(
        MediaAsset asset,
        IEnumerable<MediaSearchRoot> searchRoots,
        IEnumerable<MediaRelinkFileInfo> discovered) =>
        throw new NotImplementedException("Skeleton stub: unambiguous media relink planning (MED-050).");
}

/// <summary>File facts for relink. <see cref="Sha256"/> is computed lazily only for size matches.</summary>
public sealed record MediaRelinkFileInfo(string FullPath, long SizeBytes, string? Sha256);

/// <summary>Operator choice for an unreferenced asset in cleanup (MED-039).</summary>
public enum MediaCleanupAction
{
    /// <summary>Remove the library entry only; the file stays. Default for referenced (unmanaged) storage.</summary>
    UnlinkOnly,

    /// <summary>Delete the managed file. Never offered for a still-referenced asset (I98).</summary>
    DeleteFile,
}
