using ChurchPresenter.Models.Documents;

namespace ChurchPresenter.Services.Documents;

/// <summary>
/// Persists a presentation to disk and runs shared invalidation/workspace sync without editor session coupling.
/// </summary>
public interface IPresentationCommitService
{
    /// <summary>
    /// Writes <paramref name="project"/> to <paramref name="presentationPath"/>, refreshes caches, and publishes invalidation.
    /// Requires: <paramref name="project"/> not null; <paramref name="presentationPath"/> not blank.
    /// Ensures: on success, publishes exactly one presentation change event and invalidates the source cues of that path
    /// (AUTH-006, REQ-EDT-020); writes no live layer slot and never replaces a frozen live payload. See I72, I73.
    /// Ensures (target): a zero-size <c>slideSize</c> is rejected before any write and the previous file stays (EDT §9).
    /// Gap: C428 (no zero-size check), C432 (event kind is <c>PresentationUpdated</c>; AUTH-006 names <c>PresentationChanged</c>).
    /// </summary>
    Task<PresentationCommitResult> CommitAsync(
        PresentationProject project,
        string presentationPath,
        string? selectedSlideId = null,
        CancellationToken cancellationToken = default);
}

/// <summary>Result of a presentation commit.</summary>
public sealed class PresentationCommitResult
{
    public required PresentationProject Project { get; init; }

    public required PresentationDocument Document { get; init; }
}
