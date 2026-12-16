namespace ChurchPresenter.Services.Content;

/// <summary>One unused file that a confirmed cleanup may move to the Recycle Bin.</summary>
/// <param name="Path">Absolute path under the content root.</param>
/// <param name="ReasonUnused">Operator text that says why nothing references the file.</param>
/// <param name="WouldAffect">Titles of records that would change (empty for a truly unused file).</param>
public sealed record CleanupCandidate(string Path, string ReasonUnused, IReadOnlyList<string> WouldAffect);

/// <summary>
/// Graph-wide cleanup of unused managed files (GUD-CNT-002, REQ-FIL-009, REQ-FIL-010). Not registered in DI. Gap: C346.
/// </summary>
public interface IContentCleanupService
{
    /// <summary>
    /// Ensures: reads only; a path referenced by any presentation, media cue, bin, prop, message, macro, mask, stage layout,
    /// playlist row, or theme is never a candidate; candidates are ordered by path (ordinal, case-insensitive).
    /// </summary>
    Task<IReadOnlyList<CleanupCandidate>> PreviewUnusedAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Requires: <paramref name="operatorConfirmed"/> is true; every path is in the last preview.
    /// Ensures: each path goes to the Recycle Bin through <see cref="IRecycleBinAdapter"/> (no permanent delete, no in-app undo);
    /// a path not in the last preview, or a false confirm, throws before any move; publishes one change event per moved asset.
    /// See I52.
    /// </summary>
    Task MoveToRecycleBinAsync(IReadOnlyList<string> paths, bool operatorConfirmed, CancellationToken cancellationToken = default);
}

/// <summary>
/// Host adapter for the Windows Recycle Bin (shell file operation with the undo flag). Host implementation only. Gap: C346.
/// </summary>
public interface IRecycleBinAdapter
{
    /// <summary>Ensures: the file is in the Recycle Bin when the task completes, or the call throws and the file is unchanged.</summary>
    Task MoveAsync(string fullPath, CancellationToken cancellationToken = default);
}
