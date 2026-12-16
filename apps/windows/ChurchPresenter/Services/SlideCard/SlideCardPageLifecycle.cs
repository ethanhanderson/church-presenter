using ChurchPresenter.ViewModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Services.SlideCard;

/// <summary>
/// Shared navigation teardown for workspace pages that host raster slide cards.
/// </summary>
internal static class SlideCardPageLifecycle
{
    public static void OnNavigatedFrom(Page page, IEnumerable<WorkspaceSlideCardItem>? items)
    {
        ArgumentNullException.ThrowIfNull(page);
        NavigationTeardown.TeardownCompositionSurfaces(page);
        if (items is null)
            return;

        var list = items as IReadOnlyList<WorkspaceSlideCardItem> ?? items.ToList();
        if (list.Count == 0)
            return;

        // The page is kept between visits (I178), so its cards keep their images; only the warm queue stops.
        App.Services?.GetService<ISlideCardThumbnailService>()?.CancelWarm();
    }

    public static async Task WarmAfterLoadedAsync(
        IEnumerable<WorkspaceSlideCardItem> items,
        CancellationToken cancellationToken = default)
    {
        var list = items as IReadOnlyList<WorkspaceSlideCardItem> ?? items.ToList();
        if (list.Count == 0)
            return;

        ISlideCardThumbnailService? thumbnails = App.Services?.GetService<ISlideCardThumbnailService>();
        if (thumbnails is null)
            return;

        await thumbnails.WarmItemsAsync(list, cancellationToken).ConfigureAwait(true);
    }
}
