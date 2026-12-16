using ChurchPresenter.ViewModels;

namespace ChurchPresenter.Services.Show;

/// <summary>
/// Orchestrates slide-deck thumbnail cache apply/warm for the Show page lifecycle.
/// Deck thumbnails are CPU <see cref="Microsoft.UI.Xaml.Media.Imaging.SoftwareBitmapSource"/> instances built from
/// app-lifetime pixel buffers. The deck items own them and keep them across page navigation, so a new Show page binds the
/// images it already has. See I177.
/// </summary>
public interface IShowDeckThumbnailService
{
    /// <summary>Stops queued warm work when Show begins leaving the frame.</summary>
    void CancelWarm();

    /// <summary>Cancels inflight warm work when Show begins leaving; keeps bound images during exit transition.</summary>
    void PrepareForNavigationThumbnails(ShowViewModel show);

    /// <summary>Binds cached deck thumbnails before the Show slide-in transition starts.</summary>
    void OnNavigateToShow(ShowViewModel show);

    /// <summary>
    /// Rasterizes into the deck cache while Show is off-frame (after unload).
    /// </summary>
    void BeginCachePrefetch(ShowViewModel show);

    /// <summary>Binds cached pixel thumbnails as fresh display sources for visible deck rows.</summary>
    void BindVisibleCachedThumbnails(ShowViewModel show, string moment);

    /// <summary>
    /// Marks Show off-frame after unload.
    /// Ensures: every bound deck image stays bound, so the next Show visit draws no slide whose content and raster size
    /// did not change (I177).
    /// </summary>
    void OnShowUnloaded(ShowViewModel show);

    /// <summary>
    /// Binds cached pixels immediately and queues warm for missing rows, open presentation first.
    /// Ensures: at most <c>ShowDeckThumbnailService.WarmLanes</c> rows render at once on the UI thread, so image loads and
    /// bitmap uploads overlap while draws stay on the thread the scene caches need; a newer call stops the older queue.
    /// <paramref name="onComplete"/> runs after bind (not after warm completes).
    /// </summary>
    void OnShowPageReady(ShowViewModel show, Action? onComplete = null);

    /// <summary>
    /// Alias for <see cref="OnShowPageReady"/>; <paramref name="onComplete"/> runs after cached-pixel bind.
    /// </summary>
    void BeginRevisitDeckWarm(ShowViewModel show, Action onComplete);

    /// <summary>Legacy hook; revisit warm now runs before preview attach via <see cref="BeginRevisitDeckWarm"/>.</summary>
    void OnRevisitPreviewAttached(ShowViewModel show);

    /// <summary>
    /// Re-binds cached deck thumbnails after in-app theme change without evicting raster cache.
    /// Warms only rows that remain unbound while Show is on-frame.
    /// </summary>
    void OnThemeChanged(ShowViewModel show);

    /// <summary>
    /// Drops stale cache variants and re-warms deck thumbnails after slide-background or preview changes.
    /// </summary>
    void RefreshDeckThumbnails(ShowViewModel show, string moment);

    /// <summary>Single-row variant of <see cref="RefreshDeckThumbnails"/>.</summary>
    void RefreshDeckThumbnail(ShowViewModel show, ShowSlideDeckItem item, string moment);

    /// <summary>
    /// Re-rasters one deck row while keeping the current image visible until the new bitmap is ready.
    /// Used for Quick Edit deck preview and in-place slide text updates.
    /// </summary>
    void RefreshDeckThumbnailContent(ShowViewModel show, ShowSlideDeckItem item, string moment);
}
