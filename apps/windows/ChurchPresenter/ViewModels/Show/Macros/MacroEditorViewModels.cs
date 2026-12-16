using System.Collections.ObjectModel;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Show.Sidebar;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// The macro library side of the macro editor (C808): the macro list with its collection filter, create, duplicate, delete, run, and the open editor.
/// Reads <see cref="IMacroLibraryService"/>; runs go through <see cref="IMacroAutomationService"/> with trigger ShowControls; edits open an
/// <see cref="IMacroEditorService"/> session. Never writes a macro itself (I172); duplicate, delete, and new collections go through the library service.
/// The unsaved prompt is <see cref="MacroEditorPrompts"/>; the texts come from <see cref="MacroEditorStatus"/>. This type only adapts them.
/// Requires: created on a thread with a <see cref="SynchronizationContext"/> (the UI thread).
/// Ensures: library changes are marshalled to that thread; <see cref="Dispose"/> closes the open session and never saves; a failure is shown in
/// <see cref="StatusMessage"/>, never thrown to the view.
/// </summary>
public sealed partial class MacroLibraryViewModel : ObservableObject, IDisposable
{
    private readonly IMacroLibraryService _library;
    private readonly IMacroEditorService _editor;
    private readonly IMacroAutomationService _engine;
    private readonly IActionPalette _palette;
    private readonly IMacroReferenceOptions _references;
    private readonly SynchronizationContext _ui;
    private readonly MacroEditorPrompts _prompts = new();
    private readonly MacroOpenGate _opens = new();
    private bool _disposed;

    /// <summary>Creates the library view model.</summary>
    public MacroLibraryViewModel(IMacroLibraryService library, IMacroEditorService editor, IMacroAutomationService engine, IActionPalette palette, IMacroReferenceOptions references)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _editor = editor ?? throw new ArgumentNullException(nameof(editor));
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _palette = palette ?? throw new ArgumentNullException(nameof(palette));
        _references = references ?? throw new ArgumentNullException(nameof(references));
        _ui = SynchronizationContext.Current ?? throw new InvalidOperationException("Create the macro library view model on the UI thread.");
        _library.Changed += OnLibraryChanged;
        RefreshLists();
    }

    /// <summary>Raised when the operator confirmed closing (saved or discarded).</summary>
    public event EventHandler? CloseConfirmed;

    /// <summary>Ensures: rows follow the selected collection's order (or name order for All). Unreadable macros are listed in <see cref="UnreadableNotice"/>.</summary>
    /// <summary>The stored library now (the editor's Automatic color is chosen over it).</summary>
    public MacroCatalog Catalog => _library.Current;

    public IReadOnlyList<MacroDefinition> Rows => MacroCatalogOrder.MembersOf(_library.Current, SelectedCollectionId);

    /// <summary>The visible macro list items.</summary>
    public ObservableCollection<MacroListItemViewModel> Items { get; } = [];

    /// <summary>The collection filter: All, then each collection.</summary>
    public ObservableCollection<MacroReferenceOption> CollectionFilters { get; } = [];

    /// <summary>True for the table view; false for the list. A UserUi preference, not stored with the macros.</summary>
    [ObservableProperty]
    public partial bool IsTableView { get; set; }

    /// <summary>The chosen collection filter (empty id for All).</summary>
    [ObservableProperty]
    public partial MacroReferenceOption? SelectedFilter { get; set; }

    /// <summary>The selected list item.</summary>
    [ObservableProperty]
    public partial MacroListItemViewModel? SelectedItem { get; set; }

    /// <summary>The open editor, or null.</summary>
    [ObservableProperty]
    public partial MacroEditorViewModel? Editor { get; set; }

    /// <summary>The last library message (a refused edit, an unreadable macro, a failure), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatusMessage))]
    public partial string? StatusMessage { get; set; }

    /// <summary>The last information message (an export or import that went through), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string? Notice { get; set; }

    /// <summary>True while <see cref="Notice"/> is set (x:Bind does not call a function on a null path).</summary>
    public bool HasNotice => !string.IsNullOrEmpty(Notice);

    /// <summary>True while <see cref="StatusMessage"/> is set.</summary>
    public bool HasStatusMessage => !string.IsNullOrEmpty(StatusMessage);

    /// <summary>True while the delete confirmation is open.</summary>
    [ObservableProperty]
    public partial bool HasDeletePrompt { get; set; }

    /// <summary>True while the operator must decide about unsaved changes before a switch, a new macro, or a close.</summary>
    public bool HasUnsavedPrompt => _prompts.HasUnsavedPrompt;

    /// <summary>The selected collection id, or null for All.</summary>
    public string? SelectedCollectionId => string.IsNullOrEmpty(SelectedFilter?.Id) ? null : SelectedFilter!.Id;

    /// <summary>True when a macro is open.</summary>
    public bool HasEditor => Editor is not null;

    /// <summary>True when the list shows no macro (the list shows its empty state).</summary>
    public bool HasNoItems => Items.Count == 0;

    /// <summary>The empty list title: no macros at all, or none in the selected collection.</summary>
    public string EmptyListTitle => SelectedCollectionId is null ? "No macros yet" : "No macros in this collection";

    /// <summary>The empty list line: what a macro is for, or how a macro joins the selected collection.</summary>
    public string EmptyListMessage => SelectedCollectionId is null
        ? "A macro runs a set of actions in one click."
        : "Add a macro to it on the Macro tab.";

    /// <summary>The unreadable macros of the library, as one line, or null.</summary>
    public string? UnreadableNotice =>
        _library.Current.Unreadable.Count == 0 ? null : $"{_library.Current.Unreadable.Count} stored macro(s) could not be read and are kept unchanged: {string.Join("; ", _library.Current.Unreadable.Select(u => u.Reason))}";

    /// <summary>The delete prompt text. It names the stored macro, not the draft.</summary>
    public string DeletePromptText => Editor is { } editor ? MacroEditorStatus.DeletePrompt(editor.StoredMacro) : string.Empty;

    /// <summary>Refreshes the reference lists, then opens the first macro of the list.</summary>
    public Task InitializeAsync() => GuardAsync(async () =>
    {
        await _references.RefreshAsync().ConfigureAwait(true);
        if (Items.FirstOrDefault() is { } first)
            await SelectAsync(first.Id).ConfigureAwait(true);
    });

    /// <summary>Ensures: starts the stored macro once; a running macro follows its retrigger policy (I127). The draft never runs (I172).</summary>
    public void Run(string macroId) => _ = _engine.Start(new MacroRunRequest(macroId, MacroTriggerKind.ShowControls));

    /// <summary>Runs the stored version of the open macro.</summary>
    [RelayCommand]
    public void RunOpen()
    {
        if (Editor is { IsNew: false } editor)
            Run(editor.MacroId);
    }

    /// <summary>
    /// Opens the macro in the editor. With unsaved changes in the open editor, nothing changes and the unsaved prompt opens.
    /// Returns false when the switch waits for the prompt or the macro cannot open.
    /// </summary>
    public async Task<bool> SelectAsync(string macroId)
    {
        if (Editor is { } open && string.Equals(open.MacroId, macroId, StringComparison.OrdinalIgnoreCase))
            return true;

        bool goOn = _prompts.RequestSwitch(macroId, Editor?.IsDirty == true);
        OnPropertyChanged(nameof(HasUnsavedPrompt));
        if (!goOn)
        {
            SyncSelection();
            return false;
        }

        return await SwitchToAsync(macroId).ConfigureAwait(true);
    }

    /// <summary>Opens a new, unsaved macro in the selected collection. It is stored only when the operator saves.</summary>
    [RelayCommand]
    public Task CreateAsync() => GuardAsync(async () =>
    {
        bool goOn = _prompts.RequestCreate(Editor?.IsDirty == true);
        OnPropertyChanged(nameof(HasUnsavedPrompt));
        if (goOn)
            await OpenNewAsync().ConfigureAwait(true);
    });

    /// <summary>Ensures: through <c>IMacroLibraryService.DuplicateMacroAsync</c> only. Returns true when it succeeded.</summary>
    public async Task<bool> DuplicateAsync(string macroId) => Report(await _library.DuplicateMacroAsync(macroId).ConfigureAwait(true), "duplicate");

    /// <summary>Duplicates the stored version of the open macro.</summary>
    [RelayCommand]
    public Task DuplicateOpenAsync() => GuardAsync(async () =>
    {
        if (Editor is { IsNew: false } editor)
            await DuplicateAsync(editor.MacroId).ConfigureAwait(true);
    });

    /// <summary>Opens the delete confirmation for the open macro.</summary>
    [RelayCommand]
    public void AskDelete()
    {
        OnPropertyChanged(nameof(DeletePromptText));
        HasDeletePrompt = Editor is not null;
    }

    /// <summary>Closes the delete confirmation.</summary>
    [RelayCommand]
    public void CancelDelete() => HasDeletePrompt = false;

    /// <summary>Deletes the open macro after the confirmation; the editor closes only when the delete succeeded. A never-saved macro only closes.</summary>
    [RelayCommand]
    public Task ConfirmDeleteAsync() => GuardAsync(async () =>
    {
        HasDeletePrompt = false;
        if (Editor is not { } editor)
            return;

        bool deleted = MacroEditorDecisions.DeleteFromLibrary(editor.IsNew) && await DeleteAsync(editor.MacroId).ConfigureAwait(true);
        if (MacroEditorDecisions.CloseAfterDelete(editor.IsNew, deleted))
            SetEditor(null);
    });

    /// <summary>Ensures: the host asks first (<see cref="AskDelete"/>); through <c>IMacroLibraryService.DeleteMacroAsync</c> only. Returns true when it succeeded.</summary>
    public async Task<bool> DeleteAsync(string macroId) => Report(await _library.DeleteMacroAsync(macroId).ConfigureAwait(true), "delete");

    /// <summary>The suggested export file name (no extension) for the scope.</summary>
    public string SuggestedExportName(MacroExportScope scope) =>
        MacroEditorTransfer.SuggestedFileName(scope, Editor?.StoredMacro?.Name, SelectedCollectionId is null ? null : SelectedFilter?.Name);

    /// <summary>True when the scope has stored macros to export; otherwise <see cref="StatusMessage"/> says why and no file should be picked.</summary>
    public bool CanExport(MacroExportScope scope)
    {
        if (ExportIdsOf(scope).Count > 0)
            return true;

        StatusMessage = MacroEditorTransfer.ExportMessage(0, false);
        return false;
    }

    /// <summary>
    /// Writes the stored macros of the scope (<see cref="MacroEditorTransfer.ExportIds"/>) to <paramref name="destination"/> through
    /// <c>IMacroLibraryService.ExportAsync</c>; the draft is never exported. Ensures: true only when the library wrote the document; a failure
    /// shows in <see cref="StatusMessage"/>. The caller writes the file, then calls <see cref="ReportExported"/>.
    /// </summary>
    public async Task<bool> ExportToAsync(MacroExportScope scope, Stream destination)
    {
        IReadOnlyList<string> ids = ExportIdsOf(scope);
        if (!CanExport(scope))
            return false;

        try
        {
            await _library.ExportAsync(ids, destination).ConfigureAwait(true);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ReportFailure("export the macros", ex);
            return false;
        }
    }

    /// <summary>Shows the export notice. Call it only after the file is written.</summary>
    public void ReportExported(MacroExportScope scope) => Notice = MacroEditorTransfer.ExportMessage(ExportIdsOf(scope).Count, Editor?.IsDirty == true);

    private IReadOnlyList<string> ExportIdsOf(MacroExportScope scope) =>
        MacroEditorTransfer.ExportIds(scope, Editor is { IsNew: false } open ? open.MacroId : null, Rows);

    /// <summary>
    /// Imports an exported document through <c>IMacroLibraryService.ImportAsync</c> (one atomic library write; nothing is saved on any error).
    /// The library change reloads the list; a refusal shows in <see cref="StatusMessage"/>, success in <see cref="Notice"/>.
    /// </summary>
    public Task ImportFromAsync(Stream source) => GuardAsync(async () =>
    {
        MacroLibraryResult result = await _library.ImportAsync(source).ConfigureAwait(true);
        string message = MacroEditorTransfer.ImportMessage(result);
        if (result.Succeeded)
            Notice = message;
        else
            StatusMessage = message;
    });

    /// <summary>Clears <see cref="Notice"/>.</summary>
    [RelayCommand]
    public void DismissNotice() => Notice = null;

    /// <summary>Adds a collection with the name through <c>IMacroLibraryService.SaveCollectionAsync</c>.</summary>
    public Task CreateCollectionAsync(string name) => GuardAsync(async () =>
    {
        if (string.IsNullOrWhiteSpace(name))
            return;

        var collection = new MacroCollection { Id = Guid.NewGuid().ToString("N"), Name = name.Trim() };
        Report(await _library.SaveCollectionAsync(collection).ConfigureAwait(true), "add the collection");
    });

    /// <summary>Ensures: refreshes media first (C817), then returns the editor view model, or null for an unknown or unreadable id.</summary>
    public async Task<MacroEditorViewModel?> OpenEditorAsync(string macroId)
    {
        IMacroEditorSession? session = await _editor.OpenAsync(macroId).ConfigureAwait(true);
        return session is null ? null : Wrap(session);
    }

    /// <summary>Saves the open draft, then does the waiting switch, new macro, or close. A conflict waits for Reload or Overwrite; any other failure clears it.</summary>
    [RelayCommand]
    public Task SaveAndContinueAsync() => GuardAsync(async () =>
    {
        MacroSaveOutcome outcome = Editor is { } editor ? await editor.TrySaveAsync().ConfigureAwait(true) : MacroSaveOutcome.Saved;
        await ContinueAsync(_prompts.AfterSave(outcome)).ConfigureAwait(true);
    });

    /// <summary>
    /// Drops the draft changes, then does the waiting switch, new macro, or close. When the editor stays open (the next macro could not open),
    /// its draft is reverted conflict-aware (<see cref="MacroEditorDecisions.RevertAfterDiscard"/>).
    /// </summary>
    [RelayCommand]
    public Task DiscardAndContinueAsync() => GuardAsync(async () =>
    {
        MacroPendingAction pending = _prompts.Take();
        MacroEditorViewModel? before = Editor;
        await ContinueAsync(pending).ConfigureAwait(true);
        if (before is not null && MacroEditorDecisions.RevertAfterDiscard(pending.Kind, !ReferenceEquals(Editor, before)))
            await before.RevertAsync().ConfigureAwait(true);
    });

    /// <summary>Closes the unsaved prompt and stays on the open macro.</summary>
    [RelayCommand]
    public void StayHere()
    {
        _prompts.Cancel();
        OnPropertyChanged(nameof(HasUnsavedPrompt));
        SyncSelection();
    }

    /// <summary>Returns true when the editor may close now; with unsaved changes it opens the prompt and returns false.</summary>
    public bool RequestClose()
    {
        bool goOn = _prompts.RequestClose(Editor?.IsDirty == true);
        OnPropertyChanged(nameof(HasUnsavedPrompt));
        return goOn;
    }

    /// <summary>The stored collections, in panel order.</summary>
    internal IReadOnlyList<MacroCollection> CurrentCollections => _library.Current.Collections;

    /// <summary>Opens the macro again from the library (the stored version), for the conflict bar's Reload. Clears any waiting action.</summary>
    internal Task ReloadAsync(string macroId) => GuardAsync(async () =>
    {
        SetEditor(null);
        if (!await SwitchToAsync(macroId).ConfigureAwait(true))
            StatusMessage = "The macro was deleted on disk.";
    });

    /// <summary>Does the waiting action after the operator overwrote a conflict from the unsaved prompt.</summary>
    internal Task ContinueAfterOverwriteAsync() => GuardAsync(() => ContinueAsync(_prompts.AfterSave(MacroSaveOutcome.Saved)));

    /// <summary>Shows a failure of the view (a drop or an add that threw) in <see cref="StatusMessage"/>.</summary>
    public void ReportFailure(string what, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        StatusMessage = $"Could not {what}: {exception.Message}";
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _library.Changed -= OnLibraryChanged;
        Editor?.Dispose();
        Editor = null;
    }

    partial void OnSelectedFilterChanged(MacroReferenceOption? value) => RefreshItems();

    partial void OnEditorChanged(MacroEditorViewModel? oldValue, MacroEditorViewModel? newValue)
    {
        oldValue?.Dispose();
        HasDeletePrompt = false;
        OnPropertyChanged(nameof(HasEditor));
        OnPropertyChanged(nameof(DeletePromptText));
        SyncSelection();
    }

    partial void OnSelectedItemChanged(MacroListItemViewModel? value)
    {
        if (value is not null && !string.Equals(value.Id, Editor?.MacroId, StringComparison.OrdinalIgnoreCase))
            _ = GuardAsync(() => SelectAsync(value.Id));
    }

    private Task<bool> SwitchToAsync(string macroId) =>
        OpenGatedAsync(new MacroPendingAction(MacroPendingKind.Switch, macroId), () => OpenEditorAsync(macroId));

    private Task<bool> OpenNewAsync() =>
        OpenGatedAsync(new MacroPendingAction(MacroPendingKind.Create, null), async () => Wrap(await _editor.CreateAsync(SelectedCollectionId).ConfigureAwait(true)));

    // The latest open wins (MacroOpenGate). The dirty check runs again after the open: edits typed while it opened are never dropped.
    private async Task<bool> OpenGatedAsync(MacroPendingAction request, Func<Task<MacroEditorViewModel?>> open)
    {
        int ticket = _opens.Begin();
        MacroEditorViewModel? before = Editor;
        MacroDefinition? draftBefore = before?.Draft;
        MacroEditorViewModel? next = await open().ConfigureAwait(true);
        bool edited = Editor is { } current && (!ReferenceEquals(current, before) || !Equals(current.Draft, draftBefore));
        switch (MacroEditorDecisions.AfterOpen(_opens.IsLatest(ticket), edited))
        {
            case MacroOpenDecision.Discard:
                next?.Dispose();
                return false;
            case MacroOpenDecision.Prompt:
                next?.Dispose();
                AskAgain(request);
                return false;
            default:
                return Apply(next);
        }
    }

    private bool Apply(MacroEditorViewModel? next)
    {
        if (next is null)
        {
            StatusMessage = "This macro could not be opened.";
            SyncSelection();
            return false;
        }

        SetEditor(next);
        return true;
    }

    private void AskAgain(MacroPendingAction request)
    {
        _ = request.Kind == MacroPendingKind.Create ? _prompts.RequestCreate(dirty: true) : _prompts.RequestSwitch(request.MacroId!, dirty: true);
        OnPropertyChanged(nameof(HasUnsavedPrompt));
        SyncSelection();
    }

    // The view model owns the session from here; a constructor that throws must not leak it.
    private MacroEditorViewModel Wrap(IMacroEditorSession session)
    {
        try
        {
            return new MacroEditorViewModel(session, _palette, _references, this);
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    private async Task ContinueAsync(MacroPendingAction pending)
    {
        OnPropertyChanged(nameof(HasUnsavedPrompt));
        switch (pending.Kind)
        {
            case MacroPendingKind.Close:
                CloseConfirmed?.Invoke(this, EventArgs.Empty);
                break;
            case MacroPendingKind.Create:
                await OpenNewAsync().ConfigureAwait(true);
                break;
            case MacroPendingKind.Switch when pending.MacroId is { } id:
                await SwitchToAsync(id).ConfigureAwait(true);
                break;
            default:
                SyncSelection();
                break;
        }
    }

    // A replaced editor ends every waiting decision; after Dispose a late editor is closed at once.
    private void SetEditor(MacroEditorViewModel? editor)
    {
        if (_disposed)
        {
            editor?.Dispose();
            return;
        }

        _prompts.Cancel();
        OnPropertyChanged(nameof(HasUnsavedPrompt));
        Editor = editor;
    }

    private bool Report(MacroLibraryResult result, string verb)
    {
        StatusMessage = MacroEditorStatus.Failure(result, verb);
        return result.Succeeded;
    }

    private async Task GuardAsync(Func<Task> work)
    {
        try
        {
            await work().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ReportFailure("finish that", ex);
        }
    }

    private void OnLibraryChanged(object? sender, MacroCatalog catalog) => Post(RefreshLists);

    private void Post(Action action)
    {
        if (SynchronizationContext.Current == _ui)
            action();
        else
            _ui.Post(_ => action(), null);
    }

    private void RefreshLists()
    {
        if (_disposed)
            return;

        string selected = SelectedFilter?.Id ?? string.Empty;
        List<MacroReferenceOption> filters = [new(string.Empty, "All Macros"), .. _library.Current.Collections.Select(c => new MacroReferenceOption(c.Id, c.Name))];
        if (!filters.SequenceEqual(CollectionFilters))
        {
            CollectionFilters.Clear();
            foreach (MacroReferenceOption filter in filters)
                CollectionFilters.Add(filter);
        }

        SelectedFilter = CollectionFilters.FirstOrDefault(filter => filter.Id == selected) ?? CollectionFilters[0];
        RefreshItems();
        OnPropertyChanged(nameof(UnreadableNotice));
        Editor?.RefreshCollections();
    }

    private void RefreshItems()
    {
        IReadOnlyList<MacroDefinition> rows = Rows;
        SidebarListSync.Sync(
            Items,
            rows,
            macro => macro.Id,
            item => item.Id,
            (macro, _) => new MacroListItemViewModel(macro),
            (item, macro, _) => item.Update(macro),
            Items.Move);
        OnPropertyChanged(nameof(HasNoItems));
        OnPropertyChanged(nameof(EmptyListTitle));
        OnPropertyChanged(nameof(EmptyListMessage));
        SyncSelection();
    }

    private void SyncSelection()
    {
        MacroListItemViewModel? wanted = Items.FirstOrDefault(item => string.Equals(item.Id, Editor?.MacroId, StringComparison.OrdinalIgnoreCase));
        if (!ReferenceEquals(SelectedItem, wanted))
            SelectedItem = wanted;
    }
}

/// <summary>One macro in the editor's macro list.</summary>
public sealed partial class MacroListItemViewModel : ObservableObject
{
    internal MacroListItemViewModel(MacroDefinition macro)
    {
        Id = macro.Id;
        AutomationId = MacroEditorRowText.AutomationId("MacroEditorMacro", macro.Id);
        Update(macro);
    }

    /// <summary>The macro id.</summary>
    public string Id { get; }

    /// <summary>The UI Automation id of the row.</summary>
    public string AutomationId { get; }

    /// <summary>The name.</summary>
    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    /// <summary>The color as <c>#RRGGBB</c>, or empty.</summary>
    [ObservableProperty]
    public partial string Color { get; set; } = string.Empty;

    /// <summary>The count of top-level actions, as text.</summary>
    [ObservableProperty]
    public partial string Detail { get; set; } = string.Empty;

    /// <summary>The icon key the tile shows: the stored icon, or the automatic icon of the actions (<see cref="MacroAutoStyle.ResolvedIcon"/>).</summary>
    [ObservableProperty]
    public partial string Icon { get; set; } = string.Empty;

    /// <summary>The name: the list item's fallback automation name.</summary>
    public override string ToString() => Name;

    internal void Update(MacroDefinition macro)
    {
        Name = string.IsNullOrWhiteSpace(macro.Name) ? "Macro" : macro.Name;
        Color = macro.Color ?? string.Empty;
        Detail = macro.Actions.Count == 1 ? "1 action" : $"{macro.Actions.Count} actions";
        Icon = MacroAutoStyle.ResolvedIcon(macro);
    }
}
