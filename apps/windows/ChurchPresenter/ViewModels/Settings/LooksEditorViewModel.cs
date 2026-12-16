using System.Collections.ObjectModel;
using System.ComponentModel;

using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Backend.Pipeline.Cues;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Models.Output;
using ChurchPresenter.Models.Themes;
using ChurchPresenter.Services.Output;
using ChurchPresenter.Services.Settings;
using ChurchPresenter.Services.Themes;

using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// Settings › Screens › Looks: a tab per Look, a gallery of audience-screen tiles that show what the selected Look puts on
/// each screen, and one settings panel for the selected screens. Every Look is editable (I146), as in ProPresenter.
/// Requires: <see cref="LoadAsync"/> runs on the UI thread before the page binds.
/// Ensures: an edit updates the tiles and the panel at once, then writes the selected Look through
/// <c>IOutputRoutingService.SetLookRoutesAsync</c>; writes run one at a time and the last state wins. An edit never makes a
/// Look live; only <see cref="MakeLiveAsync"/> does, through <c>ICueDispatcher.SetLookAsync</c> (I9, I15).
/// Ensures: Audio is never shown, and a route for it is neither read nor written (I101, C740).
/// Ensures: <c>IOutputRoutingService.Changed</c> may arrive on a worker thread; the view model reloads on the UI thread, keeps
/// the selected Look and the selected screens, and does not undo an edit that is still being written.
/// </summary>
public sealed partial class LooksEditorViewModel : ObservableObject
{
    private readonly IOutputRoutingService _routing;
    private readonly ICueDispatcher _cues;
    private readonly IThemeLibraryService _themes;
    private readonly IMachineStateService _machineState;
    private readonly ISharedConfigService _sharedConfig;
    private readonly ILayerStackService _stack;
    private readonly ILogger<LooksEditorViewModel> _logger;

    private DispatcherQueue? _dispatcher;
    private CancellationTokenSource _cts = new();
    private bool _detached;

    // Writes run one at a time. _pending holds the newest unconfirmed routes of each Look, so a reload never undoes an edit.
    private readonly Dictionary<string, List<OutputLookFeedRouting>> _pending = new(StringComparer.Ordinal);
    private Task _drain = Task.CompletedTask;
    private bool _writing;
    private bool _reloadDeferred;

    private bool _reloading;
    private bool _panelRefresh;
    private List<OutputLookFeedRouting> _working = [];
    private List<string> _selectedFeedIds = [];

    private Dictionary<string, string> _themeLabels = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, WriteableBitmap?> _previews = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _rendering = new(StringComparer.OrdinalIgnoreCase);
    private readonly ThemeSlidePreviewRenderer _renderer = new();

    public LooksEditorViewModel(
        IOutputRoutingService routing,
        ICueDispatcher cues,
        IThemeLibraryService themes,
        IMachineStateService machineState,
        ISharedConfigService sharedConfig,
        ILayerStackService stack,
        ILogger<LooksEditorViewModel> logger)
    {
        _routing = routing ?? throw new ArgumentNullException(nameof(routing));
        _cues = cues ?? throw new ArgumentNullException(nameof(cues));
        _themes = themes ?? throw new ArgumentNullException(nameof(themes));
        _machineState = machineState ?? throw new ArgumentNullException(nameof(machineState));
        _sharedConfig = sharedConfig ?? throw new ArgumentNullException(nameof(sharedConfig));
        _stack = stack ?? throw new ArgumentNullException(nameof(stack));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Height of the layer stack drawn in each tile: one 30 px slot per layer, plus the sheet box (62 px).</summary>
    [ObservableProperty]
    public partial double StackHeight { get; set; } = 242;

    private static readonly LayerId SlideLayer = new(BuiltInLayerIds.Slide);
    private static readonly LayerId MaskLayer = new(BuiltInLayerIds.Mask);

    // The visual layers of the stack, top of the output first. Audio is never here (I101).
    private IReadOnlyList<LayerDefinition> _layers = [];

    // Reads the stack into the panel switches, in place by layer id: a custom layer gets a switch, a removed one loses it.
    private void SyncLayers()
    {
        _layers = LookLayers.TopFirst(_stack.Current);
        StackHeight = 62 + (Math.Clamp(_layers.Count, 1, LookScreenTile.MaxVisibleSlots) - 1) * 30;
        _panelRefresh = true;
        try
        {
            for (int index = 0; index < _layers.Count; index++)
                PlaceSwitch(_layers[index], index);

            for (int i = Layers.Count - 1; i >= _layers.Count; i--)
            {
                Layers[i].PropertyChanged -= OnSwitchChanged;
                Layers.RemoveAt(i);
            }
        }
        finally
        {
            _panelRefresh = false;
        }
    }

    private void PlaceSwitch(LayerDefinition layer, int index)
    {
        int at = IndexOfSwitch(layer.Id);
        LookLayerSwitch layerSwitch;
        if (at < 0)
        {
            layerSwitch = new LookLayerSwitch { Layer = layer.Id, IsOn = false };
            layerSwitch.PropertyChanged += OnSwitchChanged;
            Layers.Insert(index, layerSwitch);
        }
        else
        {
            layerSwitch = Layers[at];
            if (at != index)
                Layers.Move(at, index);
        }

        layerSwitch.IsAvailable = layer.IsEnabled;
        layerSwitch.DisplayName = layer.IsEnabled ? LookLayers.Name(layer) : $"{LookLayers.Name(layer)} (layer is off)";
        layerSwitch.Glyph = LookLayers.Glyph(layer);
    }

    private int IndexOfSwitch(LayerId id)
    {
        for (int i = 0; i < Layers.Count; i++)
        {
            if (Layers[i].Layer == id)
                return i;
        }

        return -1;
    }

    private void OnStackChanged(object? sender, LayerStackChangedEventArgs e)
    {
        DispatcherQueue? queue = _dispatcher;
        if (queue is null)
            return;

        if (queue.HasThreadAccess)
            Reload();
        else
            queue.TryEnqueue(() => Reload());
    }

    // ── Looks (tabs) ─────────────────────────────────────────────────────────

    /// <summary>Every Look, in stored order. Never empty after <see cref="LoadAsync"/> (I146).</summary>
    public ObservableCollection<LookListItem> Looks { get; } = [];

    /// <summary>The Look being edited. Ensures: never null after <see cref="LoadAsync"/>; the live Look is selected first.</summary>
    [ObservableProperty]
    public partial LookListItem? SelectedLook { get; set; }

    /// <summary>True when <see cref="SelectedLook"/> is live; the page hides Make live.</summary>
    [ObservableProperty]
    public partial bool IsSelectedLive { get; set; }
    partial void OnSelectedLookChanged(LookListItem? value)
    {
        // A reload sets the selection while it syncs; it refreshes everything once at the end.
        if (_reloading || value is null)
            return;

        IsSelectedLive = value.IsLive;
        RefreshSelectedLook();
    }

    /// <summary>Ensures: true when <paramref name="look"/> is not live and is not the only Look (I146).</summary>
    public bool CanDelete(LookListItem look) => !look.IsLive && Looks.Count > 1;

    /// <summary>Ensures: creates "New look" (every layer on) after the others and selects it; the live Look does not change.</summary>
    public async Task NewLookAsync()
    {
        await WaitForWritesAsync();
        await RunLookEditAsync(() => _routing.CreateLookAsync("New look"), "The look could not be created.");
    }

    /// <summary>Ensures: creates "{name} copy" from <paramref name="look"/> and selects it; the live Look does not change.</summary>
    public async Task DuplicateAsync(LookListItem look)
    {
        await WaitForWritesAsync();
        await RunLookEditAsync(() => _routing.CreateLookAsync($"{look.Name} copy", look.Id), "The look could not be copied.");
    }

    // Runs a create or copy. A failure shows in ErrorMessage; a success selects the new Look.
    private async Task RunLookEditAsync(Func<Task<OutputLookDefinition>> create, string failure)
    {
        try
        {
            OutputLookDefinition created = await create();
            ErrorMessage = string.Empty;
            Reload(created.Id);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "A Look edit failed.");
            ErrorMessage = failure;
        }
    }

    /// <summary>Plain message when the last Look write failed; empty otherwise. The page shows it in an InfoBar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorMessage { get; set; } = string.Empty;

    /// <summary>True while <see cref="ErrorMessage"/> has text.</summary>
    public bool HasError => ErrorMessage.Length > 0;

    /// <summary>Ensures: a blank name changes nothing; otherwise the Look takes the (unique) name.</summary>
    public async Task RenameAsync(LookListItem look, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return;

        await WaitForWritesAsync();
        try
        {
            await _routing.RenameLookAsync(look.Id, name);
            ErrorMessage = string.Empty;
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Could not rename Look {LookId}.", look.Id);
            ErrorMessage = "The look could not be renamed.";
        }

        Reload();
    }

    /// <summary>
    /// Requires: <see cref="CanDelete"/>; otherwise nothing happens. Ensures: the Look is deleted; when it was selected, the
    /// live Look is selected.
    /// </summary>
    public async Task DeleteAsync(LookListItem look)
    {
        if (!CanDelete(look))
            return;

        await WaitForWritesAsync();
        try
        {
            await _routing.DeleteLookAsync(look.Id);
            ErrorMessage = string.Empty;
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Could not delete Look {LookId}.", look.Id);
            ErrorMessage = "The look could not be deleted.";
        }

        Reload();
    }

    /// <summary>Ensures: <paramref name="look"/> becomes live through <c>ICueDispatcher.SetLookAsync</c> only.</summary>
    public async Task MakeLiveAsync(LookListItem look)
    {
        // Pending edits reach the Look first, so the live Look carries what the operator sees.
        await WaitForWritesAsync();
        DispatchReceipt receipt = await _cues.SetLookAsync(look.Id);
        if (!receipt.Succeeded)
            _logger.LogWarning("Make live was not accepted for Look {LookId}.", look.Id);
        ErrorMessage = receipt.Succeeded ? string.Empty : "The look could not be made live.";

        Reload();
    }

    // ── Screens (gallery) ────────────────────────────────────────────────────

    /// <summary>One tile per audience screen, in feed order, showing <see cref="SelectedLook"/>.</summary>
    public ObservableCollection<LookScreenTile> Screens { get; } = [];

    /// <summary>
    /// Sets the screens the panel edits. The page calls it when the gallery selection changes.
    /// Ensures: an empty selection is replaced by the first screen; <see cref="Layers"/>, <see cref="SelectionTitle"/>,
    /// <see cref="SelectionDetail"/>, the theme summary, and the mask summary describe the selection.
    /// </summary>
    public void SetScreenSelection(IEnumerable<LookScreenTile> tiles)
    {
        _selectedFeedIds = tiles.Select(static tile => tile.FeedId).ToList();
        RefreshSelection();
    }

    /// <summary>The selected screens, in feed order. Never empty while <see cref="Screens"/> is not empty.</summary>
    public IReadOnlyList<LookScreenTile> SelectedScreens { get; private set; } = [];

    /// <summary>The screen name, or "{n} screens".</summary>
    [ObservableProperty]
    public partial string SelectionTitle { get; set; } = string.Empty;

    /// <summary>Empty for one screen; the screen names, comma separated, for several.</summary>
    [ObservableProperty]
    public partial string SelectionDetail { get; set; } = string.Empty;

    /// <summary>True when there is at least one audience screen.</summary>
    [ObservableProperty]
    public partial bool HasScreens { get; set; }

    // ── Panel ────────────────────────────────────────────────────────────────

    /// <summary>
    /// One switch per visual layer of the stack, top of the output first, custom layers included.
    /// Ensures: each <see cref="LookLayerSwitch.IsOn"/> is true when every selected screen has the layer on, false when none
    /// has, and null when they differ. Setting it to true or false sets the layer on every selected screen.
    /// </summary>
    public ObservableCollection<LookLayerSwitch> Layers { get; } = [];

    /// <summary>Slide themes of the library, for the theme picker; empty until <see cref="LoadAsync"/> loads them.</summary>
    public IReadOnlyList<ThemeTemplate> Themes { get; private set; } = [];

    /// <summary>Theme ids of the selected screens that show slides: one id, or several when they differ ("" is the presentation's theme).</summary>
    public IReadOnlyList<string> SelectedThemeIds { get; private set; } = [];

    /// <summary>"Presentation default", a theme slide label such as "Worship: Lyrics", or "{n} themes".</summary>
    [ObservableProperty]
    public partial string ThemeSummary { get; set; } = string.Empty;

    /// <summary>Preview of the selected theme for the picker button; null for the presentation's theme or several themes.</summary>
    [ObservableProperty]
    public partial ImageSource? ThemeSummaryPreview { get; set; }

    /// <summary>Visible when the Slide switch is on or mixed.</summary>
    [ObservableProperty]
    public partial Visibility ThemePickerVisibility { get; set; } = Visibility.Collapsed;

    /// <summary>Recent theme choices for the first selected screen's picker, newest first (machine-local, <see cref="RecentPicks"/>).</summary>
    public IReadOnlyList<string> RecentThemePicks()
    {
        if (SelectedScreens.Count == 0)
            return [];

        return RecentPicks.Get(_machineState.RecentFiles, RecentPicks.LookThemePicker(SelectedScreens[0].FeedId));
    }

    /// <summary>
    /// Ensures: every selected screen shows slides with <paramref name="themeVariantId"/>; the id becomes the newest recent
    /// pick of each selected screen's picker; a failed save of the recent list is logged only.
    /// </summary>
    public async Task ChooseThemeAsync(string themeVariantId)
    {
        string id = themeVariantId ?? string.Empty;
        SelectedLookRouting(out List<OutputLookFeedRouting> routes);
        foreach (OutputLookFeedRouting routing in routes)
            LookRoutingEditor.SetTheme(routing, id);

        CommitEdit();
        await RememberThemePickAsync(id);
    }

    private async Task RememberThemePickAsync(string id)
    {
        string[] feedIds = SelectedScreens.Select(static tile => tile.FeedId).ToArray();
        _machineState.UpdateRecentFiles(state =>
        {
            foreach (string feedId in feedIds)
                RecentPicks.Push(state, RecentPicks.LookThemePicker(feedId), id);
        });

        try
        {
            await _machineState.SaveAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not save the recent theme picks.");
        }
    }

    /// <summary>Masks a screen can use, without "None" (the Mask switch turns a mask off).</summary>
    public ObservableCollection<LookPickerOption> MaskOptions { get; } = [];

    /// <summary>The mask name, or "{n} masks" when the selected screens differ.</summary>
    [ObservableProperty]
    public partial string MaskSummary { get; set; } = string.Empty;

    /// <summary>The mask id when every selected screen uses the same mask; empty otherwise.</summary>
    [ObservableProperty]
    public partial string SelectedMaskId { get; set; } = string.Empty;

    /// <summary>Visible when the Mask switch is on or mixed.</summary>
    [ObservableProperty]
    public partial Visibility MaskPickerVisibility { get; set; } = Visibility.Collapsed;

    /// <summary>Ensures: every selected screen uses mask <paramref name="maskId"/> and the Mask layer is on for each.</summary>
    public void ChooseMask(string maskId)
    {
        SelectedLookRouting(out List<OutputLookFeedRouting> routes);
        foreach (OutputLookFeedRouting routing in routes)
            LookRoutingEditor.SetMask(routing, maskId);

        CommitEdit();
    }

    // ── Lifetime ─────────────────────────────────────────────────────────────

    /// <summary>Ensures: Looks, tiles, the panel, themes, and masks reflect the routing service; the live Look and the first screen are selected.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        _dispatcher ??= DispatcherQueue.GetForCurrentThread();
        if (_cts.IsCancellationRequested)
        {
            _cts.Dispose();
            _cts = new CancellationTokenSource();
        }

        _detached = false;
        _routing.Changed -= OnRoutingChanged;
        _routing.Changed += OnRoutingChanged;
        _stack.Changed -= OnStackChanged;
        _stack.Changed += OnStackChanged;

        Themes = await _themes.LoadAsync(cancellationToken);
        OnPropertyChanged(nameof(Themes));
        _themeLabels = ThemeVariantOptionCatalog.EnumerateWithLabels(Themes)
            .ToDictionary(static option => option.Id, static option => option.Label, StringComparer.OrdinalIgnoreCase);
        _previews.Clear();

        _selectedFeedIds = [];
        Reload(_routing.ActiveLookId);
    }

    /// <summary>Ensures: the view model stops listening to the routing service. The page calls it when it unloads.</summary>
    public void Detach()
    {
        _detached = true;
        _routing.Changed -= OnRoutingChanged;
        _stack.Changed -= OnStackChanged;
        _cts.Cancel();
    }

    // ── Reload ───────────────────────────────────────────────────────────────

    private void OnRoutingChanged(object? sender, EventArgs e)
    {
        DispatcherQueue? queue = _dispatcher;
        if (queue is null)
            return;

        if (queue.HasThreadAccess)
            Reload();
        else
            queue.TryEnqueue(() => Reload());
    }

    // Reads the routing service into the view model, in place. Skipped while an edit is still being written, so the edit is not undone.
    private void Reload(string? selectLookId = null)
    {
        if (_detached)
            return;

        if (_writing || _pending.Count > 0)
        {
            _reloadDeferred = true;
            return;
        }

        SyncLooks(selectLookId);
        RefreshSelectedLook();
    }

    private void SyncLooks(string? selectLookId)
    {
        IReadOnlyList<OutputLookDefinition> stored = _routing.Looks;
        string liveId = _routing.ActiveLookId;
        string wantId = selectLookId ?? SelectedLook?.Id ?? liveId;
        if (!stored.Any(look => look.Id == wantId))
            wantId = liveId;

        _reloading = true;
        try
        {
            for (int i = 0; i < stored.Count; i++)
                PlaceLook(stored[i], i, liveId);

            SelectedLook = Looks.FirstOrDefault(item => item.Id == wantId) ?? Looks.FirstOrDefault();
            for (int i = Looks.Count - 1; i >= stored.Count; i--)
                Looks.RemoveAt(i);
        }
        finally
        {
            _reloading = false;
        }

        IsSelectedLive = SelectedLook?.IsLive == true;    }

    private void PlaceLook(OutputLookDefinition definition, int index, string liveId)
    {
        int at = IndexOfLook(definition.Id);
        LookListItem item;
        if (at < 0)
        {
            item = new LookListItem { Id = definition.Id };
            Looks.Insert(index, item);
        }
        else
        {
            item = Looks[at];
            if (at != index)
                Looks.Move(at, index);
        }

        item.Name = definition.Name;
        item.IsLive = definition.Id == liveId;
    }

    private int IndexOfLook(string id)
    {
        for (int i = 0; i < Looks.Count; i++)
        {
            if (Looks[i].Id == id)
                return i;
        }

        return -1;
    }

    // Reads the routes of the selected Look (an unconfirmed edit wins), then updates masks, tiles, and the panel.
    private void RefreshSelectedLook()
    {
        if (SelectedLook is not { } look)
            return;

        SyncLayers();
        _working = RoutesFor(look.Id);
        SyncMaskOptions();
        SyncTiles();
        RefreshSelection();
    }

    private List<OutputLookFeedRouting> RoutesFor(string lookId)
    {
        IEnumerable<OutputLookFeedRouting> source = _pending.TryGetValue(lookId, out List<OutputLookFeedRouting>? pending)
            ? pending
            : _routing.Looks.FirstOrDefault(look => look.Id == lookId)?.Routes ?? [];
        List<OutputLookFeedRouting> stored = source.ToList();

        return _routing.Feeds
            .Select(feed => stored.FirstOrDefault(route => string.Equals(route.FeedId, feed.Id, StringComparison.OrdinalIgnoreCase))?.Clone()
                ?? new OutputLookFeedRouting { FeedId = feed.Id })
            .ToList();
    }

    private void SyncMaskOptions()
    {
        // Every mask defined in settings, then any id a Look still uses that settings no longer defines.
        var wanted = new List<LookPickerOption> { new(MaskAssetCatalog.FullFrameMaskId, "Full frame") };
        IEnumerable<string> ids = (_sharedConfig.Output.Masks ?? []).Select(static mask => mask.Id)
            .Concat(_routing.Looks.SelectMany(static look => look.Routes).Concat(_working).Select(LookRoutingEditor.MaskIdOf));
        foreach (string id in ids)
        {
            if (id.Length > 0 && !wanted.Any(option => string.Equals(option.Id, id, StringComparison.OrdinalIgnoreCase)))
                wanted.Add(new LookPickerOption(id, MaskName(id)));
        }

        if (MaskOptions.SequenceEqual(wanted))
            return;

        MaskOptions.Clear();
        foreach (LookPickerOption option in wanted)
            MaskOptions.Add(option);
    }

    // The mask name from settings; the id itself when settings has no other name for it.
    private string MaskName(string id) =>
        (_sharedConfig.Output.Masks ?? []).FirstOrDefault(mask => string.Equals(mask.Id, id, StringComparison.OrdinalIgnoreCase)) is { Name.Length: > 0 } mask
            && !string.Equals(mask.Name, id, StringComparison.OrdinalIgnoreCase)
            ? mask.Name
            : id;

    private void SyncTiles()
    {
        IReadOnlyList<OutputFeedDefinition> feeds = _routing.Feeds;
        for (int i = 0; i < feeds.Count; i++)
        {
            int at = IndexOfTile(feeds[i].Id);
            LookScreenTile tile;
            if (at < 0)
            {
                tile = new LookScreenTile { FeedId = feeds[i].Id };
                Screens.Insert(i, tile);
            }
            else
            {
                tile = Screens[at];
                if (at != i)
                    Screens.Move(at, i);
            }

            ApplyTile(tile, feeds[i].DisplayName);
        }

        for (int i = Screens.Count - 1; i >= feeds.Count; i--)
            Screens.RemoveAt(i);

        HasScreens = Screens.Count > 0;
    }

    private int IndexOfTile(string feedId)
    {
        for (int i = 0; i < Screens.Count; i++)
        {
            if (string.Equals(Screens[i].FeedId, feedId, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    private void ApplyTile(LookScreenTile tile, string? name = null)
    {
        OutputLookFeedRouting routing = _working.FirstOrDefault(route => string.Equals(route.FeedId, tile.FeedId, StringComparison.OrdinalIgnoreCase))
            ?? new OutputLookFeedRouting { FeedId = tile.FeedId };
        string themeId = LookRoutingEditor.ThemeIdOf(routing);
        string maskId = LookRoutingEditor.MaskIdOf(routing);
        tile.Apply(routing, name ?? tile.Name, ThemeLabelFor(themeId), MaskLabelFor(maskId), _layers);
    }

    private string ThemeLabelFor(string themeId)
    {
        if (themeId.Length == 0)
            return "Presentation default";

        return _themeLabels.TryGetValue(themeId, out string? label) ? label : themeId;
    }

    private string MaskLabelFor(string maskId)
    {
        LookPickerOption? option = MaskOptions.FirstOrDefault(item => string.Equals(item.Id, maskId, StringComparison.OrdinalIgnoreCase));
        return option?.Label ?? maskId;
    }

    // ── Selection and panel ──────────────────────────────────────────────────

    private void RefreshSelection()
    {
        List<LookScreenTile> selected = Screens
            .Where(tile => _selectedFeedIds.Contains(tile.FeedId, StringComparer.OrdinalIgnoreCase))
            .ToList();
        if (selected.Count == 0 && Screens.Count > 0)
            selected.Add(Screens[0]);

        _selectedFeedIds = selected.Select(static tile => tile.FeedId).ToList();
        SelectedScreens = selected;
        OnPropertyChanged(nameof(SelectedScreens));

        SelectionTitle = selected.Count switch
        {
            0 => string.Empty,
            1 => selected[0].Name,
            _ => $"{selected.Count} screens",
        };
        SelectionDetail = selected.Count > 1 ? string.Join(", ", selected.Select(static tile => tile.Name)) : string.Empty;
        RefreshPanel();
    }

    private void RefreshPanel()
    {
        // Setting a switch here must not count as an operator edit.
        _panelRefresh = true;
        try
        {
            RefreshSwitches();
            RefreshThemeSummary();
            RefreshMaskSummary();
        }
        finally
        {
            _panelRefresh = false;
        }
    }

    private void RefreshSwitches()
    {
        foreach (LookLayerSwitch layerSwitch in Layers)
        {
            List<bool> states = SelectedScreens.Select(tile => tile.IsOn(layerSwitch.Layer)).Distinct().ToList();
            layerSwitch.IsOn = states.Count switch
            {
                0 => false,
                1 => states[0],
                _ => null,
            };
        }
    }

    private void RefreshThemeSummary()
    {
        List<LookScreenTile> showing = SelectedScreens.Where(static tile => tile.IsOn(SlideLayer)).ToList();
        string[] ids = showing.Select(static tile => tile.ThemeId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        SelectedThemeIds = ids;
        OnPropertyChanged(nameof(SelectedThemeIds));

        ThemePickerVisibility = showing.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ThemeSummary = ids.Length switch
        {
            0 => string.Empty,
            1 => ThemeLabelFor(ids[0]),
            _ => $"{ids.Length} themes",
        };
        ThemeSummaryPreview = ids.Length == 1 ? PreviewFor(ids[0]) : null;
    }

    private void RefreshMaskSummary()
    {
        List<LookScreenTile> masked = SelectedScreens.Where(static tile => tile.IsOn(MaskLayer)).ToList();
        string[] ids = masked.Select(static tile => tile.MaskId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        MaskPickerVisibility = masked.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SelectedMaskId = ids.Length == 1 ? ids[0] : string.Empty;
        MaskSummary = ids.Length switch
        {
            0 => string.Empty,
            1 => MaskLabelFor(ids[0]),
            _ => $"{ids.Length} masks",
        };
    }

    // ── Edits ────────────────────────────────────────────────────────────────

    private void OnSwitchChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_panelRefresh || e.PropertyName != nameof(LookLayerSwitch.IsOn))
            return;

        if (sender is LookLayerSwitch { IsOn: bool on } layerSwitch)
            ApplyLayer(layerSwitch.Layer, on);
    }

    private void ApplyLayer(LayerId layer, bool on)
    {
        SelectedLookRouting(out List<OutputLookFeedRouting> routes);
        string firstMask = MaskOptions.Count > 0 ? MaskOptions[0].Id : MaskAssetCatalog.FullFrameMaskId;
        foreach (OutputLookFeedRouting routing in routes)
            LookRoutingEditor.SetLayer(routing, layer, on, firstMask);

        CommitEdit();
    }

    // The working routes of the selected screens.
    private void SelectedLookRouting(out List<OutputLookFeedRouting> routes)
    {
        routes = _working
            .Where(route => SelectedScreens.Any(tile => string.Equals(tile.FeedId, route.FeedId, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    // Updates the tiles and the panel at once, then queues the write.
    private void CommitEdit()
    {
        if (SelectedLook is not { } look)
            return;

        SyncMaskOptions();
        foreach (LookScreenTile tile in Screens)
            ApplyTile(tile);

        RefreshPanel();
        _pending[look.Id] = _working.Select(static route => route.Clone()).ToList();
        if (!_writing)
            _drain = DrainAsync();
    }

    private async Task DrainAsync()
    {
        _writing = true;
        bool failed = false;
        try
        {
            while (_pending.Count > 0)
            {
                KeyValuePair<string, List<OutputLookFeedRouting>> next = _pending.First();
                try
                {
                    List<OutputLookFeedRouting> copy = next.Value.Select(static route => route.Clone()).ToList();
                    await _routing.SetLookRoutesAsync(next.Key, copy, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    failed = true;
                    _logger.LogWarning(ex, "Could not write the routes of Look {LookId}.", next.Key);
                    ErrorMessage = "The change to this look could not be saved. The screens show what is stored.";
                }

                // A newer edit stays pending and is written next.
                if (_pending.TryGetValue(next.Key, out List<OutputLookFeedRouting>? current) && ReferenceEquals(current, next.Value))
                    _pending.Remove(next.Key);
            }
        }
        finally
        {
            _writing = false;
        }

        if (!failed)
            ErrorMessage = string.Empty;

        if (failed || _reloadDeferred)
        {
            _reloadDeferred = false;
            Reload();
        }
    }

    private Task WaitForWritesAsync() => _drain;

    // ── Previews ─────────────────────────────────────────────────────────────

    // The cached render of a theme for the theme picker button, or null for the presentation's own theme or while it
    // renders (the render then refreshes the panel).
    private ImageSource? PreviewFor(string themeId)
    {
        if (themeId.Length == 0)
            return null;

        if (_previews.TryGetValue(themeId, out WriteableBitmap? bitmap))
            return bitmap;

        _ = RenderPreviewAsync(themeId);
        return null;
    }

    private (ThemeTemplate Theme, ThemeTemplateSlide Slide)? ResolveSlide(string id)
    {
        foreach (ThemeTemplate theme in Themes)
        {
            ThemeTemplateSlide? slide = theme.Slides.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase))
                ?? theme.Slides.FirstOrDefault(item => AnswersTo(item, id));
            if (slide is not null)
                return (theme, slide);
        }

        return null;
    }

    private static bool AnswersTo(ThemeTemplateSlide slide, string key) =>
        slide.Roles.Concat(slide.RoleAliases).Any(role => string.Equals(role, key, StringComparison.OrdinalIgnoreCase));

    // ThumbnailEngine refuses renders while the cached Show page is in its blocked thumbnail phase (for example right
    // after leaving Show), so a failed render is retried a few times instead of leaving the tile without a preview.
    private async Task<WriteableBitmap?> RenderWithRetryAsync(Func<Task<WriteableBitmap?>> render, CancellationToken token)
    {
        for (int attempt = 0; attempt < PreviewRenderAttempts && !token.IsCancellationRequested; attempt++)
        {
            if (await render() is { } bitmap)
                return bitmap;

            try
            {
                await Task.Delay(PreviewRetryDelay, token);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }

        return null;
    }

    private const int PreviewRenderAttempts = 6;
    private static readonly TimeSpan PreviewRetryDelay = TimeSpan.FromMilliseconds(500);

    private async Task RenderPreviewAsync(string themeId)
    {
        if (!_rendering.Add(themeId))
            return;

        try
        {
            if (ResolveSlide(themeId) is not { } found)
            {
                _previews[themeId] = null;
                return;
            }

            CancellationToken token = _cts.Token;
            WriteableBitmap? bitmap = await RenderWithRetryAsync(
                () => _renderer.RenderDurableAsync(found.Theme, found.Slide, token), token);
            if (token.IsCancellationRequested || bitmap is null)
                return;

            _previews[themeId] = bitmap;
        }
        finally
        {
            _rendering.Remove(themeId);
        }

        RefreshPanel();
    }
}
