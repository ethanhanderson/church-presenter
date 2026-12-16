using System.Collections.ObjectModel;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// Target macro editor (C808) over one <see cref="IMacroEditorSession"/>: name, color, icon, collections, run on startup, retrigger,
/// the action list with per-kind editors, the Action Palette, event triggers, and the active-run highlight (<see cref="MacroRunHighlight"/>).
/// The rules live in Application (<see cref="MacroEditorStatus"/>, <see cref="MacroPropertyEdits"/>, <see cref="MacroEditorLayout"/>,
/// <see cref="MacroEditorRowText"/>); this type adapts them to bindable state.
/// Requires: created on a thread with a <see cref="SynchronizationContext"/> (the UI thread).
/// Ensures: every change goes through <see cref="IMacroEditorSession.Update"/>; Save calls <see cref="IMacroEditorSession.SaveAsync"/> only (I172).
/// Ensures: session changes are marshalled to that thread; rows update in place by key, so selection and focus survive an edit; text the
/// operator typed is never replaced by the same value (the caret stays).
/// </summary>
public sealed partial class MacroEditorViewModel : ObservableObject, IDisposable
{
    private readonly IMacroEditorSession _session;
    private readonly IActionPalette _palette;
    private readonly IMacroReferenceOptions _references;
    private readonly MacroLibraryViewModel? _owner;
    private readonly SynchronizationContext _ui;
    private readonly MacroDefinition _initialDraft;
    private bool _loading;
    private bool _forceReload;
    private bool _disposed;

    /// <summary>Creates the editor over an open session. The view model owns the session and disposes it.</summary>
    public MacroEditorViewModel(IMacroEditorSession session, IActionPalette palette, IMacroReferenceOptions references, MacroLibraryViewModel? owner = null)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _palette = palette ?? throw new ArgumentNullException(nameof(palette));
        _references = references ?? throw new ArgumentNullException(nameof(references));
        _owner = owner;
        _ui = SynchronizationContext.Current ?? throw new InvalidOperationException("Create the macro editor view model on the UI thread.");
        _initialDraft = session.Draft;
        MacroId = session.Draft.Id;
        PaletteGroups = palette.Available.GroupBy(d => d.Category).Select(g => new MacroPaletteGroup(g.Key.ToString(), g.ToArray())).ToArray();
        _session.Changed += OnSessionChanged;
        Actions.CollectionChanged += (_, _) => RaiseEmptyStates();
        Triggers.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasNoTriggers));
        Collections.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasNoCollections));
        _forceReload = true;
        Reload();
    }

    /// <summary>The macro id (never changes).</summary>
    public string MacroId { get; }

    /// <summary>The action rows, top level and If branches flattened with depth (branch headers included).</summary>
    public ObservableCollection<MacroActionRowViewModel> Actions { get; } = [];

    /// <summary>The event trigger rows.</summary>
    public ObservableCollection<MacroTriggerRowViewModel> Triggers { get; } = [];

    /// <summary>The Action Palette grouped by category, in category order.</summary>
    public IReadOnlyList<MacroPaletteGroup> PaletteGroups { get; }

    /// <summary>The fields of the selected action.</summary>
    public ObservableCollection<MacroFieldViewModel> ActionFields { get; } = [];

    /// <summary>The collection memberships of the draft.</summary>
    public ObservableCollection<MacroCollectionToggleViewModel> Collections { get; } = [];

    /// <summary>The retrigger choices (the same list for every editor).</summary>
    public IReadOnlyList<MacroReferenceOption> RetriggerOptions => RetriggerChoices;

    /// <summary>
    /// The retrigger choices as one static list. The combo box binds it once: a new list on each macro switch made the combo box clear its
    /// selection and write null back into the new editor, so the box showed blank.
    /// </summary>
    public static IReadOnlyList<MacroReferenceOption> RetriggerChoices { get; } =
    (MacroReferenceOption[])[
        new(nameof(MacroRetriggerPolicy.Restart), "Restart the macro"),
        new(nameof(MacroRetriggerPolicy.Ignore), "Ignore the new trigger"),
        new(nameof(MacroRetriggerPolicy.Parallel), "Run another copy"),
    ];

    /// <summary>The trigger kind choices for Add.</summary>
    public IReadOnlyList<MacroChoice> TriggerKinds => MacroTriggerFields.KindChoices;

    /// <summary>The draft.</summary>
    public MacroDefinition Draft => _session.Draft;

    /// <summary>The stored macro, or null for a macro that was never saved.</summary>
    public MacroDefinition? StoredMacro => _session.Stored;

    /// <summary>The stored-change conflict state of the session.</summary>
    public MacroEditorConflict Conflict => _session.Conflict;

    /// <summary>True when the draft has changes (<see cref="MacroEditorStatus.IsDirty"/>: an untouched new macro is not dirty).</summary>
    public bool IsDirty => MacroEditorStatus.IsDirty(_session.Stored, _session.Draft, _initialDraft, _session.IsDirty);

    /// <summary>True for a macro that was never saved.</summary>
    public bool IsNew => _session.Stored is null;

    /// <summary>True when Save may run (<see cref="MacroEditorDecisions.CanSave"/>): never while <see cref="ColorError"/> is set.</summary>
    public bool CanSave => MacroEditorDecisions.CanSave(IsNew, IsDirty, _session.Validation, ColorError);

    /// <summary>True when a conflict is open.</summary>
    public bool HasConflict => Conflict != MacroEditorConflict.None;

    /// <summary>The conflict text, or null.</summary>
    public string? ConflictText => MacroEditorStatus.ConflictText(Conflict);

    /// <summary>The validation error that blocks Save, or null.</summary>
    public string? ValidationError => MacroEditorStatus.ValidationError(_session.Validation);

    /// <summary>True while the "Cannot save" bar is open (<see cref="MacroEditorStatus.ShowsValidationBar"/>).</summary>
    public bool HasValidationError => MacroEditorStatus.ShowsValidationBar(ValidationError);

    /// <summary>The draft name. A set writes the draft.</summary>
    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    /// <summary>The color text. A valid <c>#RRGGBB</c> or empty text writes the draft; other text shows <see cref="ColorError"/>.</summary>
    [ObservableProperty]
    public partial string Color { get; set; } = string.Empty;

    /// <summary>The color error, or null. While it is set, Save is off and <see cref="SaveMessage"/> says why.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    public partial string? ColorError { get; set; }

    /// <summary>
    /// The draft icon key as stored (a glyph key, a <c>nucleo:</c> key, or an <c>image:</c> key), or empty for an automatic icon.
    /// A set writes the draft; empty and <see cref="MacroAutoStyle.AutoIconKey"/> make the icon automatic (stored as null).
    /// </summary>
    [ObservableProperty]
    public partial string Icon { get; set; } = string.Empty;

    /// <summary>The icon the header tile shows: the stored icon, or the automatic icon of the draft's actions (<see cref="MacroAutoStyle.ResolvedIcon"/>).</summary>
    public string HeaderIcon => MacroAutoStyle.ResolvedIcon(Draft);

    /// <summary>The icon the generator gives the draft's actions now (<see cref="MacroAutoStyle.IconFor"/>); the picker's Automatic button shows it.</summary>
    public string AutoIcon => MacroAutoStyle.IconFor(Draft);

    /// <summary>True when the draft's icon is automatic.</summary>
    public bool IsAutoIcon => MacroAutoStyle.IsAuto(Draft);

    /// <summary>The color the generator gives this macro (<see cref="MacroAutoStyle.ColorFor"/>, over the stored library); the picker's Automatic button sets it.</summary>
    public string AutoColor => MacroAutoStyle.ColorFor(_owner?.Catalog ?? EmptyCatalog, Draft.Id);

    private static readonly MacroCatalog EmptyCatalog = new(new Dictionary<string, MacroDefinition>(), [], 0);

    /// <summary>Run once after startup. A set writes the draft.</summary>
    [ObservableProperty]
    public partial bool RunOnStartup { get; set; }

    /// <summary>The retrigger choice. A set writes the draft.</summary>
    [ObservableProperty]
    public partial MacroReferenceOption? SelectedRetrigger { get; set; }

    /// <summary>The selected action row (or branch header).</summary>
    [ObservableProperty]
    public partial MacroActionRowViewModel? SelectedRow { get; set; }

    /// <summary>The note of the selected action. A set writes the draft.</summary>
    [ObservableProperty]
    public partial string SelectedNote { get; set; } = string.Empty;

    /// <summary>The condition editor of the selected If or Wait Until action, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasConditionEditor))]
    public partial MacroConditionEditorViewModel? ConditionEditor { get; set; }

    /// <summary>True while <see cref="ConditionEditor"/> is set. x:Bind does not call a function on a null path, so the view binds this.</summary>
    public bool HasConditionEditor => ConditionEditor is not null;

    /// <summary>The selected trigger row.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveSelectedTriggerCommand))]
    public partial MacroTriggerRowViewModel? SelectedTrigger { get; set; }

    /// <summary>True while a trigger row is selected (Remove trigger is enabled).</summary>
    public bool HasSelectedTrigger => SelectedTrigger is not null;

    /// <summary>The editor of the selected trigger, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTriggerEditor))]
    public partial MacroTriggerEditorViewModel? TriggerEditor { get; set; }

    /// <summary>True while <see cref="TriggerEditor"/> is set.</summary>
    public bool HasTriggerEditor => TriggerEditor is not null;

    /// <summary>The last save message, or null.</summary>
    [ObservableProperty]
    public partial string? SaveMessage { get; set; }

    /// <summary>True when an action (not a header) is selected.</summary>
    public bool HasSelectedAction => SelectedRow is { IsHeader: false };

    /// <summary>True when the selected action is unsupported (read-only, I164).</summary>
    public bool IsSelectedUnsupported => SelectedRow is { IsHeader: false, IsUnsupported: true };

    /// <summary>True when the selected action has no fields to edit.</summary>
    public bool SelectedHasNoFields => HasSelectedAction && ActionFields.Count == 0 && ConditionEditor is null && !IsSelectedUnsupported;

    /// <summary>The selected action's title; empty with no selection (the Action tab then shows its empty state).</summary>
    public string SelectedTitle => SelectedRow?.Title ?? string.Empty;

    /// <summary>True when the macro has no actions (the action list shows its empty state).</summary>
    public bool HasNoActions => Actions.Count == 0;

    /// <summary>True when no action row is selected (the Action tab shows its empty state).</summary>
    public bool ShowsNoSelection => SelectedRow is null;

    /// <summary>True when the macro has no event triggers (the Triggers tab shows its empty state).</summary>
    public bool HasNoTriggers => Triggers.Count == 0;

    /// <summary>True when the library has no collections (the Macro tab says so above the new collection box).</summary>
    public bool HasNoCollections => Collections.Count == 0;

    /// <summary>Ensures: inserts <c>IActionPalette.CreateDefault(kind)</c> at the slot; an unknown kind changes nothing.</summary>
    public void AddAction(string kind, MacroActionSlot slot, int index)
    {
        if (_palette.CreateDefault(kind) is not { } action)
            return;

        Edit(draft => MacroDraftEdits.Insert(draft, slot, index, action));
        Select(action.Id);
    }

    /// <summary>Adds an action of the kind after the selection (or into the selected branch, or at the end).</summary>
    [RelayCommand]
    public void AddActionHere(string kind)
    {
        MacroEditorTarget target = MacroEditorLayout.InsertTarget(Draft, SelectedRow?.Key);
        AddAction(kind, target.Slot, target.Index);
    }

    /// <summary>Ensures: drag reorder through <see cref="MacroDraftEdits.Move"/>.</summary>
    public void MoveAction(string actionId, MacroActionSlot slot, int index) => Edit(draft => MacroDraftEdits.Move(draft, actionId, slot, index));

    /// <summary>
    /// Moves an action to the drop gap before row <paramref name="gapIndex"/> (a drag drop; <see cref="MacroEditorLayout.GapTarget"/>, so a drop can
    /// cross branches and reach every branch end). A drop into the action itself does nothing.
    /// </summary>
    public void DropAction(string actionId, int gapIndex, int depthHint)
    {
        if (MacroEditorLayout.GapTarget(Draft, MacroEditorLayout.Flatten(Draft), gapIndex, depthHint, actionId) is { } target)
            MoveAction(actionId, target.Slot, target.Index);
    }

    /// <summary>The keyboard "Move to" choices of the selected action (<see cref="MacroEditorLayout.MoveTargets"/>); empty with no action selected.</summary>
    public IReadOnlyList<MacroMoveTarget> MoveTargets() =>
        SelectedRow is { IsHeader: false } row ? MacroEditorLayout.MoveTargets(Draft, row.Action.Id) : Array.Empty<MacroMoveTarget>();

    /// <summary>Moves the selected action to a "Move to" choice and keeps it selected.</summary>
    [RelayCommand]
    public void MoveSelectedTo(MacroMoveTarget? target)
    {
        if (target is null || SelectedRow is not { IsHeader: false } row)
            return;

        string id = row.Action.Id;
        MoveAction(id, target.Target.Slot, target.Target.Index);
        Select(id);
    }

    /// <summary>Moves the selected action up one place in its list.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedAction))]
    public void MoveUp() => StepSelected(-1);

    /// <summary>Moves the selected action down one place in its list.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedAction))]
    public void MoveDown() => StepSelected(1);

    /// <summary>Ensures: one <see cref="IMacroEditorSession.Update"/> with the changed macro properties; <see cref="MacroPropertyEdits.KeepStructure"/>.</summary>
    public void SetProperties(Func<MacroDefinition, MacroDefinition> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        Edit(draft => MacroPropertyEdits.KeepStructure(draft, change(draft)));
    }

    /// <summary>Ensures: through <see cref="MacroDraftEdits.Remove"/>.</summary>
    public void RemoveAction(string actionId) => Edit(draft => MacroDraftEdits.Remove(draft, actionId));

    /// <summary>Removes the selected action.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedAction))]
    public void RemoveSelected()
    {
        if (SelectedRow is { IsHeader: false } row)
            RemoveAction(row.Action.Id);
    }

    /// <summary>Ensures: through <see cref="MacroDraftEdits.DuplicateAction"/>; new ids.</summary>
    public void DuplicateAction(string actionId) => Edit(draft => MacroDraftEdits.DuplicateAction(draft, actionId));

    /// <summary>Duplicates the selected action.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedAction))]
    public void DuplicateSelected()
    {
        if (SelectedRow is { IsHeader: false } row)
            DuplicateAction(row.Action.Id);
    }

    /// <summary>Ensures: through <see cref="MacroDraftEdits.SetEnabled"/>.</summary>
    public void SetActionEnabled(string actionId, bool enabled) => Edit(draft => MacroDraftEdits.SetEnabled(draft, actionId, enabled));

    /// <summary>Turns the selected action on or off.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedAction))]
    public void ToggleSelectedEnabled()
    {
        if (SelectedRow is { IsHeader: false } row)
            SetActionEnabled(row.Action.Id, !row.Action.Enabled);
    }

    /// <summary>Ensures: through <see cref="MacroDraftEdits.Replace"/> (the per-kind action editors).</summary>
    public void ReplaceAction(MacroAction action) => Edit(draft => MacroDraftEdits.Replace(draft, action));

    /// <summary>Ensures: appends, replaces, or removes one event trigger by index; the index keys the fire log (I168).</summary>
    public void SetTrigger(int index, MacroEventTrigger? trigger) => Edit(draft => MacroEditorLayout.SetTrigger(draft, index, trigger));

    /// <summary>Appends a trigger of the kind and selects it.</summary>
    [RelayCommand]
    public void AddTrigger(string kind)
    {
        if (MacroTriggerFields.CreateDefault(kind) is not { } trigger)
            return;

        int index = Draft.EventTriggers.Count;
        SetTrigger(index, trigger);
        SelectedTrigger = Triggers.ElementAtOrDefault(index);
    }

    /// <summary>Removes the selected trigger.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedTrigger))]
    public void RemoveSelectedTrigger()
    {
        if (SelectedTrigger is { } row)
            SetTrigger(row.Index, null);
    }

    /// <summary>Drops the draft changes. During a conflict this is Reload: <see cref="IMacroEditorSession.Revert"/> would restore the older stored copy.</summary>
    [RelayCommand]
    public async Task RevertAsync()
    {
        if (MacroEditorDecisions.Revert(Conflict, canReload: _owner is not null) == MacroRevertStep.Reload)
            await _owner!.ReloadAsync(MacroId).ConfigureAwait(true);
        else
            RevertDraft();
    }

    /// <summary>Ensures: through <see cref="IMacroEditorSession.Revert"/>; every field shows the draft again, typed text included.</summary>
    public void RevertDraft()
    {
        _forceReload = true;
        _session.Revert();
        Reload();
    }

    /// <summary>Saves when allowed. A conflict leaves the decision to the conflict bar (Reload or Overwrite).</summary>
    [RelayCommand]
    public Task SaveAsync() => TrySaveAsync();

    /// <summary>Saves after the operator chose Overwrite in the conflict bar, then does what waited for the unsaved prompt.</summary>
    [RelayCommand]
    public async Task OverwriteAsync()
    {
        if (await SaveNowAsync().ConfigureAwait(true) == MacroSaveOutcome.Saved && _owner is not null)
            await _owner.ContinueAfterOverwriteAsync().ConfigureAwait(true);
    }

    /// <summary>Drops the draft and opens the stored version again (the conflict bar's Reload). Without a library it reverts through the session.</summary>
    [RelayCommand]
    public async Task ReloadAsync()
    {
        if (_owner is not null)
            await _owner.ReloadAsync(MacroId).ConfigureAwait(true);
        else
            RevertDraft();
    }

    /// <summary>Saves when allowed and returns the outcome. Writes nothing while <see cref="MacroEditorDecisions.SaveBlock"/> blocks it.</summary>
    public async Task<MacroSaveOutcome> TrySaveAsync()
    {
        if (MacroEditorDecisions.SaveBlock(ColorError, _session.Validation, Conflict) is { } block)
        {
            SaveMessage = block.Message;
            return block.Outcome;
        }

        return await SaveNowAsync().ConfigureAwait(true);
    }

    /// <summary>Reloads the collection toggles after the library's collections changed.</summary>
    public void RefreshCollections()
    {
        if (!_disposed)
            LoadCollections(Draft);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _session.Changed -= OnSessionChanged;
        _session.Dispose();
    }

    partial void OnNameChanged(string value)
    {
        if (!_loading)
            SetProperties(draft => draft with { Name = value });
    }

    partial void OnColorChanged(string value)
    {
        if (_loading)
            return;

        bool valid = MacroPropertyEdits.TryParseColor(value, out string? color);
        ColorError = valid ? null : MacroPropertyEdits.ColorError;
        SaveMessage = MacroEditorDecisions.SaveBlock(ColorError, MacroValidationResult.Valid, MacroEditorConflict.None)?.Message;
        if (valid)
            SetProperties(draft => draft with { Color = color });
    }

    partial void OnIconChanged(string value)
    {
        if (!_loading)
            SetProperties(draft => draft with { Icon = MacroAutoStyle.IsAutoIcon(value) ? null : value });
    }

    partial void OnRunOnStartupChanged(bool value)
    {
        if (!_loading)
            SetProperties(draft => draft with { RunOnStartup = value });
    }

    partial void OnSelectedRetriggerChanged(MacroReferenceOption? value)
    {
        if (!_loading && value is not null && Enum.TryParse(value.Id, out MacroRetriggerPolicy policy))
            SetProperties(draft => draft with { Retrigger = policy });
    }

    partial void OnSelectedRowChanged(MacroActionRowViewModel? value)
    {
        RaiseSelectionCommands();
        if (!_loading && value is not null)
            LoadSelection(rebuild: true);
    }

    partial void OnSelectedNoteChanged(string value)
    {
        if (!_loading && SelectedRow is { IsHeader: false } row && Current(row.Action.Id) is { } action)
            ReplaceAction(action with { Note = value.Length == 0 ? null : value });
    }

    partial void OnSelectedTriggerChanged(MacroTriggerRowViewModel? value)
    {
        if (!_loading)
            LoadTriggerEditor();
    }

    internal void ToggleCollection(string collectionId, bool member) =>
        SetProperties(draft => MacroPropertyEdits.WithCollection(draft, collectionId, member));

    private async Task<MacroSaveOutcome> SaveNowAsync()
    {
        try
        {
            MacroLibraryResult result = await _session.SaveAsync().ConfigureAwait(true);
            SaveMessage = MacroEditorStatus.SaveMessage(result);
            return MacroEditorStatus.OutcomeOf(result);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            SaveMessage = $"Not saved: {ex.Message}";
            return MacroSaveOutcome.Failed;
        }
    }

    private void Edit(Func<MacroDefinition, MacroDefinition> edit)
    {
        // A late UI event can arrive after the dialog closed the session; that edit has nowhere to go.
        if (_disposed)
            return;

        try
        {
            _session.Update(edit);
        }
        catch (ObjectDisposedException)
        {
            // The session closed between the check and the edit: drop the edit.
        }
        catch (ArgumentException ex)
        {
            // An edit that does not fit the draft (a stale row after a reload) changes nothing.
            SaveMessage = ex.Message;
        }
    }

    private void StepSelected(int delta)
    {
        if (SelectedRow is { IsHeader: false } row && MacroEditorLayout.StepTarget(Draft, row.Action.Id, delta) is { } target)
            MoveAction(row.Action.Id, target.Slot, target.Index);
    }

    private MacroAction? Current(string actionId) =>
        MacroEditorLayout.Flatten(Draft).FirstOrDefault(row => row.Kind == MacroEditorRowKind.Action && string.Equals(row.Action.Id, actionId, StringComparison.OrdinalIgnoreCase))?.Action;

    private void Select(string key) => SelectedRow = Actions.FirstOrDefault(row => string.Equals(row.Key, key, StringComparison.OrdinalIgnoreCase));

    private void OnSessionChanged(object? sender, EventArgs e)
    {
        if (SynchronizationContext.Current == _ui)
            Reload();
        else
            _ui.Post(_ => Reload(), null);
    }

    private void Reload()
    {
        if (_disposed)
            return;

        bool force = _forceReload;
        _forceReload = false;
        _loading = true;
        try
        {
            MacroDefinition draft = Draft;
            LoadProperties(draft, force);
            LoadCollections(draft);
            LoadRows(draft);
        }
        finally
        {
            _loading = false;
        }

        if (force)
            TriggerEditor = null;

        LoadSelection(rebuild: force);
        LoadTriggerEditor();
        RaiseState();
    }

    private void LoadRows(MacroDefinition draft)
    {
        string? selectedKey = SelectedRow?.Key;
        MacroEditorRows.Sync(Actions, MacroEditorRows.Build(draft, _session, _palette));
        SelectedRow = Actions.FirstOrDefault(row => string.Equals(row.Key, selectedKey, StringComparison.OrdinalIgnoreCase));
        int? trigger = SelectedTrigger?.Index;
        MacroEditorRows.Sync(Triggers, MacroEditorRows.BuildTriggers(draft, _session));
        SelectedTrigger = trigger is { } index ? Triggers.ElementAtOrDefault(index) : null;
    }

    private void LoadProperties(MacroDefinition draft, bool force)
    {
        Name = draft.Name;
        if (force || !MacroPropertyEdits.KeepColorText(Color, draft.Color))
        {
            Color = draft.Color ?? string.Empty;
            ColorError = null;
        }

        Icon = draft.Icon ?? string.Empty;
        // The automatic icon follows the actions, so the header and the Automatic button change with every draft change.
        OnPropertyChanged(nameof(HeaderIcon));
        OnPropertyChanged(nameof(AutoIcon));
        OnPropertyChanged(nameof(IsAutoIcon));
        OnPropertyChanged(nameof(AutoColor));
        RunOnStartup = draft.RunOnStartup;
        SelectedRetrigger = RetriggerOptions.First(option => option.Id == draft.Retrigger.ToString());
    }

    private void LoadCollections(MacroDefinition draft)
    {
        IReadOnlyList<MacroCollection> collections = _owner?.CurrentCollections ?? Array.Empty<MacroCollection>();
        if (!collections.Select(c => c.Id).SequenceEqual(Collections.Select(c => c.Id)))
        {
            Collections.Clear();
            foreach (MacroCollection collection in collections)
                Collections.Add(new MacroCollectionToggleViewModel(this, collection.Id, collection.Name));
        }

        foreach (MacroCollectionToggleViewModel toggle in Collections)
            toggle.Load(draft.CollectionIds.Contains(toggle.Id, StringComparer.OrdinalIgnoreCase));
    }

    // Rebuild the property fields only when the selected action changed (or on Revert); otherwise reload their values in place (focus survives).
    private void LoadSelection(bool rebuild)
    {
        MacroAction? action = SelectedRow is { IsHeader: false } row ? Current(row.Action.Id) : null;
        _loading = true;
        SelectedNote = action?.Note ?? string.Empty;
        _loading = false;
        if (rebuild || ActionFields.Count == 0 || action is null)
            RebuildFields(action);
        else
            ReloadFields(action);

        RaiseSelection();
    }

    private void RebuildFields(MacroAction? action)
    {
        ActionFields.Clear();
        ConditionEditor = null;
        if (action is null || action is UnsupportedMacroAction)
            return;

        string id = action.Id;
        foreach (MacroFieldSpec<MacroAction> spec in MacroActionFields.For(action))
            ActionFields.Add(MacroFieldViewModel.Create(spec, () => Current(id), ReplaceAction, _references, "MacroEditorField"));

        if (MacroActionFields.ConditionOf(action) is not null)
            ConditionEditor = new MacroConditionEditorViewModel(() => Current(id) is { } a ? MacroActionFields.ConditionOf(a) : null, c => ApplyCondition(id, c), _references, "MacroEditorCondition");
    }

    private void ReloadFields(MacroAction action)
    {
        IReadOnlyList<MacroFieldSpec<MacroAction>> specs = MacroActionFields.For(action);
        if (!specs.Select(spec => spec.Key).SequenceEqual(ActionFields.Select(field => field.Key)))
        {
            RebuildFields(action);
            return;
        }

        for (int index = 0; index < specs.Count; index++)
            ActionFields[index].Load(specs[index].Read(action), specs[index].Context?.Invoke(action));

        ConditionEditor?.Reload();
    }

    private void ApplyCondition(string actionId, MacroCondition condition)
    {
        if (Current(actionId) is { } action)
            ReplaceAction(MacroActionFields.WithCondition(action, condition));
    }

    private void LoadTriggerEditor()
    {
        if (SelectedTrigger is not { } row)
        {
            TriggerEditor = null;
            return;
        }

        if (TriggerEditor?.Index == row.Index)
        {
            TriggerEditor.Reload();
            return;
        }

        int index = row.Index;
        TriggerEditor = new MacroTriggerEditorViewModel(index, () => Draft.EventTriggers.ElementAtOrDefault(index), trigger => SetTrigger(index, trigger), _references);
    }

    private void RaiseState()
    {
        OnPropertyChanged(nameof(Draft));
        OnPropertyChanged(nameof(StoredMacro));
        OnPropertyChanged(nameof(Conflict));
        OnPropertyChanged(nameof(HasConflict));
        OnPropertyChanged(nameof(ConflictText));
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(IsNew));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(ValidationError));
        OnPropertyChanged(nameof(HasValidationError));
    }

    private void RaiseSelection()
    {
        OnPropertyChanged(nameof(HasSelectedAction));
        OnPropertyChanged(nameof(IsSelectedUnsupported));
        OnPropertyChanged(nameof(SelectedHasNoFields));
        OnPropertyChanged(nameof(SelectedTitle));
        OnPropertyChanged(nameof(ShowsNoSelection));
        RaiseSelectionCommands();
    }

    private void RaiseEmptyStates()
    {
        OnPropertyChanged(nameof(HasNoActions));
        OnPropertyChanged(nameof(ShowsNoSelection));
    }

    // The action commands are enabled only with an action selected, so the toolbar arrows and the More items show their disabled look
    // instead of doing nothing.
    private void RaiseSelectionCommands()
    {
        MoveUpCommand.NotifyCanExecuteChanged();
        MoveDownCommand.NotifyCanExecuteChanged();
        RemoveSelectedCommand.NotifyCanExecuteChanged();
        DuplicateSelectedCommand.NotifyCanExecuteChanged();
        ToggleSelectedEnabledCommand.NotifyCanExecuteChanged();
    }
}

/// <summary>One category of the Action Palette.</summary>
/// <param name="Category">The category name.</param>
/// <param name="Items">The action kinds of the category.</param>
public sealed record MacroPaletteGroup(string Category, IReadOnlyList<MacroActionDescriptor> Items);

/// <summary>One collection membership toggle of the open macro.</summary>
public sealed partial class MacroCollectionToggleViewModel : ObservableObject
{
    private readonly MacroEditorViewModel _owner;
    private bool _loading;

    internal MacroCollectionToggleViewModel(MacroEditorViewModel owner, string id, string name)
    {
        _owner = owner;
        Id = id;
        Name = name;
        AutomationId = MacroEditorRowText.AutomationId("MacroEditorCollection", id);
    }

    /// <summary>The collection id.</summary>
    public string Id { get; }

    /// <summary>The collection name.</summary>
    public string Name { get; }

    /// <summary>The UI Automation id of the toggle.</summary>
    public string AutomationId { get; }

    /// <summary>Whether the macro is in the collection. A set from the view writes the draft.</summary>
    [ObservableProperty]
    public partial bool IsMember { get; set; }

    internal void Load(bool value)
    {
        _loading = true;
        IsMember = value;
        _loading = false;
    }

    partial void OnIsMemberChanged(bool value)
    {
        if (!_loading)
            _owner.ToggleCollection(Id, value);
    }
}
