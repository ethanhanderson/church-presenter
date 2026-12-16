namespace ChurchPresenter.Models.Documents;

/// <summary>
/// Category of an authoring change. It decides when the change reaches disk (EDT §4.7, AUTH-003, AUTH-004).
/// </summary>
public enum DocumentMutationCategory
{
    /// <summary>Scene objects, transforms, paint, text. Debounced autosave.</summary>
    Scene,

    /// <summary>Slide label, group, enabled, hot key, notes, transition, build. Debounced autosave.</summary>
    SlideMetadata,

    /// <summary>Title, copyright, default background, destination. Debounced autosave.</summary>
    PresentationMetadata,

    /// <summary>Insert, duplicate, delete, reorder slides; split or merge groups; arrangement edits. Persist immediately (I71).</summary>
    Structural,

    /// <summary>Theme apply from the Editor (debounced) or from the Theme Library (immediate).</summary>
    ThemeApply,
}

/// <summary>
/// One document change for the single-writer pipeline: gesture → mutation → service → persist → change bus → source
/// invalidation (AUTH-002, AUTH-PAT-001, PAT-EDT-001). Target input of <c>IPresentationDocumentService.CommitAsync</c>.
/// Gap: C405 (no service takes this type yet; writes go through <c>IEditorMutationService</c> and <c>IPresentationCommitService</c>).
/// </summary>
/// <param name="PresentationPath">Content-root-relative or absolute path of the presentation folder.</param>
/// <param name="Category">Decides immediate or debounced persistence.</param>
/// <param name="Label">Undo and log label.</param>
/// <param name="Apply">Mutates the working copy. Must not touch live output.</param>
public sealed record DocumentMutation(
    string PresentationPath,
    DocumentMutationCategory Category,
    string Label,
    Action<PresentationProject> Apply);

/// <summary>Persistence timing rule for <see cref="DocumentMutationCategory"/> (stub).</summary>
public static class DocumentMutationPolicy
{
    /// <summary>
    /// Ensures: true for <see cref="DocumentMutationCategory.Structural"/> (when a save path exists), and for
    /// <see cref="DocumentMutationCategory.ThemeApply"/> when <paramref name="fromThemeLibrary"/>; false otherwise
    /// (those use the debounced autosave). False when <paramref name="hasSavePath"/> is false.
    /// </summary>
    public static bool PersistsImmediately(DocumentMutationCategory category, bool hasSavePath, bool fromThemeLibrary = false) =>
        throw new NotImplementedException("Skeleton stub: DocumentMutationPolicy.PersistsImmediately.");
}
