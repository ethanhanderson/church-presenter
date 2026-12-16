namespace ChurchPresenter.Services.Import;

/// <summary>
/// Chooses an importer per source from extension plus file signature (IMP-035, I §4 sniff table).
/// </summary>
public static class ImportSniffer
{
    /// <summary>
    /// Requires: <paramref name="head"/> is the first bytes of the file (empty allowed).
    /// Ensures: <c>.txt</c>/<c>.text</c> -> Text; <c>.rtf</c> -> Text (extractor) or Unknown with <c>RtfNotSupported</c>.
    /// Ensures: <c>.pptx</c> only when a zip with <c>[Content_Types].xml</c> -> OfficePptx; <c>.ppt</c> -> OfficePptx so preview reports <c>LegacyPptNotSupported</c>.
    /// Ensures: ProPresenter signatures or known extensions -> ProPresenter; <c>.cpres</c>/<c>.cplibrary</c>/<c>.cpplaylist</c>/<c>.cpsupport</c> -> NativeHandOff.
    /// Ensures: anything else -> Unknown (reported as <c>UnknownFormat</c>). Pure: reads no file.
    /// </summary>
    public static ImportKind Classify(string path, ReadOnlySpan<byte> head) =>
        throw new NotImplementedException("Skeleton stub: import source sniffing (IMP-035).");
}
