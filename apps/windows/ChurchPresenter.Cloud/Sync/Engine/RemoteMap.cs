using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;

namespace ChurchPresenter.Cloud.Sync.Engine;

/// <summary>The pull (I138) and the merged remote view that <c>SyncPlanner.Plan</c> reads.</summary>
internal static class RemoteMap
{
    private const int PageSize = 1000;

    /// <summary>Pulls pages until <c>HasMore</c> is false. The cursor comes only from these pages.</summary>
    public static async Task<(Dictionary<SyncPath, RemoteEntry> Delta, long Cursor)> PullAsync(
        ICloudFileApi files, Guid workspaceId, long cursor, CancellationToken cancellationToken)
    {
        var delta = new Dictionary<SyncPath, RemoteEntry>();
        var next = cursor;
        while (true)
        {
            var page = await files.ListChangesAsync(workspaceId, next, PageSize, cancellationToken).ConfigureAwait(false);
            foreach (var entry in page.Entries)
            {
                if (!delta.TryGetValue(entry.Path, out var old) || entry.ChangeSeq >= old.ChangeSeq)
                    delta[entry.Path] = entry;
            }

            var advanced = page.NextCursor > next;
            next = Math.Max(next, page.NextCursor);
            if (!page.HasMore || !advanced)
                return (delta, next);
        }
    }

    /// <summary>The baseline as remote rows, overlaid with the pulled delta.</summary>
    public static Dictionary<SyncPath, RemoteEntry> Merge(
        IReadOnlyDictionary<SyncPath, BaseEntry> baseline, IReadOnlyDictionary<SyncPath, RemoteEntry> delta)
    {
        var map = baseline.Values.ToDictionary(
            b => b.Path,
            b => new RemoteEntry(b.Path, b.Sha256, 0, b.Revision, 0, false, null, DateTimeOffset.MinValue));
        foreach (var (path, entry) in delta)
            map[path] = entry;
        return map;
    }
}
