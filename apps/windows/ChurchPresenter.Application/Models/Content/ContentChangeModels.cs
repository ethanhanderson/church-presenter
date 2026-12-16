namespace ChurchPresenter.Models.Content;

/// <summary>
/// Identifies the type of content mutation or refresh that can invalidate caches.
/// A handler of any kind never replaces a live layer payload (see the runtime area's invariant; REQ-CNT-007).
/// Target: one <c>MediaAssetChanged</c> kind for asset add/update/relink and a <c>Scope</c> on the event. Gap: C341.
/// </summary>
public enum ContentChangeKind
{
    ContentRootChanged,
    CatalogRefreshed,
    SharedConfigChanged,
    MachineBindingChanged,
    PresentationAdded,
    PresentationUpdated,
    PresentationChanged,
    PresentationRenamed,
    PresentationDeleted,
    PresentationReplaced,
    ThemeChanged,
    MediaAssetAdded,
    MediaAssetUpdated,
    MediaAssetDeleted,
    MediaAssetRelinked,
    MediaAssetMissing,
    MediaCueChanged,
    SupportRecordChanged,
    LinkedSourceChanged,
    LookOrScreenConfigChanged,
    PackageImportCompleted,
    AuditCompleted,
    RepairCompleted,
}

/// <summary>
/// Describes an application-owned content change so caches and diagnostics can react coherently.
/// </summary>
public sealed record ContentChangeEvent
{
    /// <summary>The type of change that occurred.</summary>
    public ContentChangeKind Kind { get; init; }

    /// <summary>Primary content path, asset id, or configuration id affected by the change.</summary>
    public string? SubjectId { get; init; }

    /// <summary>Previous path or identity for rename/replace events.</summary>
    public string? PreviousSubjectId { get; init; }

    /// <summary>Resource stamp captured after the change, when relevant.</summary>
    public ContentResourceStamp? Stamp { get; init; }

    /// <summary>Optional source component that published the change.</summary>
    public string? Source { get; init; }

    /// <summary>UTC timestamp when the change was published.</summary>
    public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;
}
