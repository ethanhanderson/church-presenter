namespace ChurchPresenter.Services.Documents;

/// <summary>Result of a Quick Edit commit.</summary>
/// <param name="Saved">True when the presentation was committed through the document services.</param>
/// <param name="EditedSlideIsLive">True when the edited slide is the live program slide; output still shows the frozen payload.</param>
public sealed record QuickEditCommitResult(bool Saved, bool EditedSlideIsLive);

/// <summary>
/// Target shape of Quick Edit (REQ-EDT-015, AUTH-038, AUTH-058, AC-EDT-009, EDT §4.5).
/// Today the work is split between <see cref="IQuickEditTextLayerService"/> (<c>BuildDraftAsync</c>, <c>ApplyEdits</c>)
/// and the Show host, which saves. Gap: C423 (no implementation; the target merges both into this interface).
/// See I73.
/// </summary>
public interface IQuickEditService
{
    /// <summary>
    /// Ensures: same rules as <see cref="IQuickEditTextLayerService.BuildDraftAsync"/>; no document or disk change.
    /// </summary>
    Task<QuickEditTextLayerDraft> CreateDraftAsync(PresentationProject project, PresentationSlide slide, CancellationToken cancellationToken);

    /// <summary>
    /// Applies the text values and commits through <see cref="IPresentationCommitService"/>.
    /// Ensures: never calls <c>ICueDispatcher</c>; never takes, clears, or replaces a live payload.
    /// Ensures: when the slide is live, <see cref="QuickEditCommitResult.EditedSlideIsLive"/> is true, the source cue is
    /// invalidated, and the live query reports source-newer-than-live until a retake, clear, or explicit refresh.
    /// Ensures: on a failed save, returns <c>Saved = false</c> and the document on disk is unchanged.
    /// </summary>
    Task<QuickEditCommitResult> CommitAsync(
        string presentationPath,
        PresentationProject project,
        string slideId,
        QuickEditTextLayerDraft draft,
        IReadOnlyDictionary<string, string> textByLayerId,
        CancellationToken cancellationToken);
}
