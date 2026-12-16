namespace ChurchPresenter.Models.Documents;

/// <summary>
/// Identifies one occurrence of a slide inside an arrangement, so repeated groups (chorus × 3) are distinct for
/// stage current/next and live advance (AUTH-041). A playlist occurrence may pick an arrangement without
/// mutating the presentation document.
/// Gap: C426 (no code uses this key yet; runtime and libraries own the take path).
/// </summary>
/// <param name="ArrangementId">Arrangement id, or null for the natural (document) order.</param>
/// <param name="GroupOccurrenceIndex">Zero-based index of the group reference inside the arrangement.</param>
/// <param name="SlideIndexInGroup">Zero-based index of the slide inside that group.</param>
/// <param name="PlaylistItemId">Playlist item id when the take comes from a playlist occurrence, else null.</param>
public readonly record struct ArrangementOccurrenceKey(
    string? ArrangementId,
    int GroupOccurrenceIndex,
    int SlideIndexInGroup,
    string? PlaylistItemId)
{
    /// <summary>
    /// Ensures: a stable text form; two keys are equal iff their texts are equal; <see cref="TryParse"/> inverts it.
    /// </summary>
    public string Format() => throw new NotImplementedException("Skeleton stub: ArrangementOccurrenceKey.Format.");

    /// <summary>Ensures: true and the same key for any text from <see cref="Format"/>; false for other text.</summary>
    public static bool TryParse(string? text, out ArrangementOccurrenceKey key) =>
        throw new NotImplementedException("Skeleton stub: ArrangementOccurrenceKey.TryParse.");
}
