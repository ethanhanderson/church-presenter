using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text.Json;


using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Windows.Storage.Pickers;

using ChurchPresenter.Features.Editor.Shells;
using ChurchPresenter.Features.Show.Transitions;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Editor;
using ChurchPresenter.Services.Editor;
using ChurchPresenter.Services.Authoring;
using ChurchPresenter.Services.Content;
using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.Show.Browse;
using ChurchPresenter.Services.Show.Deck;
using ChurchPresenter.Services.SlideCard;

namespace ChurchPresenter.ViewModels;

public partial class EditorWorkspaceViewModel : ObservableObject
{
    private static readonly JsonSerializerOptions JsonOptions = PresentationJsonSerialization.CreateOptions();

    private readonly IPresentationProjectService _projects;
    private readonly ISlideItemActionService _slideActions;
    private readonly IThemeLibraryService _themeLibrary;
    private readonly IThemeApplicationService _themeApplier;
    private readonly IThemeResolutionService _themeResolution;
    private readonly IWorkspaceService _workspace;
    private readonly IActivePresentationService _activePresentation;
    private readonly ISettingsService _settings;
    private readonly IEditorSessionService _editorSession;
    private readonly IEditorMutationService _editorMutation;
    private readonly IEditorCanvasGeometryService _canvasGeometry;
    private readonly IEditorCanvasViewportService _viewportService;
    private readonly IEditorCanvasSnapService _snapService;
    private readonly IEditorCanvasGuideStore _guideStore;
    private readonly ISlideTextStyleClipboardService _textStyleClipboard;
    private readonly ILogger<EditorWorkspaceViewModel> _logger;

    private readonly IContentChangeBus _contentChanges;
    private string? _currentPath;
    private PresentationProject? _project;
    private PresentationSlide? _selectedSlide;
    private SlideLayer? _selectedLayer;
    private bool _suppressSessionSelectionReset;
    private bool _warmingLayerPropertySections;
    private bool _layerPropertySectionsWarmed;
    private string _statusMessage = "";
    private bool _isDirty;
    private AuthoringAutosaveCoordinator? _autosaveCoordinator;

    private string _layerSearchFilter = string.Empty;
    private double _zoomPercent = 100;
    private bool _isSlideTransitionRowSelected;
    private bool _isSlideBackgroundRowSelected;

    public EditorWorkspaceViewModel(
        IPresentationProjectService projects,
        ISlideItemActionService slideActions,
        IThemeLibraryService themeLibrary,
        IThemeApplicationService themeApplier,
        IThemeResolutionService themeResolution,
        IWorkspaceService workspace,
        IActivePresentationService activePresentation,
        ISettingsService settings,
        IEditorSessionService editorSession,
        IEditorMutationService editorMutation,
        IEditorCanvasGeometryService canvasGeometry,
        IEditorCanvasViewportService viewportService,
        IEditorCanvasSnapService snapService,
        IEditorCanvasGuideStore guideStore,
        ISlideTextStyleClipboardService textStyleClipboard,
        IContentChangeBus contentChanges,
        ILogger<EditorWorkspaceViewModel> logger)
    {
        _projects = projects ?? throw new ArgumentNullException(nameof(projects));
        _slideActions = slideActions ?? throw new ArgumentNullException(nameof(slideActions));
        _themeLibrary = themeLibrary ?? throw new ArgumentNullException(nameof(themeLibrary));
        _themeApplier = themeApplier ?? throw new ArgumentNullException(nameof(themeApplier));
        _themeResolution = themeResolution ?? throw new ArgumentNullException(nameof(themeResolution));
        _workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
        _activePresentation = activePresentation ?? throw new ArgumentNullException(nameof(activePresentation));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _editorSession = editorSession ?? throw new ArgumentNullException(nameof(editorSession));
        _editorMutation = editorMutation ?? throw new ArgumentNullException(nameof(editorMutation));
        _canvasGeometry = canvasGeometry ?? throw new ArgumentNullException(nameof(canvasGeometry));
        _viewportService = viewportService ?? throw new ArgumentNullException(nameof(viewportService));
        _snapService = snapService ?? throw new ArgumentNullException(nameof(snapService));
        _guideStore = guideStore ?? throw new ArgumentNullException(nameof(guideStore));
        _textStyleClipboard = textStyleClipboard ?? throw new ArgumentNullException(nameof(textStyleClipboard));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _contentChanges = contentChanges;
        contentChanges.Changed += ContentChanges_Changed;

        Slides = new ObservableCollection<WorkspaceSlideCardItem>();
        Layers = new ObservableCollection<SlideLayer>();
        AvailableThemes = new ObservableCollection<ThemeTemplate>();
        AvailableThemeSlides = new ObservableCollection<ThemeTemplateSlide>();
        SectionOptions = PresentationModelUtilities.SongSections.ToList();
        SlideSectionChoices = PresentationModelUtilities.SongSections
            .Select(value => new SlideSectionChoice(value, PresentationModelUtilities.FormatSectionLabel(value)))
            .ToList();
        ShapeTypeOptions =
        (string[])[
            "rectangle",
            "roundedRectangle",
            "ellipse",
            "isoscelesTriangle",
            "rightTriangle",
            "rhombus",
            "star",
            "polygon",
            "rightArrow",
            "doubleArrow",
            "line",
            "custom",
        ];

        _editorSession.SelectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasLayerSelection));
            OnPropertyChanged(nameof(ShowLayerPropertySections));
            OnPropertyChanged(nameof(ShowGlobalPropertySectionsOnly));
            OnPropertyChanged(nameof(HasMultipleLayerSelection));
            NotifyAlignmentCommandsCanExecuteChanged();
            RefreshAdornerLayout();
        };

        NavigatorModel = new EditorSlideNavigatorViewModel(this);
        LayersModel = new EditorLayersViewModel(this);
        PropertiesModel = new EditorPropertiesViewModel(this);
        LoadCanvasSettings();
    }

    public EditorSlideNavigatorViewModel NavigatorModel { get; }

    public EditorLayersViewModel LayersModel { get; }

    public EditorPropertiesViewModel PropertiesModel { get; }

    public bool HasLayerSelection => SelectedLayer != null;

    public bool ShowLayerPropertySections => HasLayerSelection || _warmingLayerPropertySections;

    public bool ShowGlobalPropertySectionsOnly => !HasLayerSelection;

    public string LayerSearchFilter
    {
        get => _layerSearchFilter;
        set
        {
            if (SetProperty(ref _layerSearchFilter, value))
            {
                OnPropertyChanged(nameof(FilteredLayers));
                OnPropertyChanged(nameof(FilteredLayerTreeItems));
                OnPropertyChanged(nameof(CanReorderLayers));
            }
        }
    }

    public double ZoomPercent
    {
        get => _zoomPercent;
        set
        {
            if (SetProperty(ref _zoomPercent, Math.Clamp(value, 10, 400)))
                NotifyZoomPickerChanged();
        }
    }

    public string ZoomPercentLabel => $"{ZoomPercent:F1}%";

    public bool FollowFitZoom => _followFitZoom;

    public string ZoomPickerLabel => _followFitZoom ? "Fit" : $"{ZoomPercent:F0}%";

    public IEnumerable<SlideLayer> FilteredLayers =>
        string.IsNullOrWhiteSpace(LayerSearchFilter)
            ? Layers
            : Layers.Where(layer => layer.Name.Contains(LayerSearchFilter, StringComparison.OrdinalIgnoreCase));

    public ObservableCollection<WorkspaceSlideCardItem> Slides { get; }

    public ObservableCollection<SlideLayer> Layers { get; }

    public ObservableCollection<ThemeTemplate> AvailableThemes { get; }

    public ObservableCollection<ThemeTemplateSlide> AvailableThemeSlides { get; }

    public IReadOnlyList<string> SectionOptions { get; }

    /// <summary>Ensures: the section choices; they start with the plugin empty choice when <c>Labels.SectionEmptyChoice</c> is set. Rebuilt once by <c>AttachShell</c>.</summary>
    public IReadOnlyList<SlideSectionChoice> SlideSectionChoices { get; private set; }

    public IReadOnlyList<string> ShapeTypeOptions { get; }

    public IReadOnlyList<string> AspectRatioChoices { get; } = new[] { "16:9", "4:3", "16:10" };

    public PresentationProject? Project
    {
        get => _project;
        private set
        {
            if (SetProperty(ref _project, value))
            {
                OnPropertyChanged(nameof(HasProject));
                OnPropertyChanged(nameof(PresentationTitle));
                OnPropertyChanged(nameof(PresentationAspectRatio));
                OnPropertyChanged(nameof(PresentationSizeCaption));
                OnPropertyChanged(nameof(PresentationDefaultTransitionCaption));
                OnPropertyChanged(nameof(ProjectPreview));
                OnPropertyChanged(nameof(PresentationFontFamilies));
            }
        }
    }

    public PresentationSlide? SelectedSlide
    {
        get => _selectedSlide;
        private set
        {
            string? previousSlideId = _selectedSlide?.Id;
            if (SetProperty(ref _selectedSlide, value))
            {
                RefreshLayersCollection();
                OnPropertyChanged(nameof(HasSelectedSlide));
                OnPropertyChanged(nameof(SelectedSlideTitle));
                if (!string.Equals(previousSlideId, value?.Id, StringComparison.OrdinalIgnoreCase))
                {
                    IsSlideTransitionRowSelected = false;
                    IsSlideBackgroundRowSelected = false;
                }

                OnPropertyChanged(nameof(SelectedSlideTransitionLabel));
                OnPropertyChanged(nameof(SelectedSlideTransitionType));
                OnPropertyChanged(nameof(SelectedSlideTransitionPickerKey));
                OnPropertyChanged(nameof(HasSelectedSlideTransition));
                OnPropertyChanged(nameof(CanAddSlideTransition));
                OnPropertyChanged(nameof(SelectedSlideSection));
                OnPropertyChanged(nameof(SelectedSlideSectionLabel));
                OnPropertyChanged(nameof(SelectedSlideNotes));
                OnPropertyChanged(nameof(SelectedSlideNotesRtf));
                OnPropertyChanged(nameof(SelectedSlidePreview));
                OnPropertyChanged(nameof(SelectedSlideMediaLayers));
                NotifySlideBackgroundProperties();
                RefreshThemeState();
                RefreshBuildStepCollections();
                RefreshAdornerLayout();
                NotifyAlignmentCommandsCanExecuteChanged();
            }
        }
    }

    public SlideLayer? SelectedLayer
    {
        get => _selectedLayer;
        private set
        {
            if (SetProperty(ref _selectedLayer, value))
            {
                if (!_suppressSessionSelectionReset)
                {
                    _editorSession.SetSelectedLayerIds(value == null ? Array.Empty<string>() : [value.Id]);
                    OnPropertyChanged(nameof(CanvasInteractionLayerIds));
                }

                RefreshAdornerLayout();
                NotifyLayerState();
                OnPropertyChanged(nameof(HasLayerSelection));
                OnPropertyChanged(nameof(ShowLayerPropertySections));
                OnPropertyChanged(nameof(ShowGlobalPropertySectionsOnly));
                RefreshBuildStepCollections();
            }
        }
    }

    public bool HasProject => Project != null;

    public PresentationProject? ProjectPreview => Project;

    public bool HasSelectedSlide => SelectedSlide != null;

    public PresentationSlide? SelectedSlidePreview => SelectedSlide;

    public MediaLayersState SelectedSlideMediaLayers => SlideMediaLayerBuilder.Build(SelectedSlide);

    public bool HasSelectedSlideTransition =>
        !string.IsNullOrWhiteSpace(SelectedSlide?.Animations?.Transition?.Type);

    public bool CanAddSlideTransition => HasSelectedSlide && !HasSelectedSlideTransition;

    public bool IsSlideTransitionRowSelected
    {
        get => _isSlideTransitionRowSelected;
        private set => SetProperty(ref _isSlideTransitionRowSelected, value);
    }

    public bool IsSlideBackgroundRowSelected
    {
        get => _isSlideBackgroundRowSelected;
        private set => SetProperty(ref _isSlideBackgroundRowSelected, value);
    }

    public string SelectedSlideTransitionType =>
        SelectedSlide?.Animations?.Transition?.Type ?? string.Empty;

    public string SelectedSlideTransitionPickerKey
    {
        get
        {
            SlideTransition? transition = SelectedSlide?.Animations?.Transition;
            if (transition == null || string.IsNullOrWhiteSpace(transition.Type))
                return string.Empty;

            SavedTransitionPreset? preset = FindMatchingSavedTransitionPreset(transition);
            return preset == null ? transition.Type : "preset:" + preset.Id;
        }
    }

    public IReadOnlyList<SavedTransitionPreset> SavedSlideTransitionPresets =>
        _settings.Settings.Show.SavedTransitions ?? [];

    public string SelectedSlideTransitionLabel
    {
        get
        {
            var transition = SelectedSlide?.Animations?.Transition;
            if (transition == null || string.IsNullOrWhiteSpace(transition.Type))
                return "Uses presentation/global fallback";

            SavedTransitionPreset? preset = FindMatchingSavedTransitionPreset(transition);
            if (!string.IsNullOrWhiteSpace(preset?.Name))
                return preset.Name;

            var name = TransitionCatalog.Find(transition.Type)?.Name;
            if (!string.IsNullOrWhiteSpace(name))
                return name;

            var label = MediaCueTransitionFormatter.FormatLabel(transition);
            return string.IsNullOrWhiteSpace(label) ? "Custom transition" : label;
        }
    }

    public bool HasSelectedLayer => SelectedLayer != null;

    /// <summary>
    /// Layer ids the editor canvas must compile before interactive overlay preview (REQ-SEL-066).
    /// </summary>
    public IReadOnlyList<string> CanvasInteractionLayerIds =>
        _editorSession.SelectedLayerIds.Count > 0
            ? _editorSession.SelectedLayerIds
            : SelectedLayer == null ? [] : (string[])[SelectedLayer.Id];

    public bool HasSelectedTextLayer => SelectedLayer is TextLayer;

    public bool HasSelectedShapeLayer => SelectedLayer is ShapeLayer;

    public string PresentationTitle
    {
        get => Project?.Manifest.Title ?? string.Empty;
        set
        {
            if (Project == null || string.Equals(Project.Manifest.Title, value, StringComparison.Ordinal))
                return;

            Project.Manifest.Title = value;
            MarkDirty($"Updated title to {value}");
            OnPropertyChanged();
        }
    }

    public string PresentationAspectRatio
    {
        get => Project?.Manifest.AspectRatio ?? "16:9";
        set
        {
            if (Project == null)
                return;

            string normalized = NormalizeAspectRatio(value);
            if (string.Equals(Project.Manifest.AspectRatio, normalized, StringComparison.OrdinalIgnoreCase))
                return;

            Project.Manifest.AspectRatio = normalized;
            Project.Manifest.SlideSize = PresentationModelUtilities.GetBaseSlideSize(normalized);
            foreach (PresentationSlide slide in Project.Slides)
                PresentationModelUtilities.NormalizeSlide(slide, Project.Manifest.SlideSize);

            PresentationModelUtilities.ReconcileArrangement(Project);
            RefreshSlidesCollection();
            OnPropertyChanged(nameof(ProjectPreview));
            OnPropertyChanged(nameof(SelectedSlidePreview));
            MarkDirty($"Updated aspect ratio to {normalized}");
        }
    }

    public string SelectedSlideTitle => SelectedSlide?.SectionLabel ?? SelectedSlide?.Type ?? "Slide";

    public string SelectedSlideSection
    {
        get => SelectedSlide?.Section ?? string.Empty;
        set => CommitSlideMutation(slide =>
        {
            slide.Section = string.IsNullOrWhiteSpace(value) ? null : value;
            if (SupportsSectionSetsSlideLabel && !string.IsNullOrWhiteSpace(slide.Section))
                slide.SectionLabel = PresentationModelUtilities.FormatSectionLabel(slide.Section, slide.SectionIndex);
        });
    }

    public string SelectedSlideSectionLabel
    {
        get => SelectedSlide?.SectionLabel ?? string.Empty;
        set => CommitSlideMutation(slide => slide.SectionLabel = value);
    }

    public string SelectedSlideNotes
    {
        get => SelectedSlide?.Notes ?? string.Empty;
        set
        {
            string? notes = string.IsNullOrWhiteSpace(value) ? null : value;
            if (SelectedSlide == null
                || (string.Equals(SelectedSlide.Notes, notes, StringComparison.Ordinal) && SelectedSlide.NotesRtf == null))
                return;

            CommitSlideMutation(slide =>
            {
                slide.Notes = notes;
                slide.NotesRtf = null;
            });
        }
    }

    public string? SelectedSlideNotesRtf => SelectedSlide?.NotesRtf;

    public void CommitSlideNotes(string? plain, string? rtf)
    {
        if (SelectedSlide == null)
            return;

        string? notes = NormalizeSlideNotes(plain);
        string? formatted = notes == null || string.IsNullOrWhiteSpace(rtf) ? null : rtf.TrimEnd('\0');
        if (string.Equals(SelectedSlide.Notes, notes, StringComparison.Ordinal)
            && string.Equals(SelectedSlide.NotesRtf, formatted, StringComparison.Ordinal))
            return;

        CommitSlideMutation(slide =>
        {
            slide.Notes = notes;
            slide.NotesRtf = formatted;
        });
    }

    private static string? NormalizeSlideNotes(string? plain)
    {
        if (string.IsNullOrEmpty(plain))
            return null;

        string normalized = plain.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        if (normalized.EndsWith('\n'))
            normalized = normalized[..^1];

        return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }

    public ThemeTemplate? SelectedThemeForSlide
    {
        get
        {
            if (SelectedSlide?.ThemeBinding is { } binding)
            {
                if (string.IsNullOrWhiteSpace(binding.ThemeId))
                    return null;

                return AvailableThemes.FirstOrDefault(theme =>
                    string.Equals(theme.Id, binding.ThemeId, StringComparison.OrdinalIgnoreCase));
            }

            var themeId = Project?.Manifest.ThemeBinding?.ThemeId ?? Project?.Manifest.ThemeId;
            return AvailableThemes.FirstOrDefault(theme =>
                string.Equals(theme.Id, themeId, StringComparison.OrdinalIgnoreCase));
        }
    }

    public ThemeTemplateSlide? SelectedThemeSlideForSlide => AvailableThemeSlides.FirstOrDefault(slide =>
        string.Equals(slide.Id, SelectedSlide?.ThemeBinding?.ThemeSlideId, StringComparison.OrdinalIgnoreCase))
        ?? AvailableThemeSlides.FirstOrDefault();

    public bool SelectedSlideUpdatesWithTheme
    {
        get => !string.Equals(SelectedSlide?.ThemeBinding?.Mode, ThemeBindingModes.Detached, StringComparison.OrdinalIgnoreCase)
               && !string.Equals(SelectedSlide?.ThemeBinding?.Mode, ThemeBindingModes.Materialized, StringComparison.OrdinalIgnoreCase);
        set
        {
            if (SelectedSlide == null)
                return;

            if (value)
            {
                CommitSlideMutation(slide =>
                {
                    slide.ThemeBinding ??= new PresentationThemeBinding();
                    slide.ThemeBinding.Mode = ThemeBindingModes.Linked;
                });
            }
            else if (SelectedThemeForSlide != null && SelectedThemeSlideForSlide != null && Project != null)
            {
                DetachSelectedSlideTheme();
            }
        }
    }

    public string ThemeUpdateMessage
    {
        get
        {
            var state = _themeResolution.GetSourceUpdateState(SelectedSlide?.ThemeBinding ?? Project?.Manifest.ThemeBinding, SelectedThemeForSlide);
            return state.Message;
        }
    }

    public bool CanDetachSelectedSlideTheme =>
        HasSelectedSlide
        && SelectedSlideUpdatesWithTheme
        && SelectedThemeForSlide != null
        && SelectedThemeSlideForSlide != null;

    public bool HasAddedSlideTheme =>
        HasSelectedSlide
        && (SelectedSlide?.ThemeBinding != null || SelectedThemeForSlide != null);

    public bool CanAddSlideTheme => HasSelectedSlide && !HasAddedSlideTheme;

    public bool CanRemoveSelectedSlideTheme => HasAddedSlideTheme;

    public bool HasThemeUpdate =>
        _themeResolution.GetSourceUpdateState(SelectedSlide?.ThemeBinding ?? Project?.Manifest.ThemeBinding, SelectedThemeForSlide).CanUpdate;

    public bool SelectedSlideEnabled
    {
        get => SelectedSlide == null || !SelectedSlide.Disabled;
        set => CommitSlideMutation(slide => slide.Disabled = !value);
    }

    public string SelectedLayerName
    {
        get => SelectedLayer?.Name ?? string.Empty;
        set => CommitLayerMutation(layer => layer.Name = value);
    }

    public double SelectedLayerX
    {
        get => SelectedLayer?.Transform.X ?? 0;
        set
        {
            value = EditorNumericPrecision.RoundPresentationPixel(value);
            if (_interactiveGeometryPreview)
            {
                PreviewSelectedLayerTransform(transform => transform.X = value);
                return;
            }

            CommitLayerMutation(layer => layer.Transform.X = value);
        }
    }

    public double SelectedLayerY
    {
        get => SelectedLayer?.Transform.Y ?? 0;
        set
        {
            value = EditorNumericPrecision.RoundPresentationPixel(value);
            if (_interactiveGeometryPreview)
            {
                PreviewSelectedLayerTransform(transform => transform.Y = value);
                return;
            }

            CommitLayerMutation(layer => layer.Transform.Y = value);
        }
    }

    public double SelectedLayerWidth
    {
        get => TryGetCanvasTextBox(SelectedLayer?.Id ?? string.Empty, out _, out _, out double width, out _)
            ? width
            : SelectedLayer?.Transform.Width ?? 0;
        set
        {
            value = Math.Max(1, EditorNumericPrecision.RoundPresentationPixel(value));
            if (_interactiveGeometryPreview)
            {
                PreviewSelectedLayerWidth(value);
                return;
            }

            if (TryPreviewTextBoxEdge(width: true, value))
                return;

            string content = ReadSelectedTextContent();
            CommitLayerMutation(layer =>
            {
                layer.Transform.Width = value;
                if (layer is not TextLayer text)
                    return;

                TextBoxSizing sizing = TextBoxSizingPolicy.Parse(text.TextBoxSizing);
                if (sizing == TextBoxSizing.AutoWidth)
                {
                    sizing = TextBoxSizing.AutoHeight;
                    text.TextBoxSizing = TextBoxSizingPolicy.ToDocument(sizing);
                }

                if (sizing == TextBoxSizing.AutoHeight)
                    ApplyFittedTextBox(text, content, sizing);
            });
            OnPropertyChanged(nameof(SelectedTextBoxSizing));
        }
    }

    public double SelectedLayerHeight
    {
        get => TryGetCanvasTextBox(SelectedLayer?.Id ?? string.Empty, out _, out _, out _, out double height)
            ? height
            : SelectedLayer?.Transform.Height ?? 0;
        set
        {
            value = Math.Max(1, EditorNumericPrecision.RoundPresentationPixel(value));
            if (_interactiveGeometryPreview)
            {
                PreviewSelectedLayerHeight(value);
                return;
            }

            if (TryPreviewTextBoxEdge(width: false, value))
                return;

            CommitLayerMutation(layer =>
            {
                if (layer is TextLayer text
                    && TextBoxSizingPolicy.Parse(text.TextBoxSizing) is TextBoxSizing.AutoHeight or TextBoxSizing.AutoWidth)
                {
                    text.TextBoxSizing = TextBoxSizingPolicy.FixedDocument;
                }

                layer.Transform.Height = value;
            });
            OnPropertyChanged(nameof(SelectedTextBoxSizing));
        }
    }

    public IReadOnlyList<string> TextBoxSizingOptions => TextBoxSizingPolicy.Labels;

    public string SelectedTextBoxSizing
    {
        get => TextBoxSizingPolicy.Label(SelectedLayer is TextLayer text
            ? ResolveTextBoxSizing(text)
            : TextBoxSizing.AutoHeight);
        set
        {
            if (!TextBoxSizingPolicy.TryParseLabel(value, out TextBoxSizing sizing))
                return;

            if (SelectedLayer is TextLayer text && ResolveTextBoxSizing(text) == sizing)
                return;

            CommitTextBoxSizing(sizing);
        }
    }

    public double SelectedLayerRotation
    {
        get => SelectedLayer?.Transform.Rotation ?? 0;
        set
        {
            value = EditorNumericPrecision.RoundInspectorDecimal(value);
            if (_interactiveGeometryPreview)
            {
                PreviewSelectedLayerTransform(transform => transform.Rotation = value);
                return;
            }

            CommitLayerMutation(layer => layer.Transform.Rotation = value);
        }
    }

    public double SelectedLayerOpacity
    {
        get => SelectedLayer?.Transform.Opacity ?? 1;
        set
        {
            value = EditorNumericPrecision.RoundOpacityUnit(value);
            if (_interactiveGeometryPreview)
            {
                PreviewSelectedLayerOpacity(value);
                return;
            }

            CommitLayerMutation(layer => layer.Transform.Opacity = value);
        }
    }

    public string SelectedTextContent
    {
        get
        {
            if (SelectedSlide != null && SelectedLayer is TextLayer textLayer)
                return PresentationModelUtilities.ResolveTextBlock(SelectedSlide, textLayer.TextBinding)?.Text ?? textLayer.Content;

            return string.Empty;
        }
        set
        {
            if (SelectedLayer is not TextLayer selectedTextLayer)
                return;

            string selectedLayerId = selectedTextLayer.Id;
            CommitSlideMutation(slide =>
            {
                TextLayer? textLayer = slide.Layers.OfType<TextLayer>().FirstOrDefault(candidate =>
                    string.Equals(candidate.Id, selectedLayerId, StringComparison.OrdinalIgnoreCase));
                if (textLayer == null)
                    return;

                PresentationModelUtilities.ApplyTextLayerContent(slide, textLayer, value);
            });
        }
    }

    public string SelectedTextFontFamily
    {
        get => (SelectedLayer as TextLayer)?.Style?.Font.Family ?? string.Empty;
        set => CommitLayerMutation(layer =>
        {
            if (layer is TextLayer textLayer)
                (textLayer.Style ??= PresentationModelUtilities.CreateDefaultTextStyle()).Font.Family = value;
        });
    }

    public double SelectedTextFontSize
    {
        get => (SelectedLayer as TextLayer)?.Style?.Font.Size ?? 0;
        set => PreviewOrCommitTextFont(font =>
            font.Size = Math.Max(1, EditorNumericPrecision.RoundInspectorDecimal(value)));
    }

    public IReadOnlyList<string> FontFamilyOptions
    {
        get
        {
            IReadOnlyList<string> installed = InstalledFontCatalog.Families;
            string current = (SelectedLayer as TextLayer)?.Style?.Font.Family ?? string.Empty;
            if (string.IsNullOrWhiteSpace(current))
                return installed;

            foreach (string family in installed)
            {
                if (string.Equals(family, current, StringComparison.OrdinalIgnoreCase))
                    return installed;
            }

            return (string[])[current, ..installed];
        }
    }

    public IReadOnlyList<string> PresentationFontFamilies
    {
        get
        {
            if (Project?.Slides == null)
                return [];

            return Project.Slides
                .SelectMany(slide => slide.Layers)
                .OfType<TextLayer>()
                .Select(layer => layer.Style?.Font.Family)
                .Where(family => !string.IsNullOrWhiteSpace(family))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)
                .Cast<string>()
                .ToArray();
        }
    }

    public IReadOnlyList<string> TextStyleOptions { get; } = (string[])["Regular", "Italic", "Bold", "Bold italic"];

    public string SelectedTextStyle
    {
        get
        {
            TextFontModel? font = (SelectedLayer as TextLayer)?.Style?.Font;
            if (font == null)
                return "Regular";

            bool bold = font.Weight >= 600;
            return (bold, font.Italic) switch
            {
                (true, true) => "Bold italic",
                (true, false) => "Bold",
                (false, true) => "Italic",
                _ => "Regular",
            };
        }
        set => CommitLayerMutation(layer =>
        {
            if (layer is not TextLayer textLayer)
                return;

            TextFontModel font = (textLayer.Style ??= PresentationModelUtilities.CreateDefaultTextStyle()).Font;
            switch (value)
            {
                case "Italic":
                    font.Weight = 400;
                    font.Italic = true;
                    break;
                case "Bold":
                    font.Weight = 700;
                    font.Italic = false;
                    break;
                case "Bold italic":
                    font.Weight = 700;
                    font.Italic = true;
                    break;
                default:
                    font.Weight = 400;
                    font.Italic = false;
                    break;
            }

            if (font.VariationAxes is { } axes && axes.ContainsKey("wght"))
                axes["wght"] = font.Weight;
        });
    }

    public double SelectedTextLineHeight
    {
        get => (SelectedLayer as TextLayer)?.Style?.Font.LineHeight ?? 0;
        set => PreviewOrCommitTextFont(font =>
            font.LineHeight = value <= 0 ? null : EditorNumericPrecision.RoundInspectorDecimal(value));
    }

    public double SelectedTextLetterSpacing
    {
        get => (SelectedLayer as TextLayer)?.Style?.Font.LetterSpacing ?? 0;
        set => PreviewOrCommitTextFont(font =>
            font.LetterSpacing = EditorNumericPrecision.RoundInspectorDecimal(value));
    }

    private void PreviewOrCommitTextFont(Action<TextFontModel> apply)
    {
        if (SelectedLayer is not TextLayer)
            return;

        if (_interactiveGeometryPreview && SelectedLayer is TextLayer live)
        {
            apply((live.Style ??= PresentationModelUtilities.CreateDefaultTextStyle()).Font);
            MarkInteractivePreviewMutated();
            NotifyInteractivePreviewChanged(EditorLivePropertyKind.Typography);
            return;
        }

        CommitLayerMutation(layer =>
        {
            if (layer is TextLayer textLayer)
                apply((textLayer.Style ??= PresentationModelUtilities.CreateDefaultTextStyle()).Font);
        });
    }

    public IReadOnlyList<string> TextCaseOptions { get; } = (string[])["None", "Uppercase", "Lowercase", "Title"];

    public string SelectedTextCase
    {
        get => ((SelectedLayer as TextLayer)?.Style?.Capitalization ?? "none").ToLowerInvariant() switch
        {
            "uppercase" or "allcaps" => "Uppercase",
            "lowercase" => "Lowercase",
            "title" or "titlecase" => "Title",
            "smallcaps" => "Small caps",
            "smallcapsforced" => "Forced small caps",
            _ => "None",
        };
        set
        {
            CommitLayerMutation(layer =>
            {
                if (layer is not TextLayer textLayer)
                    return;

                (textLayer.Style ??= PresentationModelUtilities.CreateDefaultTextStyle()).Capitalization = value switch
                {
                    "Uppercase" => "uppercase",
                    "Lowercase" => "lowercase",
                    "Title" => "title",
                    "Small caps" => "smallCaps",
                    "Forced small caps" => "smallCapsForced",
                    _ => "none",
                };
            });
            NotifyTextTypeSettings();
        }
    }

    public bool IsTextAlignLeft
    {
        get => TextAlignment((SelectedLayer as TextLayer)?.Style?.Alignment) == "left";
        set => SelectExclusive(value, IsTextAlignLeft, () => SetTextAlignment("left"), nameof(IsTextAlignLeft));
    }

    public bool IsTextAlignCenter
    {
        get => TextAlignment((SelectedLayer as TextLayer)?.Style?.Alignment) == "center";
        set => SelectExclusive(value, IsTextAlignCenter, () => SetTextAlignment("center"), nameof(IsTextAlignCenter));
    }

    public bool IsTextAlignRight
    {
        get => TextAlignment((SelectedLayer as TextLayer)?.Style?.Alignment) == "right";
        set => SelectExclusive(value, IsTextAlignRight, () => SetTextAlignment("right"), nameof(IsTextAlignRight));
    }

    public bool IsTextAlignJustified
    {
        get => TextAlignment((SelectedLayer as TextLayer)?.Style?.Alignment) == "justified";
        set => SelectExclusive(value, IsTextAlignJustified, () => SetTextAlignment("justified"), nameof(IsTextAlignJustified));
    }

    public bool IsTextAlignTop
    {
        get => VerticalTextAlignment((SelectedLayer as TextLayer)?.Style?.VerticalAlignment) == "top";
        set => SelectExclusive(value, IsTextAlignTop, () => SetVerticalTextAlignment("top"), nameof(IsTextAlignTop));
    }

    public bool IsTextAlignMiddle
    {
        get => VerticalTextAlignment((SelectedLayer as TextLayer)?.Style?.VerticalAlignment) == "middle";
        set => SelectExclusive(value, IsTextAlignMiddle, () => SetVerticalTextAlignment("middle"), nameof(IsTextAlignMiddle));
    }

    public bool IsTextAlignBottom
    {
        get => VerticalTextAlignment((SelectedLayer as TextLayer)?.Style?.VerticalAlignment) == "bottom";
        set => SelectExclusive(value, IsTextAlignBottom, () => SetVerticalTextAlignment("bottom"), nameof(IsTextAlignBottom));
    }

    private static string TextAlignment(string? value) => (value ?? "center").Trim().ToLowerInvariant() switch
    {
        "left" or "start" => "left",
        "right" or "end" => "right",
        "justified" or "justify" => "justified",
        _ => "center",
    };

    private static string VerticalTextAlignment(string? value) => (value ?? "middle").Trim().ToLowerInvariant() switch
    {
        "top" => "top",
        "bottom" => "bottom",
        _ => "middle",
    };

    private void SetTextAlignment(string alignment)
    {
        if (SelectedLayer is TextLayer text && TextAlignment(text.Style?.Alignment) == alignment)
            return;

        CommitLayerMutation(layer =>
        {
            if (layer is TextLayer textLayer)
                (textLayer.Style ??= PresentationModelUtilities.CreateDefaultTextStyle()).Alignment = alignment;
        });
        NotifyTextAlignment();
    }

    private void SetVerticalTextAlignment(string alignment)
    {
        if (SelectedLayer is TextLayer text && VerticalTextAlignment(text.Style?.VerticalAlignment) == alignment)
            return;

        CommitLayerMutation(layer =>
        {
            if (layer is TextLayer textLayer)
                (textLayer.Style ??= PresentationModelUtilities.CreateDefaultTextStyle()).VerticalAlignment = alignment;
        });
        NotifyTextAlignment();
    }

    private void NotifyTextAlignment()
    {
        OnPropertyChanged(nameof(IsTextAlignLeft));
        OnPropertyChanged(nameof(IsTextAlignCenter));
        OnPropertyChanged(nameof(IsTextAlignRight));
        OnPropertyChanged(nameof(IsTextAlignJustified));
        OnPropertyChanged(nameof(IsTextAlignTop));
        OnPropertyChanged(nameof(IsTextAlignMiddle));
        OnPropertyChanged(nameof(IsTextAlignBottom));
    }

    public string SelectedTextColor
    {
        get => (SelectedLayer as TextLayer)?.Fills?.FirstOrDefault()?.Color
               ?? (SelectedLayer as TextLayer)?.Style?.Color
               ?? "#FFFFFF";
        set => CommitLayerMutation(layer =>
        {
            if (layer is not TextLayer textLayer)
                return;

            var fills = textLayer.Fills ??= new List<LayerFillModel>();
            if (fills.Count == 0)
            {
                fills.Add(new LayerFillModel
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Color = value,
                    Opacity = 1,
                    Enabled = true,
                });
            }
            else
            {
                fills[0].Color = value;
            }

            (textLayer.Style ??= PresentationModelUtilities.CreateDefaultTextStyle()).Color = value;
        });
    }

    public string SelectedShapeType
    {
        get => (SelectedLayer as ShapeLayer)?.ShapeType ?? "rectangle";
        set
        {
            CommitLayerMutation(layer =>
            {
                if (layer is ShapeLayer shapeLayer)
                    shapeLayer.ShapeType = value;
            });
            OnPropertyChanged(nameof(ShowShapeRoundnessField));
            OnPropertyChanged(nameof(ShowShapeStarFields));
            OnPropertyChanged(nameof(ShowShapePolygonFields));
            OnPropertyChanged(nameof(ShowShapeArrowFields));
        }
    }

    public string SelectedShapeFillColor
    {
        get => (SelectedLayer as ShapeLayer)?.Fills?.FirstOrDefault()?.Color
               ?? (SelectedLayer as ShapeLayer)?.Style?.Fill
               ?? "#3B82F6";
        set => CommitLayerMutation(layer =>
        {
            if (layer is not ShapeLayer shapeLayer)
                return;

            var fills = shapeLayer.Fills ??= new List<LayerFillModel>();
            if (fills.Count == 0)
            {
                fills.Add(new LayerFillModel
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Color = value,
                    Opacity = 1,
                    Enabled = true,
                });
            }
            else
            {
                fills[0].Color = value;
            }

            shapeLayer.Style.Fill = value;
        });
    }

    public string SelectedShapeStrokeColor
    {
        get => (SelectedLayer as ShapeLayer)?.Strokes?.FirstOrDefault()?.Color
               ?? (SelectedLayer as ShapeLayer)?.Style?.Stroke
               ?? "#1D4ED8";
        set => CommitLayerMutation(layer =>
        {
            if (layer is not ShapeLayer shapeLayer)
                return;

            var strokes = shapeLayer.Strokes ??= new List<LayerStrokeModel>();
            if (strokes.Count == 0)
            {
                strokes.Add(new LayerStrokeModel
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Color = value,
                    Opacity = 1,
                    Width = 2,
                    Position = "inside",
                    Sides = "all",
                    Enabled = true,
                });
            }
            else
            {
                strokes[0].Color = value;
            }

            shapeLayer.Style.Stroke = value;
        });
    }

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

    public string? CurrentPath => _currentPath;

    public async Task FlushPendingSaveAsync()
    {
        _autosaveCoordinator?.Cancel();
        if (_shell == null || !IsDirty || Project == null || string.IsNullOrWhiteSpace(_currentPath))
            return;

        try
        {
            EditorShellDocument committed = await _shell.CommitAsync(CurrentDocument(), CancellationToken.None).ConfigureAwait(true);
            Project = committed.Project;
            _editorSession.SetDirty(false);
            IsDirty = false;
            ClearSaveFailure();
        }
        catch (Exception ex)
        {
            // The document stays dirty, so a leave prompt follows; the alert says why the save did not happen (I175).
            _logger.LogError(ex, "Editor flush-on-navigation failed.");
            ReportSaveFailure($"Could not save: {ex.Message}");
        }
    }

    /// <summary>
    /// Ensures: loads the document the plugin names. <paramref name="preferredSlideId"/> (a reload passes the current selection) wins over
    /// the plugin's selection when that slide still exists in the loaded document.
    /// </summary>
    public async Task InitializeAsync(string? requestedKey = null, string? preferredSlideId = null)
    {
        try
        {
            await _workspace.LoadAsync().ConfigureAwait(true);
            await LoadThemesAsync().ConfigureAwait(true);

            IEditorShellPlugin shell = RequireShell();
            EditorShellDocument? document = await shell.LoadAsync(requestedKey, CancellationToken.None).ConfigureAwait(true);
            if (document != null)
            {
                _documentKey = document.Key;
                string? selected = ContainsSlide(document.Project, preferredSlideId) ? preferredSlideId : document.SelectedSlideId;
                LoadProject(document.Project, document.Path, selected);
                return;
            }

            Project = null;
            Slides.Clear();
            Layers.Clear();
            SelectedSlide = null;
            SelectedLayer = null;
            _autosaveCoordinator?.Cancel();
            IsDirty = false;
            StatusMessage = shell.EmptyMessage;
        }
        catch (Exception ex)
        {
            // A corrupt presentation or workspace must not crash the editor on navigation; reset to a safe
            // empty state and surface the failure instead of letting the async-void Loaded handler throw.
            _logger.LogError(ex, "Editor failed to initialize.");
            Project = null;
            Slides.Clear();
            Layers.Clear();
            SelectedSlide = null;
            SelectedLayer = null;
            IsDirty = false;
            ReportFailure($"Editor could not load the presentation: {ex.Message}");
        }
    }

    public async Task<bool> ConfirmNavigateAwayAsync()
    {
        await FlushPendingSaveAsync().ConfigureAwait(true);
        if (!IsDirty)
            return true;

        var root = App.MainWindow?.Content as FrameworkElement;
        if (root?.XamlRoot == null)
            return true;

        EditorLeavePrompt prompt = RequireShell().LeavePrompt;
        var dialog = new ContentDialog
        {
            Title = prompt.Title,
            Content = prompt.Message,
            PrimaryButtonText = prompt.SaveText,
            SecondaryButtonText = prompt.DiscardText,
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

    public void SelectSlideById(string? slideId)
    {
        if (string.IsNullOrWhiteSpace(slideId))
        {
            SelectedSlide = null;
            SelectedLayer = null;
            _shell?.OnSlideSelectionChanged(null);
            return;
        }

        PresentationSlide? nextSlide = Slides.FirstOrDefault(card =>
            string.Equals(card.Slide.Id, slideId, StringComparison.OrdinalIgnoreCase))?.Slide;

        List<string> preservedLayerIds = [];
        string? preferredPrimaryId = SelectedLayer?.Id;
        if (nextSlide != null
            && SelectedSlide != null
            && string.Equals(SelectedSlide.Id, nextSlide.Id, StringComparison.OrdinalIgnoreCase))
        {
            preservedLayerIds = CaptureSelectedLayerIds();
        }

        SelectedSlide = nextSlide;
        SyncSlideCardSelection();
        if (preservedLayerIds.Count > 0)
            ApplyLayerSelection(preservedLayerIds, preferredPrimaryId);
        else
            SelectedLayer = null;

        _editorSession.SetActiveSlideId(SelectedSlide?.Id, clearLayerSelection: preservedLayerIds.Count == 0);
        _shell?.OnSlideSelectionChanged(SelectedSlide?.Id);
    }

    public async Task PromptSlideTransitionAsync(Microsoft.UI.Xaml.XamlRoot xamlRoot)
    {
        if (!HasSelectedSlide)
            return;

        var picker = new TransitionPickerDialogContent();
        picker.Initialize(null, GetSelectedSlideTransitionForPicker());

        var dialog = new ContentDialog
        {
            Title = "Slide Transition Override",
            PrimaryButtonText = "Apply",
            SecondaryButtonText = "Clear",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot,
            Content = picker,
        };

        ContentDialogResult result = await dialog.ShowAsync();
        switch (result)
        {
            case ContentDialogResult.Primary:
                SetSelectedSlideTransition(picker.BuildTransition());
                break;
            case ContentDialogResult.Secondary:
                SetSelectedSlideTransition(null);
                break;
        }
    }

    public SlideTransition? GetSelectedSlideTransitionForPicker()
    {
        var transition = SelectedSlide?.Animations?.Transition;
        return transition == null ? null : PresentationModelUtilities.DeepClone(transition);
    }

    public void SetSelectedSlideTransition(SlideTransition? transition)
    {
        CommitSlideMutation(slide =>
        {
            if (transition == null)
            {
                if (slide.Animations != null)
                    slide.Animations.Transition = null;
                return;
            }

            slide.Animations ??= new SlideAnimations();
            slide.Animations.Transition = TransitionStorageNormalizer.NormalizeForStorage(transition) ?? transition;
        });
        NotifySlideTransitionChrome();
    }

    public void AddSelectedSlideTransition()
    {
        if (!CanAddSlideTransition)
            return;

        SetSelectedSlideTransition(TransitionCatalog.FindOrDefault("fade").CreateDefault());
        IsSlideTransitionRowSelected = true;
    }

    public void RemoveSelectedSlideTransition()
    {
        if (!HasSelectedSlideTransition)
            return;

        SetSelectedSlideTransition(null);
        IsSlideTransitionRowSelected = false;
    }

    public void ChooseSelectedSlideTransitionType(string? key)
    {
        if (!HasSelectedSlide || string.IsNullOrWhiteSpace(key))
            return;

        SlideTransition? current = SelectedSlide?.Animations?.Transition;
        if (current != null && string.Equals(current.Type, key, StringComparison.OrdinalIgnoreCase))
            return;

        ApplyCatalogSlideTransition(key);
    }

    public void ApplyCatalogSlideTransition(string? key)
    {
        if (!HasSelectedSlide || string.IsNullOrWhiteSpace(key))
            return;

        SlideTransition? current = SelectedSlide?.Animations?.Transition;
        int duration = current?.Duration > 0 ? current.Duration : 400;
        string? easing = current?.Easing;
        SlideTransition created = TransitionCatalog.FindOrDefault(key).CreateDefault(duration);
        if (!string.Equals(created.Type, "cut", StringComparison.OrdinalIgnoreCase))
            created.Easing = string.IsNullOrWhiteSpace(easing) ? null : easing;

        SetSelectedSlideTransition(created);
        IsSlideTransitionRowSelected = true;
    }

    public void ApplySavedSlideTransitionPreset(string? id)
    {
        if (!HasSelectedSlide || string.IsNullOrWhiteSpace(id))
            return;

        SavedTransitionPreset? preset = SavedSlideTransitionPresets.FirstOrDefault(item =>
            string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
        if (preset == null)
            return;

        SetSelectedSlideTransition(preset.ToTransition());
        IsSlideTransitionRowSelected = true;
    }

    public void SetSelectedSlideTransitionDirection(string? direction)
    {
        if (string.IsNullOrWhiteSpace(direction))
            return;

        UpdateSelectedSlideTransition(transition =>
        {
            transition.Parameters ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            transition.Parameters["direction"] = direction;
        });
    }

    public void SetSelectedSlideTransitionEasing(string? easing)
    {
        UpdateSelectedSlideTransition(transition =>
            transition.Easing = string.IsNullOrWhiteSpace(easing) ? null : easing.Trim());
    }

    public void SetSelectedSlideTransitionDuration(int durationMs)
    {
        UpdateSelectedSlideTransition(transition => transition.Duration = durationMs);
    }

    public async Task<string?> SaveSelectedSlideTransitionPresetAsync(string? name)
    {
        SlideTransition? current = GetSelectedSlideTransitionForPicker();
        if (current == null || string.IsNullOrWhiteSpace(name))
            return null;

        SavedTransitionPreset preset = SavedTransitionPreset.FromTransition(current, name.Trim());
        _settings.Update(settings =>
        {
            settings.Show.SavedTransitions ??= [];
            settings.Show.SavedTransitions.Add(preset);
        });
        await _settings.SaveAsync().ConfigureAwait(true);
        NotifySlideTransitionChrome();
        return preset.Id;
    }

    private void UpdateSelectedSlideTransition(Action<SlideTransition> mutate)
    {
        SlideTransition? current = GetSelectedSlideTransitionForPicker();
        if (current == null)
            return;

        mutate(current);
        SetSelectedSlideTransition(current);
        IsSlideTransitionRowSelected = true;
    }

    private SavedTransitionPreset? FindMatchingSavedTransitionPreset(SlideTransition transition)
    {
        for (int index = SavedSlideTransitionPresets.Count - 1; index >= 0; index--)
        {
            SavedTransitionPreset preset = SavedSlideTransitionPresets[index];
            if (TransitionsMatch(preset, transition))
                return preset;
        }

        return null;
    }

    private static bool TransitionsMatch(SavedTransitionPreset preset, SlideTransition transition)
    {
        if (!string.Equals(preset.Type, transition.Type, StringComparison.OrdinalIgnoreCase))
            return false;

        if (preset.Duration != transition.Duration)
            return false;

        string presetEasing = preset.Easing?.Trim() ?? string.Empty;
        string transitionEasing = transition.Easing?.Trim() ?? string.Empty;
        if (!string.Equals(presetEasing, transitionEasing, StringComparison.OrdinalIgnoreCase))
            return false;

        string presetDirection = preset.Parameters?.GetValueOrDefault("direction") ?? string.Empty;
        string transitionDirection = transition.GetParameter("direction");
        return string.Equals(presetDirection, transitionDirection, StringComparison.OrdinalIgnoreCase);
    }

    public void SelectSlideTransitionRow()
    {
        if (!HasSelectedSlideTransition)
            return;

        ClearSlideBackgroundRowSelection();
        IsSlideTransitionRowSelected = true;
    }

    public void SelectSlideBackgroundRow()
    {
        if (SelectedSlide?.Background == null)
            return;

        ClearSlideTransitionRowSelection();
        IsSlideBackgroundRowSelected = true;
    }

    public void ClearSlideBackgroundRowSelection()
    {
        if (!IsSlideBackgroundRowSelected)
            return;

        IsSlideBackgroundRowSelected = false;
    }

    public void ClearSlideTransitionRowSelection()
    {
        if (!IsSlideTransitionRowSelected)
            return;

        IsSlideTransitionRowSelected = false;
    }

    private void NotifySlideTransitionChrome()
    {
        OnPropertyChanged(nameof(HasSelectedSlideTransition));
        OnPropertyChanged(nameof(SelectedSlideTransitionLabel));
        OnPropertyChanged(nameof(SelectedSlideTransitionType));
        OnPropertyChanged(nameof(SelectedSlideTransitionPickerKey));
        OnPropertyChanged(nameof(CanAddSlideTransition));
    }

    public void SelectLayerById(string? layerId)
    {
        if (SelectedSlide == null || string.IsNullOrWhiteSpace(layerId))
        {
            SelectedLayer = null;
            return;
        }

        SelectedLayer = SelectedSlide.Layers.FirstOrDefault(layer => string.Equals(layer.Id, layerId, StringComparison.OrdinalIgnoreCase));
    }

    public void SelectThemeForSlide(string? themeId)
    {
        if (Project == null || SelectedSlide == null || string.IsNullOrWhiteSpace(themeId))
            return;

        ThemeTemplate? theme = AvailableThemes.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, themeId, StringComparison.OrdinalIgnoreCase));
        if (theme == null)
            return;

        ThemeTemplateSlide? themeSlide = theme.Slides.FirstOrDefault();
        CommitSlideMutation(slide => _themeApplier.ApplyLinkedTheme(Project, slide, theme, themeSlide));
        RefreshThemeState();
    }

    public void SelectThemeSlideForSlide(string? themeSlideId)
    {
        if (Project == null || SelectedSlide == null || SelectedThemeForSlide == null || string.IsNullOrWhiteSpace(themeSlideId))
            return;

        ThemeTemplateSlide? themeSlide = SelectedThemeForSlide.Slides.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, themeSlideId, StringComparison.OrdinalIgnoreCase));
        if (themeSlide == null)
            return;

        CommitSlideMutation(slide => _themeApplier.ApplyLinkedTheme(Project, slide, SelectedThemeForSlide, themeSlide));
        RefreshThemeState();
    }

    [RelayCommand]
    private void DetachSelectedSlideTheme()
    {
        if (Project == null || SelectedSlide == null || SelectedThemeForSlide == null || SelectedThemeSlideForSlide == null)
            return;

        var options = new ThemeApplyOptions
        {
            ScaleMode = string.Equals(SelectedThemeForSlide.AspectRatio, Project.Manifest.AspectRatio, StringComparison.OrdinalIgnoreCase) ? "none" : "fit",
            SourceSize = SelectedThemeForSlide.BaseSize,
            TargetSize = Project.Manifest.SlideSize ?? PresentationModelUtilities.GetBaseSlideSize(Project.Manifest.AspectRatio),
        };
        CommitSlideMutation(slide => _themeApplier.DetachSlideTheme(slide, SelectedThemeSlideForSlide, options));
        RefreshThemeState();
    }

    [RelayCommand]
    private void RemoveSelectedSlideTheme()
    {
        if (SelectedSlide == null)
            return;

        CommitSlideMutation(slide =>
        {
            slide.ThemeBinding = new PresentationThemeBinding
            {
                Mode = ThemeBindingModes.Detached,
            };
        });
        RefreshThemeState();
    }

    // Add slide at the end. The attached plugin builds the slide (section rules differ by document); the core never branches on shell.
    [RelayCommand]
    private Task AddSlide() => AddSlideAfterSlideAsync(null);

    /// <summary>
    /// Requires: <paramref name="afterSlideId"/> is a slide id, or null to append.
    /// Ensures: the plugin adds a blank slide after it and the view model adopts the result (dirty, autosave scheduled); a failure reports
    /// a failure alert (<see cref="ReportAlert"/>, I175) and never throws (C446).
    /// </summary>
    public Task AddSlideAfterSlideAsync(string? afterSlideId) =>
        ApplySlideStructureAsync(
            (shell, document) => shell.AddSlideAsync(document, afterSlideId, CancellationToken.None),
            "Added slide",
            createdChange: true);

    [RelayCommand]
    private async Task DuplicateSlide()
    {
        string? slideId = SelectedSlide?.Id;
        if (slideId == null)
            return;

        await ApplySlideStructureAsync((shell, document) => shell.DuplicateSlideAsync(document, slideId, CancellationToken.None), "Duplicated slide").ConfigureAwait(true);
    }

    // Runs one plugin slide-structure operation (the plugin persists first where its document needs it) and adopts the result.
    // A dirty result (a theme edits in memory) makes the view model dirty; a failure keeps the document as it was and says so.
    private async Task ApplySlideStructureAsync(
        Func<IEditorShellPlugin, EditorShellDocument, Task<EditorShellDocument>> operation,
        string status,
        bool createdChange = false)
    {
        if (Project == null)
            return;

        EditorShellDocument result;
        try
        {
            result = await operation(RequireShell(), CurrentDocument()).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Editor slide structure change failed.");
            ReportFailure($"Could not change the slides: {ex.Message}");
            return;
        }

        AdoptDocument(result, status, createdChange);
    }

    [RelayCommand]
    private async Task DeleteSlide()
    {
        string? slideId = SelectedSlide?.Id;
        if (slideId == null)
            return;

        await ApplySlideStructureAsync((shell, document) => shell.DeleteSlideAsync(document, slideId, CancellationToken.None), "Deleted slide").ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task MoveSlideUp()
    {
        await MoveSelectedSlideAsync(-1).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task MoveSlideDown()
    {
        await MoveSelectedSlideAsync(1).ConfigureAwait(true);
    }

    [RelayCommand]
    private void AddTextLayer()
    {
        if (Project == null || SelectedSlide == null)
            return;

        CommitSlideMutation(slide =>
        {
            TextLayer layer = PresentationModelUtilities.CreateTextLayer("New text", slideSize: Project.Manifest.SlideSize);
            SlideTextBlock block = PresentationModelUtilities.CreateTextBlock("New text", "body", layer.Name, layer.Id);
            layer.TextBinding = new ThemeTextBinding
            {
                TextBlockId = block.Id,
                Role = block.Role,
                FallbackIndex = slide.TextBlocks.Count,
                PlaceholderText = "New text",
            };
            slide.TextBlocks.Add(block);
            slide.Layers.Add(layer);
        });

        SelectedLayer = SelectedSlide?.Layers.LastOrDefault();
    }

    [RelayCommand]
    private void AddShapeLayer()
    {
        if (Project == null || SelectedSlide == null)
            return;

        CommitSlideMutation(slide =>
        {
            slide.Layers.Add(PresentationModelUtilities.CreateShapeLayer(slideSize: Project.Manifest.SlideSize));
        });

        SelectedLayer = SelectedSlide?.Layers.LastOrDefault();
        _editorSession.SetSelectedLayerIds(SelectedLayer == null ? Array.Empty<string>() : [SelectedLayer.Id]);
    }

    [RelayCommand]
    private void ToggleFitZoom() => ToggleFitZoomMode(_lastViewportWidth, _lastViewportHeight);

    [RelayCommand]
    private void SelectZoomPreset(object parameter)
    {
        if (!TryParseZoomPresetPercent(parameter, out double zoomPercent))
            return;

        SetZoomToPreset(_lastViewportWidth, _lastViewportHeight, zoomPercent);
    }

    // Editor Show (REQ-EDT-013, AUTH-028, AC-EDT-011). Requires: a selected slide id, else no-op.
    // Ensures (target): save first through SaveCoreAsync (Save As when there is no path); take only after the save
    // succeeds, with the same take command and effective destination as a Show card primary click. Gap: C403.
    [RelayCommand(CanExecute = nameof(CanShowLive))]
    private async Task ShowLive()
    {
        if (Project == null || SelectedSlide == null || string.IsNullOrWhiteSpace(_currentPath))
            return;

        // Save first through the shared save path so the working copy, dirty flag, and session reflect the commit;
        // the plugin then takes the slide and commits nothing more (the document is clean).
        string slideId = SelectedSlide.Id;
        if (!await SaveCoreAsync().ConfigureAwait(true))
            return;

        try
        {
            bool taken = await RequireShell().ShowLiveAsync(CurrentDocument(), slideId, CancellationToken.None).ConfigureAwait(true);
            if (taken)
                StatusMessage = "Slide is live";
            else
                ReportFailure("Could not take slide live.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Editor could not take the slide live.");
            ReportFailure($"Could not take slide live: {ex.Message}");
        }
    }

    [RelayCommand]
    private void UpdateThemeFromLibrary()
    {
        if (!HasThemeUpdate || SelectedSlide == null || SelectedThemeForSlide == null || SelectedThemeSlideForSlide == null)
            return;

        CommitSlideMutation(slide => _themeApplier.ApplyLinkedTheme(Project!, slide, SelectedThemeForSlide, SelectedThemeSlideForSlide));
        RefreshThemeState();
        MarkDirty("Updated theme from library");
    }

    [RelayCommand]
    private void DeleteLayer()
    {
        if (SelectedSlide == null || SelectedLayer == null)
            return;

        string layerId = SelectedLayer.Id;
        SelectedLayer = null;
        _editorSession.SetSelectedLayerIds(Array.Empty<string>());

        SyncSessionForMutation();
        if (ApplyMutationResult(_editorMutation.DeleteSelectedLayers((string[])[layerId]), "Deleted layer"))
            return;

        CommitSlideMutation(slide =>
            slide.Layers.RemoveAll(layer => string.Equals(layer.Id, layerId, StringComparison.OrdinalIgnoreCase)));
        RefreshLayersCollection();
    }

    [RelayCommand]
    private async Task FlushNowAsync()
    {
        await SaveCoreAsync().ConfigureAwait(true);
    }

    [RelayCommand(CanExecute = nameof(CanSaveAs))]
    private async Task SaveAs()
    {
        await SaveCoreAsync(forceSaveAs: true).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task ReloadAsync()
    {
        await InitializeAsync(requestedKey: null, preferredSlideId: SelectedSlide?.Id).ConfigureAwait(true);
    }

    private static bool ContainsSlide(PresentationProject project, string? slideId) =>
        !string.IsNullOrWhiteSpace(slideId)
        && project.Slides.Any(slide => string.Equals(slide.Id, slideId, StringComparison.OrdinalIgnoreCase));

    private void LoadProject(PresentationProject project, string? path, string? selectedSlideId)
    {
        _currentPath = string.IsNullOrWhiteSpace(path) ? project.SourcePath : path;
        _autosaveCoordinator?.Cancel();
        ResetCanvasViewportForProject();
        Project = project;
        _editorSession.Load(project, _currentPath ?? project.SourcePath, selectedSlideId);
        RefreshSlidesCollection();
        SelectSlideById(selectedSlideId ?? Slides.FirstOrDefault()?.Slide.Id);
        IsDirty = false;
        StatusMessage = $"Editing {Project?.Manifest.Title}";
        RefreshThemeState();
    }

    private async Task LoadThemesAsync()
    {
        var themes = await _themeLibrary.LoadAsync().ConfigureAwait(true);
        AvailableThemes.Clear();
        foreach (var theme in themes)
            AvailableThemes.Add(theme);
    }

    private async Task MoveSelectedSlideAsync(int delta)
    {
        string? slideId = SelectedSlide?.Id;
        if (slideId == null)
            return;

        await ApplySlideStructureAsync((shell, document) => shell.MoveSlideAsync(document, slideId, delta, CancellationToken.None), "Reordered slides").ConfigureAwait(true);
    }

    private void RefreshSlidesCollection()
    {
        if (Project == null)
        {
            Slides.Clear();
            return;
        }

        if (Slides.Count == Project.Slides.Count
            && Slides.Zip(Project.Slides).All(pair => string.Equals(pair.First.Slide.Id, pair.Second.Id, StringComparison.OrdinalIgnoreCase)))
        {
            for (var index = 0; index < Project.Slides.Count; index++)
            {
                Slides[index].ApplySlideModel(Project.Slides[index]);
                Slides[index].UpdateOrdinal(index + 1);
            }
        }
        else
        {
            RebuildSlideCardsReusingExisting();
            _ = WarmSlideCardsSafeAsync();
        }

        SyncSlideCardSelection();
        RefreshSlideGroups();
        OnPropertyChanged(nameof(PresentationTitle));
        OnPropertyChanged(nameof(PresentationAspectRatio));
    }

    private string? _slideCardsDocumentKey;

    // A structure change (add, duplicate, delete, reorder) keeps the card of every slide that still exists,
    // so its bound thumbnail stays on screen instead of starting empty in a new card.
    private void RebuildSlideCardsReusingExisting()
    {
        Dictionary<string, WorkspaceSlideCardItem> existing = new(StringComparer.OrdinalIgnoreCase);
        // Cards of another document never carry over, even when slide ids match.
        if (string.Equals(_slideCardsDocumentKey, _documentKey, StringComparison.Ordinal))
        {
            foreach (WorkspaceSlideCardItem card in Slides)
                existing.TryAdd(card.Slide.Id, card);
        }

        _slideCardsDocumentKey = _documentKey;

        Slides.Clear();
        for (var index = 0; index < Project!.Slides.Count; index++)
        {
            PresentationSlide slide = Project.Slides[index];
            if (existing.Remove(slide.Id, out WorkspaceSlideCardItem? card))
            {
                card.SyncThumbnailProject(Project);
                card.ApplySlideModel(slide);
                card.UpdateOrdinal(index + 1);
            }
            else
            {
                card = new WorkspaceSlideCardItem(slide, index + 1, Project, SlideCardThumbnailScope.EditorPane);
            }

            Slides.Add(card);
        }
    }

    internal void SyncSlideCardSelection()
    {
        foreach (WorkspaceSlideCardItem card in Slides)
        {
            card.IsSelected = SelectedSlide != null
                && string.Equals(card.Slide.Id, SelectedSlide.Id, StringComparison.OrdinalIgnoreCase);
        }
    }

    public async Task WarmSlideCardsAsync(CancellationToken cancellationToken = default) =>
        await SlideCardPageLifecycle.WarmAfterLoadedAsync(Slides, cancellationToken).ConfigureAwait(true);

    private async Task WarmSlideCardsSafeAsync()
    {
        try
        {
            await WarmSlideCardsAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Editor failed to warm slide card thumbnails.");
        }
    }

    public void RefreshSlideCardThumbnails(string moment) =>
        App.Services?.GetService<ISlideCardThumbnailService>()?.RefreshItems(Slides, moment);

    /// <summary>
    /// Re-rasters navigator cards for a committed slide without waiting for autosave (REQ-EDT-024).
    /// </summary>
    private void RefreshCommittedSlideThumbnails(PresentationSlide? slide)
    {
        if (slide == null)
            return;

        foreach (WorkspaceSlideCardItem card in Slides)
        {
            if (!string.Equals(card.Slide.Id, slide.Id, StringComparison.OrdinalIgnoreCase))
                continue;

            card.ApplySlideModel(slide);
        }
    }

    private static string NormalizeAspectRatio(string? aspectRatio) =>
        aspectRatio?.Trim() switch
        {
            "4:3" => "4:3",
            "16:10" => "16:10",
            _ => "16:9",
        };

    private void RefreshLayersCollection()
    {
        var preservedLayerIds = CaptureSelectedLayerIds();
        string? preferredPrimaryId = SelectedLayer?.Id;

        Layers.Clear();
        if (SelectedSlide == null)
        {
            SelectedLayer = null;
            return;
        }

        foreach (var layer in SelectedSlide.Layers)
            Layers.Add(layer);

        ApplyLayerSelection(preservedLayerIds, preferredPrimaryId);
        OnPropertyChanged(nameof(HasLayerSelection));
        OnPropertyChanged(nameof(ShowLayerPropertySections));
        RefreshLayerTreeItems();
        RefreshAdornerLayout();
    }

    private List<string> CaptureSelectedLayerIds()
    {
        var ids = _editorSession.SelectedLayerIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (ids.Count == 0 && SelectedLayer != null)
            ids.Add(SelectedLayer.Id);
        return ids;
    }

    private List<string> FilterExistingLayerIds(IEnumerable<string> layerIds)
    {
        if (SelectedSlide == null)
            return [];

        var remaining = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string id in layerIds)
        {
            if (string.IsNullOrWhiteSpace(id) || !seen.Add(id))
                continue;
            if (SelectedSlide.Layers.Any(layer =>
                string.Equals(layer.Id, id, StringComparison.OrdinalIgnoreCase)))
            {
                remaining.Add(id);
            }
        }

        return remaining;
    }

    private void ApplyLayerSelection(IReadOnlyList<string> layerIds, string? preferredPrimaryId = null)
    {
        var remaining = FilterExistingLayerIds(layerIds);
        string? primaryId = preferredPrimaryId;
        if (string.IsNullOrWhiteSpace(primaryId)
            || remaining.FindIndex(id => string.Equals(id, primaryId, StringComparison.OrdinalIgnoreCase)) < 0)
        {
            primaryId = remaining.FirstOrDefault();
        }

        SlideLayer? primary = string.IsNullOrWhiteSpace(primaryId)
            ? null
            : SelectedSlide?.Layers.FirstOrDefault(layer =>
                string.Equals(layer.Id, primaryId, StringComparison.OrdinalIgnoreCase));

        _suppressSessionSelectionReset = true;
        try
        {
            SelectedLayer = primary;
        }
        finally
        {
            _suppressSessionSelectionReset = false;
        }

        _editorSession.SetSelectedLayerIds(remaining);
        OnPropertyChanged(nameof(CanvasInteractionLayerIds));
    }

    private void RefreshThemeState()
    {
        AvailableThemeSlides.Clear();
        foreach (ThemeTemplateSlide slide in SelectedThemeForSlide?.Slides ?? [])
            AvailableThemeSlides.Add(slide);

        OnPropertyChanged(nameof(SelectedThemeForSlide));
        OnPropertyChanged(nameof(SelectedThemeSlideForSlide));
        OnPropertyChanged(nameof(SelectedSlideUpdatesWithTheme));
        OnPropertyChanged(nameof(ThemeUpdateMessage));
        OnPropertyChanged(nameof(HasThemeUpdate));
        OnPropertyChanged(nameof(CanDetachSelectedSlideTheme));
        OnPropertyChanged(nameof(HasAddedSlideTheme));
        OnPropertyChanged(nameof(CanAddSlideTheme));
        OnPropertyChanged(nameof(CanRemoveSelectedSlideTheme));
    }

    /// <summary>
    /// Builds every selected-object property section while the Editor page is opening,
    /// including text-only sections, so the first selection only fills values (REQ-EDT-003).
    /// </summary>
    internal void WarmLayerPropertySections(Action measure)
    {
        if (_layerPropertySectionsWarmed)
            return;

        _layerPropertySectionsWarmed = true;
        _warmingLayerPropertySections = true;
        NotifyLayerSectionVisibility();
        measure();
        _warmingLayerPropertySections = false;
        NotifyLayerSectionVisibility();
        measure();
    }

    private void NotifyLayerSectionVisibility()
    {
        OnPropertyChanged(nameof(ShowLayerPropertySections));
        OnPropertyChanged(nameof(ShowShapePaintSections));
        OnPropertyChanged(nameof(ShowTextPaintSections));
    }

    private void NotifyLayerState()
    {
        OnPropertyChanged(nameof(HasSelectedLayer));
        OnPropertyChanged(nameof(HasSelectedTextLayer));
        OnPropertyChanged(nameof(HasSelectedShapeLayer));
        OnPropertyChanged(nameof(SelectedLayerName));
        OnPropertyChanged(nameof(SelectedLayerX));
        OnPropertyChanged(nameof(SelectedLayerY));
        OnPropertyChanged(nameof(SelectedLayerWidth));
        OnPropertyChanged(nameof(SelectedLayerHeight));
        OnPropertyChanged(nameof(SelectedLayerRotation));
        OnPropertyChanged(nameof(SelectedLayerOpacity));
        OnPropertyChanged(nameof(SelectedLayerCornerRadius));
        OnPropertyChanged(nameof(SelectedLayerCornerRadiusTopLeft));
        OnPropertyChanged(nameof(SelectedLayerCornerRadiusTopRight));
        OnPropertyChanged(nameof(SelectedLayerCornerRadiusBottomRight));
        OnPropertyChanged(nameof(SelectedLayerCornerRadiusBottomLeft));
        SyncIndividualCornerRadiusVisibilityFromLayer();
        OnPropertyChanged(nameof(SelectedTextContent));
        OnPropertyChanged(nameof(SelectedTextFontFamily));
        OnPropertyChanged(nameof(FontFamilyOptions));
        OnPropertyChanged(nameof(PresentationFontFamilies));
        OnPropertyChanged(nameof(SelectedTextFontSize));
        OnPropertyChanged(nameof(SelectedTextStyle));
        OnPropertyChanged(nameof(SelectedTextLineHeight));
        OnPropertyChanged(nameof(SelectedTextLetterSpacing));
        OnPropertyChanged(nameof(SelectedTextCase));
        OnPropertyChanged(nameof(SelectedTextFit));
        NotifyTextAlignment();
        NotifyTextTypeSettings();
        OnPropertyChanged(nameof(SelectedTextColor));
        OnPropertyChanged(nameof(UnderlineColorSwatchHex));
        OnPropertyChanged(nameof(SelectedTextBoxSizing));
        OnPropertyChanged(nameof(SelectedShapeType));
        OnPropertyChanged(nameof(SelectedShapeFillColor));
        OnPropertyChanged(nameof(SelectedShapeStrokeColor));
        NotifyInspectorPaintState();
        OnPropertyChanged(nameof(AdornerSizeLabel));
        SyncLayerTreeSelection();
        RefreshAdornerLayout();
    }

    private void MarkDirty(string message, bool createdChange = false)
    {
        IsDirty = true;
        StatusMessage = message;
        TryGetAutosaveCoordinator()?.Schedule(createdChange);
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

    // The one save path for Ctrl+S, Save As, autosave, the leave prompt, and Show. Ensures: never throws; a failed commit keeps the
    // document dirty, reports a failure alert (I175), and returns false (C446).
    private async Task<bool> SaveCoreAsync(bool forceSaveAs = false)
    {
        try
        {
            return await CommitWorkingCopyAsync(forceSaveAs).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Editor save failed.");
            ReportSaveFailure($"Could not save: {ex.Message}");
            return false;
        }
    }

    private async Task<bool> CommitWorkingCopyAsync(bool forceSaveAs)
    {
        if (Project == null)
            return false;

        IEditorShellPlugin shell = RequireShell();
        EditorShellDocument document = CurrentDocument();
        EditorShellDocument? saved = forceSaveAs || string.IsNullOrWhiteSpace(_currentPath)
            ? await shell.SaveAsAsync(document, CancellationToken.None).ConfigureAwait(true)
            : await shell.CommitAsync(document, CancellationToken.None).ConfigureAwait(true);
        if (saved == null)
            return false;

        _editorSession.Load(saved.Project, saved.Path ?? saved.Key, SelectedSlide?.Id);
        _editorSession.SetDirty(false);
        Project = saved.Project;
        _documentKey = saved.Key;
        _currentPath = saved.Path;
        _autosaveCoordinator?.Cancel();
        IsDirty = false;
        ClearSaveFailure();
        StatusMessage = forceSaveAs ? $"Saved a copy of {Project.Manifest.Title}" : $"Saved {Project.Manifest.Title}";
        RefreshSlidesCollection();
        SelectSlideById(SelectedSlide?.Id ?? Slides.FirstOrDefault()?.Slide.Id);
        return true;
    }

    private async Task<bool> PersistBeforeSharedSlideMutationAsync()
    {
        if (string.IsNullOrWhiteSpace(_currentPath))
            return await SaveCoreAsync(forceSaveAs: true).ConfigureAwait(true);
        if (!IsDirty)
            return true;

        return await SaveCoreAsync().ConfigureAwait(true);
    }

    private static void RegenerateSlideIds(PresentationSlide slide)
    {
        slide.Id = Guid.NewGuid().ToString("N");
        slide.CreatedAt = DateTime.UtcNow.ToString("O");
        slide.UpdatedAt = slide.CreatedAt;

        foreach (var layer in slide.Layers)
        {
            layer.Id = Guid.NewGuid().ToString("N");

            if (layer.Fills != null)
            {
                foreach (var fill in layer.Fills)
                    fill.Id = Guid.NewGuid().ToString("N");
            }

            if (layer.Strokes != null)
            {
                foreach (var stroke in layer.Strokes)
                    stroke.Id = Guid.NewGuid().ToString("N");
            }

            if (layer.Effects != null)
            {
                foreach (var effect in layer.Effects)
                    effect.Id = Guid.NewGuid().ToString("N");
            }
        }

        if (slide.MediaCues != null)
        {
            foreach (var cue in slide.MediaCues)
                cue.Id = Guid.NewGuid().ToString("N");
        }

        foreach (SlideBuildStep buildStep in slide.BuildSteps)
            buildStep.Id = Guid.NewGuid().ToString("N");
    }

    private static bool AreEquivalent<T>(T current, T updated)
    {
        return string.Equals(
            JsonSerializer.Serialize(current, JsonOptions),
            JsonSerializer.Serialize(updated, JsonOptions),
            StringComparison.Ordinal);
    }
}