namespace ChurchPresenter.Services.Import;

/// <summary>
/// Importer chosen for one dropped or picked source (IMP-035). Native packages are handed off, never mapped here (IMP-004).
/// </summary>
public enum ImportKind
{
    Text,
    OfficePptx,
    ProPresenter,
    NativeHandOff,
    Unknown,
}

/// <summary>
/// Pre-commit summary for one source (IMP-005). One preview row per source in a multi-file drop (IMP-035).
/// </summary>
/// <remarks>
/// Issues use <see cref="ImportReportEntry"/> (Gap: C531 for the spec <c>ImportIssue</c> name).
/// <see cref="EstimatedCopyBytesIsGuess"/> is true when compressed size x2 was used and <c>SizeEstimate</c> was reported (IMP-051).
/// </remarks>
public sealed record ImportPreview(
    ImportKind Kind,
    string SourceFileName,
    int PresentationCount,
    int SlideCount,
    int MediaFileCount,
    long EstimatedCopyBytes,
    bool EstimatedCopyBytesIsGuess,
    bool CanCommit,
    IReadOnlyList<ImportReportEntry> Issues,
    string? SuggestedTitle);

/// <summary>
/// Operator choices from the preview dialog (IMP-005, IMP-008, IMP-052).
/// </summary>
/// <param name="DestinationLibraryId">Required destination library.</param>
/// <param name="DestinationPlaylistId">Optional playlist; occurrence refs are added after the documents exist (IMP-007).</param>
/// <param name="AddPresentationsToLibrary">Library ownership opt-in for library/playlist package imports (IMP-028).</param>
/// <param name="CopyMediaManaged">Manage Media Automatically; bundle extracts always copy to managed storage (IMP-008).</param>
/// <param name="ReplaceSameTitle">False (default) makes new ids on re-import; true replaces after the operator confirms occurrence counts (IMP-052).</param>
/// <param name="IncludeFullSourcePath">False (default) stores only the file name in provenance (IMP-009).</param>
public sealed record ImportCommitRequest(
    string DestinationLibraryId,
    string? DestinationPlaylistId,
    bool AddPresentationsToLibrary,
    bool CopyMediaManaged,
    bool ReplaceSameTitle = false,
    bool IncludeFullSourcePath = false);

/// <summary>
/// Outcome of one committed source. <see cref="Report"/> is viewable after commit and savable as UTF-8 (IMP-032).
/// </summary>
public sealed record ImportResult(
    IReadOnlyList<string> CreatedPresentationIds,
    string? CreatedPlaylistId,
    ImportReport Report);

/// <summary>
/// Provenance written on every presentation an importer creates (IMP-009, IMP-025).
/// Kind is <c>TextImport</c>, <c>OfficeImport</c>, or <c>ProPresenterImport</c>. No account tokens, no full path unless opted in.
/// </summary>
/// <remarks>Gap: C530 (no persisted provenance record holds these fields yet).</remarks>
public sealed record ImportProvenance(
    string Kind,
    string SourceFileName,
    string? SourceSha256,
    DateTimeOffset ImportedAt)
{
    public const string TextImport = "TextImport";
    public const string OfficeImport = "OfficeImport";
    public const string ProPresenterImport = "ProPresenterImport";
}

/// <summary>
/// One-way foreign import: text/lyrics, <c>.pptx</c>, ProPresenter (IMP-001..054). Nothing here writes ProPresenter formats (I90),
/// calls the network (I91), or reads XML outside <see cref="SafeXml"/> (I92). Not registered in DI yet.
/// </summary>
public interface IImportService
{
    /// <summary>
    /// Classifies and parses one source and returns counts, estimated copy size, and issues.
    /// Requires: <paramref name="path"/> names a readable file.
    /// Ensures: no write to the catalog, content root, or media storage (IMP-006); temp extract, if any, is removed before return.
    /// Ensures: an empty source, <c>.ppt</c>, encrypted Office, zip-slip, or a limit hit returns <see cref="ImportPreview.CanCommit"/> false with the code.
    /// Ensures: zip sources stream the central directory only; media is not inflated (I §6 performance).
    /// Ensures: never throws for a bad source; a fault becomes an <c>error</c> issue (IMP-033).
    /// </summary>
    Task<ImportPreview> PreviewAsync(string path, CancellationToken ct);

    /// <summary>
    /// Writes native documents for one source.
    /// Requires: <paramref name="request"/>.DestinationLibraryId names an existing library.
    /// Ensures: re-runs preview validation first (TOCTOU, I §4); all-or-nothing per source (IMP-006).
    /// Ensures: new presentations use the daily store folder <c>Presentations/{Title}/</c> with a <c>_2</c> suffix on a name clash and new ids (IMP-007, IMP-044, AGENTS).
    /// Ensures: one bad slide or entry records an <c>error</c> and the rest commit (IMP-033).
    /// Ensures: content-change events publish only after the catalog commit succeeds; cancel or failure removes the temp extract and every uncommitted document of this source (I94).
    /// </summary>
    Task<ImportResult> CommitAsync(string path, ImportCommitRequest request, CancellationToken ct);
}
