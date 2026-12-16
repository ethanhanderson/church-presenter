namespace ChurchPresenter.Services.Content;

/// <summary>Preview row states for content sync and migration (REQ-CNT-013).</summary>
public enum SyncPreviewRowKind
{
    Add,
    Replace,
    Merge,
    Newer,
    Older,
    Unchanged,
    Conflict,
    MissingDependency,
    Delete,
}

/// <summary>One previewed sync row. <paramref name="RelativePath"/> is content-root relative with forward slashes.</summary>
public sealed record SyncPreviewRow(SyncPreviewRowKind Kind, string RelativePath, bool RequiresConfirm, string? Message);

/// <summary>A sync preview. <paramref name="Signature"/> changes when any destination stamp changes.</summary>
public sealed record SyncPreview(string IncomingRoot, IReadOnlyList<SyncPreviewRow> Rows, string Signature);

/// <summary>
/// Previewable replace and merge between two content roots (REQ-CNT-013, AC-CNT-013). Extends the replace-only
/// <see cref="FolderRepositorySyncService"/>. Not registered in DI. Gap: C345.
/// </summary>
public interface IContentSyncService
{
    /// <summary>Ensures: writes nothing; MachineState is never in a row; Delete rows have <c>RequiresConfirm</c>.</summary>
    Task<SyncPreview> PreviewReplaceAsync(string incomingRoot, CancellationToken cancellationToken = default);

    /// <summary>Ensures: writes nothing; a file changed on both sides is Conflict; last-write-wins only after confirm.</summary>
    Task<SyncPreview> PreviewMergeAsync(string incomingRoot, CancellationToken cancellationToken = default);

    /// <summary>
    /// Requires: the preview signature still matches the disk (else throws before any write).
    /// Ensures: Delete, Replace, and Conflict rows apply only when <paramref name="operatorConfirmed"/> is true; publishes one
    /// <c>CatalogRefreshed</c> after the last write. See I58.
    /// </summary>
    Task ApplyAsync(SyncPreview preview, bool operatorConfirmed, CancellationToken cancellationToken = default);
}
