using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Models.Content;
using ChurchPresenter.Services.Content;

namespace ChurchPresenter.Cloud.Sync.Engine;

/// <summary>
/// Publishes what a pass changed on disk through <see cref="IContentChangeBus"/> so the catalog and caches refresh (I138).
/// A change event never replaces a live payload (I10, I140); this class never touches the pipeline.
/// </summary>
internal static class ChangePublisher
{
    internal const string Source = "CloudSync";

    public static void Publish(IContentChangeBus bus, string root, IReadOnlyCollection<SyncPath> touched, DateTimeOffset at)
    {
        if (touched.Count == 0)
            return;

        foreach (var item in touched.Select(SyncItemKey.For).Distinct())
        {
            bus.Publish(new ContentChangeEvent
            {
                Kind = KindFor(item),
                SubjectId = LocalFiles.FullPath(root, SyncPath.Parse(item.Value)),
                Source = Source,
                OccurredAt = at,
            });
        }

        bus.Publish(new ContentChangeEvent { Kind = ContentChangeKind.CatalogRefreshed, SubjectId = root, Source = Source, OccurredAt = at });
    }

    private static ContentChangeKind KindFor(SyncItemKey item)
    {
        if (item.Value.StartsWith("Presentations/", StringComparison.OrdinalIgnoreCase))
            return ContentChangeKind.PresentationChanged;

        return item.Value.StartsWith("Media/", StringComparison.OrdinalIgnoreCase)
            ? ContentChangeKind.MediaAssetUpdated
            : ContentChangeKind.SharedConfigChanged;
    }
}
