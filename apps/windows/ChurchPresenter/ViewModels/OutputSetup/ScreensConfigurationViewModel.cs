#nullable enable

using System.Collections.ObjectModel;

using ChurchPresenter.Backend.Output;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Services.Output.Screens;

using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.UI.Dispatching;

namespace ChurchPresenter.ViewModels;

/// <summary>One blend zone drawn on a preview tile.</summary>
/// <param name="Left">Zone left, 0..1 of the tile.</param>
/// <param name="Width">Zone width, 0..1 of the tile.</param>
public sealed record PreviewBlendZone(double Left, double Width);

/// <summary>One slot of the arrangement preview.</summary>
/// <remarks>Ensures: <c>X</c>, <c>Y</c>, <c>Width</c>, and <c>Height</c> are normalized 0..1 of the preview canvas.</remarks>
/// <param name="Slot">Zero-based slot.</param>
/// <param name="X">Tile left.</param>
/// <param name="Y">Tile top.</param>
/// <param name="Width">Tile width.</param>
/// <param name="Height">Tile height.</param>
/// <param name="MonitorName">Assigned monitor name, or empty for a free slot.</param>
/// <param name="BlendZones">Edge-blend zones, only on inner edges (I151).</param>
public sealed record ArrangementPreviewTile(
    int Slot,
    double X,
    double Y,
    double Width,
    double Height,
    string MonitorName,
    IReadOnlyList<PreviewBlendZone> BlendZones);

/// <summary>
/// View model of the operator Screens configuration (Settings › Screens).
/// Ensures: reloads when <c>IScreenConfigurationService.Changed</c> or <c>IOutputTopologyService.Changed</c> fires, marshaled to the UI thread;
/// never polls (I148); a command that the service rejects leaves the lists unchanged and surfaces the error text in <see cref="ErrorMessage"/>.
/// Requires: constructed and used on the UI thread; the view calls <see cref="AttachAsync"/> when it loads and <see cref="Detach"/> when it unloads.
/// </summary>
public sealed partial class ScreensConfigurationViewModel : ObservableObject
{
    private const int DefaultOverlapPx = 128;

    private readonly IScreenConfigurationService _screens;
    private readonly IOutputTopologyService _topology;
    private readonly ILocalDisplayCatalogService _displays;
    private readonly IMonitorIdentifyService _identify;
    private readonly DispatcherQueue? _dispatcher;
    private IReadOnlyList<ConfiguredScreen> _current = Array.Empty<ConfiguredScreen>();
    private IReadOnlyList<MonitorInfoDto> _monitorList = Array.Empty<MonitorInfoDto>();
    private bool _attached;
    private bool _reloadQueued;
    private string? _selectedId;

    /// <summary>Creates the view model.</summary>
    public ScreensConfigurationViewModel(
        IScreenConfigurationService screens,
        IOutputTopologyService topology,
        ILocalDisplayCatalogService displays,
        IMonitorIdentifyService identify)
    {
        _screens = screens ?? throw new ArgumentNullException(nameof(screens));
        _topology = topology ?? throw new ArgumentNullException(nameof(topology));
        _displays = displays ?? throw new ArgumentNullException(nameof(displays));
        _identify = identify ?? throw new ArgumentNullException(nameof(identify));
        _dispatcher = DispatcherQueue.GetForCurrentThread();
    }

    /// <summary>Audience screens in configured order.</summary>
    public ObservableCollection<ScreenRowItem> AudienceScreens { get; } = new();

    /// <summary>Stage screens in configured order.</summary>
    public ObservableCollection<ScreenRowItem> StageScreens { get; } = new();

    /// <summary>Connected monitors that can fill a slot, in stable order.</summary>
    public ObservableCollection<MonitorInfoDto> Monitors { get; } = new();

    /// <summary>Preview tiles of the selected screen, one per slot.</summary>
    public ObservableCollection<ArrangementPreviewTile> PreviewTiles { get; } = new();

    /// <summary>The screen the preview shows; null when none is selected.</summary>
    public ScreenRowItem? SelectedScreen
    {
        get => AllRows().FirstOrDefault(row => row.Id == _selectedId);
        set => Select(value);
    }

    /// <summary>Name of the previewed screen.</summary>
    [ObservableProperty]
    public partial string PreviewName { get; set; } = string.Empty;

    /// <summary>Picture size of the previewed screen, such as "7280 × 2160"; "No monitor assigned" when no slot has a monitor.</summary>
    [ObservableProperty]
    public partial string PreviewSize { get; set; } = string.Empty;

    /// <summary>True when a screen is selected, so the preview has something to draw.</summary>
    [ObservableProperty]
    public partial bool HasPreview { get; set; }

    /// <summary>True while the identify overlays of the selected screen show. Selecting another screen turns it off.</summary>
    [ObservableProperty]
    public partial bool IsIdentifying { get; set; }

    /// <summary>Width divided by height of the preview area.</summary>
    [ObservableProperty]
    public partial double PreviewAspect { get; set; } = 16.0 / 9.0;

    /// <summary>Raised value that changes when the preview picture changed; the view redraws on it.</summary>
    [ObservableProperty]
    public partial int PreviewVersion { get; set; }

    /// <summary>True when the selected screen is Mirrored, so each tile says "Same picture".</summary>
    [ObservableProperty]
    public partial bool PreviewIsMirror { get; set; }

    /// <summary>Operator-facing text of the last rejected command; empty when none.</summary>
    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    /// <summary>True while <see cref="ErrorMessage"/> shows.</summary>
    [ObservableProperty]
    public partial bool HasError { get; set; }

    /// <summary>True when the selected screen has at least one connected monitor to identify.</summary>
    [ObservableProperty]
    public partial bool CanIdentify { get; set; }

    /// <summary>Loads the screens and starts to follow changes.</summary>
    /// <remarks>Ensures: after the first attach and after each <see cref="Detach"/>, the first audience screen is selected and open, so the preview is never empty while a screen exists.</remarks>
    public async Task AttachAsync()
    {
        if (_attached)
            return;

        _attached = true;
        _screens.Changed += OnServiceChanged;
        _topology.Changed += OnServiceChanged;
        try
        {
            await _screens.LoadAsync().ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
        }

        Reload();
    }

    /// <summary>Stops to follow changes and hides identify overlays.</summary>
    public void Detach()
    {
        if (!_attached)
            return;

        _attached = false;
        _screens.Changed -= OnServiceChanged;
        _topology.Changed -= OnServiceChanged;
        _identify.HideIdentifiers();
        IsIdentifying = false;

        // The next open starts on the first audience screen, not on the screen shown last time.
        _selectedId = null;
    }

    /// <summary>Adds an Audience screen and selects it.</summary>
    public async Task AddAudienceScreenAsync() => await AddAsync(OutputScreenKind.Audience).ConfigureAwait(true);

    /// <summary>Adds a Stage screen and selects it.</summary>
    public async Task AddStageScreenAsync() => await AddAsync(OutputScreenKind.Stage).ConfigureAwait(true);

    /// <summary>Renames a screen.</summary>
    public Task RenameAsync(string screenId, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            FindRow(screenId)?.ResetControls();
            return Task.CompletedTask;
        }

        return RunAsync(screenId, () => _screens.RenameScreenAsync(screenId, name.Trim()));
    }

    /// <summary>Deletes a screen; the last Audience screen cannot be deleted.</summary>
    public Task DeleteAsync(string screenId)
    {
        if (FindRow(screenId) is { CanDelete: false })
        {
            ShowError("The last audience screen cannot be deleted.");
            return Task.CompletedTask;
        }

        return RunAsync(screenId, () => _screens.DeleteScreenAsync(screenId));
    }

    /// <summary>Changes the arrangement of a screen.</summary>
    public Task SetArrangementAsync(string screenId, ScreenArrangement arrangement)
    {
        ConfiguredScreen? screen = _current.FirstOrDefault(s => s.Id == screenId);
        string? invalid = screen is null ? null : arrangement.Validate(screen.Kind, screen.CellWidth);
        if (invalid is not null)
        {
            ShowError(invalid);
            FindRow(screenId)?.ResetControls();
            return Task.CompletedTask;
        }

        return RunAsync(screenId, () => _screens.SetArrangementAsync(screenId, arrangement));
    }

    /// <summary>Switches a screen to another arrangement type with sensible grid and overlap values.</summary>
    public Task SetArrangementTypeAsync(string screenId, ScreenArrangementType type)
    {
        ConfiguredScreen? screen = _current.FirstOrDefault(s => s.Id == screenId);
        if (screen is null || screen.Arrangement.Type == type)
            return Task.CompletedTask;

        return SetArrangementAsync(screenId, ArrangementFor(screen.Arrangement, type, screen.CellWidth));
    }

    /// <summary>Assigns a monitor to a slot, or clears it when <paramref name="displayKey"/> is null.</summary>
    public async Task<OutputCommandResult> AssignDisplayAsync(string screenId, int slot, string? displayKey)
    {
        try
        {
            OutputCommandResult result = await _screens.AssignDisplayAsync(screenId, slot, displayKey).ConfigureAwait(true);
            if (result.Succeeded)
                ClearError();
            else
                ShowError(DescribeError(result));

            Reload();
            if (!result.Succeeded)
                FindRow(screenId)?.ResetControls();

            return result;
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
            Reload();
            return new OutputCommandResult(OutputCommandError.EndpointMissing, exception.Message);
        }
    }

    /// <summary>Shows or hides the identify overlay on each connected monitor of the selected screen.</summary>
    /// <remarks>Ensures: overlays of other screens are hidden first, so only the selected screen's monitors show a number.</remarks>
    public void SetIdentifying(bool show)
    {
        _identify.HideIdentifiers();
        ConfiguredScreen? screen = _current.FirstOrDefault(s => s.Id == _selectedId);
        IsIdentifying = show && screen is not null;
        if (!IsIdentifying)
            return;

        foreach (ScreenSlotAssignment slot in screen!.Slots.Where(s => s.IsConnected))
        {
            MonitorInfoDto? monitor = _monitorList.FirstOrDefault(m => m.StableKey == slot.DisplayKey);
            if (monitor is not null)
                _identify.ToggleIdentifier(monitor.Index);
        }
    }

    /// <summary>Clears the error text.</summary>
    public void ClearError()
    {
        ErrorMessage = string.Empty;
        HasError = false;
    }

    /// <summary>Re-reads the screens and monitors and updates every list in place.</summary>
    public void Reload()
    {
        _reloadQueued = false;
        IReadOnlyList<ConfiguredScreen> screens = _screens.Screens;
        IReadOnlyList<MonitorInfoDto> monitors = _displays.GetDisplays();
        _current = screens;
        _monitorList = monitors;
        SyncMonitors(monitors);

        var context = new ScreenListContext(monitors, screens);
        int audienceCount = screens.Count(s => s.Kind == OutputScreenKind.Audience);
        SyncRows(AudienceScreens, screens.Where(s => s.Kind == OutputScreenKind.Audience).ToList(), context, audienceCount);
        SyncRows(StageScreens, screens.Where(s => s.Kind == OutputScreenKind.Stage).ToList(), context, audienceCount);
        EnsureSelection();
        RebuildPreview();
    }

    private static ScreenArrangement ArrangementFor(ScreenArrangement current, ScreenArrangementType type, int cellWidth) => type switch
    {
        ScreenArrangementType.Grouped => new ScreenArrangement(type, Math.Max(1, current.Rows), current.Columns > 1 ? current.Columns : 2),
        ScreenArrangementType.EdgeBlend => new ScreenArrangement(type, 1, Math.Max(2, current.Columns), Math.Min(DefaultOverlapPx, cellWidth / 2)),
        _ => new ScreenArrangement(type),
    };

    private static string DescribeError(OutputCommandResult result) => result.Error switch
    {
        OutputCommandError.OutputCapacityExceeded =>
            $"A machine can drive at most {OutputCapacity.MaxUniqueOutputs} outputs. Remove a monitor from another screen first.",
        OutputCommandError.EndpointMissing => "That monitor is not connected.",
        _ => string.IsNullOrWhiteSpace(result.Detail) ? $"The change was not applied ({result.Error})." : result.Detail,
    };

    private IEnumerable<ScreenRowItem> AllRows() => AudienceScreens.Concat(StageScreens);

    private ScreenRowItem? FindRow(string screenId) => AllRows().FirstOrDefault(row => row.Id == screenId);

    private void ShowError(string message)
    {
        ErrorMessage = message;
        HasError = true;
    }

    private void OnServiceChanged(object? sender, EventArgs e)
    {
        if (_dispatcher is null)
        {
            Reload();
            return;
        }

        if (_reloadQueued)
            return;

        _reloadQueued = true;
        if (!_dispatcher.TryEnqueue(Reload))
            _reloadQueued = false;
    }

    private async Task AddAsync(OutputScreenKind kind)
    {
        try
        {
            ConfiguredScreen created = await _screens.CreateScreenAsync(kind, null).ConfigureAwait(true);
            ClearError();
            _selectedId = created.Id;
            Reload();
            Select(FindRow(created.Id));
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
        }
    }

    private async Task RunAsync(string screenId, Func<Task> command)
    {
        try
        {
            await command().ConfigureAwait(true);
            ClearError();
        }
        catch (Exception exception)
        {
            ShowError(exception.Message);
            FindRow(screenId)?.ResetControls();
        }

        Reload();
    }

    private void Select(ScreenRowItem? row)
    {
        string? id = row?.Id;
        if (_selectedId != id)
        {
            if (IsIdentifying)
                SetIdentifying(false);

            _selectedId = id;
            OnPropertyChanged(nameof(SelectedScreen));
        }

        foreach (ScreenRowItem other in AllRows())
            other.IsExpanded = other.Id == id && other.IsExpanded;

        if (row is not null && !row.IsExpanded)
            row.IsExpanded = true;

        RebuildPreview();
    }

    private void OnRowExpanded(ScreenRowItem row)
    {
        if (_selectedId == row.Id)
            return;

        Select(row);
    }

    private void EnsureSelection()
    {
        if (FindRow(_selectedId ?? string.Empty) is not null)
            return;

        ScreenRowItem? first = AudienceScreens.FirstOrDefault() ?? StageScreens.FirstOrDefault();
        _selectedId = first?.Id;
        OnPropertyChanged(nameof(SelectedScreen));
        if (first is not null)
            first.IsExpanded = true;
    }

    private void SyncMonitors(IReadOnlyList<MonitorInfoDto> monitors)
    {
        if (Monitors.SequenceEqual(monitors))
            return;

        Monitors.Clear();
        foreach (MonitorInfoDto monitor in monitors)
            Monitors.Add(monitor);
    }

    private void SyncRows(
        ObservableCollection<ScreenRowItem> target,
        IReadOnlyList<ConfiguredScreen> screens,
        ScreenListContext context,
        int audienceCount)
    {
        List<ScreenRowItem> wanted = screens
            .Select(screen => AllRows().FirstOrDefault(row => row.Id == screen.Id)
                ?? new ScreenRowItem(screen.Id, screen.Kind, OnRowExpanded))
            .ToList();

        if (!target.SequenceEqual(wanted))
        {
            target.Clear();
            foreach (ScreenRowItem row in wanted)
                target.Add(row);
        }

        foreach (ConfiguredScreen screen in screens)
        {
            bool canDelete = screen.Kind != OutputScreenKind.Audience || audienceCount > 1;
            target.First(row => row.Id == screen.Id).Update(screen, context, canDelete);
        }
    }

    private void RebuildPreview()
    {
        ConfiguredScreen? screen = _current.FirstOrDefault(s => s.Id == _selectedId);
        HasPreview = screen is not null;
        if (screen is null)
        {
            PreviewName = string.Empty;
            PreviewSize = string.Empty;
            PreviewTiles.Clear();
            CanIdentify = false;
            PreviewVersion++;
            return;
        }

        ArrangementPreviewLayoutResult layout = ArrangementPreviewLayout.Build(screen);
        PixelSize canvas = screen.Arrangement.CanvasSize(screen.CellWidth, screen.CellHeight);
        PreviewName = screen.Name;
        string size = screen.Slots.Any(s => s.DisplayKey is not null) ? $"{canvas.Width} × {canvas.Height}" : "No monitor assigned";
        CanIdentify = screen.Slots.Any(s => s.IsConnected);
        PreviewIsMirror = screen.Arrangement.Type == ScreenArrangementType.Mirror;
        bool same = PreviewSize == size
            && Math.Abs(PreviewAspect - layout.Aspect) < 1e-9
            && ArrangementPreviewLayout.SameTiles(PreviewTiles.ToList(), layout.Tiles);
        if (same)
            return;

        PreviewSize = size;
        PreviewAspect = layout.Aspect;
        PreviewTiles.Clear();
        foreach (ArrangementPreviewTile tile in layout.Tiles)
            PreviewTiles.Add(tile);

        PreviewVersion++;
    }
}
