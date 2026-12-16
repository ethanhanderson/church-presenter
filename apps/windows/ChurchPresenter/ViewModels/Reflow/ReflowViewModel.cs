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

/// <summary>
/// Reflow workspace: a projection over the same presentation document (REQ-EDT-016, AUTH-036).
/// Density settings persist in <c>Configurations/Reflow.json</c>, not through autosave. Shares one document state with
/// the Editor: the other workspace reloads only after this one flushes (I80).
/// The page shows per-slide editable text blocks beside the thumbnail grid. Text edits write the slide's primary text and use
/// the debounced autosave; Ctrl+Enter and Backspace at the start of a block call <c>IReflowEditService</c> and persist at once (I71).
/// </summary>
public partial class ReflowViewModel : ObservableObject
{
    private readonly IPresentationCommitService _presentationCommit;
    private readonly IThemeLibraryService _themeLibrary;
    private readonly IThemeApplicationService _themeApplier;
    private readonly IWorkspaceService _workspace;
    private readonly IActivePresentationService _activePresentation;
    private readonly ISettingsService _settings;
    private readonly IReflowEditService _reflowEdit;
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
        IReflowEditService reflowEdit,
        ILogger<ReflowViewModel> logger)
    {
        _presentationCommit = presentationCommit ?? throw new ArgumentNullException(nameof(presentationCommit));
        _themeLibrary = themeLibrary ?? throw new ArgumentNullException(nameof(themeLibrary));
        _themeApplier = themeApplier ?? throw new ArgumentNullException(nameof(themeApplier));
        _workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
        _activePresentation = activePresentation ?? throw new ArgumentNullException(nameof(activePresentation));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _reflowEdit = reflowEdit ?? throw new ArgumentNullException(nameof(reflowEdit));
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

    public double TextSize
    {
        get => _settings.Settings.Reflow.TextSize;
        set
        {
            var size = (int)Math.Round(Math.Clamp(value, 11, 18));
            if (size == _settings.Settings.Reflow.TextSize)
                return;

            _settings.Settings.Reflow.TextSize = size;
            OnPropertyChanged();
            OnPropertyChanged(nameof(BlockFontSize));
            foreach (ReflowTextItem item in _textItems)
                item.FontSize = BlockFontSize;
            ScheduleSettingsSave();
        }
    }

    /// <summary>Editor font size: the Reflow text-size setting scaled up so blocks read like slide text.</summary>
    public double BlockFontSize => TextSize * 1.5;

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

            if (ApplySection(SelectedSlideItem, value))
            {
                SyncTextSection(SelectedSlideItem.Slide.Id);
                OnPropertyChanged();
            }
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
            RebuildTextItems();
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

    /// <summary>
    /// Brings a kept Reflow page back (I178).
    /// Ensures: reloads only when the active presentation is another one or its content changed while the page was away; an
    /// unchanged presentation keeps its slide and text lists.
    /// </summary>
    public Task ResumeAsync()
    {
        PresentationProject? active = _activePresentation.CurrentProject;
        string? activePath = _activePresentation.CurrentPath ?? active?.SourcePath;
        bool unchanged = Project is not null
            && !IsDirty
            && string.Equals(activePath, _currentPath, StringComparison.OrdinalIgnoreCase)
            && PresentationModelUtilities.HasSameContent(active, Project);
        return unchanged ? Task.CompletedTask : InitializeAsync();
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
        SyncSlidesFromProject();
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
        RebuildTextItems();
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

    private readonly List<ReflowTextItem> _textItems = [];
    private IReadOnlyList<ReflowTextGroup> _textGroups = [];
    private CancellationTokenSource? _settingsSaveDelay;

    /// <summary>Text blocks grouped by consecutive section label. Raises <see cref="TextGroupsChanged"/> when rebuilt.</summary>
    public IReadOnlyList<ReflowTextGroup> TextGroups => _textGroups;

    /// <summary>False when no slide has a section, so the editor shows a flat list without group headers.</summary>
    public bool HasSectionGroups => Project?.Slides.Any(slide => !string.IsNullOrWhiteSpace(slide.SectionLabel ?? slide.Section)) == true;

    public event EventHandler? TextGroupsChanged;

    public event EventHandler<ReflowFocusRequest>? FocusRequested;

    [ObservableProperty]
    public partial string WarningMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsWarningOpen { get; set; }

    public ReflowTextItem? FindTextItem(string? slideId) =>
        _textItems.FirstOrDefault(item => string.Equals(item.SlideId, slideId, StringComparison.OrdinalIgnoreCase));

    private void RebuildTextItems()
    {
        _textItems.Clear();
        for (var index = 0; Project != null && index < Project.Slides.Count; index++)
        {
            PresentationSlide slide = Project.Slides[index];
            var item = new ReflowTextItem(slide.Id, index + 1, ReflowSlideText.Read(slide), slide.Section, SectionOptions, BlockFontSize);
            item.Attach(ApplyTextEdit, ApplySectionEdit);
            _textItems.Add(item);
        }

        RegroupTextItems();
    }

    private void RegroupTextItems()
    {
        var groups = new List<ReflowTextGroup>();
        string? lastKey = null;
        foreach (ReflowTextItem item in _textItems)
        {
            PresentationSlide? slide = FindSlide(item.SlideId);
            var key = slide?.SectionLabel ?? slide?.Section ?? "No section";
            if (groups.Count == 0 || !string.Equals(key, lastKey, StringComparison.Ordinal))
                groups.Add(new ReflowTextGroup(key));

            groups[^1].Add(item);
            lastKey = key;
        }

        _textGroups = groups;
        OnPropertyChanged(nameof(TextGroups));
        TextGroupsChanged?.Invoke(this, EventArgs.Empty);
    }

    private PresentationSlide? FindSlide(string slideId) =>
        Project?.Slides.FirstOrDefault(slide => string.Equals(slide.Id, slideId, StringComparison.OrdinalIgnoreCase));

    private WorkspaceSlideCardItem? FindCard(string slideId) =>
        Slides.FirstOrDefault(card => string.Equals(card.Slide.Id, slideId, StringComparison.OrdinalIgnoreCase));

    private void ApplyTextEdit(ReflowTextItem item)
    {
        PresentationSlide? slide = FindSlide(item.SlideId);
        if (slide == null || !WriteTextToProject(item))
            return;

        FindCard(item.SlideId)?.ApplySlideModel(slide);
        OnPropertyChanged(nameof(SelectedSlideText));
        MarkDirty($"Edited text of slide {item.Ordinal}");
    }

    /// <summary>Writes the block text into the slide. Returns false when the slide already holds that text.</summary>
    private bool WriteTextToProject(ReflowTextItem item)
    {
        PresentationSlide? slide = FindSlide(item.SlideId);
        var text = ReflowSlideText.Normalize(item.Text);
        if (slide == null || string.Equals(ReflowSlideText.Read(slide), text, StringComparison.Ordinal))
            return false;

        ReflowSlideText.Write(slide, text);
        return true;
    }

    private void ApplySectionEdit(ReflowTextItem item)
    {
        WorkspaceSlideCardItem? card = FindCard(item.SlideId);
        if (card != null && ApplySection(card, item.Section))
        {
            RegroupTextItems();
            OnPropertyChanged(nameof(SelectedSlideSection));
        }
    }

    private bool ApplySection(WorkspaceSlideCardItem card, string? value)
    {
        var normalized = string.IsNullOrWhiteSpace(value) ? null : value;
        if (string.Equals(card.Slide.Section, normalized, StringComparison.Ordinal))
            return false;

        card.Slide.Section = normalized;
        card.Slide.SectionLabel = normalized == null
            ? null
            : PresentationModelUtilities.FormatSectionLabel(normalized, card.Slide.SectionIndex);
        card.ApplySlideModel(card.Slide);
        MarkDirty($"Updated section for slide {card.Ordinal}");
        return true;
    }

    private void SyncTextSection(string slideId)
    {
        ReflowTextItem? item = FindTextItem(slideId);
        PresentationSlide? slide = FindSlide(slideId);
        if (item != null && slide != null && !string.Equals(item.Section, slide.Section ?? string.Empty, StringComparison.Ordinal))
            item.Section = slide.Section ?? string.Empty;

        RegroupTextItems();
    }

    /// <summary>Splits a slide at the caret (Ctrl+Enter). Structural, so it persists at once (I71).</summary>
    public async Task InsertSlideBreakAsync(string slideId, int caretIndex)
    {
        ReflowTextItem? item = FindTextItem(slideId);
        if (Project == null || item == null)
            return;

        try
        {
            WriteTextToProject(item);
            var text = ReflowSlideText.Normalize(item.Text);
            ReflowEditResult result = _reflowEdit.InsertSlideBreak(Project, slideId, Math.Clamp(caretIndex, 0, text.Length));
            var index = result.Project.Slides.FindIndex(slide => string.Equals(slide.Id, slideId, StringComparison.OrdinalIgnoreCase));
            await ApplyStructuralEditAsync(result, result.Project.Slides[index + 1].Id, 0, $"Split slide {item.Ordinal}").ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            ReportEditFailure(ex);
        }
    }

    /// <summary>Merges a slide into the previous one (Backspace at the start of a block). Structural (I71).</summary>
    public async Task CombineWithPreviousAsync(string slideId)
    {
        ReflowTextItem? item = FindTextItem(slideId);
        if (Project == null || item == null || item.IsFirst)
            return;

        try
        {
            WriteTextToProject(item);
            ReflowTextItem previous = _textItems[item.Ordinal - 2];
            var caret = ReflowSlideText.Normalize(previous.Text).Length;
            ReflowEditResult result = _reflowEdit.CombineWithPrevious(Project, slideId);
            result = result with { Warnings = result.Warnings.Select(warning => DescribeWarning(warning, slideId, item.Ordinal, previous.Ordinal)).ToList() };
            await ApplyStructuralEditAsync(result, previous.SlideId, caret, $"Combined slide {item.Ordinal} into slide {previous.Ordinal}").ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            ReportEditFailure(ex);
        }
    }

    private async Task ApplyStructuralEditAsync(ReflowEditResult result, string focusSlideId, int caret, string message)
    {
        Project = result.Project;
        IsDirty = true;
        await SaveCoreAsync().ConfigureAwait(true);
        RebuildSlides();
        RebuildTextItems();
        SelectSlideById(focusSlideId);
        WarningMessage = string.Join(Environment.NewLine, result.Warnings);
        IsWarningOpen = result.Warnings.Count > 0;
        StatusMessage = message;
        FocusRequested?.Invoke(this, new ReflowFocusRequest(focusSlideId, caret));
        RefreshSlideCardThumbnails("reflow.structural");
    }

    /// <summary>Shows slide numbers instead of the slide ids that the edit service puts in its warnings.</summary>
    private static string DescribeWarning(string warning, string removedId, int removedOrdinal, int previousOrdinal) =>
        warning.Replace($"slide '{removedId}'", $"slide {removedOrdinal}").Replace("The previous slide", $"Slide {previousOrdinal}");

    private void ReportEditFailure(Exception ex)
    {
        _logger.LogWarning(ex, "Reflow edit was rejected.");
        StatusMessage = $"Reflow could not apply the edit: {ex.Message}";
    }

    private void ScheduleSettingsSave()
    {
        _settingsSaveDelay?.Cancel();
        var source = new CancellationTokenSource();
        _settingsSaveDelay = source;
        _ = SaveSettingsAfterDelayAsync(source.Token);
    }

    private async Task SaveSettingsAfterDelayAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(400, token).ConfigureAwait(true);
            await _settings.SaveAsync().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // A newer slider value replaced this save.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Reflow text size could not be saved.");
        }
    }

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
