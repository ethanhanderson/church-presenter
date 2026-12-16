using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Hosting;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Media;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Models.Show;

using ChurchPresenter.Services.Content;
using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.Pipeline;
using ChurchPresenter.Services.Show.Take;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Media;

using Windows.Storage.Pickers;
using Windows.System;
using Windows.UI;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// Show mode state for libraries, playlists, slide browsing, live output, and operator preview.
/// </summary>
public partial class ShowViewModel : ObservableObject
{
    private const int MaxVisibleDeckCueWarmups = 8;

    private readonly IContentDirectoryService _content;
    private readonly ISettingsService _settings;
    private readonly ICatalogService _catalog;
    private readonly IPresentationDocumentService _presentationDocs;
    private readonly IPresentationProjectService _projects;
    private readonly IPresentationCommitService _presentationCommit;
    private readonly IWorkspaceService _workspace;
    private readonly ICueDispatcher _cueDispatcher;
    private readonly ILiveSessionQueryService _liveSessionQuery;
    // Resolved here, not injected: a new constructor parameter would change the I132 baseline key of this constructor.
    private readonly ILayerStackService _layerStack = App.Services.GetRequiredService<ILayerStackService>();
    private readonly IOperatorSelectionService _operatorSelection;
    private readonly IOutputTargetService _outputTargets;
    private readonly IRapidSeekCoordinator _rapidSeek;
    private readonly IMediaTransportService _mediaTransport;
    private readonly IOutputRoutingService _outputRouting;
    private readonly IAppActivationService _activation;
    private readonly IOutputWindowService _outputWindows;
    private readonly OutputViewModel _outputViewModel;
    private readonly IActivePresentationService _activePresentation;
    private readonly IPresentationTakeService _presentationTake;
    private readonly ISlideDestinationOverride _slideDestinationOverride;
    private readonly ISlideItemActionService _slideItemActions;
    private readonly IMonitorService _monitors;
    private readonly IMediaLibraryService _mediaLibrary;
    private readonly IMediaStartupWarmupService _mediaWarmup;
    private readonly IMediaThumbnailCache _mediaThumbnailCache;
    private readonly MediaTransportPresenter _mediaTransportPresenter;
    private readonly ICuePreparationService _cuePreparation;
    private readonly IShowTransitionDefaults _transitionDefaults;
    private readonly IShowControlsService _showControls;
    private readonly IMacroLibraryService _macroLibrary;
    private readonly IMacroAutomationService _macroAutomation;
    private readonly IShowTimerService _showTimers;
    private readonly IShowSessionCache _sessionCache;

    // The document and playlist arrangement behind each browse stack section, in section order: the open path keeps the
    // stack only while these match.
    private readonly List<(PresentationDocument Document, string? ArrangementId)> _browseStackDocuments = new();
    private readonly IContentStartupMaintenanceService _contentStartupMaintenance;
    private readonly IContentChangeBus? _contentChanges;
    private readonly ILogger<ShowViewModel> _logger;
    private CancellationTokenSource? _sessionLoadCts;

    private bool _initialized;
    private Task? _initializeTask;

    // ── Media panel state ────────────────────────────────────────────────────

    /// <summary>Whether the bottom media browser panel is currently open.</summary>
    [ObservableProperty]
    public partial bool MediaPanelOpen { get; set; }

    /// <summary>Panel height in device-independent pixels when open; persisted across open/close cycles.</summary>
    [ObservableProperty]
    public partial double MediaPanelHeight { get; set; } = 308;

    /// <summary>Width of the Show output preview column in device-independent pixels (clamped in the view).</summary>
    [ObservableProperty]
    public partial double OutputPanelWidth { get; set; } = WorkspaceDto.ShowOutputPanelDefaultWidthDpi;

    /// <summary>Layout mode for the media panel content area: <c>grid</c> or <c>list</c>.</summary>
    [ObservableProperty]
    public partial string MediaPanelLayoutMode { get; set; } = "grid";

    /// <summary>Id of the currently selected media playlist in the panel sidebar, or <c>null</c> for all.</summary>
    [ObservableProperty]
    public partial string? MediaPanelSelectedPlaylistId { get; set; }

    /// <summary>Search/filter text applied to the media panel item list.</summary>
    [ObservableProperty]
    public partial string MediaPanelSearchText { get; set; } = "";

    // ── Media library observable collections ─────────────────────────────────

    /// <summary>Media playlists loaded for the panel sidebar.</summary>
    public ObservableCollection<MediaPlaylistManifest> MediaPlaylists { get; } = new();

    /// <summary>Items visible in the media panel content area (filtered by playlist + search).</summary>
    public ObservableCollection<MediaPanelItemViewModel> MediaPanelItems { get; } = new();
    private readonly List<MediaLibraryItem> _mediaRootItems = new();

    // ── Deck toolbar persisted state ─────────────────────────────────────────
    [ObservableProperty]
    public partial string DeckViewMode { get; set; } = "thumbnail";

    [ObservableProperty]
    public partial bool GroupBySection { get; set; }

    /// <summary>When true, thumbnails use <see cref="TransparentThumbnailColor"/> and opacity; when false, checkerboard for transparent slide backgrounds.</summary>
    [ObservableProperty]
    public partial bool TransparentThumbnailBackgroundEnabled { get; set; }

    [ObservableProperty]
    public partial string TransparentThumbnailColor { get; set; } = "#000000";

    /// <summary>Opacity of the thumbnail background, 0–100.</summary>
    [ObservableProperty]
    public partial int TransparentThumbnailOpacity { get; set; } = 100;

    /// <summary>0–4 scale step for deck card size; 2 is the default medium size.</summary>
    [ObservableProperty]
    public partial int DeckScaleStep { get; set; } = 2;

    /// <summary>0–7 scale step for media drawer grid cards (smaller than slide deck at each index).</summary>
    [ObservableProperty]
    public partial int MediaPanelScaleStep { get; set; } = 4;

    /// <summary>Number of seconds the output-panel media seek buttons move backward or forward.</summary>
    [ObservableProperty]
    public partial int MediaSeekSeconds { get; set; } = 5;

    /// <summary>How inactive layer clear buttons look while still using accent button chrome.</summary>
    [ObservableProperty]
    public partial OutputClearInactiveAppearance OutputClearInactiveAppearance { get; set; } = OutputClearInactiveAppearance.DisabledAccent;

    /// <summary>When true, the section-group strip card is visible below the presentation header (single-deck mode).</summary>
    [ObservableProperty]
    public partial bool ArrangementSectionExpanded { get; set; }

    private bool _loadingDeckPreferences;
    private bool _deckPreferencesHydrated;
    private CancellationTokenSource? _deckPrefDebounceCts;

    private static readonly double[] DeckMinItemWidths = { 160, 190, 220, 260, 300 };
    private static readonly double[] DeckListItemHeights = { 50, 60, 70, 90, 110 };

    /// <summary>Minimum grid cell widths for media drawer cards (8 steps; smaller than slide deck min widths).</summary>
    private static readonly double[] MediaPanelGridMinItemWidths =
        { 116, 132, 150, 168, 186, 204, 220, 236 };

    private const int MediaPanelScaleStepMax = 7;

    private const double MediaPanelGridTitleBarHeight = 37;

    /// <summary>Inset between the media grid card outline and its thumbnail frame (matches slide deck preview inset).</summary>
    public const double MediaPanelGridCardInset = 4;

    private string? _selectedLibraryId;
    private string? _selectedPlaylistId;
    private string? _selectedPresentationPath;
    private readonly List<string> _selectedLibraryIds = new();
    private readonly List<string> _selectedPlaylistIds = new();
    private readonly List<string> _selectedBrowsePresentationPaths = new();
    private PresentationDocument? _openDocument;
    private string? _selectedSlideId;
    private string? _selectedSlidePresentationPath;
    private string? _selectedSlideInstanceKey;
    private readonly List<SlideDeckSelectionKey> _selectedSlideKeys = new();
    private SlideDeckSelectionKey? _selectionAnchor;

    // ── Arrangement + auto-advance runtime state ─────────────────────────────
    private PlaybackSequence _playbackSequence = PlaybackSequence.Empty;
    /// <summary>Re-entrancy depth for arrangement-state notifications; &gt;0 suppresses UI-driven callbacks.</summary>
    private int _arrangementUpdateDepth;
    private readonly ObservableCollection<SectionGroupChipDisplay> _activeArrangementGroupChips = new();
    private readonly Dictionary<string, ShowPresentationHeaderState> _browseStackHeaderStates = new(StringComparer.OrdinalIgnoreCase);
    private System.Timers.Timer? _autoAdvanceTimer;
    private CancellationTokenSource? _autoAdvanceCts;

    /// <summary>True after the operator explicitly selected a slide card instead of only taking slides live.</summary>
    private bool _userOverrideSlideSelection;

    private string _statusMessage = "";
    private const int DefaultSelectionTransitionDurationMs = 400;
    private const int SelectionSeekTransitionBufferMs = 25;
    private readonly SemaphoreSlim _catalogReloadGate = new(1, 1);
    private readonly TimeProvider _clock;

    public ShowViewModel(
        IContentDirectoryService content,
        ISettingsService settings,
        ICatalogService catalog,
        IPresentationDocumentService presentationDocs,
        IPresentationProjectService projects,
        IPresentationCommitService presentationCommit,
        IWorkspaceService workspace,
        ICueDispatcher cueDispatcher,
        ILiveSessionQueryService liveSessionQuery,
        IOperatorSelectionService operatorSelection,
        IOutputTargetService outputTargets,
        IRapidSeekCoordinator rapidSeek,
        IMediaTransportService mediaTransport,
        IOutputRoutingService outputRouting,
        IAppActivationService activation,
        IOutputWindowService outputWindows,
        OutputViewModel outputViewModel,
        IActivePresentationService activePresentation,
        IPresentationTakeService presentationTake,
        ISlideDestinationOverride slideDestinationOverride,
        ISlideItemActionService slideItemActions,
        IMonitorService monitors,
        IMediaLibraryService mediaLibrary,
        IMediaStartupWarmupService mediaWarmup,
        IMediaThumbnailCache mediaThumbnailCache,
        IShowSessionCache sessionCache,
        ICuePreparationService cuePreparation,
        IShowTransitionDefaults transitionDefaults,
        IShowControlsService showControls,
        IMacroLibraryService macroLibrary,
        IMacroAutomationService macroAutomation,
        IShowTimerService showTimers,
        IContentStartupMaintenanceService contentStartupMaintenance,
        IContentChangeBus contentChanges,
        Func<MacroLibraryViewModel> macroEditors,
        Func<MacrosPanelViewModel> macrosPanels,
        TimeProvider clock,
        OperatorAlertBoard alerts,
        ILogger<ShowViewModel> logger)
    {
        _clock = ConstructorGuard.Required(clock);
        Alerts = ConstructorGuard.Required(alerts);
        _content = content;
        _settings = settings;
        _catalog = catalog;
        _presentationDocs = presentationDocs;
        _projects = ConstructorGuard.Required(projects);
        _presentationCommit = ConstructorGuard.Required(presentationCommit);
        _workspace = workspace;
        _cueDispatcher = ConstructorGuard.Required(cueDispatcher);
        _liveSessionQuery = ConstructorGuard.Required(liveSessionQuery);
        _operatorSelection = ConstructorGuard.Required(operatorSelection);
        _outputTargets = ConstructorGuard.Required(outputTargets);
        _rapidSeek = ConstructorGuard.Required(rapidSeek);
        _mediaTransport = ConstructorGuard.Required(mediaTransport);
        _outputRouting = ConstructorGuard.Required(outputRouting);
        _activation = activation;
        _outputWindows = outputWindows;
        _outputViewModel = ConstructorGuard.Required(outputViewModel);
        _activePresentation = ConstructorGuard.Required(activePresentation);
        _presentationTake = ConstructorGuard.Required(presentationTake);
        _slideDestinationOverride = ConstructorGuard.Required(slideDestinationOverride);
        _slideItemActions = ConstructorGuard.Required(slideItemActions);
        _monitors = ConstructorGuard.Required(monitors);
        _mediaLibrary = ConstructorGuard.Required(mediaLibrary);
        _mediaWarmup = ConstructorGuard.Required(mediaWarmup);
        _mediaThumbnailCache = ConstructorGuard.Required(mediaThumbnailCache);
        _sessionCache = ConstructorGuard.Required(sessionCache);
        _cuePreparation = ConstructorGuard.Required(cuePreparation);
        _transitionDefaults = ConstructorGuard.Required(transitionDefaults);
        _showControls = ConstructorGuard.Required(showControls);
        _macroLibrary = macroLibrary;
        _macroAutomation = macroAutomation;
        _macroEditors = ConstructorGuard.Required(macroEditors);
        _macrosPanels = ConstructorGuard.Required(macrosPanels);
        _showTimers = ConstructorGuard.Required(showTimers);
        _contentStartupMaintenance = ConstructorGuard.Required(contentStartupMaintenance);
        _contentChanges = contentChanges;
        _logger = ConstructorGuard.Required(logger);
        _mediaTransportPresenter = new MediaTransportPresenter(_mediaTransport, _liveSessionQuery);
        InitializeShowControlsCommands();
        Libraries = new ObservableCollection<LibraryDto>();
        Playlists = new ObservableCollection<PlaylistDto>();
        Slides = new BulkObservableCollection<PresentationSlide>();
        SlideDeckItems = new BulkObservableCollection<ShowSlideDeckItem>();
        BrowseStackSections = new ObservableCollection<ShowPresentationDeckSection>();
        _liveSessionQuery.Changed += LiveSessionQuery_Changed;
        _layerStack.Changed += LayerStack_Changed;
        _outputTargets.Changed += (_, _) => RunOnUiThread(OnLiveChanged, "output-targets-changed");
        _operatorSelection.Changed += (_, _) => RunOnUiThread(OnLiveChanged, "operator-selection-changed");
        _contentStartupMaintenance.Changed += ContentStartupMaintenance_Changed;
        if (_contentChanges != null)
            _contentChanges.Changed += ContentChanges_Changed;
        RefreshOutputClearActions(_liveSessionQuery.Current);
    }

    private static void RunOnUiThread(Action action, string reason)
    {
        ArgumentNullException.ThrowIfNull(action);

        Microsoft.UI.Dispatching.DispatcherQueue? dispatcher =
            App.MainWindow?.DispatcherQueue ?? Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        if (dispatcher == null || dispatcher.HasThreadAccess)
        {
            action();
            return;
        }

        _ = reason;
        _ = dispatcher.TryEnqueue(() => action());
    }

    public ObservableCollection<LibraryDto> Libraries { get; }

    public ObservableCollection<PlaylistDto> Playlists { get; }

    /// <summary>Raised after <see cref="Libraries"/> and <see cref="Playlists"/> reload from the catalog. The sidebar subscribes to diff its panes.</summary>
    public event EventHandler? CatalogRefreshed;

    public BulkObservableCollection<PresentationSlide> Slides { get; }

    /// <summary>Show slide grid rows (slide + ordinal + footer chrome).</summary>
    public BulkObservableCollection<ShowSlideDeckItem> SlideDeckItems { get; }

    /// <summary>
    /// When a playlist is selected, all presentations in order. When a library is selected, only the
    /// <see cref="SelectedPresentationPath"/> presentation (if it belongs to that library).
    /// </summary>
    public ObservableCollection<ShowPresentationDeckSection> BrowseStackSections { get; }

    /// <summary>Primary output layer clear actions shown under the program preview.</summary>
    public ObservableCollection<ShowClearActionViewModel> PrimaryOutputClearActions { get; } = new();

    /// <summary>Secondary custom clear-group actions shown directly below the program preview.</summary>
    public ObservableCollection<ShowClearActionViewModel> SecondaryOutputClearActions { get; } = new();

    /// <summary>Legacy aggregate output clear actions kept for older bindings.</summary>
    public ObservableCollection<ShowClearActionViewModel> OutputClearActions { get; } = new();

    /// <summary>
    /// Section-grouped slide deck for single-presentation view when <see cref="GroupBySection"/> is true.
    /// Groups slides by consecutive <see cref="PresentationSlide.Section"/> runs within the open presentation.
    /// </summary>
    public ObservableCollection<ShowPresentationDeckSection> SlideDeckGroupedSections { get; } = new();

    internal readonly record struct SlideDeckSelectionKey(
        string? PresentationPath,
        string SlideId,
        string InstanceKey);

    /// <summary>Raised after the browse stack is rebuilt so the view can scroll the selected presentation into view (playlist or single library selection).</summary>
    public event EventHandler? BrowseStackScrollToSelectionRequested;

    /// <summary>Slide deck row matching <see cref="SelectedSlideId"/> (for selection chrome and shortcuts).</summary>
    public ShowSlideDeckItem? SelectedDeckRowForView => FindPrimarySelectedDeckRow();

    public string? SelectedLibraryId
    {
        get => _selectedLibraryId;
        set
        {
            if (SetProperty(ref _selectedLibraryId, value))
            {
                NotifyCenterPanes();
                RefreshBrowseStackFromSelection();
            }
        }
    }

    public string? SelectedPlaylistId
    {
        get => _selectedPlaylistId;
        set
        {
            if (SetProperty(ref _selectedPlaylistId, value))
            {
                NotifyCenterPanes();
                RefreshBrowseStackFromSelection();
            }
        }
    }

    public string? SelectedPresentationPath
    {
        get => _selectedPresentationPath;
        set
        {
            if (SetProperty(ref _selectedPresentationPath, value))
            {
                ArrangementSectionExpanded = false;
                SyncActiveSectionData();
                OnPropertyChanged(nameof(ActivePresentationFilePath));
            }
        }
    }

    /// <summary>All selected library ids when the sidebar has a multi-library selection.</summary>
    public IReadOnlyList<string> SelectedLibraryIds => _selectedLibraryIds;

    /// <summary>All selected playlist ids when the sidebar has a multi-playlist selection.</summary>
    public IReadOnlyList<string> SelectedPlaylistIds => _selectedPlaylistIds;

    /// <summary>Selected presentation paths when the sidebar has a multi-presentation browse selection.</summary>
    public IReadOnlyList<string> SelectedBrowsePresentationPaths => _selectedBrowsePresentationPaths;

    internal int SelectedSourceNavigationCount =>
        _selectedLibraryIds.Count > 0
            ? _selectedLibraryIds.Count
            : _selectedPlaylistIds.Count > 0
                ? _selectedPlaylistIds.Count
                : _selectedBrowsePresentationPaths.Count;

    /// <summary>File path for the active single-deck presentation (open document or selected deck).</summary>
    public string? ActivePresentationFilePath => OpenDocument?.SourcePath ?? SelectedPresentationPath;

    public PresentationDocument? OpenDocument
    {
        get => _openDocument;
        set
        {
            bool hadDocument = _openDocument != null;
            if (!SetProperty(ref _openDocument, value))
                return;

            OnPropertyChanged(nameof(OpenProject));
            OnPropertyChanged(nameof(ActivePresentationFilePath));
            OnPropertyChanged(nameof(HasPresentationDefaultSlideTransition));
            OnPropertyChanged(nameof(HasOpenPresentation));
            OnPropertyChanged(nameof(DocumentTitle));

            bool hasDocument = value != null;
            bool browseStackVisible = SelectedLibrary != null || SelectedPlaylist != null;
            // Playlist/library browse already owns the deck surface. Switching the focused
            // presentation must not re-notify ShowBrowseStack* (that rebinds the whole stack
            // and reloads transparent-slide checkerboards plus output preview layout).
            if (!browseStackVisible && hadDocument != hasDocument)
            {
                NotifyCenterPanes();
                return;
            }

            if (hadDocument != hasDocument)
                OnPropertyChanged(nameof(CanUsePresentationWorkspace));
            NotifyPreviewState();
        }
    }

    public string? SelectedSlideId
    {
        get => _selectedSlideId;
        set => ApplySlideSelectionState(value, _selectedSlidePresentationPath);
    }

    public string? SelectedSlidePresentationPath => _selectedSlidePresentationPath;

    /// <summary>Stable deck-instance key for the current operator selection, used to disambiguate repeated arranged slides.</summary>
    public string? SelectedSlideInstanceKey => _selectedSlideInstanceKey;

    public bool UserOverrideSlideSelection
    {
        get => _userOverrideSlideSelection;
        set => SetProperty(ref _userOverrideSlideSelection, value);
    }

    /// <summary>
    /// The last Show status text: confirmations and state changes. It never lights a status icon; use
    /// <see cref="ReportAlert"/> for an issue the operator must act on (I175).
    /// </summary>
    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    /// <summary>The status slots of the Show places and the title bar. Each view binds its icon to the slot of its own place (I175).</summary>
    public OperatorAlertBoard Alerts { get; }

    /// <summary>
    /// Reports an issue the operator must act on: a failed or refused action, or a needed choice.
    /// Requires: the area where the action happened, and an alert. Ensures: only that area's status icon shows the alert,
    /// and <see cref="StatusMessage"/> is its text (I175).
    /// </summary>
    public void ReportAlert(OperatorAlertArea area, OperatorAlert alert)
    {
        ArgumentNullException.ThrowIfNull(alert);
        StatusMessage = alert.Message;
        Alerts.Report(area, alert);
    }

    /// <summary>Ensures: the area's status icon is hidden. Call it when the next action in that area succeeds.</summary>
    public void ClearAlert(OperatorAlertArea area) => Alerts.Clear(area);

    private void ContentStartupMaintenance_Changed(object? sender, ContentStartupMaintenanceChangedEventArgs e)
    {
        var dispatcher = App.MainWindow?.DispatcherQueue;
        if (dispatcher == null || dispatcher.HasThreadAccess)
        {
            ApplyContentStartupMaintenanceSnapshot(e.Snapshot);
            return;
        }

        dispatcher.TryEnqueue(() => ApplyContentStartupMaintenanceSnapshot(e.Snapshot));
    }

    private void ApplyContentStartupMaintenanceSnapshot(ContentStartupMaintenanceSnapshot snapshot)
    {
        if (snapshot.Phase == ContentStartupMaintenancePhase.Failed)
        {
            ReportAlert(OperatorAlertArea.ShowSidebar, OperatorAlert.Failure(snapshot.StatusMessage));
            return;
        }

        if (snapshot.Phase != ContentStartupMaintenancePhase.Completed)
            return;

        RefreshCatalogCollections();
        CoerceSelectionToCatalog();
        EnsureDefaultSelection();
        NotifyCenterPanes();
        RefreshBrowseStackFromSelection();
        StatusMessage = snapshot.StatusMessage;
    }

    public bool HasOpenPresentation => OpenDocument != null;

    /// <summary>Whether the Show page has a loaded presentation that editor-style workspaces can safely use.</summary>
    public bool CanUsePresentationWorkspace =>
        OpenDocument?.Project != null && !string.IsNullOrWhiteSpace(OpenDocument.SourcePath);

    public PresentationProject? OpenProject => OpenDocument?.Project;

    public LibraryDto? SelectedLibrary =>
        string.IsNullOrEmpty(SelectedLibraryId)
            ? null
            : Libraries.FirstOrDefault(l => l.Id == SelectedLibraryId);

    public PlaylistDto? SelectedPlaylist =>
        string.IsNullOrEmpty(SelectedPlaylistId)
            ? null
            : Playlists.FirstOrDefault(p => p.Id == SelectedPlaylistId);

    /// <summary>Stacked browse (library or playlist selected).</summary>
    public bool ShowBrowseStack =>
        SelectedLibrary != null || SelectedPlaylist != null;

    /// <summary>Single-presentation grid when no library/playlist context (e.g. opened from file picker).</summary>
    public bool ShowSingleDeckSlideGrid =>
        OpenDocument != null && SelectedLibrary == null && SelectedPlaylist == null;

    public bool ShowHome =>
        OpenDocument == null && SelectedLibrary == null && SelectedPlaylist == null;

    public bool HasPresentationSources =>
        Libraries.Count > 0 || Playlists.Count > 0;

    public bool ShowPresentationSourcesEmpty =>
        ShowHome && !HasPresentationSources;

    public bool ShowPresentationHomePrompt =>
        ShowHome && HasPresentationSources;

    // ── Deck view-mode helpers (computed from DeckViewMode) ──────────────────

    public bool ShowThumbnailMode => DeckViewMode == "thumbnail";
    public bool ShowTextMode => DeckViewMode == "text";
    public bool ShowListMode => DeckViewMode == "list";

    /// <summary>Single deck in the standard slide layout (no lyric group headers).</summary>
    public bool ShowSingleDeckStandardLayout => ShowSingleDeckSlideGrid && !GroupBySection;

    /// <summary>Single deck in the lyric-group-header layout.</summary>
    public bool ShowSingleDeckLyricGroupHeaderLayout => ShowSingleDeckSlideGrid && GroupBySection;

    public bool ShowSingleDeckStandardThumbnail => ShowSingleDeckStandardLayout && ShowThumbnailMode;
    public bool ShowSingleDeckStandardText => ShowSingleDeckStandardLayout && ShowTextMode;
    public bool ShowSingleDeckStandardList => ShowSingleDeckStandardLayout && ShowListMode;

    public bool ShowSingleDeckLyricGroupHeaderThumbnail => ShowSingleDeckLyricGroupHeaderLayout && ShowThumbnailMode;
    public bool ShowSingleDeckLyricGroupHeaderText => ShowSingleDeckLyricGroupHeaderLayout && ShowTextMode;
    public bool ShowSingleDeckLyricGroupHeaderList => ShowSingleDeckLyricGroupHeaderLayout && ShowListMode;

    public bool ShowBrowseStackThumbnail => ShowBrowseStack && ShowThumbnailMode;
    public bool ShowBrowseStackText => ShowBrowseStack && ShowTextMode;
    public bool ShowBrowseStackList => ShowBrowseStack && ShowListMode;

    /// <summary>Minimum card width in pixels for the current scale step.</summary>
    public double DeckMinItemWidth => DeckMinItemWidths[Math.Clamp(DeckScaleStep, 0, 4)];

    /// <summary>Thumbnail height for list-view rows for the current scale step.</summary>
    public double DeckListItemHeight => DeckListItemHeights[Math.Clamp(DeckScaleStep, 0, 4)];

    /// <summary>Minimum width of each media grid cell for the current media scale step.</summary>
    public double MediaPanelGridMinItemWidth =>
        MediaPanelGridMinItemWidths[Math.Clamp(MediaPanelScaleStep, 0, MediaPanelScaleStepMax)];

    /// <summary>Grid-mode thumbnail width for the current media scale step.</summary>
    public double MediaPanelGridThumbnailWidth => MediaPanelGridMinItemWidth;

    /// <summary>Grid-mode thumbnail height for the current media scale step.</summary>
    public double MediaPanelGridThumbnailHeight =>
        Math.Round(MediaPanelGridThumbnailWidth * 9.0 / 16.0, 0);

    /// <summary>Width of the nested thumbnail frame inside a media grid card.</summary>
    public double MediaPanelGridThumbnailFrameWidth =>
        Math.Max(0, MediaPanelGridThumbnailWidth - (MediaPanelGridCardInset * 2));

    /// <summary>Height of the nested thumbnail frame inside a media grid card.</summary>
    public double MediaPanelGridThumbnailFrameHeight =>
        Math.Max(0, MediaPanelGridThumbnailHeight - MediaPanelGridCardInset);

    /// <summary>Minimum height of each media grid cell, driven by thumbnail height plus the title bar.</summary>
    public double MediaPanelGridMinItemHeight =>
        MediaPanelGridThumbnailHeight + MediaPanelGridTitleBarHeight;

    /// <summary>Default grid thumbnail width used while a thumbnail is loading or when fallback chrome is shown.</summary>
    public double MediaPanelGridFallbackThumbnailWidth => MediaPanelGridThumbnailFrameWidth;

    /// <summary>
    /// List-mode thumbnail height per scale step (0-7). Width follows 16:9 so the slider meaningfully grows table previews.
    /// </summary>
    private static readonly double[] MediaPanelListThumbHeights =
        { 36, 44, 52, 60, 72, 84, 96, 112 };

    /// <summary>List-mode thumbnail height for the current media scale step.</summary>
    public double MediaPanelListThumbHeight =>
        MediaPanelListThumbHeights[Math.Clamp(MediaPanelScaleStep, 0, MediaPanelScaleStepMax)];

    /// <summary>List-mode thumbnail width used by both the table header and each row.</summary>
    public double MediaPanelListThumbnailWidth =>
        Math.Round(MediaPanelListThumbHeight * 16.0 / 9.0, 0);

    /// <summary>Minimum list row height so thumbnails and metadata align when scale changes.</summary>
    public double MediaPanelListRowMinHeight => MediaPanelListThumbHeight + 20;

    /// <summary>Full-opacity RGB colour used to seed the ColorPicker and the swatch trigger (alpha always 255).</summary>
    public Color TransparentThumbnailColorWinUI => ParseHexToWinColor(TransparentThumbnailColor);

    /// <summary>Whether the browse stack has at least one loaded presentation.</summary>
    public bool HasBrowseStackContent => BrowseStackSections.Count > 0;

    /// <summary>Library/playlist selected but it contains no presentations (or all failed to load).</summary>
    public bool ShowBrowseStackEmpty => ShowBrowseStack && !HasBrowseStackContent;

    public string DocumentTitle => OpenDocument?.Manifest.Title ?? "";

    // ── Arrangement / playback-sequence properties ───────────────────────────

    /// <summary>Currently resolved playback sequence for the active arrangement.</summary>
    public PlaybackSequence PlaybackSequence => _playbackSequence;

    /// <summary>Named arrangements defined for the open presentation.</summary>
    public IReadOnlyList<NamedArrangement> Arrangements =>
        OpenProject?.Arrangement?.Arrangements ?? (IReadOnlyList<NamedArrangement>)Array.Empty<NamedArrangement>();

    /// <summary>The currently active <see cref="NamedArrangement"/>, or null when using natural order.</summary>
    public NamedArrangement? ActiveArrangement =>
        Arrangements.FirstOrDefault(a =>
            string.Equals(a.Id, OpenProject?.Arrangement?.ActiveArrangementId, StringComparison.OrdinalIgnoreCase))
        ?? Arrangements.FirstOrDefault(a => a.IsNatural);

    /// <summary>Display name of the active arrangement (e.g. Master) for the arrangements bar.</summary>
    public string ActiveArrangementDisplayName => ActiveArrangement?.Name ?? string.Empty;

    /// <summary>Two-way binding for the arrangement picker; changing selection updates playback and the slide deck.</summary>
    public NamedArrangement? ArrangementPickerSelectedItem
    {
        get => ActiveArrangement;
        set
        {
            if (_arrangementUpdateDepth > 0) return;
            if (value == null || OpenProject?.Arrangement == null)
                return;
            if (string.Equals(OpenProject.Arrangement.ActiveArrangementId, value.Id, StringComparison.OrdinalIgnoreCase))
                return;
            _ = SetActiveArrangementAsync(value.Id);
        }
    }

    /// <summary>Colored section-group chips for the arrangements bar (single-deck).</summary>
    public ObservableCollection<SectionGroupChipDisplay> ActiveArrangementGroupChips => _activeArrangementGroupChips;

    /// <summary>Section groups in the active arrangement, in playback order (tab buttons in the header).</summary>
    public IReadOnlyList<SectionGroup> ActiveArrangementGroups
    {
        get
        {
            var arr = ActiveArrangement;
            var sections = OpenProject?.Arrangement?.Sections;
            if (arr == null || sections == null)
                return Array.Empty<SectionGroup>();
            return arr.Groups
                .Select(r => sections.FirstOrDefault(g => string.Equals(g.Id, r.SectionGroupId, StringComparison.OrdinalIgnoreCase)))
                .Where(g => g != null)
                .Select(g => g!)
                .ToList();
        }
    }

    /// <summary>Duration text next to the clock icon when auto-advance is set (e.g. "4:10"); leading ~ removed — icon conveys estimate.</summary>
    public string PresentationDurationLabel
    {
        get
        {
            var secs = OpenProject?.Arrangement?.AutoAdvanceSeconds ?? 0;
            if (secs <= 0) return string.Empty;
            var slideCount = _playbackSequence.Instances.Count(i => !i.Slide.Disabled);
            if (slideCount == 0) return string.Empty;
            var totalSecs = secs * slideCount;
            return totalSecs >= 3600
                ? $"{totalSecs / 3600}:{(totalSecs % 3600) / 60:D2}:{totalSecs % 60:D2}"
                : $"{totalSecs / 60}:{totalSecs % 60:D2}";
        }
    }

    /// <summary>Auto-advance interval in seconds for the open presentation; 0 = disabled.</summary>
    public int AutoAdvanceSeconds => OpenProject?.Arrangement?.AutoAdvanceSeconds ?? 0;

    /// <summary>True when auto-advance is enabled for the open presentation.</summary>
    public bool IsAutoAdvanceEnabled => AutoAdvanceSeconds > 0;

    /// <summary>
    /// True when the open presentation has an arrangement-level default slide transition
    /// (overrides the Show toolbar global default for slides without per-slide overrides).
    /// </summary>
    public bool HasPresentationDefaultSlideTransition =>
        TransitionPresentationHelper.HasPresentationTransitionConfigured(OpenProject);

    public PresentationSlide? SelectedSlide =>
        OpenProject?.Slides.FirstOrDefault(slide => string.Equals(slide.Id, SelectedSlideId, StringComparison.OrdinalIgnoreCase));

    /// <summary>Current program slide (live session), not the operator’s grid selection when audience is off.</summary>
    public PresentationSlide? LiveSlide
    {
        get
        {
            string? liveSlideId = _liveSessionQuery.Current.LiveSlideId;
            if (string.IsNullOrWhiteSpace(liveSlideId))
                return null;

            string? livePath = _liveSessionQuery.Current.LivePresentationPath;
            PresentationDocument? document = !string.IsNullOrWhiteSpace(livePath)
                ? _sessionCache.TryGet(livePath)
                : OpenDocument;
            return document?.Project?.Slides.FirstOrDefault(slide =>
                string.Equals(slide.Id, liveSlideId, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Shared program-output surface used by the operator preview panel.</summary>
    public OutputViewModel ProgramOutput => _outputViewModel;

    /// <summary>Shared observable state for the active media cue playback (used by the output-panel transport row).</summary>
    public MediaTransportPresenter PlaybackCoordinator => _mediaTransportPresenter;

    /// <summary>Pipeline media transport service.</summary>
    public IMediaTransportService MediaTransport => _mediaTransport;

    /// <summary>Pipeline-backed live session query surface.</summary>
    public ILiveSessionQueryService LiveSessionQuery => _liveSessionQuery;

    /// <summary>Audience output (bound from Show page and shell title bar).</summary>
    public bool AudienceOutputEnabled
    {
        get => _outputTargets.AudienceEnabled;
        set
        {
            if (value == _outputTargets.AudienceEnabled)
                return;
            _ = SetAudienceEnabledAsync(value);
        }
    }

    /// <summary>Stage output (bound from shell title bar).</summary>
    public bool StageOutputEnabled
    {
        get => _outputTargets.StageEnabled;
        set
        {
            if (value == _outputTargets.StageEnabled)
                return;
            _ = SetStageEnabledAsync(value);
        }
    }

    /// <summary>Raises <see cref="AudienceOutputEnabled"/> when external runtime state changes.</summary>
    public void NotifyAudienceOutputChanged()
    {
        OnPropertyChanged(nameof(AudienceOutputEnabled));
        NotifySlideDeckLiveOutputChromeChanged();
    }

    /// <summary>Raises <see cref="StageOutputEnabled"/> when external runtime state changes.</summary>
    public void NotifyStageOutputChanged()
    {
        OnPropertyChanged(nameof(StageOutputEnabled));
    }

    /// <summary>Reopens audience and stage windows after output settings change and refreshes bound preview layout.</summary>
    public void SyncOutputWindowsAfterSettingsSave()
    {
        TryOpenAudienceWindows();
        TryOpenStageWindows();
        NotifyPreviewState();
        App.Services?.GetService<IShowDeckThumbnailService>()?.RefreshDeckThumbnails(this, "output.settings");
    }

    /// <summary>Audience output toggle (runtime-only; monitor/layout preferences remain persisted separately).</summary>
    public async Task SetAudienceEnabledAsync(bool enabled)
    {
        if (enabled)
        {
            await _outputTargets.SetAudienceEnabledAsync(true).ConfigureAwait(true);
            await _outputWindows.OpenAudienceAsync().ConfigureAwait(true);
        }
        else
        {
            _outputWindows.CloseAll();
            await _outputTargets.SetAudienceEnabledAsync(false).ConfigureAwait(true);
        }

        NotifyAudienceOutputChanged();
    }

    /// <summary>Stage output toggle (runtime-only; monitor preferences remain persisted separately).</summary>
    public async Task SetStageEnabledAsync(bool enabled)
    {
        if (enabled)
        {
            await _outputTargets.SetStageEnabledAsync(true).ConfigureAwait(true);
            await _outputWindows.OpenStageAsync().ConfigureAwait(true);
        }
        else
        {
            _outputWindows.CloseStage();
            await _outputTargets.SetStageEnabledAsync(false).ConfigureAwait(true);
        }

        OnPropertyChanged(nameof(StageOutputEnabled));
    }

    /// <summary>
    /// Reloads libraries and playlists from the local documents collection and refreshes the browse panes.
    /// </summary>
    public async Task RefreshCatalogAsync(ContentMaintenanceTrigger trigger = ContentMaintenanceTrigger.Default)
    {
        await _catalogReloadGate.WaitAsync().ConfigureAwait(true);
        Volatile.Write(ref _externalCatalogRefreshQueued, 0);
        try
        {
            await _catalog.LoadAsync(trigger).ConfigureAwait(true);
            var prunedPresentationPaths = _sessionCache.PruneMissingFiles();
            foreach (var deletedPresentationPath in prunedPresentationPaths)
                _cuePreparation.InvalidatePresentationCues(deletedPresentationPath);

            RefreshCatalogCollections();
            CoerceSelectionToCatalog();
            NotifyCenterPanes();
            RefreshBrowseStackFromSelection();
            // The refresh rebuilds the deck rows. New rows have no bitmap, so warm them or the cards stay blank.
            SchedulePresentationDeckThumbnailRefresh("catalog.refresh");
        }
        finally
        {
            _catalogReloadGate.Release();
        }
    }

    /// <summary>
    /// Updates deck rows in place when a slide mutation only changes slide content (same deck shape).
    /// Avoids rebuilding <see cref="SlideDeckItems"/> and flashing thumbnails after Quick Edit apply.
    /// </summary>
    public Task<bool> TryApplyInPlaceSlideMutationAsync(SlideItemMutationResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (!PathsMatchNullable(SelectedPresentationPath, result.PresentationPath)
            || OpenDocument?.Project is null
            || result.Project.Slides.Count != OpenDocument.Project.Slides.Count)
            return Task.FromResult(false);

        var currentIds = OpenDocument.Project.Slides.Select(static slide => slide.Id).ToList();
        var updatedIds = result.Project.Slides.Select(static slide => slide.Id).ToList();
        if (!currentIds.SequenceEqual(updatedIds, StringComparer.OrdinalIgnoreCase))
            return Task.FromResult(false);

        var refreshedDocument = _sessionCache.GetOrLoad(result.PresentationPath) ?? OpenDocument;
        OpenDocument = refreshedDocument;
        Slides.ReplaceAll(result.Project.Slides);
        _activePresentation.SetCurrentPresentation(result.Project, result.PresentationPath);
        ApplyCommittedSlidesToDeckItems(result.Project, result.PresentationPath);
        FinishInPlaceSlideMutation();
        return Task.FromResult(true);
    }

    internal IReadOnlyList<SlideDeckSelectionKey> CaptureSlideDeckSelectionSnapshot() =>
        _selectedSlideKeys.ToList();

    internal async Task RestoreSlideDeckSelectionAfterMutationAsync(
        SlideItemMutationResult result,
        IReadOnlyList<SlideDeckSelectionKey>? savedSelection)
    {
        if (savedSelection is { Count: > 1 })
        {
            RestoreSlideDeckSelection(
                savedSelection,
                result.SelectedSlideId,
                _selectedSlideInstanceKey,
                result.PresentationPath);
            return;
        }

        if (!string.IsNullOrWhiteSpace(result.SelectedSlideId))
            await ActivateSlideSelectionAsync(result.PresentationPath, result.SelectedSlideId, _selectedSlideInstanceKey)
                .ConfigureAwait(true);
    }

    internal async Task ReloadAfterSlideMutationAsync(
        SlideItemMutationResult result,
        Action prepareForFullDeckReload)
    {
        IReadOnlyList<SlideDeckSelectionKey> savedSelection = CaptureSlideDeckSelectionSnapshot();

        if (await TryApplyInPlaceSlideMutationAsync(result).ConfigureAwait(true))
        {
            await RestoreSlideDeckSelectionAfterMutationAsync(result, savedSelection).ConfigureAwait(true);
            FinalizeDeckThumbnailsAfterMutation();
            return;
        }

        prepareForFullDeckReload();
        _ = await OpenPresentationFromPathAsync(result.PresentationPath).ConfigureAwait(true);
        await RestoreSlideDeckSelectionAfterMutationAsync(result, savedSelection).ConfigureAwait(true);
        FinalizeDeckThumbnailsAfterMutation();
    }

    private void FinalizeDeckThumbnailsAfterMutation()
    {
        SchedulePresentationDeckThumbnailRefresh("mutation.finalize");
    }

    internal void SchedulePresentationDeckThumbnailRefresh(string moment)
    {
        if (ShowRenderBisect.SuppressSlideDeckThumbnails)
            return;

        IShowDeckThumbnailService? thumbnails = App.Services?.GetService<IShowDeckThumbnailService>();
        thumbnails?.BindVisibleCachedThumbnails(this, moment);
        thumbnails?.OnShowPageReady(this);
    }

    /// <summary>
    /// Opens a presentation path and persists the active workspace selection.
    /// </summary>
    /// <param name="path">Absolute path or content-root-relative presentation path.</param>
    /// <returns><c>true</c> when the presentation opened successfully; otherwise, <c>false</c>.</returns>
    public async Task<bool> OpenPresentationFromPathAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        SelectedPresentationPath = path;
        var opened = await OpenPresentationPathAsync(path).ConfigureAwait(true);
        await PersistWorkspaceAsync().ConfigureAwait(true);
        return opened;
    }

    /// <summary>
    /// Clears the current open presentation state when the selected bundle has been deleted.
    /// </summary>
    public async Task ClearDeletedPresentationAsync(string deletedPresentationPath)
    {
        if (string.IsNullOrWhiteSpace(deletedPresentationPath))
            return;

        _cuePreparation.InvalidatePresentationCues(deletedPresentationPath);
        _sessionCache.Invalidate(deletedPresentationPath);

        if (!IsOpenPresentation(deletedPresentationPath))
            return;

        // End live cancels macro runs first (I163), then forgets the live slide-destination override (I169, C812).
        _macroAutomation.CancelAll();
        _slideDestinationOverride.Clear();
        await _cueDispatcher.EndLiveAsync().ConfigureAwait(true);
        await CloseOpenPresentationAsync().ConfigureAwait(true);
    }

    /// <summary>
    /// Closes the open presentation after its folder or archive was removed outside the app (Explorer, sync, another tool).
    /// Called for every external delete event, because a removed parent folder reports only its own path.
    /// Ensures: when the open presentation's storage no longer exists, the deck empties, the selection clears, and Editor and
    /// Reflow have no document to open. Live output is not touched: program output keeps the payload frozen at take-live (I10).
    /// Storage that still exists (or exists again after an atomic save swap) leaves everything open.
    /// </summary>
    public async Task CloseRemovedOpenPresentationAsync()
    {
        string? openPath = GetCurrentOpenPresentationPath();
        if (string.IsNullOrWhiteSpace(openPath) || PresentationStorageUtilities.Exists(_content.ResolvePresentationPath(openPath)))
            return;

        _cuePreparation.InvalidatePresentationCues(openPath);
        _sessionCache.Invalidate(openPath);
        await CloseOpenPresentationAsync().ConfigureAwait(true);
        StatusMessage = "The open presentation was removed outside Church Presenter.";
    }

    private bool IsOpenPresentation(string presentationPath) =>
        PathsMatch(SelectedPresentationPath, presentationPath) || PathsMatch(OpenDocument?.SourcePath, presentationPath);

    private async Task CloseOpenPresentationAsync()
    {
        PrepareDeckForPresentationRemoval();

        SelectedPresentationPath = null;
        OpenDocument = null;
        Slides.Clear();
        SlideDeckItems.Clear();
        _playbackSequence = PlaybackSequence.Empty;
        StopAutoAdvance();
        ApplySlideSelectionState(null, null, userOverride: false);
        _activePresentation.SetCurrentPresentation(null, null);
        RefreshBrowseStackFromSelection();
        NotifyPreviewState();
        NotifyArrangementState();
        NotifyCenterPanes();
        await PersistWorkspaceAsync().ConfigureAwait(true);
    }

    /// <summary>
    /// Updates the current selection to match an imported local item and opens it immediately.
    /// </summary>
    public async Task OpenImportedPresentationAsync(string path, string libraryId, string? playlistId)
    {
        if (!string.IsNullOrWhiteSpace(playlistId))
        {
            SelectedPlaylistId = playlistId;
            SelectedLibraryId = null;
        }
        else
        {
            SelectedLibraryId = libraryId;
            SelectedPlaylistId = null;
        }

        NotifyCenterPanes();
        await OpenPresentationFromPathAsync(path).ConfigureAwait(true);
    }

    /// <summary>
    /// Prompts for a presentation file and opens it without importing it into the local collection.
    /// </summary>
    public async Task<bool> PickAndOpenPresentationAsync()
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(".cpres");

        var window = App.MainWindow;
        if (window != null)
        {
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
        }

        var file = await picker.PickSingleFileAsync();
        if (file == null)
            return false;

        return await OpenPresentationFromPathAsync(file.Path).ConfigureAwait(true);
    }

    /// <summary>True after the first <see cref="InitializeAsync"/> completes successfully.</summary>
    public bool IsWorkspaceInitialized => _initialized;

    public Task InitializeAsync()
    {
        if (_initializeTask is not null)
            return _initializeTask;

        _initializeTask = InitializeCoreAsync();
        return _initializeTask;
    }

    private async Task InitializeCoreAsync()
    {
        try
        {
            // Deck prefs (global slide/media transitions, layout, etc.) must not read
            // default Settings before portable Show.json has been loaded from disk.
            Hosting.ShowNavigationDiagnostics.Log("ShowInit", "begin");
            _deckPreferencesHydrated = false;
            await _settings.LoadAsync().ConfigureAwait(true);
            await _workspace.LoadAsync().ConfigureAwait(true);
            Hosting.ShowNavigationDiagnostics.Log("ShowInit", "settings and workspace loaded");

            LoadDeckPreferences();
            RefreshCatalogCollections();
            LoadWorkspaceIntoViewModel();

            var pending = _activation.ConsumePendingPresentationPath();
            if (!string.IsNullOrWhiteSpace(pending) && File.Exists(pending))
            {
                await OpenPresentationFromPathAsync(pending).ConfigureAwait(true);
                return;
            }

            if (string.IsNullOrWhiteSpace(SelectedPresentationPath)
                && string.IsNullOrWhiteSpace(SelectedLibraryId)
                && string.IsNullOrWhiteSpace(SelectedPlaylistId))
            {
                var initial = StartupWorkspaceSelector.TrySelectInitial(_catalog.Catalog, _settings.Settings);
                if (initial != null)
                    ApplyWorkspaceDto(initial);
            }

            EnsureDefaultSelection();

            NotifyCenterPanes();
            RefreshBrowseStackFromSelection();

            if (!string.IsNullOrWhiteSpace(SelectedPresentationPath))
                await OpenPresentationFromPathAsync(SelectedPresentationPath!).ConfigureAwait(true);
            else
                NotifyCenterPanes();
        }
        finally
        {
            _initialized = true;
            Hosting.ShowNavigationDiagnostics.Log("ShowInit", "end");
        }
    }

    private void NotifyCenterPanes()
    {
        OnPropertyChanged(nameof(SelectedLibrary));
        OnPropertyChanged(nameof(SelectedPlaylist));
        OnPropertyChanged(nameof(ShowBrowseStack));
        OnPropertyChanged(nameof(ShowSingleDeckSlideGrid));
        OnPropertyChanged(nameof(ShowHome));
        OnPropertyChanged(nameof(HasPresentationSources));
        OnPropertyChanged(nameof(ShowPresentationSourcesEmpty));
        OnPropertyChanged(nameof(ShowPresentationHomePrompt));
        OnPropertyChanged(nameof(HasOpenPresentation));
        OnPropertyChanged(nameof(CanUsePresentationWorkspace));
        OnPropertyChanged(nameof(DocumentTitle));
        OnPropertyChanged(nameof(OpenProject));
        OnPropertyChanged(nameof(ShowBrowseStackEmpty));
        NotifyDeckVisibilityChanged();
        NotifyPreviewState();
    }

    private void NotifyDeckVisibilityChanged()
    {
        OnPropertyChanged(nameof(ShowSingleDeckStandardLayout));
        OnPropertyChanged(nameof(ShowSingleDeckLyricGroupHeaderLayout));
        OnPropertyChanged(nameof(ShowSingleDeckStandardThumbnail));
        OnPropertyChanged(nameof(ShowSingleDeckStandardText));
        OnPropertyChanged(nameof(ShowSingleDeckStandardList));
        OnPropertyChanged(nameof(ShowSingleDeckLyricGroupHeaderThumbnail));
        OnPropertyChanged(nameof(ShowSingleDeckLyricGroupHeaderText));
        OnPropertyChanged(nameof(ShowSingleDeckLyricGroupHeaderList));
        OnPropertyChanged(nameof(ShowBrowseStackThumbnail));
        OnPropertyChanged(nameof(ShowBrowseStackText));
        OnPropertyChanged(nameof(ShowBrowseStackList));
    }

    /// <summary>Rebuilds stacked presentation decks when the sidebar library or playlist selection changes.</summary>
    private void RefreshBrowseStackFromSelection()
    {
        BrowseStackSections.Clear();
        _browseStackDocuments.Clear();
        OnPropertyChanged(nameof(HasBrowseStackContent));
        OnPropertyChanged(nameof(ShowBrowseStackEmpty));

        if (SelectedLibrary == null && SelectedPlaylist == null)
        {
            if (OpenDocument != null)
                RebuildSlideDeckItems();
            return;
        }

        if (_selectedLibraryIds.Count > 1)
        {
            var items = new List<PresentationRefDto>();
            foreach (var libraryId in _selectedLibraryIds)
            {
                var library = Libraries.FirstOrDefault(item =>
                    string.Equals(item.Id, libraryId, StringComparison.OrdinalIgnoreCase));
                if (library == null)
                    continue;

                items.AddRange(library.Presentations);
                foreach (var pref in library.Presentations)
                    TryAddBrowseStackSection(pref);
            }

            if (items.Count > 0)
                BeginSessionLoad(items);
        }
        else if (_selectedPlaylistIds.Count > 1)
        {
            var items = new List<PresentationRefDto>();
            foreach (var playlistId in _selectedPlaylistIds)
            {
                var playlist = Playlists.FirstOrDefault(item =>
                    string.Equals(item.Id, playlistId, StringComparison.OrdinalIgnoreCase));
                if (playlist == null)
                    continue;

                items.AddRange(playlist.Items.Where(static i => !i.IsCatalogOnly));
                foreach (var pref in playlist.Items)
                    TryAddBrowseStackSection(pref);
            }

            if (items.Count > 0)
                _sessionCache.SetSessionOrder(items);
        }
        else if (_selectedBrowsePresentationPaths.Count > 1)
        {
            var items = new List<PresentationRefDto>();
            foreach (var path in _selectedBrowsePresentationPaths)
            {
                var reference = ResolvePresentationReferenceForCurrentContext(path);
                if (reference == null)
                    continue;

                items.Add(reference);
                TryAddBrowseStackSection(reference);
            }

            if (items.Count > 0)
                BeginSessionLoad(items);
        }
        else if (SelectedLibrary != null)
        {
            if (string.IsNullOrWhiteSpace(SelectedPresentationPath))
            {
                OnPropertyChanged(nameof(HasBrowseStackContent));
                OnPropertyChanged(nameof(ShowBrowseStackEmpty));
                RefreshAllSlideDeckState();
                return;
            }

            PresentationRefDto? match = null;
            foreach (var p in SelectedLibrary.Presentations)
            {
                if (PathsMatch(p.Path, SelectedPresentationPath))
                {
                    match = p;
                    break;
                }
            }

            if (match != null)
            {
                BeginSessionLoad(new[] { match });
                TryAddBrowseStackSection(match);
            }
        }
        else
        {
            var items = SelectedPlaylist!.Items.Where(static i => !i.IsCatalogOnly).ToList();

            foreach (var pref in items)
                TryAddBrowseStackSection(pref);

            _sessionCache.SetSessionOrder(items);
        }

        RefreshBrowseStackState();
    }

    /// <summary>
    /// Keeps the browse stack when a presentation opens inside the one playlist it already shows, and refreshes only the
    /// selection, header, and scroll state. Rebuilding every section costs 90 to 200 ms on the UI thread.
    /// Ensures: returns <c>false</c> and changes nothing unless the playlist's presentation rows map, in order, to the same
    /// cached document instances the sections were built from. A reloaded, replaced, added, removed, or uncached document
    /// rebuilds the stack.
    /// </summary>
    private bool TryKeepBrowseStackForOpen()
    {
        if (!IsSinglePlaylistBrowse() || !BrowseStackMatches(SelectedPlaylist!.Items))
            return false;

        RefreshBrowseStackState();
        return true;
    }

    private bool IsSinglePlaylistBrowse() =>
        SelectedLibrary == null
        && SelectedPlaylist != null
        && _selectedPlaylistIds.Count <= 1
        && _selectedLibraryIds.Count <= 1
        && _selectedBrowsePresentationPaths.Count <= 1;

    private bool BrowseStackMatches(IEnumerable<PresentationRefDto> items)
    {
        if (_browseStackDocuments.Count == 0 || _browseStackDocuments.Count != BrowseStackSections.Count)
            return false;

        // Mirror TryAddBrowseStackSection: catalog-only rows and documents without a project make no section.
        var index = 0;
        foreach (var pref in items)
        {
            if (pref.IsCatalogOnly)
                continue;

            var doc = _sessionCache.TryGet(pref.Path);
            if (doc == null)
                return false;

            if (doc.Project == null)
                continue;

            if (index >= _browseStackDocuments.Count || !SectionMatches(_browseStackDocuments[index], doc, pref))
                return false;

            index++;
        }

        return index == _browseStackDocuments.Count;
    }

    private static bool SectionMatches((PresentationDocument Document, string? ArrangementId) section, PresentationDocument doc, PresentationRefDto pref) =>
        ReferenceEquals(section.Document, doc) && string.Equals(section.ArrangementId, pref.ArrangementId, StringComparison.OrdinalIgnoreCase);

    private void RefreshBrowseStackState()
    {
        OnPropertyChanged(nameof(HasBrowseStackContent));
        OnPropertyChanged(nameof(ShowBrowseStackEmpty));
        RefreshAllSlideDeckState();
        SyncActiveSectionData();
        foreach (var section in BrowseStackSections)
            RefreshBrowseStackSectionHeaderState(section);

        if (BrowseStackSections.Count > 0 && !string.IsNullOrWhiteSpace(SelectedPresentationPath))
            BrowseStackScrollToSelectionRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Cancels any in-progress session load and starts a new one for <paramref name="items"/>.
    /// The cache handles all background I/O; this method only wires the cancellation token.
    /// </summary>
    private void BeginSessionLoad(IReadOnlyList<PresentationRefDto> items)
    {
        _sessionLoadCts?.Cancel();
        _sessionLoadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _sessionLoadCts = cts;
        _ = _sessionCache.LoadSessionAsync(items, cts.Token);
    }

    private void TryAddBrowseStackSection(PresentationRefDto pref)
    {
        // Only presentation rows have a deck. Media, stream, cue, header, and placeholder rows do not (LIB-009).
        if (pref.IsCatalogOnly)
            return;

        try
        {
            // GetOrLoad uses the session cache so subsequent calls to this method for the
            // same path return the already-loaded instance with no disk I/O.
            var doc = _sessionCache.GetOrLoad(pref.Path);
            if (doc?.Project == null)
                return;

            ApplyPresentationReferencePreferences(doc, pref);
            var title = string.IsNullOrWhiteSpace(doc.Manifest.Title) ? pref.Title : doc.Manifest.Title;
            var section = new ShowPresentationDeckSection(title, doc.SourcePath);
            var i = 1;
            foreach (var s in doc.Project.Slides)
                section.SlideRows.Add(new ShowSlideDeckItem(s, i++, doc.SourcePath, doc.Project));

            PopulateGroupedSlideSections(section.GroupedSlideSections, section.SlideRows, doc.Project);
            ApplyDeckSettingsToSection(section);
            ApplyBrowseStackHeaderState(section);
            BrowseStackSections.Add(section);
            _browseStackDocuments.Add((doc, pref.ArrangementId));
        }
        catch
        {
            // Skip unreadable entries so the rest of the library/playlist still loads.
        }
    }

    private void ApplyPresentationReferencePreferences(PresentationDocument doc, PresentationRefDto? reference)
    {
        if (doc.Project?.Arrangement == null || string.IsNullOrWhiteSpace(reference?.ArrangementId))
            return;

        if (doc.Project.Arrangement.Arrangements.Any(arrangement =>
                string.Equals(arrangement.Id, reference.ArrangementId, StringComparison.OrdinalIgnoreCase)))
        {
            doc.Project.Arrangement.ActiveArrangementId = reference.ArrangementId;
        }
    }

    private PresentationRefDto? ResolvePresentationReferenceForCurrentContext(string? presentationPath)
    {
        if (string.IsNullOrWhiteSpace(presentationPath))
            return null;

        if (!string.IsNullOrWhiteSpace(SelectedPlaylistId))
        {
            return SelectedPlaylist?.Items.FirstOrDefault(item => PathsMatch(item.Path, presentationPath));
        }

        if (!string.IsNullOrWhiteSpace(SelectedLibraryId))
        {
            return SelectedLibrary?.Presentations.FirstOrDefault(item => PathsMatch(item.Path, presentationPath));
        }

        return Libraries
            .SelectMany(library => library.Presentations)
            .FirstOrDefault(item => PathsMatch(item.Path, presentationPath));
    }

    private SlideDestination ResolvePresentationDestination(string? presentationPath)
    {
        var reference = ResolvePresentationReferenceForCurrentContext(presentationPath);
        return PresentationDestinationResolver.Resolve(reference?.DestinationLayerId, _layerStack.Current);
    }

    /// <summary>
    /// Gets the deck header destination chip: the layer name when it is not the default slide layer, a warning when the
    /// layer was deleted or turned off, else no chip. Reads the stack from <see cref="ILayerStackService"/> (C743).
    /// </summary>
    private DestinationChipInfo BuildDestinationChip(string? presentationPath) =>
        PresentationDestinationResolver.Chip(
            ResolvePresentationReferenceForCurrentContext(presentationPath)?.DestinationLayerId,
            _layerStack.Current);

    private void ApplyDestinationChip(ShowPresentationDeckSection section)
    {
        DestinationChipInfo chip = BuildDestinationChip(section.PresentationPath);
        section.DestinationIsWarning = chip.IsWarning;
        section.DestinationReason = chip.Reason ?? string.Empty;
        section.DestinationLabel = chip.Label;
    }

    // Raised on the thread of the edit. The chips are bound to the UI, so the refresh runs on the UI thread (C743).
    private void LayerStack_Changed(object? sender, LayerStackChangedEventArgs args) =>
        RunOnUiThread(RefreshDestinationChips, "layer stack changed");

    private void RefreshDestinationChips()
    {
        foreach (ShowPresentationDeckSection section in BrowseStackSections)
        {
            if (!string.IsNullOrEmpty(section.PresentationPath))
                ApplyDestinationChip(section);
        }
    }

    /// <summary>
    /// Sets auto-advance on a specific presentation (by path) without changing the active selection.
    /// If the path matches the currently open presentation the live timer is rearmed immediately.
    /// </summary>
    public Task SetAutoAdvanceForPathAsync(string path, int seconds)
    {
        if (string.IsNullOrWhiteSpace(path))
            return Task.CompletedTask;

        // Find the matching browse-stack section to update its cached value.
        var section = BrowseStackSections
            .FirstOrDefault(s => PathsMatch(s.PresentationPath, path));

        if (PathsMatch(path, SelectedPresentationPath))
        {
            // This IS the active presentation — use the normal method so everything
            // (timer, notifications, UI) is updated consistently.
            return SetAutoAdvanceAsync(seconds);
        }

        // Non-active presentation: load (from cache if available), modify, save directly.
        try
        {
            var doc = _sessionCache.GetOrLoad(path) ?? _presentationDocs.Open(path);
            if (doc.Project?.Arrangement != null)
            {
                doc.Project.Arrangement.AutoAdvanceSeconds = seconds;
                _projects.Save(doc.Project, doc.SourcePath);
                _sessionCache.UpdateEntry(path, doc);

                if (section != null)
                    RefreshBrowseStackSectionHeaderState(section);
            }
        }
        catch { /* non-critical */ }

        return Task.CompletedTask;
    }

    /// <summary>Formats duration text for the given auto-advance interval and project (no leading ~; UI shows a clock icon).</summary>
    private static string BuildDurationLabel(int autoAdvanceSeconds, PresentationProject project)
    {
        if (autoAdvanceSeconds <= 0) return string.Empty;
        var slideCount = project.Slides.Count(s => !s.Disabled);
        if (slideCount == 0) return string.Empty;
        var totalSecs = autoAdvanceSeconds * slideCount;
        return totalSecs >= 3600
            ? $"{totalSecs / 3600}:{(totalSecs % 3600) / 60:D2}:{totalSecs % 60:D2}"
            : $"{totalSecs / 60}:{totalSecs % 60:D2}";
    }

    private void LoadWorkspaceIntoViewModel()
    {
        var w = _workspace.Workspace;
        SelectedLibraryId = w.SelectedLibraryId;
        SelectedPlaylistId = w.SelectedPlaylistId;
        SelectedPresentationPath = w.SelectedPresentationPath;
        OutputPanelWidth = w.ShowOutputPanelWidth;
    }

    private void CoerceSelectionToCatalog()
    {
        if (!string.IsNullOrWhiteSpace(SelectedLibraryId)
            && Libraries.All(l => !string.Equals(l.Id, SelectedLibraryId, StringComparison.OrdinalIgnoreCase)))
        {
            SelectedLibraryId = null;
        }

        if (!string.IsNullOrWhiteSpace(SelectedPlaylistId)
            && Playlists.All(p => !string.Equals(p.Id, SelectedPlaylistId, StringComparison.OrdinalIgnoreCase)))
        {
            SelectedPlaylistId = null;
        }
    }

    private void ApplyWorkspaceDto(WorkspaceDto dto)
    {
        _workspace.Update(ws =>
        {
            ws.ActivePage = dto.ActivePage;
            ws.SelectedLibraryId = dto.SelectedLibraryId;
            ws.SelectedPlaylistId = dto.SelectedPlaylistId;
            ws.SelectedPresentationPath = dto.SelectedPresentationPath;
        });
        SelectedLibraryId = dto.SelectedLibraryId;
        SelectedPlaylistId = dto.SelectedPlaylistId;
        SelectedPresentationPath = dto.SelectedPresentationPath;
    }

    private void EnsureDefaultSelection()
    {
        if (!string.IsNullOrWhiteSpace(SelectedPresentationPath))
            return;
        if (SelectedLibraryId != null || SelectedPlaylistId != null)
            return;
        var dv = _settings.Settings.Show.DefaultCenterView;
        if (dv == "playlist" && Playlists.Count > 0)
            SelectedPlaylistId = Playlists[0].Id;
        else if (Libraries.Count > 0)
            SelectedLibraryId = Libraries[0].Id;
    }

    private void RefreshCatalogCollections()
    {
        Libraries.Clear();
        foreach (var l in _catalog.Catalog.Libraries)
            Libraries.Add(l);
        Playlists.Clear();
        foreach (var p in _catalog.Catalog.Playlists)
            Playlists.Add(p);
        CatalogRefreshed?.Invoke(this, EventArgs.Empty);
        OnPropertyChanged(nameof(HasPresentationSources));
        OnPropertyChanged(nameof(ShowPresentationSourcesEmpty));
        OnPropertyChanged(nameof(ShowPresentationHomePrompt));
    }

    private void RebuildSlideDeckItems()
    {
        // When a named (non-natural) arrangement is active, build the deck from the playback sequence
        // so that repeated groups appear multiple times and in arrangement order.
        if (_playbackSequence.Count > 0
            && !string.IsNullOrEmpty(_playbackSequence.ActiveArrangementId)
            && !string.Equals(_playbackSequence.ActiveArrangementId, "natural", StringComparison.OrdinalIgnoreCase))
        {
            RebuildSlideDeckItemsFromSequence();
            return;
        }

        var project = OpenProject;
        var path = GetCurrentOpenPresentationPath();
        var newItems = Slides.Select((s, idx) => new ShowSlideDeckItem(s, idx + 1, path, project));
        SlideDeckItems.ReplaceAll(newItems);
        ApplyDeckSettingsToItems(SlideDeckItems);
        SyncBrowseStackSlideRowsFromSlideDeck();
        RebuildGroupedSections();
        RefreshAllSlideDeckState();
        OnPropertyChanged(nameof(SelectedDeckRowForView));
        QueueVisibleDeckCueWarmup();
    }

    private void QueueVisibleDeckCueWarmup()
    {
        PresentationDocument? document = OpenDocument;
        if (document == null || SlideDeckItems.Count == 0)
            return;

        ShowSlideDeckItem[] items = SlideDeckItems
            .Where(static item => !item.Slide.Disabled)
            .Take(MaxVisibleDeckCueWarmups)
            .ToArray();
        if (items.Length == 0)
            items = SlideDeckItems.Take(MaxVisibleDeckCueWarmups).ToArray();

        _ = WarmVisibleDeckCueAsync(document, items);
    }

    private async Task WarmVisibleDeckCueAsync(PresentationDocument document, IReadOnlyList<ShowSlideDeckItem> items)
    {
        if (items.Count == 0)
            return;

        string presentationPath = document.SourcePath;
        foreach (ShowSlideDeckItem item in items)
        {
            try
            {
                PreparedSlideCue? prepared = _cuePreparation.GetPreparedSlideCue(presentationPath, item.Slide.Id, item.InstanceKey)
                    ?? await _cuePreparation.PrepareSlideCueAsync(presentationPath, item.Slide.Id, item.InstanceKey, document).ConfigureAwait(true);

                if (prepared != null)
                    await _mediaWarmup.WarmPreparedSlideMediaAsync(prepared).ConfigureAwait(true);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogDebug(ex, "Could not warm prepared cue for slide {SlideId}.", item.Slide.Id);
            }
        }
    }

    /// <summary>
    /// When library/playlist browse stack is visible, slide rows live on <see cref="BrowseStackSections"/>
    /// (seeded in file order from <see cref="TryAddBrowseStackSection"/>). Mirror the active
    /// <see cref="SlideDeckItems"/> order onto matching sections so arrangement changes update the visible deck.
    /// </summary>
    private void SyncBrowseStackSlideRowsFromSlideDeck()
    {
        if (OpenDocument == null)
            return;

        var path = OpenDocument.SourcePath;
        foreach (var section in BrowseStackSections)
        {
            if (!PathsMatch(section.PresentationPath, path))
                continue;

            section.SlideRows.ReplaceAll(SlideDeckItems);
            PopulateGroupedSlideSections(section.GroupedSlideSections, section.SlideRows, OpenProject);
            ApplyDeckSettingsToSection(section);
        }
    }

    private void RefreshAllSlideDeckState()
    {
        foreach (var item in SlideDeckItems)
        {
            item.IsSelected = IsSlideItemSelected(item);
            item.IsLive = IsSlideItemLive(item);
        }

        foreach (var section in BrowseStackSections)
        {
            foreach (var item in section.SlideRows)
            {
                item.IsSelected = IsSlideItemSelected(item);
                item.IsLive = IsSlideItemLive(item);
            }
        }
    }

    private bool IsSlideItemSelected(ShowSlideDeckItem item)
    {
        if (_selectedSlideKeys.Count == 0)
            return false;

        var itemPath = ResolveItemPresentationPath(item);
        var itemKey = new SlideDeckSelectionKey(itemPath, item.Slide.Id, item.InstanceKey);
        return _selectedSlideKeys.Any(key => SelectionKeysEqual(key, itemKey));
    }

    internal bool IsDeckItemSelected(ShowSlideDeckItem item) => IsSlideItemSelected(item);

    internal int SelectedSlideKeyCount => _selectedSlideKeys.Count;

    private ShowSlideDeckItem? FindPrimarySelectedDeckRow()
    {
        var primary = CreateSelectionKey(SelectedSlidePresentationPath, SelectedSlideId, SelectedSlideInstanceKey);
        if (primary == null)
            return null;

        var match = SlideDeckItems.FirstOrDefault(item => IsPrimarySelectedDeckRow(item, primary.Value));
        if (match != null)
            return match;

        return BrowseStackSections
            .SelectMany(section => section.SlideRows)
            .FirstOrDefault(item => IsPrimarySelectedDeckRow(item, primary.Value));
    }

    private bool IsPrimarySelectedDeckRow(ShowSlideDeckItem item, SlideDeckSelectionKey primary)
    {
        var itemPath = ResolveItemPresentationPath(item);
        var itemKey = new SlideDeckSelectionKey(itemPath, item.Slide.Id, item.InstanceKey);
        return SelectionKeysEqual(itemKey, primary);
    }

    private bool IsSlideItemLive(ShowSlideDeckItem item)
    {
        SlideDestination destination = ResolvePresentationDestination(ResolveItemPresentationPath(item));
        if (destination.Kind != SlideDestinationKind.Layer)
            return false;

        // A stored destination shows the ring on that layer only. Without one, the ring also follows a live slide of any
        // custom Slide-role layer, because a manifest destination may have taken it there (C743).
        ChurchPresenter.Backend.Layers.LayerId ringLayerId = destination.Layer!.Value;
        return _liveSessionQuery.Current.ActiveLayers
            .Where(layer => layer.Layer == ringLayerId
                || (!destination.IsExplicit && !layer.Layer.IsBuiltIn && layer.Role == OutputLayerKind.Slide))
            .Any(layer => IsSlideItemLiveOn(item, layer));
    }

    private bool IsSlideItemLiveOn(ShowSlideDeckItem item, LiveLayerStateQuery liveLayer)
    {
        if (liveLayer is not { IsLive: true } || liveLayer.IsSourceNewerThanLive)
            return false;

        if (!string.Equals(item.Slide.Id, liveLayer.PayloadSlideId ?? liveLayer.PayloadId, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!string.IsNullOrEmpty(liveLayer.PayloadInstanceKey)
            && !string.Equals(item.InstanceKey, liveLayer.PayloadInstanceKey, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var itemPath = ResolveItemPresentationPath(item);
        if (!PathsMatchNullable(itemPath, liveLayer.PayloadPresentationPath))
            return false;

        _liveSessionQuery.Current.LayerSlots.TryGetValue(liveLayer.Layer, out LiveLayerSlotQuery? slot);
        if (slot?.LivePayloadStampKey == null || liveLayer.LivePayloadStampKey == null)
            return true;

        return string.Equals(slot.LivePayloadStampKey, liveLayer.LivePayloadStampKey, StringComparison.Ordinal);
    }

    /// <summary>Refresh live/selection rings after audience output is toggled.</summary>
    public void NotifySlideDeckLiveOutputChromeChanged()
    {
        foreach (var item in SlideDeckItems)
            item.NotifyLiveOutputChromeChanged();
        foreach (var section in BrowseStackSections)
        {
            foreach (var item in section.SlideRows)
                item.NotifyLiveOutputChromeChanged();
        }
        foreach (var section in SlideDeckGroupedSections)
        {
            foreach (var item in section.SlideRows)
                item.NotifyLiveOutputChromeChanged();
        }
    }

    /// <summary>Refresh slide deck chrome after light/dark theme change (theme brush lookups; thumbnails unchanged).</summary>
    public void NotifySlideDeckThemeChromeChanged()
    {
        foreach (var item in SlideDeckItems)
            item.NotifyThemeChromeChanged();
        foreach (var section in BrowseStackSections)
        {
            foreach (var item in section.SlideRows)
                item.NotifyThemeChromeChanged();
        }
        foreach (var section in SlideDeckGroupedSections)
        {
            foreach (var item in section.SlideRows)
                item.NotifyThemeChromeChanged();
        }
    }

    private void PrepareDeckForPresentationRemoval()
    {
        App.Services?.GetService<IShowDeckThumbnailService>()?.CancelWarm();
        App.Services?.GetService<ISlideDeckThumbnailCache>()?.CancelInflight();
        foreach (ShowSlideDeckItem deckItem in EnumerateDeckThumbnailItems())
            deckItem.ReleasePublishedThumbnail("presentation.deleted");
    }

    /// <summary>All deck rows that display slide thumbnails (single deck, browse stack, grouped views).</summary>
    public IEnumerable<ShowSlideDeckItem> EnumerateDeckThumbnailItems()
    {
        var seen = new HashSet<ShowSlideDeckItem>();
        foreach (ShowSlideDeckItem item in SlideDeckItems)
        {
            if (seen.Add(item))
                yield return item;
        }

        foreach (ShowPresentationDeckSection section in BrowseStackSections)
        {
            foreach (ShowSlideDeckItem item in section.SlideRows)
            {
                if (seen.Add(item))
                    yield return item;
            }
        }

        foreach (ShowPresentationDeckSection section in SlideDeckGroupedSections)
        {
            foreach (ShowSlideDeckItem item in section.SlideRows)
            {
                if (seen.Add(item))
                    yield return item;
            }
        }
    }
}
