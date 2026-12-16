using ChurchPresenter.ViewModels;

namespace ChurchPresenter.Services.SlideCard;

/// <summary>
/// Off-screen deck thumbnail warm and refresh for workspace slide cards (Editor, Reflow, Themes).
/// Ensures: cards exist from identity and metadata before any raster; a raster arrival updates the card in place (REQ-RND-010, AC-RND-008).
/// Ensures: a raster miss shows type chrome and never blocks take-live (rendering edge case "thumbnail miss").
/// Ensures: rasters come from the one scene compiler at Thumbnail intent (I30) and stay alpha (I45, Gap: C205).
/// </summary>
public interface ISlideCardThumbnailService
{
    void CancelWarm();

    Task WarmItemsAsync(IReadOnlyList<WorkspaceSlideCardItem> items, CancellationToken cancellationToken = default);

    void RefreshItem(WorkspaceSlideCardItem item, string moment);

    void RefreshItems(IReadOnlyList<WorkspaceSlideCardItem> items, string moment);

    void ReleaseItems(IReadOnlyList<WorkspaceSlideCardItem> items, string moment);
}
