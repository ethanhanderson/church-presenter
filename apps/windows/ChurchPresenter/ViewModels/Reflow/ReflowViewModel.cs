using System.Collections.ObjectModel;

using ChurchPresenter.Services.Authoring;
using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.SlideCard;

using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.ViewModels;

public partial class ReflowViewModel : ObservableObject
{
    private readonly IPresentationCommitService _presentationCommit;
    private readonly IThemeLibraryService _themeLibrary;
    private readonly IThemeApplicationService _themeApplier;
    private readonly IWorkspaceService _workspace;
    private readonly IActivePresentationService _activePresentation;
    private readonly ISettingsService _settings;
    private readonly ILogger<ReflowViewModel> _logger;

    private string? _currentPath;
    private string _statusMessage = "";
    private bool _isDirty;
    private AuthoringAutosaveCoordinator? _autosaveCoordinator;

    public ReflowViewModel(
        IPresentationCommitService presentationCommit,
        IThemeLibraryService themeLibrary,
        IThemeApplicationService themeApplier,
        IWorkspaceService workspace,
        IActivePresentationService activePresentation,
        ISettingsService settings,
        ILogger<ReflowViewModel> logger)
    {
        _presentationCommit = presentationCommit ?? throw new ArgumentNullException(nameof(presentationCommit));
        _themeLibrary = themeLibrary ?? throw new ArgumentNullException(nameof(themeLibrary));
        _themeApplier = themeApplier ?? throw new ArgumentNullException(nameof(themeApplier));
        _workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
        _activePresentation = activePresentation ?? throw new ArgumentNullException(nameof(activePresentation));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        Slides = new ObservableCollection<WorkspaceSlideCardItem>();
        AvailableThemes = new ObservableCollection<ThemeTemplate>();
        AvailableThemeSlides = new ObservableCollection<ThemeTemplateSlide>();
        SectionOptions = PresentationModelUtilities.SongSections.ToList();
    }

    public string Hint { get; } = "Review slide text, sections, and visual flow across the active presentation.";

    public ObservableCollection<WorkspaceSlideCardItem> Slides { get; }

    public ObservableCollection<ThemeTemplate> AvailableThemes { get; }

    public ObservableCollection<ThemeTemplateSlide> AvailableThemeSlides { get; }

    public IReadOnlyList<string> SectionOptions { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProject))]
    [NotifyPropertyChangedFor(nameof(PresentationTitle))]
    [NotifyPropertyChangedFor(nameof(ProjectPreview))]
    [NotifyPropertyChangedFor(nameof(SelectedSlidePreview))]
    public partial PresentationProject? Project { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedSlidePreview))]
    [NotifyPropertyChangedFor(nameof(SelectedSlideMediaLayers))]
    [NotifyPropertyChangedFor(nameof(SelectedSlideSection))]
    [NotifyPropertyChangedFor(nameof(SelectedSlideNotes))]
    [NotifyPropertyChangedFor(nameof(SelectedSlideText))]
    [NotifyPropertyChangedFor(nameof(SelectedSlideHeader))]
    public partial WorkspaceSlideCardItem? SelectedSlideItem { get; set; }

    partial void OnSelectedSlideItemChanged(WorkspaceSlideCardItem? value)
    {
        SyncSlideCardSelection();
        RefreshThemeState();
    }

    public bool HasProject => Project != null;

    public string PresentationTitle => Project?.Manifest.Title ?? "Reflow";

    public PresentationProject? ProjectPreview => Project;

    public PresentationSlide? SelectedSlidePreview => SelectedSlideItem?.Slide;

    public MediaLayersState SelectedSlideMediaLayers => SlideMediaLayerBuilder.Build(SelectedSlideItem?.Slide);

    public string CurrentPath => _currentPath ?? string.Empty;

    public double TextSize => _settings.Settings.Reflow.TextSize;

    public string DensityLabel => _settings.Settings.Reflow.PreviewDensity == "compact" ? "Compact preview density" : "Comfortable preview density";

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            if (SetProperty(ref _isDirty, value))
                OnPropertyChanged(nameof(SaveStateLabel));
        }
    }

    public string SaveStateLabel => IsDirty ? "Unsaved changes" : "Saved";

    public string SelectedSlideHeader => SelectedSlideItem == null ? "No slide selected" : $"Slide {SelectedSlideItem.Ordinal}";

    public string SelectedSlideSection
    {
        get => SelectedSlideItem?.Slide.Section ?? string.Empty;
        set
        {
            if (SelectedSlideItem?.Slide == null)
                return;

            var normalized = string.IsNullOrWhiteSpace(value) ? null : value;
            if (string.Equals(SelectedSlideItem.Slide.Section, normalized, StringComparison.Ordinal))
                return;

            SelectedSlideItem.Slide.Section = normalized;
            SelectedSlideItem.Slide.SectionLabel = normalized == null
                ? null
                : PresentationModelUtilities.FormatSectionLabel(normalized, SelectedSlideItem.Slide.SectionIndex);
            SelectedSlideItem.ApplySlideModel(SelectedSlideItem.Slide);
            MarkDirty($"Updated section for slide {SelectedSlideItem.Ordinal}");
            OnPropertyChanged();
        }
    }

    public string SelectedSlideNotes
    {
        get => SelectedSlideItem?.Slide.Notes ?? string.Empty;
        set
        {
            if (SelectedSlideItem?.Slide == null)
                return;

            var normalized = string.IsNullOrWhiteSpace(value) ? null : value;
            if (string.Equals(SelectedSlideItem.Slide.Notes, normalized, StringComparison.Ordinal))
                return;

            SelectedSlideItem.Slide.Notes = normalized;
            SelectedSlideItem.Slide.NotesRtf = null;
            MarkDirty($"Updated notes for slide {SelectedSlideItem.Ordinal}");
            OnPropertyChanged();
        }
    }

    public string SelectedSlideText
    {
        get
        {
            if (SelectedSlideItem == null)
                return string.Empty;

            var text = SlideCardItem.BuildRawText(SelectedSlideItem.Slide);
            return string.IsNullOrWhiteSpace(text) ? "No text" : text;
        }
    }

    public ThemeTemplate? PresentationTheme => AvailableThemes.FirstOrDefault(theme =>
        string.Equals(theme.Id, Project?.Manifest.ThemeBinding?.ThemeId ?? Project?.Manifest.ThemeId, StringComparison.OrdinalIgnoreCase));

    public ThemeTemplateSlide? SelectedSlideStyle => AvailableThemeSlides.FirstOrDefault(slide =>
        string.Equals(slide.Id, SelectedSlideItem?.Slide.ThemeBinding?.ThemeSlideId, StringComparison.OrdinalIgnoreCase))
        ?? AvailableThemeSlides.FirstOrDefault();

    public async Task InitializeAsync()
    {
        try
        {
            await _workspace.LoadAsync().ConfigureAwait(true);
            await _settings.LoadAsync().ConfigureAwait(true);
            await LoadThemesAsync().ConfigureAwait(true);

            var activeProject = _activePresentation.CurrentProject;
            var activePath = _activePresentation.CurrentPath ?? activeProject?.SourcePath;
            if (activeProject != null && !string.IsNullOrWhiteSpace(activePath))
            {
                LoadProject(PresentationModelUtilities.CloneProject(activeProject), activePath);
                return;
            }

            Project = null;
            Slides.Clear();
            SelectedSlideItem = null;
            StatusMessage = "Open a presentation from Show to review it in Reflow.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Reflow failed to initialize.");
            Project = null;
            Slides.Clear();
            SelectedSlideItem = null;
            IsDirty = false;
            StatusMessage = $"Reflow could not load the presentation: {ex.Message}";
        }
    }

    public void SelectSlideById(string? slideId)
    {
        if (string.IsNullOrWhiteSpace(slideId))
        {
            SelectedSlideItem = null;
            _activePresentation.SetSelectedSlideId(null);
            return;
        }

        SelectedSlideItem = Slides.FirstOrDefault(item => string.Equals(item.Slide.Id, slideId, StringComparison.OrdinalIgnoreCase));
        SyncSlideCardSelection();
        _activePresentation.SetSelectedSlideId(SelectedSlideItem?.Slide.Id);
    }

    public async Task FlushPendingSaveAsync()
    {
        AuthoringAutosaveCoordinator? coordinator = TryGetAutosaveCoordinator();
        if (coordinator == null)
            return;

        await coordinator.FlushAsync().ConfigureAwait(true);
    }

    private async Task<bool> SaveCoreAsync()
    {
        if (Project == null || string.IsNullOrWhiteSpace(_currentPath))
        {
            IsDirty = false;
            return true;
        }

        PresentationCommitResult commitResult = await _presentationCommit
            .CommitAsync(Project, _currentPath, SelectedSlideItem?.Slide.Id)
            .ConfigureAwait(true);
        Project = commitResult.Project;
        _autosaveCoordinator?.Cancel();
        IsDirty = false;
        StatusMessage = $"Saved {Project.Manifest.Title}";
        return true;
    }

    public async Task<bool> ConfirmNavigateAwayAsync()
    {
        await FlushPendingSaveAsync().ConfigureAwait(true);
        if (!IsDirty)
            return true;

        if (App.MainWindow?.Content is not FrameworkElement { XamlRoot: { } } root)
            return true;

        var dialog = new ContentDialog
        {
            Title = "Unsaved changes",
            Content = "Save your Reflow changes before leaving?",
            PrimaryButtonText = "Save",
            SecondaryButtonText = "Discard",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = root.XamlRoot,
        };

        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
            return await SaveCoreAsync().ConfigureAwait(true);
        if (result == ContentDialogResult.Secondary)
            return true;

        return false;
    }

    private void LoadProject(PresentationProject project, string? path)
    {
        _currentPath = string.IsNullOrWhiteSpace(path) ? project.SourcePath : path;
        _autosaveCoordinator?.Cancel();
        Project = project;
        RebuildSlides();
        SelectSlideById(_activePresentation.SelectedSlideId ?? Slides.FirstOrDefault()?.Slide.Id);
        IsDirty = false;
        StatusMessage = $"Reviewing {project.Manifest.Title}";
        OnPropertyChanged(nameof(CurrentPath));
        OnPropertyChanged(nameof(TextSize));
        OnPropertyChanged(nameof(DensityLabel));
        RefreshThemeState();
    }

    public void SelectPresentationTheme(string? themeId)
    {
        if (Project == null || string.IsNullOrWhiteSpace(themeId))
            return;

        ThemeTemplate? theme = AvailableThemes.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, themeId, StringComparison.OrdinalIgnoreCase));
        if (theme == null)
            return;

        _themeApplier.ApplyLinkedThemeToPresentation(Project, theme);
        SyncSlidesFromProject();
        RefreshThemeState();
        RefreshSlideCardThumbnails("theme.presentation");
        MarkDirty($"Using {theme.Name}");
    }

    public void SelectSlideStyle(string? themeSlideId)
    {
        if (Project == null || SelectedSlideItem?.Slide == null || PresentationTheme == null || string.IsNullOrWhiteSpace(themeSlideId))
            return;

        ThemeTemplateSlide? themeSlide = PresentationTheme.Slides.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, themeSlideId, StringComparison.OrdinalIgnoreCase));
        if (themeSlide == null)
            return;

        _themeApplier.ApplyLinkedTheme(Project, SelectedSlideItem.Slide, PresentationTheme, themeSlide);
        SelectedSlideItem.ApplySlideModel(SelectedSlideItem.Slide);
        RefreshThemeState();
        MarkDirty($"Updated slide {SelectedSlideItem.Ordinal} style");
    }

    private async Task LoadThemesAsync()
    {
        AvailableThemes.Clear();
        foreach (ThemeTemplate theme in await _themeLibrary.LoadAsync().ConfigureAwait(true))
            AvailableThemes.Add(theme);
    }

    private void RefreshThemeState()
    {
        AvailableThemeSlides.Clear();
        foreach (ThemeTemplateSlide slide in PresentationTheme?.Slides ?? [])
            AvailableThemeSlides.Add(slide);

        OnPropertyChanged(nameof(PresentationTheme));
        OnPropertyChanged(nameof(SelectedSlideStyle));
    }

    private void RebuildSlides()
    {
        Slides.Clear();
        if (Project == null)
            return;

        for (var index = 0; index < Project.Slides.Count; index++)
        {
            Slides.Add(new WorkspaceSlideCardItem(
                Project.Slides[index],
                index + 1,
                Project,
                SlideCardThumbnailScope.ReflowPane));
        }
    }

    private void SyncSlidesFromProject()
    {
        if (Project == null)
            return;

        for (var index = 0; index < Project.Slides.Count && index < Slides.Count; index++)
            Slides[index].ApplySlideModel(Project.Slides[index]);
    }

    private void SyncSlideCardSelection()
    {
        foreach (WorkspaceSlideCardItem card in Slides)
        {
            card.IsSelected = SelectedSlideItem != null && ReferenceEquals(card, SelectedSlideItem);
        }
    }

    public async Task WarmSlideCardsAsync(CancellationToken cancellationToken = default) =>
        await SlideCardPageLifecycle.WarmAfterLoadedAsync(Slides, cancellationToken).ConfigureAwait(true);

    public void RefreshSlideCardThumbnails(string moment) =>
        App.Services?.GetService<ISlideCardThumbnailService>()?.RefreshItems(Slides, moment);

    private void MarkDirty(string message)
    {
        IsDirty = true;
        StatusMessage = message;
        TryGetAutosaveCoordinator()?.Schedule();
    }

    private AuthoringAutosaveCoordinator? TryGetAutosaveCoordinator()
    {
        var dispatcher = App.MainWindow?.DispatcherQueue;
        if (dispatcher == null)
            return null;

        _autosaveCoordinator ??= new AuthoringAutosaveCoordinator(
            _settings,
            () => IsDirty,
            () => SaveCoreAsync(),
            dispatcher,
            _logger);

        return _autosaveCoordinator;
    }
}
