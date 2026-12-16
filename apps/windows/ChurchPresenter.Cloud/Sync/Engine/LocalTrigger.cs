using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Models.Content;

namespace ChurchPresenter.Cloud.Sync.Engine;

/// <summary>Decides whether a content change event is a local edit that should start a round (I138).</summary>
internal static class LocalTrigger
{
    /// <summary>
    /// True when the event is not the engine's own and names a synced path under the root. The engine's own events (Source CloudSync) are
    /// ignored; the root watcher's events for the engine's downloads can pass and cause one extra round that finds nothing to do.
    /// </summary>
    public static bool IsRelevant(ContentChangeEvent change, string root)
    {
        if (change.Source == ChangePublisher.Source || string.IsNullOrWhiteSpace(change.SubjectId))
            return false;

        var relative = Relative(change.SubjectId, root);
        if (relative is null)
            return false;

        try
        {
            return SyncScope.IsSynced(SyncPath.Parse(relative.Replace('\\', '/')));
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static string? Relative(string subject, string root)
    {
        if (!Path.IsPathRooted(subject))
            return subject;

        var relative = Path.GetRelativePath(root, subject);
        return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? null : relative;
    }
}
