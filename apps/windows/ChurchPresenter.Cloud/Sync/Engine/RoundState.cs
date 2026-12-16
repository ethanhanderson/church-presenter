using ChurchPresenter.Cloud.Model;

namespace ChurchPresenter.Cloud.Sync.Engine;

/// <summary>Everything one pass collects while it applies a plan.</summary>
internal sealed class RoundState(Dictionary<SyncPath, BaseEntry> baseline)
{
    public Dictionary<SyncPath, BaseEntry> Baseline { get; } = baseline;

    /// <summary>True when an item was skipped or a commit was refused: the cursor is held and another pass helps.</summary>
    public bool NeedsRetry { get; set; }

    /// <summary>Redacted, user-facing failure messages.</summary>
    public List<string> Failures { get; } = [];

    /// <summary>Paths written, replaced, or removed under the content root.</summary>
    public List<SyncPath> Touched { get; } = [];

    public List<SyncConflict> Conflicts { get; } = [];

    /// <summary>Paths the cloud refuses (too large), with the sha256 that was refused. Carried from pass to pass.</summary>
    public Dictionary<SyncPath, string> UnableToSync { get; set; } = [];

    public void Fail(string message) => Failures.Add(message);
}

/// <summary>The outcome of one pass.</summary>
internal sealed record RoundResult(RoundState State, long Cursor, int PendingUp, int PendingDown);

/// <summary>Thrown inside a pass when the workspace is no longer in the user's list.</summary>
internal sealed class WorkspaceVanishedException : Exception
{
}

/// <summary>What a pass needs from the engine.</summary>
internal sealed record RoundContext(
    string Root,
    Guid WorkspaceId,
    string DeviceId,
    string DeviceName,
    TimeProvider Time);
