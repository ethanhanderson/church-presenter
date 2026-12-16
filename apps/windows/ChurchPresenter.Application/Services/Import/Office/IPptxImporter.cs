namespace ChurchPresenter.Services.Import.Office;

/// <summary>
/// <c>.pptx</c> importer (IMP-016..022, IMP-045, IMP-046). Reads parts only through <see cref="SafeXml"/> (I92).
/// No dependency is added only for binary <c>.ppt</c> (IMP-016).
/// </summary>
public interface IPptxImporter
{
    /// <summary>
    /// Requires: <paramref name="package"/> came from <see cref="ISafeZipReader.ExtractAsync"/>.
    /// Ensures: one native slide per PPTX slide in order; title placeholder -> title block; body -> body blocks; other shapes -> text objects in XML order (IMP-017).
    /// Ensures: a blank layout with one text box gives one text object (I §9).
    /// Ensures: pictures become media assets plus slide-element media nodes, EMU -> DIP bounds; a missing embed part reports <c>MissingPptxImage</c> and keeps the slide (IMP-018).
    /// Ensures: notes map to slide notes (HTML flattened); hidden slides import with enabled = false (IMP-019, IMP-045).
    /// Ensures: animations, morph, OLE, SmartArt, unmapped transitions, VBA never execute; each reports <c>UnsupportedAnimation</c> (IMP-020).
    /// Ensures: slide size -> native slide size; theme colors approximate; uninstalled fonts keep family names (IMP-021).
    /// Ensures: tables become text objects with joined cells or report <c>UnsupportedTable</c>; never throw (IMP-046).
    /// Ensures: a fault on one slide reports <c>error</c> for that slide and the others map (IMP-033).
    /// </summary>
    Task<ImportedDocumentSet> MapAsync(SafeExtractResult package, ImportReport report, CancellationToken ct);

    /// <summary>
    /// Ensures: an encrypted (OLE compound) file reports <c>EncryptedOffice</c>; a <c>.ppt</c> file reports <c>LegacyPptNotSupported</c>; both return false. No password attempts (IMP-022).
    /// </summary>
    bool CanOpen(string path, ReadOnlySpan<byte> head, ImportReport report);
}
