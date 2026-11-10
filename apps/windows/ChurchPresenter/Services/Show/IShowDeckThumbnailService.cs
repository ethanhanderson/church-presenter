using ChurchPresenter.ViewModels;

namespace ChurchPresenter.Services.Show;

/// <summary>
/// Orchestrates slide-deck thumbnail cache apply/warm for the Show page lifecycle.
/// Deck thumbnails are CPU <see cref="Microsoft.UI.Xaml.Media.Imaging.SoftwareBitmapSource"/>
/// instances created fresh per Show visit from app-lifetime pixel buffers.
/// </summary>
public interface IShowDeckThumbnailService
{
    /// <summary>Stops queued warm work when Show begins leaving the frame.</summary>
    void CancelWarm();

    /// <summary>Cancels inflight warm work when Show begins leaving; keeps bound images during exit transition.</summary>
    void PrepareForNavigationThumbnails(ShowViewModel show);

    /// <summary>Binds cached deck thumbnails before the Show slide-in transition starts.</summary>
    void OnNavigateToShow(ShowViewModel show);

    /// <summary>Releases deck thumbnail bindings after Show is off the visual tree.</summary>
    void FinalizeHiddenThumbnails(ShowViewModel show);

    /// <summary>Fallback when <see cref="FinalizeHiddenThumbnails"/> does not run from Unloaded.</summary>
    void ScheduleFinalizeAfterLeave(ShowViewModel show);

    /// <summary>
    /// Rasterizes into the deck cache while Show is off-frame (after unload).
    /// </summary>
    void BeginCachePrefetch(ShowViewModel show);

    /// <summary>Binds cached pixel thumbnails as fresh display sources for visible deck rows.</summary>
    void BindVisibleCachedThumbnails(ShowViewModel show, string moment);

    /// <summary>Marks Show off-frame after unload.</summary>
    void OnShowUnloaded(ShowViewModel show);

    /// <summary>
    /// Binds cached pixels immediately and queues background warm for missing rows.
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
