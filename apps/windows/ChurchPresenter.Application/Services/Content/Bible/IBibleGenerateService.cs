namespace ChurchPresenter.Services.Content.Bible;

/// <summary>Slide-building options for a generated passage (LIB-028, LIB-041). Stored per workspace.</summary>
public sealed record BibleSlideOptions(int MaxVersesPerSlide, bool ShowVerseNumbers, bool BreakOnNewParagraph, string? SecondTranslationId);

/// <summary>A generate request. The target library and playlist are optional; none means "current document".</summary>
public sealed record BibleGenerateRequest(
    string TranslationId,
    string PassageQuery,
    string ThemeId,
    BibleSlideOptions Options,
    string? TargetLibraryId,
    string? TargetPlaylistId);

/// <summary>The result. <paramref name="Error"/> is set and <paramref name="PresentationId"/> is null for an invalid passage.</summary>
public sealed record BibleGenerateResult(string? PresentationId, string? PresentationPath, string? Error);

/// <summary>Regenerate preview (LIB-030): which slides were edited locally and would be replaced.</summary>
public sealed record BibleRegeneratePreview(string PresentationId, IReadOnlyList<string> EditedSlideIds, bool KeepEditsByDefault);

/// <summary>
/// Generates presentations from local Bible files (USFM/OSIS) (LIB-028..LIB-030, LIB-041..LIB-044, LIB-SEC-002).
/// Not registered in DI. Gap: C349.
/// </summary>
public interface IBibleGenerateService
{
    /// <summary>
    /// Requires: the translation is installed locally; Bible files are read as data only.
    /// Ensures: an invalid passage returns <see cref="BibleGenerateResult.Error"/> and writes nothing; else one presentation is
    /// written through the native writer with provenance <c>bibleGeneration</c> (translation id, query, options hash); slide
    /// size comes from the first audience screen's RenderSize; never replaces a live payload.
    /// </summary>
    Task<BibleGenerateResult> GenerateAsync(BibleGenerateRequest request, CancellationToken cancellationToken = default);

    /// <summary>Ensures: reads only; the default choice keeps local edits.</summary>
    Task<BibleRegeneratePreview> PreviewRegenerateAsync(string presentationId, CancellationToken cancellationToken = default);
}
