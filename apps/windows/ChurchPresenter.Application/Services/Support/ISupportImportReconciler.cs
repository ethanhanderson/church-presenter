namespace ChurchPresenter.Services.Support;

/// <summary>One reconciliation finding. <paramref name="Code"/> is <see cref="SupportPackageErrorCode.UnresolvedBinding"/> for a gap.</summary>
public sealed record SupportReconciliationIssue(SupportPackageErrorCode Code, string RecordKind, string RecordId, string Message);

/// <summary>Result of reconciliation after a support import.</summary>
/// <param name="BoundScreenIds">Logical screens matched to a local endpoint by name and kind.</param>
/// <param name="PlaceholderScreenIds">Logical screens bound to a Placeholder endpoint.</param>
/// <param name="Issues">Looks that name missing screens, stage layouts that name missing timers, and similar gaps.</param>
public sealed record SupportReconciliationResult(
    IReadOnlyList<string> BoundScreenIds,
    IReadOnlyList<string> PlaceholderScreenIds,
    IReadOnlyList<SupportReconciliationIssue> Issues);

/// <summary>
/// Post-import reconciliation of portable support records with this PC (cpsupport REQ-006, §4.5; REQ-ADM-012; PAT-ADM-001).
/// Not registered in DI. Gap: C327.
/// </summary>
public interface ISupportImportReconciler
{
    /// <summary>
    /// Requires: a support import finished.
    /// Ensures: each logical screen binds to a local endpoint matched by name and kind, else to a Placeholder endpoint; no
    /// packaged endpoint id is used or invented; writes only MachineState <c>OutputBinding</c>; Looks keep routing by logical
    /// screen id; publishes one <c>LookOrScreenConfigChanged</c>.
    /// </summary>
    Task<SupportReconciliationResult> ReconcileAsync(CancellationToken cancellationToken = default);
}
