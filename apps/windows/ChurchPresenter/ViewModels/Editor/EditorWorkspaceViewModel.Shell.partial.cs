using ChurchPresenter.Features.Editor.Shells;
using ChurchPresenter.Models.Editor;
using ChurchPresenter.Services.Documents;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// Shell attachment for the shared Editor core. Every document-specific step (load, commit, Save As, slide structure, Show, selection sync,
/// external change, leave prompt) calls <see cref="Shell"/> unconditionally. The view binds the <c>Supports*</c> flags to hide sections.
/// No member checks which shell is attached (I143).
/// </summary>
public partial class EditorWorkspaceViewModel
{
    private IEditorShellPlugin? _shell;
    private string _documentKey = string.Empty;
    private bool _detached;

    /// <summary>The attached shell plugin; null until <see cref="AttachShell"/> runs.</summary>
    public IEditorShellPlugin? Shell => _shell;

    /// <summary>Ensures: the attached plugin capabilities (None before attach); the view reads this to show or hide Notes, Build, Show, Save As, and the inspector Theme section.</summary>
    public EditorShellCapabilities Capabilities => _shell?.Capabilities ?? EditorShellCapabilities.None;

    public bool SupportsNotes => Capabilities.HasFlag(EditorShellCapabilities.Notes);

    public bool SupportsBuild => Capabilities.HasFlag(EditorShellCapabilities.Build);

    public bool SupportsShowLive => Capabilities.HasFlag(EditorShellCapabilities.ShowLive);

    public bool SupportsSaveAs => Capabilities.HasFlag(EditorShellCapabilities.SaveAs);

    public bool SupportsApplyTheme => Capabilities.HasFlag(EditorShellCapabilities.ApplyThemeInInspector);

    public bool SupportsSlideTransition => Capabilities.HasFlag(EditorShellCapabilities.SlideTransition);

    public bool SupportsSectionSetsSlideLabel => Capabilities.HasFlag(EditorShellCapabilities.SectionSetsSlideLabel);

    /// <summary>Ensures: the presentation text of the attached plugin (the Presentation words before attach). The view binds inspector headers to it.</summary>
    public EditorShellLabels Labels => _shell?.Labels ?? EditorShellLabels.Presentation;

    /// <summary>
    /// Requires: called once, before <c>InitializeAsync</c>; <paramref name="plugin"/> is not null.
    /// Ensures: the view model uses the plugin for every document-specific step from then on, and raises a change for <c>Capabilities</c>.
    /// </summary>
    public void AttachShell(IEditorShellPlugin plugin)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        if (_shell != null)
            throw new InvalidOperationException("A shell plugin is already attached.");

        _shell = plugin;
        if (plugin.Labels.SectionEmptyChoice is { } emptyChoice)
        {
            SlideSectionChoices = [new SlideSectionChoice(string.Empty, emptyChoice), .. SlideSectionChoices];
            OnPropertyChanged(nameof(SlideSectionChoices));
        }

        OnPropertyChanged(nameof(Shell));
        OnPropertyChanged(nameof(Capabilities));
        OnPropertyChanged(nameof(SupportsNotes));
        OnPropertyChanged(nameof(SupportsBuild));
        OnPropertyChanged(nameof(SupportsShowLive));
        OnPropertyChanged(nameof(SupportsSaveAs));
        OnPropertyChanged(nameof(SupportsApplyTheme));
        OnPropertyChanged(nameof(SupportsSlideTransition));
        OnPropertyChanged(nameof(SupportsSectionSetsSlideLabel));
        OnPropertyChanged(nameof(Labels));
        SaveAsCommand.NotifyCanExecuteChanged();
        ShowLiveCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Ensures: the key of the open document (presentation path or theme id); empty before a load.</summary>
    public string DocumentKey => _documentKey;

    /// <summary>Ensures: the working copy as a shell document, or null when nothing is open. Shell menus pass it back to their plugin.</summary>
    public EditorShellDocument? ShellDocument => Project == null ? null : CurrentDocument();

    /// <summary>
    /// Requires: <paramref name="document"/> came from the attached plugin and shares the working project this view model edits (or replaces it).
    /// Ensures: the view model shows <paramref name="document"/>; when it is dirty the view model is dirty too and autosave is scheduled.
    /// </summary>
    public void AdoptDocument(EditorShellDocument document, string status, bool createdChange = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        _documentKey = document.Key;
        LoadProject(document.Project, document.Path, document.SelectedSlideId);
        SelectSlideById(document.SelectedSlideId);
        if (document.IsDirty)
            MarkDirty(status, createdChange);
        else
            StatusMessage = status;
    }

    /// <summary>
    /// Ensures: this view model no longer reacts to content changes or autosave. Pages call it when they are left, so a page that is gone
    /// cannot reload into the shared editor session (C456).
    /// </summary>
    public void Detach()
    {
        if (_detached)
            return;

        _detached = true;
        _contentChanges.Changed -= ContentChanges_Changed;
        _autosaveCoordinator?.Cancel();
    }

    /// <summary>
    /// Brings a kept page's view model back after <see cref="Detach"/> (I178).
    /// Ensures: the view model reacts to content changes again; it reloads only when the plugin's document is not the one already
    /// loaded (another presentation, or content that changed while the page was away); an unchanged document keeps its slide list.
    /// </summary>
    public async Task ResumeAsync()
    {
        if (_detached)
        {
            _detached = false;
            _contentChanges.Changed += ContentChanges_Changed;
        }

        if (Project is null || IsDirty || _shell is null)
        {
            await InitializeAsync(preferredSlideId: SelectedSlide?.Id).ConfigureAwait(true);
            return;
        }

        try
        {
            EditorShellDocument? document = await _shell.LoadAsync(null, CancellationToken.None).ConfigureAwait(true);
            if (document is not null
                && string.Equals(document.Key, _documentKey, StringComparison.OrdinalIgnoreCase)
                && PresentationModelUtilities.HasSameContent(document.Project, Project))
                return;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Editor could not check the document on return; reloading it.");
        }

        await InitializeAsync(preferredSlideId: SelectedSlide?.Id).ConfigureAwait(true);
    }
    private IEditorShellPlugin RequireShell() =>
        _shell ?? throw new InvalidOperationException("No shell plugin is attached. Call AttachShell before use.");

    /// <summary>Ensures: the working copy as a shell document. Requires: <see cref="Project"/> is not null.</summary>
    private EditorShellDocument CurrentDocument() =>
        new(_documentKey, _currentPath, Project!, SelectedSlide?.Id, IsDirty);

    private bool CanSaveAs() => SupportsSaveAs;

    private bool CanShowLive() => SupportsShowLive;
}
