namespace ChurchPresenter.Models.Content;

/// <summary>Relink state of one referenced resource (file-access §4.1). Part of the target <see cref="ContentResourceStamp"/> (C342).</summary>
public enum RelinkState
{
    /// <summary>The resource resolves at its stored path or hash.</summary>
    Ok,

    /// <summary>The resource does not resolve; the reference stays (I7).</summary>
    Missing,

    /// <summary>An operator or search-root match relinked the resource; one change event was published.</summary>
    Relinked,

    /// <summary>A search over the relink roots is in progress.</summary>
    SearchPending,
}

/// <summary>Operator recovery commands (REQ-FIL-014). The host picks; Application repairs ids and stamps.</summary>
public enum RecoveryCommandKind
{
    /// <summary>Choose a new file for a missing or inaccessible resource.</summary>
    Relink,

    /// <summary>Recreate the player for a media lane.</summary>
    ResetPlayer,

    /// <summary>Drop and rebuild a cache entry for a corrupt or outdated artifact.</summary>
    RebuildCache,

    /// <summary>Bind a logical screen to another local endpoint (writes MachineState only).</summary>
    RemapEndpoint,
}

/// <summary>Default failure-to-recovery map (file-access §4.10). Gap: C347.</summary>
public static class RecoveryCommandMap
{
    /// <summary>
    /// Ensures: Missing, Locked, Unauthorized, Unavailable map to <see cref="RecoveryCommandKind.Relink"/>;
    /// Corrupt and Outdated map to <see cref="RecoveryCommandKind.RebuildCache"/>; None returns null; pure.
    /// </summary>
    public static RecoveryCommandKind? DefaultFor(ContentAccessFailureKind kind) =>
        throw new NotImplementedException("Skeleton stub: RecoveryCommandMap.DefaultFor.");
}
