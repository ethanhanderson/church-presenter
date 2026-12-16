using ChurchPresenter.Features.Editor.Navigator;
using ChurchPresenter.Models.Editor;
using ChurchPresenter.ViewModels;

using Windows.Storage.Pickers;

namespace ChurchPresenter.Features.Editor.Shells;

/// <summary>
/// Presentation shell: the document is the active presentation file. Owns what <c>EditorWorkspaceViewModel</c> did before for load
/// (active presentation), save (commit service, Save As picker), slide structure (<c>ISlideItemActionService</c> with a persist step first),
/// Show take, and selection sync (<c>IActivePresentationService.SetSelectedSlideId</c>). The Editor look for presentations does not change.
/// </summary>
public sealed class PresentationShellPlugin : IEditorShellPlugin
{
    private static readonly EditorLeavePrompt PresentationLeavePrompt = new(
        "Unsaved changes",
        "Save your presentation changes before leaving the editor?",
        "Save",
        "Discard");

    private readonly IActivePresentationService _active;
    private readonly IPresentationCommitService _commit;
    private readonly ISlideItemActionService _slideActions;
    private readonly IShowContentBrowseService _contentBrowse;
    private readonly IContentDirectoryService _contentDirectories;
    private readonly IPresentationDocumentService _documents;

    public PresentationShellPlugin(
        IActivePresentationService active,
        IPresentationCommitService commit,
        ISlideItemActionService slideActions,
        IShowContentBrowseService contentBrowse,
        IContentDirectoryService contentDirectories,
        IPresentationDocumentService documents)
    {
        _documents = documents ?? throw new ArgumentNullException(nameof(documents));
        _active = active ?? throw new ArgumentNullException(nameof(active));
        _commit = commit ?? throw new ArgumentNullException(nameof(commit));
        _slideActions = slideActions ?? throw new ArgumentNullException(nameof(slideActions));
        _contentBrowse = contentBrowse ?? throw new ArgumentNullException(nameof(contentBrowse));
        _contentDirectories = contentDirectories ?? throw new ArgumentNullException(nameof(contentDirectories));
    }

    public EditorShellKind Kind => EditorShellKind.Presentation;

    public EditorShellCapabilities Capabilities => EditorShellCapabilityTable.For(Kind);

    public IReadOnlyList<EditorInspectorScope> InspectorScopes { get; } =
        [EditorInspectorScope.Slide, EditorInspectorScope.SlideObject];

    public EditorLeavePrompt LeavePrompt => PresentationLeavePrompt;

    public EditorShellLabels Labels => EditorShellLabels.Presentation;

    public string EmptyMessage => "Open a presentation from Show to edit it here.";

    public object CreateNavigatorContent(EditorWorkspaceViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        return new SlideNavigatorView { DataContext = viewModel };
    }

    public Task<EditorShellDocument?> LoadAsync(string? requestedKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PresentationProject? activeProject = _active.CurrentProject;
        string? activePath = _active.CurrentPath ?? activeProject?.SourcePath;
        if (activeProject == null || string.IsNullOrWhiteSpace(activePath))
            return Task.FromResult<EditorShellDocument?>(null);

        // Disk is the source of truth: the active snapshot can be stale after an external edit (Show refreshes it only when its deck is
        // open). Load from disk and bring the snapshot in step, so a reload or a re-entry shows what is on disk (C456).
        PresentationProject source = TryOpenFromDisk(activePath) ?? activeProject;
        if (!ReferenceEquals(source, activeProject))
            _active.SetCurrentPresentation(source, activePath);

        PresentationProject working = PresentationModelUtilities.CloneProject(source);
        return Task.FromResult<EditorShellDocument?>(
            new EditorShellDocument(activePath, activePath, working, _active.SelectedSlideId, false));
    }

    private PresentationProject? TryOpenFromDisk(string path)
    {
        try
        {
            return _documents.Open(path).Project;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public async Task<EditorShellDocument> CommitAsync(EditorShellDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrWhiteSpace(document.Path))
            throw new InvalidOperationException("A presentation without a path needs Save As before it can be committed.");

        document.Project.Manifest.UpdatedAt = DateTime.UtcNow.ToString("O");
        PresentationCommitResult result = await _commit
            .CommitAsync(document.Project, document.Path, document.SelectedSlideId, cancellationToken)
            .ConfigureAwait(true);
        return document with { Project = result.Project, IsDirty = false };
    }

    public async Task<EditorShellDocument?> SaveAsAsync(EditorShellDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        string? targetPath = await PromptForSavePathAsync(document.Project).ConfigureAwait(true);
        if (string.IsNullOrWhiteSpace(targetPath))
            return null;

        return await CommitAsync(document with { Key = targetPath, Path = targetPath }, cancellationToken).ConfigureAwait(true);
    }

    public Task<EditorShellDocument> AddSlideAsync(EditorShellDocument document, string? afterSlideId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        PresentationProject project = document.Project;
        PresentationSlide slide = PresentationModelUtilities.CreateSlide("blank", slideSize: project.Manifest.SlideSize);
        int afterIndex = afterSlideId == null
            ? project.Slides.Count - 1
            : project.Slides.FindIndex(candidate => string.Equals(candidate.Id, afterSlideId, StringComparison.OrdinalIgnoreCase));
        if (afterSlideId != null && afterIndex < 0)
            return Task.FromResult(document);

        // A slide added after a neighbor joins that neighbor's slide group; an appended slide has no group.
        if (afterSlideId != null)
        {
            PresentationSlide anchor = project.Slides[afterIndex];
            slide.Section = anchor.Section;
            slide.SectionLabel = anchor.SectionLabel;
            slide.SectionIndex = anchor.SectionIndex;
        }

        project.Slides.Insert(Math.Clamp(afterIndex + 1, 0, project.Slides.Count), slide);
        PresentationModelUtilities.ReconcileArrangement(project);
        return Task.FromResult(document with { SelectedSlideId = slide.Id, IsDirty = true });
    }

    public async Task<EditorShellDocument> DuplicateSlideAsync(EditorShellDocument document, string slideId, CancellationToken cancellationToken)
    {
        EditorShellDocument saved = await PersistAsync(document, cancellationToken).ConfigureAwait(true);
        SlideItemMutationResult result = await _slideActions
            .DuplicateSlideAsync(saved.Path!, slideId, cancellationToken)
            .ConfigureAwait(true);
        return FromMutation(result);
    }

    public async Task<EditorShellDocument> DeleteSlideAsync(EditorShellDocument document, string slideId, CancellationToken cancellationToken)
    {
        EditorShellDocument saved = await PersistAsync(document, cancellationToken).ConfigureAwait(true);
        SlideItemMutationResult result = await _slideActions
            .DeleteSlideAsync(saved.Path!, slideId, cancellationToken)
            .ConfigureAwait(true);
        return FromMutation(result);
    }

    public async Task<EditorShellDocument> MoveSlideAsync(EditorShellDocument document, string slideId, int delta, CancellationToken cancellationToken)
    {
        EditorShellDocument saved = await PersistAsync(document, cancellationToken).ConfigureAwait(true);
        SlideItemMutationResult result = await _slideActions
            .MoveSlideAsync(saved.Path!, slideId, delta, cancellationToken)
            .ConfigureAwait(true);
        return FromMutation(result);
    }

    public async Task<EditorShellDocument> MoveSlideRelativeAsync(
        EditorShellDocument document,
        string sourceSlideId,
        string anchorSlideId,
        SlidePastePosition position,
        Action<PresentationSlide>? sectionMutation,
        CancellationToken cancellationToken)
    {
        EditorShellDocument saved = await PersistAsync(document, cancellationToken).ConfigureAwait(true);
        SlideItemMutationResult result = await _slideActions
            .MoveSlideRelativeAsync(saved.Path!, sourceSlideId, anchorSlideId, position, sectionMutation, cancellationToken)
            .ConfigureAwait(true);
        return FromMutation(result);
    }

    public void OnSlideSelectionChanged(string? slideId) => _active.SetSelectedSlideId(slideId);

    public async Task<bool> ShowLiveAsync(EditorShellDocument document, string slideId, CancellationToken cancellationToken)
    {
        EditorShellDocument saved = await PersistAsync(document, cancellationToken).ConfigureAwait(true);
        return await _contentBrowse
            .TakeSlideLiveAsync(saved.Path!, slideId, cancellationToken: cancellationToken)
            .ConfigureAwait(true);
    }

    public bool IsExternalChangeOf(EditorShellDocument document, ContentChangeEvent change)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(change);
        if (change.Source == nameof(PresentationCommitService))
            return false;

        if (change.Kind is not (ContentChangeKind.PresentationUpdated or ContentChangeKind.PresentationChanged))
            return false;

        if (string.IsNullOrWhiteSpace(change.SubjectId) || string.IsNullOrWhiteSpace(document.Path))
            return false;

        string resolvedCurrent = _contentDirectories.ResolvePresentationPath(document.Path);
        string resolvedChange = _contentDirectories.ResolvePresentationPath(change.SubjectId);
        return string.Equals(resolvedCurrent, resolvedChange, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Persist-before-mutation step: a document without a path goes through Save As, a dirty one is committed, a clean one is returned as is.
    /// Throws <see cref="OperationCanceledException"/> when the user cancels the Save As prompt.
    /// </summary>
    private async Task<EditorShellDocument> PersistAsync(EditorShellDocument document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrWhiteSpace(document.Path))
        {
            return await SaveAsAsync(document, cancellationToken).ConfigureAwait(true)
                ?? throw new OperationCanceledException("Save As was cancelled.");
        }

        return document.IsDirty
            ? await CommitAsync(document, cancellationToken).ConfigureAwait(true)
            : document;
    }

    private static EditorShellDocument FromMutation(SlideItemMutationResult result) =>
        new(result.PresentationPath, result.PresentationPath, result.Project, result.SelectedSlideId, false);

    private static async Task<string?> PromptForSavePathAsync(PresentationProject project)
    {
        var picker = new FileSavePicker
        {
            SuggestedFileName = string.IsNullOrWhiteSpace(project.Manifest.Title) ? "Presentation" : project.Manifest.Title,
        };
        picker.FileTypeChoices.Add("Church Presenter Presentation", new List<string> { ".cpres" });

        if (App.MainWindow != null)
        {
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
        }

        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }
}
