using ChurchPresenter.ViewModels;

namespace ChurchPresenter.Services.SlideCard;

/// <summary>
/// Off-screen deck thumbnail warm and refresh for workspace slide cards (Editor, Reflow, Themes).
/// </summary>
public interface ISlideCardThumbnailService
{
    void CancelWarm();

    Task WarmItemsAsync(IReadOnlyList<WorkspaceSlideCardItem> items, CancellationToken cancellationToken = default);

    void RefreshItem(WorkspaceSlideCardItem item, string moment);

    void RefreshItems(IReadOnlyList<WorkspaceSlideCardItem> items, string moment);

    void ReleaseItems(IReadOnlyList<WorkspaceSlideCardItem> items, string moment);
}
