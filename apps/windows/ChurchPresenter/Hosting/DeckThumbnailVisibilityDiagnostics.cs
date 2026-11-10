using ChurchPresenter.ViewModels;

namespace ChurchPresenter.Hosting;

/// <summary>Counts bound deck thumbnails at lifecycle moments for navigation timing diagnosis.</summary>
internal static class DeckThumbnailVisibilityDiagnostics
{
    public static void LogMoment(string moment, ShowViewModel show, string? detail = null)
    {
        var seen = new HashSet<ShowSlideDeckItem>();
        int total = 0;
        int bound = 0;
        foreach (ShowSlideDeckItem item in show.EnumerateDeckThumbnailItems())
        {
            if (!seen.Add(item))
                continue;

            total++;
            if (item.Thumbnail is not null)
                bound++;
        }

        string suffix = string.IsNullOrWhiteSpace(detail) ? string.Empty : $" {detail}";
        ShowNavigationDiagnostics.Log(
            "DeckThumb.Visible",
            $"moment={moment} total={total} bound={bound}{suffix}");
    }

    public static void LogItem(string moment, SlideCardItem item)
    {
        string kind = item.Thumbnail is null ? "empty" : "display";
        ShowNavigationDiagnostics.Log(
            "DeckThumb.Item",
            $"moment={moment} slide={item.Slide.Id} kind={kind}");
    }
}
