using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Models.Settings;

namespace ChurchPresenter.Cloud.Sync;

/// <summary>
/// Per-machine sync bookkeeping for one workspace. Stored as <c>MachineState/Cloud/&lt;workspaceId&gt;/SyncState.json</c>.
/// </summary>
/// <remarks>
/// Ensures: never travels in a package or a sync (I66, I134). <paramref name="Cursor"/> is the last pulled <c>ChangeSeq</c>.
/// Holds no token (I136). The JSON uses <see cref="SyncPathJsonConverter"/> for path values and dictionary keys.
/// </remarks>
[Portability(PortabilityClass.MachineBinding)]
public sealed record SyncState(
    Guid WorkspaceId,
    string DeviceId,
    long Cursor,
    IReadOnlyDictionary<SyncPath, BaseEntry> Baseline,
    DateTimeOffset? PausedUntil);
