
namespace ChurchPresenter.Services.Documents;

/// <summary>
/// Loads a typed <see cref="PresentationDocument"/> from a <c>.cpres</c> bundle.
/// Target (AUTH-002, AUTH §4): the single writer of presentation bytes, with
/// <c>Task&lt;PresentationDocument&gt; OpenAsync(string presentationId, CancellationToken)</c> and
/// <c>Task&lt;PresentationCommitResult&gt; CommitAsync(DocumentMutation mutation, CancellationToken)</c>. See I70.
/// Gap: C405 (today a read-only loader; writes go through <see cref="IPresentationCommitService"/> and <c>IEditorMutationService</c>).
/// </summary>
public interface IPresentationDocumentService
{
    /// <summary>Opens and parses manifest + slides JSON from an absolute or content-root-relative path.</summary>
    PresentationDocument Open(string path);
}