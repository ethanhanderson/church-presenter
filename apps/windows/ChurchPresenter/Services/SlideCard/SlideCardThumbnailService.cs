using ChurchPresenter.ViewModels;

using Microsoft.UI.Dispatching;

namespace ChurchPresenter.Services.SlideCard;

/// <inheritdoc />
internal sealed class SlideCardThumbnailService : ISlideCardThumbnailService
{
    private int _warmGeneration;

    /// <inheritdoc />
    public void CancelWarm() => Interlocked.Increment(ref _warmGeneration);

    /// <inheritdoc />
    public async Task WarmItemsAsync(IReadOnlyList<WorkspaceSlideCardItem> items, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0)
            return;

        int generation = Volatile.Read(ref _warmGeneration);
        foreach (WorkspaceSlideCardItem item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (generation != Volatile.Read(ref _warmGeneration))
                return;

            try
            {
                await item.WarmThumbnailCacheAsync(cancellationToken).ConfigureAwait(true);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                // Continue warming remaining cards.
            }
        }
    }

    /// <inheritdoc />
    public void RefreshItem(WorkspaceSlideCardItem item, string moment)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentException.ThrowIfNullOrWhiteSpace(moment);
        _ = RefreshItemsAsync((WorkspaceSlideCardItem[])[item], moment);
    }

    /// <inheritdoc />
    public void RefreshItems(IReadOnlyList<WorkspaceSlideCardItem> items, string moment)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentException.ThrowIfNullOrWhiteSpace(moment);
        if (items.Count == 0)
            return;

        _ = RefreshItemsAsync(items, moment);
    }

    /// <inheritdoc />
    public void ReleaseItems(IReadOnlyList<WorkspaceSlideCardItem> items, string moment)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentException.ThrowIfNullOrWhiteSpace(moment);
        foreach (WorkspaceSlideCardItem item in items)
            item.ReleasePublishedThumbnail(moment);
    }

    private async Task RefreshItemsAsync(IReadOnlyList<WorkspaceSlideCardItem> items, string moment)
    {
        try
        {
            int generation = Volatile.Read(ref _warmGeneration);
            foreach (WorkspaceSlideCardItem item in items)
            {
                if (generation != Volatile.Read(ref _warmGeneration))
                    return;

                item.InvalidateForThumbnailRerender();
                await item.WarmThumbnailCacheAsync(CancellationToken.None).ConfigureAwait(true);
            }
        }
        catch (Exception)
        {
            // Thumbnail refresh is best-effort and must not fault the process.
        }
    }
}
