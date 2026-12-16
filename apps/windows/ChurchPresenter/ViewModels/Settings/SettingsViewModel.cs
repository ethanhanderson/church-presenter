using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;

using ChurchPresenter;
using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Rendering;


using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.Extensions.Logging;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// Shared settings editor state for the Windows settings hub and detail pages.
/// Changes are debounced and written to <see cref="ISettingsService"/> (JSON under local app data).
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private const int PersistDebounceMs = 300;

    private static readonly HashSet<string> PersistablePropertyNames = new(StringComparer.Ordinal)
    {
        nameof(ManageMediaAutomatically),
    };

    private readonly ISettingsService _settings;
    private readonly IContentDirectoryService _content;
    private readonly IContentMaintenanceLogService _contentMaintenanceLog;
    private readonly IContentAuditService _contentAudit;
    private readonly IContentDiagnosticsQueryService _contentDiagnostics;
    private readonly IContentStartupMaintenanceService _contentStartupMaintenance;
    private readonly ISettingsHealthService _settingsHealth;
    private readonly IOutputRoutingService _routing;
    private readonly ILogger<SettingsViewModel> _logger;
    private readonly IThemeLibraryService _themeLibrary;
    private readonly IMachineStateService _machineState;
    private readonly IMediaLibraryService _mediaLibrary;
    // The stack the Clear groups page last gave; it lists the layer choices. Null until that page loads (the ctor stays at 12 arguments, I132).
    private LayerStackDefinition? _clearGroupStack;

    private bool _suspendAutoSave;
    private CancellationTokenSource? _debounceCts;

    public SettingsViewModel(
        ISettingsService settings,
        IContentDirectoryService content,
        IContentMaintenanceLogService contentMaintenanceLog,
        IContentAuditService contentAudit,
        IContentDiagnosticsQueryService contentDiagnostics,
        IContentStartupMaintenanceService contentStartupMaintenance,
        ISettingsHealthService settingsHealth,
        IOutputRoutingService routing,
        ILogger<SettingsViewModel> logger,
        IThemeLibraryService themeLibrary,
        IMachineStateService machineState,
        IMediaLibraryService mediaLibrary)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _content = content ?? throw new ArgumentNullException(nameof(content));
        _contentMaintenanceLog = contentMaintenanceLog ?? throw new ArgumentNullException(nameof(contentMaintenanceLog));
        _contentAudit = contentAudit ?? throw new ArgumentNullException(nameof(contentAudit));
        _contentDiagnostics = contentDiagnostics ?? throw new ArgumentNullException(nameof(contentDiagnostics));
        _contentStartupMaintenance = contentStartupMaintenance ?? throw new ArgumentNullException(nameof(contentStartupMaintenance));
        _settingsHealth = settingsHealth ?? throw new ArgumentNullException(nameof(settingsHealth));
        _routing = routing ?? throw new ArgumentNullException(nameof(routing));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _themeLibrary = themeLibrary ?? throw new ArgumentNullException(nameof(themeLibrary));
        _machineState = machineState ?? throw new ArgumentNullException(nameof(machineState));
        _mediaLibrary = mediaLibrary ?? throw new ArgumentNullException(nameof(mediaLibrary));
        _contentStartupMaintenance.Changed += ContentStartupMaintenance_Changed;
    }

    public string HubSubtitle { get; } =
        "Configure Church Presenter for output, show operation, editing, and appearance.";

    /// <summary>Configured clear groups for the active output look.</summary>
    public ObservableCollection<ClearGroupSettingsItem> ClearGroups { get; } = new();

    /// <summary>Per-audience-screen route settings for the active output look.</summary>
    public ObservableCollection<OutputLookScreenRouteSettingsItem> LookScreenRoutes { get; } = new();

    /// <summary>Candidate Slide theme-variant option keys from the global theme library.</summary>
    public ObservableCollection<string> SlideThemeVariantOptions { get; } = new();

    public ObservableCollection<ContentMaintenanceLogEntry> ContentMaintenanceEntries { get; } = new();

    /// <summary>Summary health cards shown at the top of the Library storage page (always visible).</summary>
    public ObservableCollection<ContentHealthSummaryCard> HealthSummaryCards { get; } = new();

    /// <summary>Settings-level health issues for the hub warning badges and per-page inline warnings.</summary>
    public ObservableCollection<SettingsHealthIssue> HealthIssues { get; } = new();

    /// <summary>Library-management health issues shown on the Library storage page.</summary>
    public ObservableCollection<SettingsHealthIssue> LibraryHealthIssues { get; } = new();

    /// <summary>Content root, catalog, cache, and media diagnostics shown on the Library storage page.</summary>
    public ObservableCollection<ContentDiagnosticItem> ContentDiagnostics { get; } = new();

    /// <summary>Issues from the last persisted or just-run content audit.</summary>
    public ObservableCollection<AuditIssue> AuditIssues { get; } = new();

    /// <summary>Missing media assets shown on Settings → Library.</summary>
    public ObservableCollection<MissingMediaRow> MissingMediaItems { get; } = new();

    /// <summary>Media search folders from machine state.</summary>
    public ObservableCollection<string> MediaSearchFolders { get; } = new();

    [ObservableProperty]
    public partial string ContentFolderPath { get; set; } = "";

    [ObservableProperty]
    public partial string DefaultContentFolderPath { get; set; } = "";

    [ObservableProperty]
    public partial string ContentMaintenanceLogPath { get; set; } = "";

    [ObservableProperty]
    public partial string ContentMaintenanceStatus { get; set; } = "Ready";

    [ObservableProperty]
    public partial string ContentMaintenanceEmptyState { get; set; } = "No maintenance entries yet.";

    [ObservableProperty]
    public partial bool IsContentMaintenanceBusy { get; set; }

    [ObservableProperty]
    public partial bool IsHistoryExpanded { get; set; }

    [ObservableProperty]
    public partial string LastAuditSummary { get; set; } = "No audit has been run yet.";

    [ObservableProperty]
    public partial string LastAuditAt { get; set; } = "Never";

    [ObservableProperty]
    public partial string BackgroundContentMaintenanceStatus { get; set; } = "Startup maintenance has not run yet.";

    [ObservableProperty]
    public partial string LibraryHealthIssuesEmptyState { get; set; } = "No library settings issues detected.";

    [ObservableProperty]
    public partial string ContentDiagnosticsEmptyState { get; set; } = "No content diagnostics reported.";

    [ObservableProperty]
    public partial string AuditIssuesEmptyState { get; set; } = "No audit issues reported.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LibraryHealthBadgeVisibility))]
    public partial int OutstandingIssueCount { get; set; }

    public Microsoft.UI.Xaml.Visibility LibraryHealthBadgeVisibility =>
        OutstandingIssueCount > 0
            ? Microsoft.UI.Xaml.Visibility.Visible
            : Microsoft.UI.Xaml.Visibility.Collapsed;

    [ObservableProperty]
    public partial string OutputHealthStatus { get; set; } = "info";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedClearGroup))]
    public partial ClearGroupSettingsItem? SelectedClearGroup { get; set; }

    /// <summary>Whether the clear-groups editor has a selected group.</summary>
    public bool HasSelectedClearGroup => SelectedClearGroup != null;

    [ObservableProperty]
    public partial bool IsUsingDefaultContentFolder { get; set; } = true;

    [ObservableProperty]
    public partial string FolderDescription { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CloudProviderVisibility))]
    [NotifyPropertyChangedFor(nameof(LocalFolderVisibility))]
    public partial bool CloudFolderIsSynced { get; set; }

    [ObservableProperty]
    public partial string CloudProviderName { get; set; } = "This PC";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OnlineOnlyVisibility))]
    public partial bool CloudFolderHasOnlineOnlyFiles { get; set; }

    [ObservableProperty]
    public partial string CloudFolderStatus { get; set; } = "";

    [ObservableProperty]
    public partial bool ManageMediaAutomatically { get; set; } = true;

    [ObservableProperty]
    public partial bool AutoRelinkMissingMedia { get; set; } = true;

    [ObservableProperty]
    public partial string MissingMediaSummary { get; set; } = "None";

    public Microsoft.UI.Xaml.Visibility CloudProviderVisibility =>
        CloudFolderIsSynced ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility LocalFolderVisibility =>
        CloudFolderIsSynced ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;

    public Microsoft.UI.Xaml.Visibility OnlineOnlyVisibility =>
        CloudFolderHasOnlineOnlyFiles ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    /// <summary>Loads every editable field from <see cref="ISettingsService.Settings"/> (hub + before navigating to detail).</summary>
    public void LoadAllFromSettings()
    {
        _suspendAutoSave = true;
        try
        {
            LoadOutputSectionFromSettings();
            LoadClearGroupsFromRouting();
            AppSettingsDto s = _settings.Settings;
            RefreshContentLocationProperties();
            ManageMediaAutomatically = s.ManageMediaAutomatically;
        }
        finally
        {
            _suspendAutoSave = false;
        }
    }

    /// <summary>
    /// Loads the library management section state, including current location, health summary cards,
    /// recent maintenance events, and settings health issues.
    /// </summary>
    public async Task LoadLibraryManagementSectionAsync(CancellationToken cancellationToken = default)
    {
        RefreshContentLocationProperties();
        ApplyContentStartupMaintenanceSnapshot(_contentStartupMaintenance.Current);
        await RefreshContentMaintenanceLogAsync(cancellationToken).ConfigureAwait(true);
        await RefreshHealthAsync(cancellationToken).ConfigureAwait(true);
        await RefreshLastAuditAsync(cancellationToken).ConfigureAwait(true);
        await RefreshContentDiagnosticsAsync(cancellationToken).ConfigureAwait(true);
        RefreshMediaSearchFolders();
        RefreshMissingMedia();
    }

    /// <summary>
    /// Reloads recent maintenance entries from local app data.
    /// </summary>
    public async Task RefreshContentMaintenanceLogAsync(CancellationToken cancellationToken = default)
    {
        var entries = await _contentMaintenanceLog.ReadRecentEntriesAsync(cancellationToken: cancellationToken).ConfigureAwait(true);

        ContentMaintenanceEntries.Clear();
        foreach (var entry in entries)
            ContentMaintenanceEntries.Add(entry);

        ContentMaintenanceEmptyState = ContentMaintenanceEntries.Count == 0
            ? "No maintenance events have been recorded yet."
            : string.Empty;
        ContentMaintenanceStatus = ContentMaintenanceEntries.Count == 0
            ? "No maintenance activity recorded yet."
            : $"Showing {ContentMaintenanceEntries.Count} recent maintenance entr{(ContentMaintenanceEntries.Count == 1 ? "y" : "ies")}.";
    }

    /// <summary>Refreshes settings health issues and rebuilds the summary health cards.</summary>
    public async Task RefreshHealthAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var snapshot = await _settingsHealth.ValidateAsync(cancellationToken).ConfigureAwait(true);

            HealthIssues.Clear();
            foreach (var issue in snapshot.Issues)
                HealthIssues.Add(issue);

            LibraryHealthIssues.Clear();
            foreach (var issue in snapshot.Issues.Where(IsLibraryHealthIssue))
                LibraryHealthIssues.Add(issue);
            LibraryHealthIssuesEmptyState = LibraryHealthIssues.Count == 0
                ? "No library settings issues detected."
                : string.Empty;

            OutstandingIssueCount = snapshot.Issues.Count(i =>
                string.Equals(i.Severity, "error", StringComparison.OrdinalIgnoreCase)
                || string.Equals(i.Severity, "warning", StringComparison.OrdinalIgnoreCase));

            var outputIssues = snapshot.Issues.Where(i => string.Equals(i.Area, "output", StringComparison.OrdinalIgnoreCase)).ToList();
            OutputHealthStatus = outputIssues.Any(i => string.Equals(i.Severity, "error", StringComparison.OrdinalIgnoreCase)) ? "error"
                : outputIssues.Any(i => string.Equals(i.Severity, "warning", StringComparison.OrdinalIgnoreCase)) ? "warning"
                : "healthy";

            RebuildHealthSummaryCards();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to refresh settings health.");
        }
    }

    /// <summary>Refreshes operator-facing content diagnostics and cache health projections.</summary>
    public async Task RefreshContentDiagnosticsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var snapshot = await _contentDiagnostics.GetSnapshotAsync(cancellationToken).ConfigureAwait(true);
            ApplyContentDiagnostics(snapshot);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to refresh content diagnostics.");
            ContentDiagnosticsEmptyState = $"Could not load content diagnostics: {ex.Message}";
        }
    }

    /// <summary>Loads the last audit result and refreshes the audit display fields.</summary>
    public async Task RefreshLastAuditAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var audit = await _contentAudit.LoadLastAuditResultAsync(cancellationToken).ConfigureAwait(true);
            ApplyAuditResult(audit);
            RebuildHealthSummaryCards();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load last audit result.");
        }
    }

    /// <summary>
    /// Points the app at a new managed content root and refreshes the in-memory catalog from that location.
    /// </summary>
    public async Task ChangeContentLibraryLocationAsync(string path, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(path) || IsContentMaintenanceBusy)
            return;

        IsContentMaintenanceBusy = true;
        try
        {
            await _content.SetDocumentsDataDirectoryOverrideAsync(path, cancellationToken).ConfigureAwait(true);
            RefreshContentLocationProperties();

            await _contentMaintenanceLog.AppendEntriesAsync(
                    new[]
                    {
                        new ContentMaintenanceLogEntry
                        {
                            Timestamp = DateTimeOffset.UtcNow.ToString("O"),
                            Trigger = ContentMaintenanceTrigger.LocationChanged.ToString(),
                            Severity = "info",
                            EventType = "content-root-updated",
                            Message = "Library location updated.",
                            Path = ContentFolderPath,
                        },
                    },
                    cancellationToken)
                .ConfigureAwait(true);

            await _contentStartupMaintenance.StartAsync(ContentMaintenanceTrigger.LocationChanged, cancellationToken).ConfigureAwait(true);
            await RefreshContentMaintenanceLogAsync(cancellationToken).ConfigureAwait(true);
            await RefreshHealthAsync(cancellationToken).ConfigureAwait(true);
            await RefreshContentDiagnosticsAsync(cancellationToken).ConfigureAwait(true);
            RefreshMissingMedia();
            RebuildHealthSummaryCards();
            ContentMaintenanceStatus = $"Using content root: {ContentFolderPath}";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to change the managed content directory.");
            ContentMaintenanceStatus = $"Could not update the library location: {ex.Message}";
        }
        finally
        {
            IsContentMaintenanceBusy = false;
        }
    }

    /// <summary>Output-only: loads the look routes and clear groups of the active look.</summary>
    public void LoadOutputSectionFromSettings()
    {
        _suspendAutoSave = true;
        try
        {
            LoadLookRoutesFromRouting();
            LoadClearGroupsFromRouting();
        }
        finally
        {
            _suspendAutoSave = false;
        }
    }

    /// <summary>
    /// Loads configured clear groups from the current output look.
    /// Ensures: when <paramref name="stack"/> is given, the groups list its layers as choices; later loads keep the last stack given.
    /// </summary>
    public void LoadClearGroupsFromRouting(LayerStackDefinition? stack = null)
    {
        _clearGroupStack = stack ?? _clearGroupStack;
        foreach (ClearGroupSettingsItem old in ClearGroups)
            old.Edited -= OnClearGroupEdited;

        ClearGroups.Clear();
        foreach (OutputLookClearGroupDefinition group in _routing.ActiveLook.ClearGroups)
            AddClearGroupItem(ClearGroupSettingsItem.FromDefinition(group, _clearGroupStack));

        SelectedClearGroup = ClearGroups.FirstOrDefault();
    }

    // An edit of any control of a group saves the groups (no focus rule), so UI Automation and keyboard edits save too.
    private void AddClearGroupItem(ClearGroupSettingsItem item)
    {
        item.Edited += OnClearGroupEdited;
        ClearGroups.Add(item);
    }

    private void OnClearGroupEdited(object? sender, EventArgs e) => _ = PersistClearGroupsAsync();

    // Clear group saves run one at a time; each takes the state of the groups when it starts, so the last edit wins.
    private readonly SemaphoreSlim _clearGroupGate = new(1, 1);

    /// <summary>Plain message when the last clear group save failed; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasClearGroupsError))]
    public partial string ClearGroupsError { get; set; } = string.Empty;

    /// <summary>True while <see cref="ClearGroupsError"/> has text.</summary>
    public bool HasClearGroupsError => ClearGroupsError.Length > 0;

    /// <summary>Loads per-screen Look route settings from the active output look.</summary>
    public void LoadLookRoutesFromRouting()
    {
        LookScreenRoutes.Clear();
        OutputLookDefinition activeLook = _routing.ActiveLook;
        foreach (OutputFeedDefinition feed in _routing.Feeds)
        {
            OutputLookFeedRouting route = activeLook.ResolveRouting(feed.Id);
            OutputLayerRouteDefinition? slide = route.ResolveLayerRoute(OutputLayerKind.Slide);
            OutputLayerRouteDefinition? mask = route.ResolveLayerRoute(OutputLayerKind.Mask);
            LookScreenRoutes.Add(new OutputLookScreenRouteSettingsItem
            {
                FeedId = feed.Id,
                DisplayName = feed.DisplayName,
                SlideEnabled = route.Routes(OutputLayerKind.Slide),
                MediaEnabled = route.Routes(OutputLayerKind.Media),
                MaskEnabled = route.Routes(OutputLayerKind.Mask),
                SlideThemeVariantId = slide?.ThemeVariantId ?? string.Empty,
                SlideThemeVariantOptions = SlideThemeVariantOptions,
                MaskId = mask?.MaskId ?? string.Empty,
            });
        }
    }

    /// <summary>Persists per-screen layer, theme, and mask route settings for the active output look.</summary>
    public Task PersistLookRoutesAsync(CancellationToken cancellationToken = default) =>
        _routing.SetRoutesAsync(
            LookScreenRoutes.Select(static route => route.ToDefinition()),
            cancellationToken);

    /// <summary>Loads candidate Slide theme-variant options from the global theme library.</summary>
    public async Task LoadThemeVariantOptionsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            IReadOnlyList<ChurchPresenter.Models.Themes.ThemeTemplate> themes =
                await _themeLibrary.LoadAsync(cancellationToken).ConfigureAwait(true);
            IReadOnlyList<string> options = ChurchPresenter.Services.Themes.ThemeVariantOptionCatalog.Enumerate(themes);

            SlideThemeVariantOptions.Clear();
            foreach (string option in options)
                SlideThemeVariantOptions.Add(option);
        }
        catch (OperationCanceledException)
        {
            // Page navigated away; the options stay empty and refresh on next load.
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Failed to load Slide theme-variant options for Output Looks.");
        }
    }

    /// <summary>Adds a new custom clear group and persists the active look.</summary>
    public async Task AddClearGroupAsync(CancellationToken cancellationToken = default)
    {
        var item = ClearGroupSettingsItem.FromDefinition(new OutputLookClearGroupDefinition
        {
            Id = $"clear-{Guid.NewGuid():N}",
            Name = "New Clear Group",
            Icon = "\uE894",
            Scopes = [OutputClearScope.Presentation],
            Layers = [],
        }, _clearGroupStack);

        AddClearGroupItem(item);
        SelectedClearGroup = item;
        await PersistClearGroupsAsync(cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Deletes the selected clear group and persists the active look.</summary>
    public async Task DeleteSelectedClearGroupAsync(CancellationToken cancellationToken = default)
    {
        if (SelectedClearGroup == null)
            return;

        int index = ClearGroups.IndexOf(SelectedClearGroup);
        SelectedClearGroup.Edited -= OnClearGroupEdited;
        ClearGroups.Remove(SelectedClearGroup);
        SelectedClearGroup = ClearGroups.Count == 0
            ? null
            : ClearGroups[Math.Clamp(index, 0, ClearGroups.Count - 1)];
        await PersistClearGroupsAsync(cancellationToken).ConfigureAwait(true);
    }

    /// <summary>
    /// Saves all clear groups. Ensures: saves run one at a time and the last state wins; a failure is logged and shown in
    /// <see cref="ClearGroupsError"/>, never thrown (callers may ignore the task).
    /// </summary>
    public async Task PersistClearGroupsAsync(CancellationToken cancellationToken = default)
    {
        await _clearGroupGate.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            List<OutputLookClearGroupDefinition> definitions = ClearGroups.Select(static group => group.ToDefinition()).ToList();
            await _routing.SetClearGroupsAsync(definitions, cancellationToken).ConfigureAwait(true);
            ClearGroupsError = string.Empty;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Could not save the clear groups.");
            ClearGroupsError = "The clear groups could not be saved. Your last change may be lost.";
        }
        finally
        {
            _clearGroupGate.Release();
        }
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_suspendAutoSave || e.PropertyName is null)
            return;
        if (!PersistablePropertyNames.Contains(e.PropertyName))
            return;

        SchedulePersist();

        if (e.PropertyName == nameof(ManageMediaAutomatically) && ManageMediaAutomatically)
            _ = CopyReferencedMediaIntoLibraryAsync();

        if (e.PropertyName == nameof(AutoRelinkMissingMedia))
        {
            _machineState.UpdateCaches(caches => caches.AutoRelinkMissingMedia = AutoRelinkMissingMedia);
            _ = _machineState.SaveAsync();
            if (AutoRelinkMissingMedia)
                _ = RelinkAllMissingMediaAsync();
        }
    }

    private void SchedulePersist()
    {
        if (_suspendAutoSave)
            return;

        _debounceCts?.Cancel();
        _debounceCts = new CancellationTokenSource();
        var token = _debounceCts.Token;
        _ = DebouncedPersistAsync(token);
    }

    private async Task DebouncedPersistAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(PersistDebounceMs, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        var dq = App.MainWindow?.DispatcherQueue;
        if (dq is null)
            return;

        dq.TryEnqueue(() => _ = PersistToStorageAsync());
    }

    private async Task PersistToStorageAsync()
    {
        try
        {
            CopyViewModelToSettings();
            await _settings.SaveAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to persist settings.");
        }
    }

    private void CopyViewModelToSettings()
    {
        _settings.Update(s =>
        {
            s.ManageMediaAutomatically = ManageMediaAutomatically;
            s.ContentDir = IsUsingDefaultContentFolder ? null : ContentFolderPath;
        });
    }

    private void RefreshContentLocationProperties()
    {
        DefaultContentFolderPath = _content.GetDefaultDocumentsDataDirectory();
        ContentFolderPath = _content.GetDocumentsDataDirectory();
        IsUsingDefaultContentFolder = string.Equals(
            Path.GetFullPath(ContentFolderPath),
            Path.GetFullPath(DefaultContentFolderPath),
            StringComparison.OrdinalIgnoreCase);
        ContentMaintenanceLogPath = _contentMaintenanceLog.GetLogPath();
        RefreshCloudFolderProfile();
    }

    private void RefreshCloudFolderProfile()
    {
        CloudFolderProfile profile = CloudStorageFolderInspector.Inspect(ContentFolderPath);
        CloudFolderIsSynced = profile.IsCloudSynced;
        CloudProviderName = profile.DisplayName;
        CloudFolderHasOnlineOnlyFiles = profile.HasOnlineOnlyFiles;
        CloudFolderStatus = profile.HasOnlineOnlyFiles
            ? "Some files aren't on this PC."
            : "Keeps this folder in sync.";
        FolderDescription = CloudStorageFolderInspector.FormatSettingsDescription(ContentFolderPath, profile);
    }

    private void RefreshMediaSearchFolders()
    {
        bool previousSuspend = _suspendAutoSave;
        _suspendAutoSave = true;
        try
        {
            AutoRelinkMissingMedia = _machineState.Caches.AutoRelinkMissingMedia;
        }
        finally
        {
            _suspendAutoSave = previousSuspend;
        }

        MediaSearchFolders.Clear();
        foreach (string root in _machineState.Caches.MediaSearchRoots
                     .Where(static path => !string.IsNullOrWhiteSpace(path))
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            MediaSearchFolders.Add(root);
        }
    }

    private void RefreshMissingMedia()
    {
        MissingMediaItems.Clear();
        foreach (var diagnostic in ContentDiagnostics.Where(static item =>
                     item.Id.StartsWith("media-missing:", StringComparison.OrdinalIgnoreCase)))
        {
            MissingMediaItems.Add(new MissingMediaRow
            {
                AssetId = diagnostic.SubjectId ?? string.Empty,
                Title = diagnostic.Title.StartsWith("Missing media: ", StringComparison.OrdinalIgnoreCase)
                    ? diagnostic.Title["Missing media: ".Length..]
                    : diagnostic.Title,
                Message = diagnostic.Message,
            });
        }

        MissingMediaSummary = MissingMediaItems.Count == 0
            ? "None"
            : MissingMediaItems.Count == 1
                ? "1 file"
                : $"{MissingMediaItems.Count} files";
    }

    public async Task AddMediaSearchFolderAsync(string folderPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return;

        string full = Path.GetFullPath(folderPath.Trim());
        _machineState.UpdateCaches(caches =>
        {
            if (!caches.MediaSearchRoots.Any(existing =>
                    string.Equals(existing, full, StringComparison.OrdinalIgnoreCase)))
            {
                caches.MediaSearchRoots.Add(full);
            }
        });
        await _machineState.SaveAsync(cancellationToken).ConfigureAwait(true);
        RefreshMediaSearchFolders();
        int relinked = await _mediaLibrary.RelinkMissingFromSearchRootsAsync(_machineState.Caches.MediaSearchRoots, cancellationToken)
            .ConfigureAwait(true);
        await RefreshContentDiagnosticsAsync(cancellationToken).ConfigureAwait(true);
        RefreshMissingMedia();
        ContentMaintenanceStatus = relinked == 0
            ? "Search folder added."
            : $"Relinked {relinked} media file{(relinked == 1 ? string.Empty : "s")}.";
    }

    public async Task RemoveMediaSearchFolderAsync(string folderPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
            return;

        _machineState.UpdateCaches(caches =>
        {
            caches.MediaSearchRoots.RemoveAll(existing =>
                string.Equals(existing, folderPath, StringComparison.OrdinalIgnoreCase));
        });
        await _machineState.SaveAsync(cancellationToken).ConfigureAwait(true);
        RefreshMediaSearchFolders();
    }

    public async Task RelinkMediaFileAsync(string assetId, string filePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(assetId) || string.IsNullOrWhiteSpace(filePath))
            return;

        bool ok = await _mediaLibrary.RelinkItemPathAsync(
                assetId,
                filePath,
                copyIntoManagedStorage: ManageMediaAutomatically,
                cancellationToken)
            .ConfigureAwait(true);
        await RefreshContentDiagnosticsAsync(cancellationToken).ConfigureAwait(true);
        RefreshMissingMedia();
        ContentMaintenanceStatus = ok ? "Media relinked." : "Could not relink that file.";
    }

    public async Task RelinkAllMissingMediaAsync(CancellationToken cancellationToken = default)
    {
        int relinked = await _mediaLibrary
            .RelinkMissingFromSearchRootsAsync(_machineState.Caches.MediaSearchRoots, cancellationToken)
            .ConfigureAwait(true);
        await RefreshContentDiagnosticsAsync(cancellationToken).ConfigureAwait(true);
        RefreshMissingMedia();
        ContentMaintenanceStatus = relinked == 0
            ? "No missing media matched the search folders."
            : $"Relinked {relinked} media file{(relinked == 1 ? string.Empty : "s")}.";
    }

    public async Task CopyReferencedMediaIntoLibraryAsync(CancellationToken cancellationToken = default)
    {
        var result = await _mediaLibrary.MigrateExternalMediaToManagedStorageAsync(cancellationToken).ConfigureAwait(true);
        ContentMaintenanceStatus = result.CopiedIntoManagedStorage == 0
            ? "No referenced media needed copying."
            : $"Copied {result.CopiedIntoManagedStorage} file{(result.CopiedIntoManagedStorage == 1 ? string.Empty : "s")} into the library.";
        await RefreshContentDiagnosticsAsync(cancellationToken).ConfigureAwait(true);
        RefreshMissingMedia();
    }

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
        BackgroundContentMaintenanceStatus = snapshot.StatusMessage;
        if (!IsContentMaintenanceBusy)
            ContentMaintenanceStatus = snapshot.StatusMessage;

        if (snapshot.Diagnostics != null)
            ApplyContentDiagnostics(snapshot.Diagnostics);
    }

    private void ApplyContentDiagnostics(ContentDiagnosticsSnapshot snapshot)
    {
        ContentDiagnostics.Clear();
        foreach (var diagnostic in snapshot.Diagnostics)
            ContentDiagnostics.Add(diagnostic);

        ContentDiagnosticsEmptyState = ContentDiagnostics.Count == 0
            ? "No content diagnostics reported."
            : string.Empty;
    }

    private void ApplyAuditResult(ContentAuditResult? audit)
    {
        AuditIssues.Clear();
        if (audit is null)
        {
            LastAuditSummary = "No audit has been run yet.";
            LastAuditAt = "Never";
            AuditIssuesEmptyState = "No audit has been run yet.";
            return;
        }

        foreach (var issue in audit.Issues)
            AuditIssues.Add(issue);
        AuditIssuesEmptyState = AuditIssues.Count == 0
            ? "No audit issues reported."
            : string.Empty;

        if (DateTimeOffset.TryParse(audit.AuditedAt, out var ts))
            LastAuditAt = ts.ToLocalTime().ToString("g");
        else
            LastAuditAt = audit.AuditedAt;

        LastAuditSummary = audit.Issues.Count == 0
            ? "No issues found"
            : $"{audit.Issues.Count} issue{(audit.Issues.Count == 1 ? string.Empty : "s")} detected";
    }

    private void RebuildHealthSummaryCards()
    {
        HealthSummaryCards.Clear();

        var contentRootIssues = HealthIssues
            .Where(IsLibraryHealthIssue)
            .ToList();
        var contentRootLevel = contentRootIssues.Any(i => string.Equals(i.Severity, "error", StringComparison.OrdinalIgnoreCase)) ? "error"
            : contentRootIssues.Any(i => string.Equals(i.Severity, "warning", StringComparison.OrdinalIgnoreCase)) ? "warning"
            : "healthy";
        HealthSummaryCards.Add(new ContentHealthSummaryCard
        {
            Title = "Content Library",
            Status = contentRootLevel == "healthy" ? "Healthy" : contentRootLevel == "warning" ? "Warning" : "Error",
            Description = contentRootLevel == "healthy"
                ? $"Located at {ContentFolderPath}"
                : contentRootIssues.FirstOrDefault()?.Message ?? "Check content root settings.",
            StatusLevel = contentRootLevel,
        });

        HealthSummaryCards.Add(new ContentHealthSummaryCard
        {
            Title = "Last Audit",
            Status = LastAuditAt == "Never" ? "Not run" : LastAuditSummary.Contains("issue") ? "Issues found" : "Passed",
            Description = $"Ran {LastAuditAt} — {LastAuditSummary}",
            StatusLevel = LastAuditAt == "Never" ? "info"
                : LastAuditSummary.Contains("issue") ? "warning"
                : "healthy",
        });

        HealthSummaryCards.Add(new ContentHealthSummaryCard
        {
            Title = "Machine Settings",
            Status = OutputHealthStatus == "healthy" ? "Healthy" : OutputHealthStatus == "warning" ? "Warning" : "Error",
            Description = OutputHealthStatus == "healthy"
                ? "Output display is configured."
                : HealthIssues.FirstOrDefault(i => string.Equals(i.Area, "output", StringComparison.OrdinalIgnoreCase))?.Message
                  ?? "One or more machine settings need attention.",
            StatusLevel = OutputHealthStatus,
        });
    }

    private static bool IsLibraryHealthIssue(SettingsHealthIssue issue) =>
        string.Equals(issue.Area, "content-root", StringComparison.OrdinalIgnoreCase)
        || string.Equals(issue.Area, "libraryManagement", StringComparison.OrdinalIgnoreCase);

}

/// <summary>Editable per-screen route row for Settings output Looks.</summary>
public sealed partial class OutputLookScreenRouteSettingsItem : ObservableObject
{
    /// <summary>Stable audience feed id.</summary>
    public string FeedId { get; init; } = string.Empty;

    /// <summary>Display name shown in Settings.</summary>
    public string DisplayName { get; init; } = string.Empty;

    [ObservableProperty]
    public partial bool SlideEnabled { get; set; } = true;

    [ObservableProperty]
    public partial bool MediaEnabled { get; set; } = true;

    [ObservableProperty]
    public partial bool MaskEnabled { get; set; } = true;

    [ObservableProperty]
    public partial string SlideThemeVariantId { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MaskId { get; set; } = string.Empty;

    /// <summary>Candidate Slide theme-variant option keys for the row dropdown.</summary>
    public System.Collections.ObjectModel.ObservableCollection<string> SlideThemeVariantOptions { get; init; } = new();

    /// <summary>Creates a persisted route definition from the editable row.</summary>
    public OutputLookFeedRouting ToDefinition()
    {
        string? themeVariantId = string.IsNullOrWhiteSpace(SlideThemeVariantId)
            ? null
            : SlideThemeVariantId.Trim();
        string? maskId = string.IsNullOrWhiteSpace(MaskId)
            ? null
            : MaskId.Trim();

        OutputLookFeedRouting route = new()
        {
            FeedId = FeedId,
            Slide = SlideEnabled,
            Media = MediaEnabled,
            Layers =
            [
                CreateRoute(OutputLayerKind.Slide, SlideEnabled, themeVariantId: themeVariantId),
                CreateRoute(OutputLayerKind.Media, MediaEnabled),
                CreateRoute(OutputLayerKind.Audio, MediaEnabled),
                CreateRoute(OutputLayerKind.Mask, MaskEnabled, maskId: maskId),
            ],
        };
        OutputRoutingDefaults.EnsureLayerRoutes(route);
        return route;
    }

    private static OutputLayerRouteDefinition CreateRoute(
        OutputLayerKind layerKind,
        bool enabled,
        string? themeVariantId = null,
        string? maskId = null) =>
        new()
        {
            Layer = OutputRoutingDefaults.GetLayerId(layerKind),
            Enabled = enabled,
            ThemeVariantId = themeVariantId,
            MaskId = maskId,
        };
}

/// <summary>Editable clear group row for Settings.</summary>
public sealed partial class ClearGroupSettingsItem : ObservableObject
{
    /// <summary>Raised when the operator changes a value the item edits (a field, a scope, or a layer choice). Not raised while the item is built.</summary>
    public event EventHandler? Edited;

    private static readonly HashSet<string> EditablePropertyNames = new(StringComparer.Ordinal)
    {
        nameof(Name), nameof(Icon), nameof(TintEnabled), nameof(TintColor),
        nameof(StopPresentationTimeline), nameof(StopAnnouncementTimeline),
    };

    /// <inheritdoc />
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is not null && EditablePropertyNames.Contains(e.PropertyName))
            Edited?.Invoke(this, EventArgs.Empty);
    }

    private void OnNestedEdited()
    {
        RefreshResolved();
        Edited?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Stable clear group id.</summary>
    public string Id { get; init; } = string.Empty;

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Icon { get; set; } = "\uE894";

    [ObservableProperty]
    public partial bool TintEnabled { get; set; }

    [ObservableProperty]
    public partial string TintColor { get; set; } = "#C42B1C";

    [ObservableProperty]
    public partial bool StopPresentationTimeline { get; set; }

    [ObservableProperty]
    public partial bool StopAnnouncementTimeline { get; set; }

    /// <summary>Editable scope checklist.</summary>
    public ObservableCollection<ClearScopeSettingsItem> Scopes { get; } = new();

    /// <summary>
    /// One row per layer of the stack, top of the output first, audio lane last; Mask is not here (it is never cleared).
    /// A checked row is an explicit id in <c>Layers</c> (C736).
    /// </summary>
    public ObservableCollection<ClearLayerSettingsItem> LayerChoices { get; } = new();

    /// <summary>"Clears Slide, Media" for the choices now made; the layers <c>ClearGroupResolver.Resolve</c> gives.</summary>
    [ObservableProperty]
    public partial string ResolvedSummary { get; set; } = string.Empty;

    private LayerStackDefinition? _stack;

    /// <summary>
    /// Creates an editable settings item from a persisted definition.
    /// Ensures: the layer rows follow <paramref name="stack"/>. An explicit id the stack does not list (no stack, or a layer it lost)
    /// is not shown but is kept, so a save never erases it. Scopes are read as stored, never inferred from <c>Layers</c>.
    /// </summary>
    public static ClearGroupSettingsItem FromDefinition(OutputLookClearGroupDefinition definition, LayerStackDefinition? stack = null)
    {
        ArgumentNullException.ThrowIfNull(definition);

        HashSet<OutputClearScope> selectedScopes = definition.Scopes.ToHashSet();
        var item = new ClearGroupSettingsItem
        {
            Id = string.IsNullOrWhiteSpace(definition.Id) ? $"clear-{Guid.NewGuid():N}" : definition.Id,
            Name = string.IsNullOrWhiteSpace(definition.Name) ? "Clear Group" : definition.Name,
            Icon = string.IsNullOrWhiteSpace(definition.Icon) ? "" : definition.Icon,
            TintEnabled = definition.TintEnabled,
            TintColor = string.IsNullOrWhiteSpace(definition.TintColor) ? "#C42B1C" : definition.TintColor!,
            StopPresentationTimeline = definition.StopPresentationTimeline,
            StopAnnouncementTimeline = definition.StopAnnouncementTimeline,
            _stack = stack,
        };

        foreach (OutputClearScope scope in Enum.GetValues<OutputClearScope>())
        {
            item.Scopes.Add(new ClearScopeSettingsItem
            {
                Scope = scope,
                DisplayName = ToDisplayName(scope),
                IsSelected = selectedScopes.Contains(scope),
            });
        }

        item.AddLayerChoices(definition);
        item.RefreshResolved();
        return item;
    }

    private void AddLayerChoices(OutputLookClearGroupDefinition definition)
    {
        foreach (ClearScopeSettingsItem scope in Scopes)
            scope.PropertyChanged += (_, _) => OnNestedEdited();

        HashSet<LayerId> explicitIds = definition.Layers
            .Select(static text => LayerId.TryNormalize(text, out LayerId id) ? id : default)
            .Where(static id => id.Value is not null)
            .ToHashSet();
        if (_stack is not null)
        {
            foreach (LayerDefinition layer in _stack.VisualBottomToTop.Reverse().Append(_stack.Audio))
                AddLayerChoice(layer, explicitIds);
        }

        // An id this page does not list (no stack given, or a layer the stack lost) is kept, so a save never erases it.
        _unlistedLayers = explicitIds.Where(id => LayerChoices.All(choice => choice.Id != id)).Select(static id => id.Value).ToList();
    }

    private void AddLayerChoice(LayerDefinition layer, HashSet<LayerId> explicitIds)
    {
        if (layer.Id.Value == BuiltInLayerIds.Mask)
            return;

        var choice = new ClearLayerSettingsItem { Id = layer.Id, DisplayName = layer.Name, IsSelected = explicitIds.Contains(layer.Id) };
        choice.PropertyChanged += (_, _) => OnNestedEdited();
        LayerChoices.Add(choice);
    }

    private List<string> _unlistedLayers = [];

    private void RefreshResolved()
    {
        if (_stack is null)
        {
            ResolvedSummary = string.Empty;
            return;
        }

        IReadOnlyList<LayerId> resolved = ClearGroupResolver.Resolve(ToDefinition(), _stack);
        ResolvedSummary = resolved.Count == 0
            ? "Clears nothing yet"
            : "Clears " + string.Join(", ", resolved.Select(id => _stack.Find(id)?.Name ?? id.Value));
    }

    /// <summary>Creates a persisted definition from the editable item. Ensures: <c>Layers</c> holds only the checked layer ids.</summary>
    public OutputLookClearGroupDefinition ToDefinition()
    {
        OutputClearScope[] selectedScopes = Scopes
            .Where(static scope => scope.IsSelected)
            .Select(static scope => scope.Scope)
            .ToArray();

        return new OutputLookClearGroupDefinition
        {
            Id = Id,
            Name = string.IsNullOrWhiteSpace(Name) ? "Clear Group" : Name.Trim(),
            Icon = string.IsNullOrWhiteSpace(Icon) ? "" : Icon.Trim(),
            TintEnabled = TintEnabled,
            TintColor = TintEnabled && !string.IsNullOrWhiteSpace(TintColor) ? TintColor.Trim() : null,
            Scopes = selectedScopes.ToList(),
            StopPresentationTimeline = StopPresentationTimeline,
            StopAnnouncementTimeline = StopAnnouncementTimeline,
            Layers = [.. LayerChoices.Where(static choice => choice.IsSelected).Select(static choice => choice.Id.Value), .. _unlistedLayers],
        };
    }


    private static string ToDisplayName(OutputClearScope scope) =>
        scope switch
        {
            OutputClearScope.AudioEffects => "Audio Effects",
            OutputClearScope.PresentationMedia => "Presentation Media",
            OutputClearScope.VideoInput => "Video Input",
            _ => scope.ToString(),
        };
}

/// <summary>One layer checkbox row of a clear group: an explicit layer id the group clears.</summary>
public sealed partial class ClearLayerSettingsItem : ObservableObject
{
    /// <summary>The layer id.</summary>
    public LayerId Id { get; init; }

    /// <summary>The layer name.</summary>
    public string DisplayName { get; init; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>One missing media asset on Settings → Library.</summary>
public sealed class MissingMediaRow
{
    public string AssetId { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string Message { get; init; } = string.Empty;
}

/// <summary>Editable clear scope checkbox row for Settings.</summary>
public sealed partial class ClearScopeSettingsItem : ObservableObject
{
    /// <summary>Scope represented by this row.</summary>
    public OutputClearScope Scope { get; init; }

    /// <summary>Operator-facing row label.</summary>
    public string DisplayName { get; init; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>Whether this scope exposes timeline stop options.</summary>
    public bool HasTimelineOption => Scope is OutputClearScope.Presentation or OutputClearScope.Announcements;
}