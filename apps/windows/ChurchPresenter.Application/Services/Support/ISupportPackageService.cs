namespace ChurchPresenter.Services.Support;

/// <summary>
/// Exports, previews, and imports portable support configuration packages (<c>.cpsupport</c>).
/// The only writer of <c>.cpsupport</c> archives (REQ-ADM-071). Depends on no catalog or presentation service (I62).
/// </summary>
public interface ISupportPackageService
{
    /// <summary>
    /// Exports the current <c>Configurations/</c> support files into a package archive.
    /// Ensures: the archive holds <c>manifest.json</c> and each top-level <c>Configurations/*.json</c> with its lowercase hex
    /// SHA-256; never a <c>MachineState/</c> entry (I50, I55); the local files do not change.
    /// Ensures (target): only <c>PortableShow</c> files are exported (no Appearance, Editor; I66); endpoint
    /// <c>nativeId</c> and <c>endpointIds</c> are cleared (<c>SupportExportSanitizer</c>); the write is atomic (I63).
    /// Gap: C302, C328, C329.
    /// </summary>
    Task ExportAsync(string destinationPath, SupportPackageExportOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Builds an import/sync preview without modifying local support files.
    /// Ensures: writes nothing; <c>MachineState/</c> entries become warnings and are skipped; each listed file is add,
    /// replace, or unchanged by hash.
    /// Ensures (target): an entry whose bytes do not match the inventory <c>sha256</c> is conflict and never applied (HIGH,
    /// SEC-001); a zip entry missing from <c>files[]</c> is a warning. Gap: C301, C319, C334.
    /// </summary>
    Task<SupportPackagePreview> PreviewImportAsync(string packagePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Imports support files after destructive replace safeguards are satisfied.
    /// Requires: the preview is still current (else throws before any write).
    /// Ensures: throws before any write when a change is destructive and <c>AllowDestructiveReplace</c> is not true (I58);
    /// writes only under <c>Configurations/</c> (I62); publishes one <c>PackageImportCompleted</c>.
    /// Ensures (target): a hash mismatch writes nothing (C301); <c>replaceMissingFiles</c> means "add a file that is missing
    /// locally", never delete (C320); reconciliation runs after import (C327); a corrupt archive fails with
    /// <c>PackageCorrupt</c> and writes nothing (C333).
    /// </summary>
    Task<SupportPackagePreview> ImportAsync(string packagePath, SupportPackageImportOptions? options = null, CancellationToken cancellationToken = default);
}
