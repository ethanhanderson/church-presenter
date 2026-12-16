namespace ChurchPresenter.Models.Support;

/// <summary>
/// First-class portable support records (content §4.8). All live under <c>Configurations/</c> and travel in <c>.cpsupport</c>.
/// Clear All is a <see cref="ClearGroup"/> record with <c>IsDefaultClearAll</c>, not a hardcoded command (C344).
/// </summary>
public enum SupportRecordKind
{
    Look,
    LogicalScreen,
    StageLayout,
    ClearGroup,
    Timer,
    Message,
    Prop,
    Macro,
    Mask,
    Label,
}

/// <summary>Stable error codes for package and repository failures (REQ-ADM-076). Gap: C333.</summary>
public enum SupportPackageErrorCode
{
    /// <summary>The archive cannot be read, or an entry is hostile (zip-slip, I64). Nothing was written.</summary>
    PackageCorrupt,

    /// <summary>The manifest type, version, or inventory hash does not match the entries.</summary>
    ManifestMismatch,

    /// <summary>A destructive change needs <c>AllowDestructiveReplace</c>.</summary>
    DestructiveReplaceBlocked,

    /// <summary>A logical screen or Look reference has no local binding after reconciliation.</summary>
    UnresolvedBinding,

    /// <summary>The folder repository path does not exist or is the content root.</summary>
    RepositoryNotFound,

    /// <summary>The feature needs a network that is not present (offline Sunday).</summary>
    OfflineNetworkFeature,
}

/// <summary>Thrown by package services with a stable <see cref="SupportPackageErrorCode"/>. Not used yet (C333).</summary>
public sealed class SupportPackageException(SupportPackageErrorCode code, string message) : Exception(message)
{
    /// <summary>The stable error code.</summary>
    public SupportPackageErrorCode Code { get; } = code;
}
