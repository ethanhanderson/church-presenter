namespace ChurchPresenter.Services.Import.Text;

/// <summary>
/// Parsed lyrics before mapping to a native presentation. Title, Author, Copyright come from leading header lines;
/// a null Title means the caller uses the file name.
/// </summary>
public sealed record TextImportDocument(
    string? Title,
    string? Author,
    string? Copyright,
    IReadOnlyList<TextImportGroup> Groups);

/// <summary>One group. <see cref="Name"/> is the canonical label (<c>Verse</c>, <c>Chorus</c>, ...) or <c>Default</c>.</summary>
public sealed record TextImportGroup(string Name, IReadOnlyList<TextImportSlide> Slides);

/// <summary>One slide; lines are joined with line breaks in the native text object.</summary>
public sealed record TextImportSlide(IReadOnlyList<string> Lines);

/// <summary>
/// Text and lyrics importer (IMP-010..015, IMP-042, IMP-043). Pure functions over bytes and text.
/// </summary>
public static class TextLyricsImporter
{
    /// <summary>Accepted extensions. <c>.rtf</c> is optional (IMP-010).</summary>
    public static IReadOnlyList<string> Extensions { get; } = [".txt", ".text"];

    /// <summary>Recognized group labels, case-insensitive, with optional colon and number (IMP-012).</summary>
    public static IReadOnlyList<string> GroupLabels { get; } =
    [
        "Verse", "V", "Chorus", "C", "Bridge", "Pre-Chorus", "Prechorus", "Tag", "Intro", "Ending",
        "Refrain", "Interlude", "Instrumental", "Reading", "Vamp",
    ];

    /// <summary>
    /// Requires: <paramref name="bytes"/> is the whole file and at most the configured max text size (IMP-041).
    /// Ensures: tries UTF-8 BOM, UTF-16 LE/BE BOM, valid UTF-8, then Windows-1252 in that order (IMP-042).
    /// Ensures: adds <c>EncodingFallback</c> only when a replacement character was needed.
    /// </summary>
    public static string Decode(ReadOnlySpan<byte> bytes, ImportReport report) =>
        throw new NotImplementedException("Skeleton stub: lyrics encoding sniff (IMP-042).");

    /// <summary>
    /// Ensures: runs of blank lines split slides; a line with only U+00A0 is not blank (I §9); consecutive lines stay on one slide (IMP-011).
    /// Ensures: a label line starts a group and is never a lyric; <c>V1</c> and <c>Verse 1</c> both start a <c>Verse</c> group (IMP-012; number rule C533).
    /// Ensures: no label in the file gives one <c>Default</c> group with all slides (AC-003).
    /// Ensures: leading <c>Title:</c>/<c>Author:</c>/<c>Copyright:</c> lines fill metadata, never slides (IMP-013).
    /// Ensures: ChordPro <c>[C]</c> tokens are removed and <c>ChordsStripped</c> is reported once (IMP-014).
    /// Ensures: empty or whitespace-only text reports <c>EmptySource</c> as an error and returns zero groups (IMP-015).
    /// </summary>
    public static TextImportDocument Parse(string text, ImportReport report) =>
        throw new NotImplementedException("Skeleton stub: lyrics slide and group parsing (IMP-011..015).");

    /// <summary>
    /// Ensures: extracts Unicode text only, no OLE; each picture reports <c>RtfImageSkipped</c> (IMP-043).
    /// Ensures: when no extractor is present the source reports <c>RtfNotSupported</c> and creates nothing (IMP-010).
    /// </summary>
    public static string ExtractRtfText(string rtf, ImportReport report) =>
        throw new NotImplementedException("Skeleton stub: RTF lyrics extraction (IMP-043).");
}
