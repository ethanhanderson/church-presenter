using System.Collections.ObjectModel;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// The Show page Macros panel: the main place to run and change macros (I173, ProPresenter parity).
/// Reads <see cref="IMacroLibraryService.Current"/> and <see cref="IMacroAutomationService.ActiveRuns"/>; builds rows with <see cref="MacroPanelLayout"/>
/// and menus with <see cref="MacroPanelMenus"/>; every change goes through <see cref="IMacroPanelService"/>. Never calls a library write member.
/// Requires: created on the UI thread. Ensures: library changes and RunStatusChanged are marshalled to it; row instances are kept by id;
/// a failure is shown in <see cref="StatusMessage"/>, never thrown to the view.
/// Ensures: every run that starts (row click, trigger, startup, MIDI, remote API) lights its row for at least <see cref="MacroPanelLayout.MinRunHighlight"/>
/// (<see cref="MacroPanelRowViewModel.ShowsRunHighlight"/>); the shown collection, filter, and view mode come from <see cref="IMacroPanelStateStore"/> on the
/// first load and are saved about 400 ms after an operator change, never while the saved state is applied. Gap: C825.
/// </summary>
public sealed partial class MacrosPanelViewModel : ObservableObject, IDisposable
{
    private const string AllMacrosName = "All Macros";

    private static readonly MacroPanelMenu EmptyMenu = new([], [], [], [], [], false, false);

    // A change waits this long before it is saved, so typing in the filter writes the file once.
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(400);

    // The highlight timer fires a little after the deadline, so the refresh sees the deadline as passed.
    private static readonly TimeSpan HighlightMargin = TimeSpan.FromMilliseconds(20);

    private readonly IMacroPanelService _panel;
    private readonly IMacroLibraryService _library;
    private readonly IMacroAutomationService _engine;
    private readonly IMacroValidator _validator;
    private readonly IActionPalette _palette;
    private readonly IMacroReferenceOptions _references;
    private readonly IMacroPanelStateStore _state;
    private readonly TimeProvider _time;
    private readonly SynchronizationContext _ui;

    // UI thread only: the end of the minimum run outline per macro id.
    private readonly Dictionary<string, DateTimeOffset> _highlightUntil = new(StringComparer.OrdinalIgnoreCase);
    private MacroDefinition? _clipboard;
    private int _popoverTicket;
    private bool _disposed;

    // True while the saved state is applied, so applying it never saves it again.
    private bool _suppressSave = true;

    // The view values the operator changed before the saved state finished loading. The late restore skips them, so a
    // click on the grid toggle or a typed filter during startup is never undone by the restore.
    private MacroPanelViewFields _changedBeforeRestore;
    private bool _hydrating = true;
    private bool _restoring;

    // A saved collection that the catalog did not hold yet (the library can load after the panel); tried again on each library change.
    private string? _pendingCollectionId;
    private CancellationTokenSource? _saveDelay;
    private MacroPanelViewState? _unsaved;

    /// <summary>Creates the panel, subscribes to the library and the engine, and starts to apply the saved view state.</summary>
    public MacrosPanelViewModel(
        IMacroPanelService panel,
        IMacroLibraryService library,
        IMacroAutomationService engine,
        IMacroValidator validator,
        IActionPalette palette,
        IMacroReferenceOptions references,
        IMacroPanelStateStore state,
        TimeProvider time)
    {
        _panel = panel ?? throw new ArgumentNullException(nameof(panel));
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _palette = palette ?? throw new ArgumentNullException(nameof(palette));
        _references = references ?? throw new ArgumentNullException(nameof(references));
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _ui = SynchronizationContext.Current ?? throw new InvalidOperationException("Create the panel on the UI thread.");
        _library.Changed += OnLibraryChanged;
        _engine.RunStatusChanged += OnRunStatusChanged;
        Refresh();
        _ = HydrateAsync();
    }

    /// <summary>The collection flyout entries (All Macros first).</summary>
    public ObservableCollection<MacroPanelCollectionViewModel> Collections { get; } = [];

    /// <summary>The rows of the shown collection, filtered.</summary>
    public ObservableCollection<MacroPanelRowViewModel> Rows { get; } = [];

    /// <summary>The palette groups for Add Action and the Action Palette flyout. Empty when the palette cannot be read (the failure shows in the status).</summary>
    public IReadOnlyList<MacroPanelActionGroup> ActionGroups => Safe(() => MacroPanelMenus.ActionGroups(_palette), Array.Empty<MacroPanelActionGroup>());

    /// <summary>The icon choices.</summary>
    public IReadOnlyList<MacroIconChoice> Icons => Safe(() => MacroPanelChoices.Icons, Array.Empty<MacroIconChoice>());

    /// <summary>The color swatches.</summary>
    /// <summary>The icon the generator gives the row's stored actions now (<see cref="MacroAutoStyle.IconFor"/>), or the default icon when the macro is gone.</summary>
    public string AutoIconFor(MacroPanelRowViewModel row) =>
        Safe(() => _library.Current.Macros.TryGetValue(row.Id, out MacroDefinition? macro) ? MacroAutoStyle.IconFor(macro) : MacroPanelChoices.DefaultIcon, MacroPanelChoices.DefaultIcon);

    /// <summary>True when the row's stored macro uses the automatic icon (<see cref="MacroAutoStyle.IsAuto"/>); true when the macro is gone.</summary>
    public bool IsAutoIconFor(MacroPanelRowViewModel row) =>
        Safe(() => !_library.Current.Macros.TryGetValue(row.Id, out MacroDefinition? macro) || MacroAutoStyle.IsAuto(macro), true);

    /// <summary>The color the generator gives the row's macro over the stored library (<see cref="MacroAutoStyle.ColorFor"/>).</summary>
    public string AutoColorFor(MacroPanelRowViewModel row) =>
        Safe(() => MacroAutoStyle.ColorFor(_library.Current, row.Id), MacroPanelChoices.DefaultColor);

    public IReadOnlyList<string> Swatches => Safe(() => MacroPanelChoices.Swatches, Array.Empty<string>());

    /// <summary>The shown collection id (<see cref="MacroPanelLayout.AllMacrosId"/> for All Macros). Kept in machine state (<see cref="IMacroPanelStateStore"/>).</summary>
    [ObservableProperty]
    public partial string CollectionId { get; set; } = MacroPanelLayout.AllMacrosId;

    /// <summary>The filter text.</summary>
    [ObservableProperty]
    public partial string Filter { get; set; } = string.Empty;

    /// <summary>True shows the grid of tiles; false shows the list.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsListView))]
    public partial bool IsGridView { get; set; }

    /// <summary>True shows the list (the inverse of <see cref="IsGridView"/>, for the toggle buttons).</summary>
    public bool IsListView
    {
        get => !IsGridView;
        set => IsGridView = !value;
    }

    /// <summary>The selected row (keyboard focus, context menu target).</summary>
    [ObservableProperty]
    public partial MacroPanelRowViewModel? SelectedRow { get; set; }

    /// <summary>The open action popover, or null.</summary>
    [ObservableProperty]
    public partial MacroActionPopoverViewModel? Popover { get; private set; }

    /// <summary>The last failure text, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string StatusMessage { get; private set; } = string.Empty;

    /// <summary>True while <see cref="StatusMessage"/> is set.</summary>
    public bool HasStatus => !string.IsNullOrEmpty(StatusMessage);

    /// <summary>True when the panel clipboard holds a macro.</summary>
    public bool CanPaste => _clipboard is not null;

    /// <summary>True when the shown collection is a stored one (rows can be reordered).</summary>
    public bool IsStoredCollection => !string.Equals(CollectionId, MacroPanelLayout.AllMacrosId, StringComparison.Ordinal);

    /// <summary>True when no row shows (the empty state).</summary>
    public bool IsEmpty => Rows.Count == 0;

    /// <summary>True when a filter is typed (the empty state then offers Clear Filter, not New Macro).</summary>
    public bool HasFilter => !string.IsNullOrWhiteSpace(Filter);

    /// <summary>True when the empty state offers New Macro: no filter is typed.</summary>
    public bool OffersNewMacro => !HasFilter;

    /// <summary>The empty state title: no match for the filter, no macros at all, or none in the shown collection.</summary>
    public string EmptyTitle => HasFilter ? "No matches" : IsStoredCollection ? "No macros in this collection" : "No macros yet";

    /// <summary>The empty state line: what to do next in that case.</summary>
    public string EmptyMessage => HasFilter
        ? "No macro name contains this text."
        : IsStoredCollection
            ? "Make one here, or right-click a macro and choose Add To."
            : "A macro runs a set of actions in one click.";

    /// <summary>Clears the filter (the empty state's Clear Filter button).</summary>
    [RelayCommand]
    private void ClearFilter() => Filter = string.Empty;

    /// <summary>The shown collection's name for the header button.</summary>
    public string CollectionName =>
        Collections.FirstOrDefault(entry => string.Equals(entry.Collection.Id, CollectionId, StringComparison.OrdinalIgnoreCase))?.Collection.Name ?? AllMacrosName;

    /// <summary>The shown collection entry, or null for an unknown id.</summary>
    public MacroPanelCollectionViewModel? CurrentCollection =>
        Collections.FirstOrDefault(entry => string.Equals(entry.Collection.Id, CollectionId, StringComparison.OrdinalIgnoreCase));

    /// <summary>Ensures: the context menu model of the row (built when the menu opens); an empty menu when the macro is gone.</summary>
    public MacroPanelMenu MenuFor(MacroPanelRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        try
        {
            MacroCatalog catalog = _library.Current;
            return catalog.Macros.TryGetValue(row.Id, out MacroDefinition? macro)
                ? MacroPanelMenus.For(macro, row.Row, catalog, _palette, _references, CanPaste)
                : EmptyMenu with { CanPaste = CanPaste };
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not build the macro menu: {ex.Message}";
            return EmptyMenu with { CanPaste = CanPaste };
        }
    }

    /// <summary>
    /// Ensures: the background menu model (a right-click on the panel away from a macro), built when the menu opens from the stored catalog
    /// and the current view state; with an unreadable catalog, only All Macros is listed and the status says why.
    /// </summary>
    public MacroPanelBackgroundMenu BackgroundMenu()
    {
        try
        {
            return MacroPanelMenus.ForBackground(_library.Current, CollectionId, Filter, IsGridView, CanPaste);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not build the panel menu: {ex.Message}";
            return new MacroPanelBackgroundMenu([new MacroPanelCollectionChoice(MacroPanelLayout.AllMacrosId, "All Macros", true)], IsGridView, CanPaste, !string.IsNullOrWhiteSpace(Filter));
        }
    }

    /// <summary>Runs the stored macro (row click, Enter).</summary>
    [RelayCommand]
    private void Run(MacroPanelRowViewModel row)
    {
        if (row is null || row.IsRenaming)
            return;

        try
        {
            MacroRunHandle handle = _panel.Run(row.Id);
            _ = ObserveRunAsync(handle, row.Row.Name);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not run \"{row.Row.Name}\": {ex.Message}";
        }
    }

    /// <summary>Creates "Macro" in the shown collection and starts its inline rename.</summary>
    [RelayCommand]
    private async Task CreateAsync()
    {
        MacroPanelEditResult? result = await ChangeAsync(() => _panel.CreateAsync(CollectionId), "Could not create a macro").ConfigureAwait(true);
        if (result is not { Outcome: MacroPanelEditOutcome.Saved, MacroId: { } id })
            return;

        // The new macro is named "Macro"; a filter could hide it before the operator names it.
        Filter = string.Empty;
        Refresh();
        if (Rows.FirstOrDefault(row => string.Equals(row.Id, id, StringComparison.OrdinalIgnoreCase)) is { } created)
        {
            SelectedRow = created;
            BeginRename(created);
        }
    }

    /// <summary>Starts the inline rename of a row (F2, Rename, New).</summary>
    public void BeginRename(MacroPanelRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        row.RenameText = row.Row.Name;
        row.IsRenaming = true;
    }

    /// <summary>Commits or cancels the inline rename. Ensures: an empty or unchanged name saves nothing.</summary>
    public async Task CommitRenameAsync(MacroPanelRowViewModel row, bool accept)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!row.IsRenaming)
            return;

        // Clear the flag first: Enter commits, then the box loses focus and asks again; the second call must do nothing.
        row.IsRenaming = false;
        string name = row.RenameText.Trim();
        if (!accept || name.Length == 0 || string.Equals(name, row.Row.Name, StringComparison.Ordinal))
            return;

        await EditAsync(row, macro => MacroPanelEdits.Rename(macro, name)).ConfigureAwait(true);
    }

    /// <summary>
    /// Applies a pure edit (color, icon, startup, Add To, Move To, Remove Action, chip move) through <see cref="IMacroPanelService.EditAsync"/>.
    /// Ensures: when the popover is open on the same macro, it is closed first (its unsaved draft is discarded), so the panel never makes its own conflict.
    /// </summary>
    public async Task EditAsync(MacroPanelRowViewModel row, Func<MacroDefinition, MacroDefinition> edit)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(edit);
        ClosePopoverOf(row.Id);
        await ChangeAsync(() => _panel.EditAsync(row.Id, edit), $"Could not change \"{row.Row.Name}\"").ConfigureAwait(true);
    }

    /// <summary>Appends an action of the kind (Add Action, palette drop) and opens its popover when it has fields.</summary>
    public async Task AddActionAsync(MacroPanelRowViewModel row, string kind)
    {
        ArgumentNullException.ThrowIfNull(row);
        ClosePopoverOf(row.Id);
        string? actionId = null;
        MacroPanelEditResult? result = await ChangeAsync(
            () => _panel.EditAsync(row.Id, macro => Append(macro, kind, id => actionId = id)),
            $"Could not add the action to \"{row.Row.Name}\"").ConfigureAwait(true);
        if (result?.Outcome != MacroPanelEditOutcome.Saved || actionId is null)
            return;

        Refresh();
        await OpenAddedActionAsync(row, actionId).ConfigureAwait(true);
    }

    /// <summary>
    /// Add Media Action › From Explorer: imports the picked file and appends its audio cue or media item action through
    /// <see cref="IMacroPanelService.AddMediaActionAsync"/>, then opens the new chip's popover. Requires: the view picked the file.
    /// Ensures: the picker names are read again first, so the popover names the new item.
    /// </summary>
    public async Task AddMediaActionAsync(MacroPanelRowViewModel row, string filePath)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (string.IsNullOrWhiteSpace(filePath))
            return;

        ClosePopoverOf(row.Id);
        MacroPanelEditResult? result = await ChangeAsync(() => _panel.AddMediaActionAsync(row.Id, filePath), $"Could not add the media to \"{row.Row.Name}\"").ConfigureAwait(true);
        if (result is not { Outcome: MacroPanelEditOutcome.Saved, ActionId: { } actionId })
            return;

        await _references.RefreshAsync().ConfigureAwait(true);
        Refresh();
        await OpenAddedActionAsync(row, actionId).ConfigureAwait(true);
    }

    /// <summary>Import Icon: copies the picked image and makes it the macro's icon through <see cref="IMacroPanelService.ImportIconAsync"/>. Requires: the view picked the file.</summary>
    public async Task ImportIconAsync(MacroPanelRowViewModel row, string sourcePath)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (string.IsNullOrWhiteSpace(sourcePath))
            return;

        ClosePopoverOf(row.Id);
        await ChangeAsync(() => _panel.ImportIconAsync(row.Id, sourcePath), $"Could not change the icon of \"{row.Row.Name}\"").ConfigureAwait(true);
    }

    /// <summary>Opens the popover of a chip. Ensures: closes any open popover first (discarding its unsaved draft).</summary>
    public async Task OpenActionAsync(MacroPanelChipViewModel chip)
    {
        ArgumentNullException.ThrowIfNull(chip);
        ClosePopover();
        if (!chip.Chip.EditsInPopover)
        {
            StatusMessage = "Use Open in Macro Editor to change this action.";
            return;
        }

        int ticket = _popoverTicket;
        try
        {
            IMacroActionPopoverSession? session = await _panel.OpenActionAsync(chip.MacroId, chip.Chip.ActionId).ConfigureAwait(true);
            ShowPopover(session, ticket);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not open the action: {ex.Message}";
        }
    }

    /// <summary>Closes the popover. Ensures: an unsaved draft is discarded.</summary>
    public void ClosePopover()
    {
        // A popover that is still opening sees a new ticket and disposes its session.
        _popoverTicket++;
        MacroActionPopoverViewModel? open = Popover;
        Popover = null;
        open?.Dispose();
    }

    /// <summary>Copies the stored macro to the panel clipboard (Copy; Cut also deletes after the copy).</summary>
    public async Task CopyAsync(MacroPanelRowViewModel row, bool cut)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!_library.Current.Macros.TryGetValue(row.Id, out MacroDefinition? macro))
        {
            StatusMessage = $"\"{row.Row.Name}\" is no longer in the library.";
            return;
        }

        _clipboard = macro;
        OnPropertyChanged(nameof(CanPaste));
        if (cut)
            await DeleteAsync(row).ConfigureAwait(true);
    }

    /// <summary>Pastes the panel clipboard into the shown collection.</summary>
    public async Task PasteAsync()
    {
        if (_clipboard is not { } copied)
            return;

        await ChangeAsync(() => _panel.PasteAsync(copied, CollectionId), $"Could not paste \"{copied.Name}\"").ConfigureAwait(true);
    }

    /// <summary>Duplicates the macro.</summary>
    public async Task DuplicateAsync(MacroPanelRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        await ChangeAsync(() => _panel.DuplicateAsync(row.Id), $"Could not duplicate \"{row.Row.Name}\"").ConfigureAwait(true);
    }

    /// <summary>Deletes the macro. Requires: the view asked the user first.</summary>
    public async Task DeleteAsync(MacroPanelRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        ClosePopoverOf(row.Id);
        await ChangeAsync(() => _panel.DeleteAsync(row.Id), $"Could not delete \"{row.Row.Name}\"").ConfigureAwait(true);
    }

    /// <summary>Moves a macro inside the shown collection (row drag). Ensures: no-op for All Macros.</summary>
    public async Task ReorderAsync(MacroPanelRowViewModel row, int index)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!IsStoredCollection)
            return;

        string collectionId = CollectionId;
        await ChangeAsync(() => _panel.ReorderAsync(collectionId, row.Id, Math.Max(0, index)), $"Could not move \"{row.Row.Name}\"").ConfigureAwait(true);
    }

    /// <summary>
    /// Moves a macro to the slot of <paramref name="target"/> in the shown collection (row drag).
    /// Ensures: the slot is the target's index in the full member order, so a filter does not change where the macro lands; no-op for All Macros, the same row, or a target that is not a member.
    /// </summary>
    public Task MoveRowAsync(MacroPanelRowViewModel row, MacroPanelRowViewModel target)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(target);
        int index = MacroPanelLayout.MemberIndex(_library.Current, CollectionId, target.Id);
        return index < 0 || ReferenceEquals(row, target) ? Task.CompletedTask : ReorderAsync(row, index);
    }

    /// <summary>
    /// Moves an action to the slot of <paramref name="target"/> in the same macro (chip drag), through <see cref="EditAsync"/>.
    /// Ensures: the slot is the target chip's index (chips are the top-level actions in run order); no-op for the same chip or a chip of another macro.
    /// </summary>
    public Task MoveActionAsync(MacroPanelChipViewModel chip, MacroPanelChipViewModel target)
    {
        ArgumentNullException.ThrowIfNull(chip);
        ArgumentNullException.ThrowIfNull(target);
        if (ReferenceEquals(chip, target) || !string.Equals(chip.MacroId, target.MacroId, StringComparison.OrdinalIgnoreCase)
            || Rows.FirstOrDefault(row => string.Equals(row.Id, chip.MacroId, StringComparison.OrdinalIgnoreCase)) is not { } owner)
            return Task.CompletedTask;

        int index = owner.Chips.IndexOf(target);
        string actionId = chip.Chip.ActionId;
        return index < 0 ? Task.CompletedTask : EditAsync(owner, macro => MacroPanelEdits.MoveAction(macro, actionId, index));
    }

    /// <summary>Creates a collection and shows it.</summary>
    public async Task CreateCollectionAsync(string name)
    {
        MacroPanelEditResult? result = await ChangeAsync(() => _panel.CreateCollectionAsync(name ?? string.Empty), "Could not create the collection").ConfigureAwait(true);
        if (result is { Outcome: MacroPanelEditOutcome.Saved, MacroId: { } id })
        {
            Refresh();
            CollectionId = id;
        }
    }

    /// <summary>Renames a collection.</summary>
    public async Task RenameCollectionAsync(MacroPanelCollectionViewModel collection, string name)
    {
        ArgumentNullException.ThrowIfNull(collection);
        collection.IsRenaming = false;
        if (collection.Collection.IsBuiltIn || string.IsNullOrWhiteSpace(name))
            return;

        await ChangeAsync(() => _panel.RenameCollectionAsync(collection.Collection.Id, name), "Could not rename the collection").ConfigureAwait(true);
    }

    /// <summary>Duplicates a collection.</summary>
    public async Task DuplicateCollectionAsync(MacroPanelCollectionViewModel collection)
    {
        ArgumentNullException.ThrowIfNull(collection);
        if (!collection.Collection.IsBuiltIn)
            await ChangeAsync(() => _panel.DuplicateCollectionAsync(collection.Collection.Id), "Could not duplicate the collection").ConfigureAwait(true);
    }

    /// <summary>Deletes a collection. Requires: the view asked the user first. Ensures: shows All Macros when it was shown.</summary>
    public async Task DeleteCollectionAsync(MacroPanelCollectionViewModel collection)
    {
        ArgumentNullException.ThrowIfNull(collection);
        if (collection.Collection.IsBuiltIn)
            return;

        string id = collection.Collection.Id;
        MacroPanelEditResult? result = await ChangeAsync(() => _panel.DeleteCollectionAsync(id), "Could not delete the collection").ConfigureAwait(true);
        if (result?.Outcome == MacroPanelEditOutcome.Saved && string.Equals(CollectionId, id, StringComparison.OrdinalIgnoreCase))
            CollectionId = MacroPanelLayout.AllMacrosId;
    }

    /// <summary>Sets the collection's MIDI index-map switch.</summary>
    public async Task SetHardwareEnabledAsync(MacroPanelCollectionViewModel collection, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(collection);
        if (!collection.Collection.IsBuiltIn && collection.Collection.HardwareEnabled != enabled)
            await ChangeAsync(() => _panel.SetHardwareEnabledAsync(collection.Collection.Id, enabled), "Could not change the hardware setting").ConfigureAwait(true);
    }

    /// <summary>Clears the status line (the operator closed it).</summary>
    public void ClearStatus() => StatusMessage = string.Empty;

    /// <summary>Shows a hint from the view in the status line (for example "Select a macro first").</summary>
    public void ShowStatus(string message) => StatusMessage = message ?? string.Empty;

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _library.Changed -= OnLibraryChanged;
        _engine.RunStatusChanged -= OnRunStatusChanged;
        _saveDelay?.Cancel();
        _saveDelay?.Dispose();
        _saveDelay = null;

        // A change still inside the save delay is written now, so closing the panel never loses it.
        if (_unsaved is { } unsaved)
            _ = SaveNowAsync(unsaved);

        ClosePopover();
    }

    partial void OnCollectionIdChanged(string value)
    {
        NoteOperatorChange(MacroPanelViewFields.Collection);
        OnPropertyChanged(nameof(IsStoredCollection));
        Refresh();
        if (!_suppressSave)
            _pendingCollectionId = null;

        ScheduleSave();
    }

    partial void OnFilterChanged(string value)
    {
        NoteOperatorChange(MacroPanelViewFields.Filter);
        LoadRowsSafe();
        ScheduleSave();
    }

    partial void OnIsGridViewChanged(bool value)
    {
        NoteOperatorChange(MacroPanelViewFields.ViewMode);
        ScheduleSave();
    }

    private void OnLibraryChanged(object? sender, MacroCatalog catalog) => Post(() =>
    {
        ApplyPendingCollection(catalog);
        Refresh();
    });

    // The active outline reads ActiveRuns at refresh time, so a missed or late event never leaves a row lit. The minimum outline needs the
    // macro and the start time now: an instant run has already left ActiveRuns when the UI thread reads it.
    private void OnRunStatusChanged(object? sender, MacroRunStatusChangedEventArgs e)
    {
        string macroId = e.Status.MacroId;
        DateTimeOffset? until = MacroPanelLayout.RunHighlightUntil(e);
        Post(() =>
        {
            NoteHighlight(macroId, until);
            LoadRowsSafe();
        });
    }

    private void NoteHighlight(string macroId, DateTimeOffset? until)
    {
        // A later step event of a long run carries a deadline that has already passed; it needs no entry and no timer.
        DateTimeOffset now = _time.GetUtcNow();
        if (until is not { } end || end <= now || (_highlightUntil.TryGetValue(macroId, out DateTimeOffset known) && known >= end))
            return;

        // Keep the latest deadline per macro: a second run inside the window is not cut short by the first run's timer.
        _highlightUntil[macroId] = end;
        _ = RefreshAfterAsync(end - now + HighlightMargin);
    }

    private async Task RefreshAfterAsync(TimeSpan wait)
    {
        if (wait > TimeSpan.Zero)
            await Task.Delay(wait, _time).ConfigureAwait(false);

        Post(LoadRowsSafe);
    }

    private void ApplyHighlights()
    {
        DateTimeOffset now = _time.GetUtcNow();
        foreach (string expired in _highlightUntil.Where(entry => entry.Value <= now).Select(entry => entry.Key).ToList())
            _highlightUntil.Remove(expired);

        foreach (MacroPanelRowViewModel row in Rows)
        {
            DateTimeOffset? until = _highlightUntil.TryGetValue(row.Id, out DateTimeOffset end) ? end : null;
            row.ShowsRunHighlight = MacroPanelLayout.ShowsRunHighlight(row.Row.IsRunning, until, now);
        }
    }

    private async Task HydrateAsync()
    {
        try
        {
            MacroPanelViewState saved = await _state.LoadAsync().ConfigureAwait(true);
            if (!_disposed)
                ApplySaved(saved);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not restore the panel view: {ex.Message}";
        }
        finally
        {
            _hydrating = false;
            _suppressSave = false;
        }

        // An operator change made during the load was not saved; save it now, merged with the restored values.
        if (_changedBeforeRestore != MacroPanelViewFields.None)
            ScheduleSave();
    }

    // A value the operator changed before the load finished keeps the operator's value (MacroPanelViewState.Restore).
    private void ApplySaved(MacroPanelViewState saved)
    {
        MacroPanelViewState shown = MacroPanelViewState.Restore(saved, MacroPanelViewState.From(CollectionId, Filter, IsGridView), _changedBeforeRestore);
        _restoring = true;
        try
        {
            string resolved = MacroPanelLayout.ResolveCollectionId(_library.Current, shown.CollectionId);
            _pendingCollectionId = resolved.Length == 0 && shown.CollectionId.Length > 0 ? shown.CollectionId : null;
            IsGridView = shown.IsGrid;
            Filter = shown.Filter;
            CollectionId = resolved;
        }
        finally
        {
            _restoring = false;
        }
    }

    // A change while the saved state loads, that the restore itself did not make, is the operator's.
    private void NoteOperatorChange(MacroPanelViewFields field)
    {
        if (_hydrating && !_restoring)
            _changedBeforeRestore |= field;
    }

    // The saved collection was not in the catalog at hydration; show it once the library holds it. Restoring it is not an operator change, so it is not saved.
    private void ApplyPendingCollection(MacroCatalog catalog)
    {
        if (_pendingCollectionId is not { } pending || MacroPanelLayout.ResolveCollectionId(catalog, pending) is not { Length: > 0 } resolved)
            return;

        _pendingCollectionId = null;
        bool suppressed = _suppressSave;
        _suppressSave = true;
        CollectionId = resolved;
        _suppressSave = suppressed;
    }

    private void ScheduleSave()
    {
        if (_suppressSave || _disposed)
            return;

        _saveDelay?.Cancel();
        _saveDelay?.Dispose();
        _saveDelay = new CancellationTokenSource();
        // While a saved collection waits for the library, keep it in the file: a filter or view change must not replace it with All Macros.
        _unsaved = MacroPanelViewState.From(_pendingCollectionId ?? CollectionId, Filter, IsGridView);
        _ = SaveLaterAsync(_saveDelay.Token);
    }

    private async Task SaveLaterAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(SaveDelay, _time, token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // A newer change restarted the delay.
            return;
        }

        if (_unsaved is { } unsaved)
            await SaveNowAsync(unsaved).ConfigureAwait(true);
    }

    private async Task SaveNowAsync(MacroPanelViewState state)
    {
        _unsaved = null;
        try
        {
            await _state.SaveAsync(state).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Post(() => StatusMessage = $"Could not keep the panel view: {ex.Message}");
        }
    }

    private void Post(Action action)
    {
        if (SynchronizationContext.Current == _ui)
        {
            RunIfAlive(action);
            return;
        }

        _ui.Post(_ => RunIfAlive(action), null);
    }

    private void RunIfAlive(Action action)
    {
        if (!_disposed)
            action();
    }

    private void Refresh()
    {
        try
        {
            MacroCatalog catalog = _library.Current;
            LoadCollections(catalog);
            LoadRows(catalog);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not show the macros: {ex.Message}";
        }
    }

    private void LoadRowsSafe()
    {
        try
        {
            LoadRows(_library.Current);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not show the macros: {ex.Message}";
        }
    }

    private void LoadCollections(MacroCatalog catalog)
    {
        MacroPanelSync.ById(
            Collections,
            MacroPanelLayout.Collections(catalog),
            entry => entry.Collection.Id,
            model => model.Id,
            model => new MacroPanelCollectionViewModel(model),
            (entry, model) => entry.Collection = model);
        foreach (MacroPanelCollectionViewModel entry in Collections)
            entry.IsSelected = string.Equals(entry.Collection.Id, CollectionId, StringComparison.OrdinalIgnoreCase);

        OnPropertyChanged(nameof(CollectionName));
        OnPropertyChanged(nameof(CurrentCollection));
    }

    private void LoadRows(MacroCatalog catalog)
    {
        var running = _engine.ActiveRuns.Select(run => run.MacroId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<MacroPanelRow> rows = MacroPanelLayout.Rows(catalog, CollectionId, Filter, macro => _validator.Validate(macro.Id, catalog), running, _palette, _panel.IconImagePath);
        string? selectedId = SelectedRow?.Id;
        MacroPanelSync.ById(Rows, rows, row => row.Id, model => model.Id, model => new MacroPanelRowViewModel(model), (row, model) => row.Load(model));
        ApplyHighlights();
        SelectedRow = Rows.FirstOrDefault(row => string.Equals(row.Id, selectedId, StringComparison.OrdinalIgnoreCase));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasFilter));
        OnPropertyChanged(nameof(OffersNewMacro));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyMessage));
    }

    private async Task OpenAddedActionAsync(MacroPanelRowViewModel row, string actionId)
    {
        if (row.Chips.FirstOrDefault(chip => string.Equals(chip.Chip.ActionId, actionId, StringComparison.OrdinalIgnoreCase)) is { Chip.EditsInPopover: true } added)
            await OpenActionAsync(added).ConfigureAwait(true);
    }

    private MacroDefinition Append(MacroDefinition macro, string kind, Action<string> added)
    {
        if (MacroPanelEdits.AppendAction(macro, kind, _palette) is not { } appended)
            return macro;

        added(appended.ActionId);
        return appended.Macro;
    }

    private void ShowPopover(IMacroActionPopoverSession? session, int ticket)
    {
        if (ticket != _popoverTicket || _disposed)
        {
            // Another chip was clicked (or the popover was closed) while this one opened; its session is not wanted.
            session?.Dispose();
            return;
        }

        if (session is null)
        {
            StatusMessage = "The action is no longer in the macro.";
            return;
        }

        Popover = new MacroActionPopoverViewModel(session, _references, _palette);
    }

    private void ClosePopoverOf(string macroId)
    {
        if (Popover is { } open && string.Equals(open.MacroId, macroId, StringComparison.OrdinalIgnoreCase))
            ClosePopover();
    }

    private async Task ObserveRunAsync(MacroRunHandle handle, string name)
    {
        try
        {
            MacroRunResult result = await handle.Completion.ConfigureAwait(true);
            StatusMessage = result.Outcome switch
            {
                MacroRunOutcome.Rejected => $"\"{name}\" did not run ({result.Validation?.Error.ToString() ?? "rejected"}).",
                MacroRunOutcome.CompletedWithErrors => $"\"{name}\" ran with errors.",
                _ => string.Empty,
            };
        }
        catch (Exception ex)
        {
            StatusMessage = $"\"{name}\" failed: {ex.Message}";
        }
    }

    // One path for every panel change: the result or the exception becomes the status line, and nothing reaches the view.
    private async Task<MacroPanelEditResult?> ChangeAsync(Func<Task<MacroPanelEditResult>> change, string failure)
    {
        try
        {
            MacroPanelEditResult result = await change().ConfigureAwait(true);
            StatusMessage = result.Outcome is MacroPanelEditOutcome.Saved or MacroPanelEditOutcome.Unchanged
                ? string.Empty
                : result.Message ?? $"{failure} ({result.Outcome}).";
            return result;
        }
        catch (Exception ex)
        {
            StatusMessage = $"{failure}: {ex.Message}";
            return null;
        }
    }

    private T Safe<T>(Func<T> read, T fallback)
    {
        try
        {
            return read();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not load the panel choices: {ex.Message}";
            return fallback;
        }
    }
}
