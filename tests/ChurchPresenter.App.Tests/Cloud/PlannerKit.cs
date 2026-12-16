using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Sync;

namespace ChurchPresenter.App.Tests.Cloud;

/// <summary>Builders for planner tests. The planner itself is never mocked.</summary>
internal static class PlannerKit
{
    public static SyncPath P(string path) => SyncPath.Parse(path);

    public static BaseEntry B(string path, string sha, long rev) => new(P(path), sha, rev);

    public static FileStamp L(string path, string sha) => new(P(path), sha, 1);

    public static RemoteEntry R(string path, string sha, long rev, bool deleted = false) =>
        new(P(path), sha, 1, rev, rev, deleted, null, DateTimeOffset.UnixEpoch);

    public static SyncPlan Run(BaseEntry[]? b = null, FileStamp[]? l = null, RemoteEntry[]? r = null) =>
        SyncPlanner.Plan(
            (b ?? []).ToDictionary(e => e.Path),
            (l ?? []).ToDictionary(e => e.Path),
            (r ?? []).ToDictionary(e => e.Path));

    public static string Describe(SyncPlan plan) => string.Join("; ", plan.Actions.Select(Describe));

    private static string Describe(SyncAction a) => a switch
    {
        SyncAction.Upload u => $"Upload({u.Local.Path},{u.BaseRevision})",
        SyncAction.Download d => $"Download({d.Remote.Path})",
        SyncAction.DeleteLocal d => $"DeleteLocal({d.Path},{d.Revision})",
        SyncAction.DeleteRemote d => $"DeleteRemote({d.Path},{d.BaseRevision})",
        SyncAction.AdoptRemote r => $"Adopt({r.Remote.Path})",
        SyncAction.Conflict c => $"Conflict({c.Item}:{string.Join(",", c.Paths)})",
    };
}
