using ChurchPresenter.Models.Documents;

namespace ChurchPresenter.Services.Documents;

/// <summary>
/// Persists a presentation to disk and runs shared invalidation/workspace sync without editor session coupling.
/// </summary>
public interface IPresentationCommitService
{
    /// <summary>
    /// Writes <paramref name="project"/> to <paramref name="presentationPath"/>, refreshes caches, and publishes invalidation.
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
