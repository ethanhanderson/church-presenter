namespace ChurchPresenter.Cloud.Model;

/// <summary>What the sync engine reports to the host. Closed hierarchy.</summary>
public closed record SyncStatus
{
    /// <summary>The active content root has no cloud binding.</summary>
    public sealed record LocalOnly : SyncStatus;

    /// <summary>Bound, but the user is not signed in. Local work continues.</summary>
    public sealed record SignedOut : SyncStatus;

    /// <summary>Up to date as of <paramref name="LastSyncAt"/> (null = never synced).</summary>
    public sealed record Idle(DateTimeOffset? LastSyncAt) : SyncStatus;

    /// <summary>A pull or push is running.</summary>
    public sealed record Syncing(int PendingUp, int PendingDown, long BytesDone, long BytesTotal) : SyncStatus;

    /// <summary>The user paused sync until <paramref name="Until"/>. It resumes by itself.</summary>
    public sealed record Paused(DateTimeOffset Until) : SyncStatus;

    /// <summary>The network or server is unreachable. Retries by itself.</summary>
    public sealed record Offline(DateTimeOffset? LastSyncAt) : SyncStatus;

    /// <summary>A step failed in a way that retry does not fix. <paramref name="Message"/> is for the operator.</summary>
    public sealed record Failed(string Message) : SyncStatus;
}
