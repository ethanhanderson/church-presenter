using ChurchPresenter.Models.Content;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Content;
using ChurchPresenter.Services.Media;
using ChurchPresenter.Services.Show.Browse;
using ChurchPresenter.Services.Show.Workspace;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.Services.Documents;

/// <inheritdoc />
public sealed class PresentationCommitService(
    IContentDirectoryService content,
    IPresentationProjectService projects,
    IPresentationDocumentService presentationDocuments,
    IShowSessionCache sessionCache,
    ICuePreparationService cuePreparation,
    IWorkspaceService workspace,
    IActivePresentationService activePresentation,
    ILogger<PresentationCommitService> logger,
    IContentChangeBus? contentChanges = null,
    IContentStore? contentStore = null,
    IContentWriteSuppressor? writeSuppressor = null) : IPresentationCommitService
{
    private readonly IContentDirectoryService _content = content ?? throw new ArgumentNullException(nameof(content));
    private readonly IPresentationProjectService _projects = projects ?? throw new ArgumentNullException(nameof(projects));
    private readonly IPresentationDocumentService _presentationDocuments = presentationDocuments ?? throw new ArgumentNullException(nameof(presentationDocuments));
    private readonly IShowSessionCache _sessionCache = sessionCache ?? throw new ArgumentNullException(nameof(sessionCache));
    private readonly ICuePreparationService _cuePreparation = cuePreparation ?? throw new ArgumentNullException(nameof(cuePreparation));
    private readonly IWorkspaceService _workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
    private readonly IActivePresentationService _activePresentation = activePresentation ?? throw new ArgumentNullException(nameof(activePresentation));
    private readonly ILogger<PresentationCommitService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    private readonly IContentChangeBus? _contentChanges = contentChanges;
    private readonly IContentStore _contentStore = contentStore ?? ContentStoreDefaults.Instance;
    private readonly IContentWriteSuppressor? _writeSuppressor = writeSuppressor;

    /// <inheritdoc />
    public async Task<PresentationCommitResult> CommitAsync(
        PresentationProject project,
        string presentationPath,
        string? selectedSlideId = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(presentationPath);

        project.Manifest.UpdatedAt = DateTime.UtcNow.ToString("O");
        PresentationModelUtilities.ReconcileArrangement(project);
        var resolvedPath = _content.ResolvePresentationPath(presentationPath);
        _writeSuppressor?.Suppress(resolvedPath, TimeSpan.FromSeconds(2));
        _projects.Save(project, presentationPath);
        PresentationDocument refreshedDocument = _presentationDocuments.Open(presentationPath);
        PresentationProject refreshedProject = refreshedDocument.Project ?? project;
        _sessionCache.UpdateEntry(presentationPath, refreshedDocument);
        _cuePreparation.InvalidatePresentationCues(presentationPath);
        _activePresentation.SetCurrentPresentation(refreshedProject, presentationPath);
        _activePresentation.SetSelectedSlideId(selectedSlideId);
        _workspace.Update(item => item.SelectedPresentationPath = presentationPath);
        await _workspace.SaveAsync().ConfigureAwait(false);
        PublishPresentationUpdated(presentationPath);

        _logger.LogInformation("Committed presentation to {PresentationPath}.", presentationPath);

        return new PresentationCommitResult
        {
            Project = refreshedProject,
            Document = refreshedDocument,
        };
    }

    private void PublishPresentationUpdated(string presentationPath)
    {
        if (_contentChanges == null)
            return;

        var resolvedPath = _content.ResolvePresentationPath(presentationPath);
        var relativePath = _content.ToContentRelativePath(resolvedPath);
        var stampResult = _contentStore.GetStamp(resolvedPath);
        _contentChanges.Publish(new ContentChangeEvent
        {
            Kind = ContentChangeKind.PresentationUpdated,
            SubjectId = relativePath,
            Stamp = stampResult.Succeeded ? stampResult.Value : null,
            Source = nameof(PresentationCommitService),
        });
    }
}
