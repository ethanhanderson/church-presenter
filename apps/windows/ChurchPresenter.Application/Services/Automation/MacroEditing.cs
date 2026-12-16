using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.Services.Automation;

// The macro editor's logic, testable without WinUI (C808). The host view models in ViewModels/Show/Macros/ hold no rules of their own:
// they call these types. The editor saves only through IMacroLibraryService (I167, I172); it never writes Configurations itself.

/// <summary>Which list of a macro an action sits in: the top-level list, or one branch of an <see cref="IfAction"/>.</summary>
/// <param name="IfActionId">Null: the top-level <see cref="MacroDefinition.Actions"/>. Else the id of the If action that holds the list.</param>
/// <param name="Branch">The branch of that If action; ignored when <paramref name="IfActionId"/> is null.</param>
public readonly record struct MacroActionSlot(string? IfActionId = null, MacroIfBranch Branch = MacroIfBranch.Then)
{
    /// <summary>The top-level list.</summary>
    public static MacroActionSlot TopLevel => default;
}

/// <summary>A branch of an <see cref="IfAction"/>.</summary>
public enum MacroIfBranch
{
    /// <summary><see cref="IfAction.Then"/>.</summary>
    Then,

    /// <summary><see cref="IfAction.Else"/> (null reads as empty; an insert creates it).</summary>
    Else,
}

/// <summary>
/// Pure edits of a draft macro. Every member returns a new <see cref="MacroDefinition"/> and never changes its input.
/// Ensures (all): an action is found by id (case-insensitive) at any depth of If branches; an unknown action id or If id throws
/// <see cref="ArgumentException"/>; action ids stay unique (I172); no member reads or writes the library.
/// </summary>
public static class MacroDraftEdits
{
    /// <summary>
    /// Inserts <paramref name="action"/> at <paramref name="index"/> of <paramref name="slot"/>.
    /// Requires: <paramref name="index"/> is 0 to the list count (else <see cref="ArgumentOutOfRangeException"/>); the action id is not already in the macro (else <see cref="ArgumentException"/>).
    /// </summary>
    public static MacroDefinition Insert(MacroDefinition macro, MacroActionSlot slot, int index, MacroAction action)
    {
        ArgumentNullException.ThrowIfNull(macro);
        ArgumentNullException.ThrowIfNull(action);
        MacroActionTree.EnsureUnique(MacroActionTree.IdList(macro.Actions), action);
        return MacroActionTree.EditList(macro, slot, list => MacroActionTree.InsertAt(list, index, action));
    }

    /// <summary>Removes the action with <paramref name="actionId"/> (an If action with its branches). Ensures: the other actions keep their order.</summary>
    public static MacroDefinition Remove(MacroDefinition macro, string actionId)
    {
        ArgumentNullException.ThrowIfNull(macro);
        return MacroActionTree.Splice(macro.Actions, actionId, _ => []) is { } actions
            ? macro with { Actions = actions }
            : throw MacroActionTree.Unknown(actionId);
    }

    /// <summary>
    /// Moves an action (drag-reorder, also into or out of an If branch) to <paramref name="index"/> of <paramref name="slot"/>, where the index counts
    /// the target list after the action is taken out. Requires: the target slot is not inside the moved action (else <see cref="ArgumentException"/>).
    /// </summary>
    public static MacroDefinition Move(MacroDefinition macro, string actionId, MacroActionSlot slot, int index)
    {
        ArgumentNullException.ThrowIfNull(macro);
        MacroAction moved = MacroActionTree.Find(macro.Actions, actionId) ?? throw MacroActionTree.Unknown(actionId);
        if (slot.IfActionId is not null && MacroActionTree.IdList([moved]).Contains(slot.IfActionId, StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("An action cannot move into itself.", nameof(slot));

        return MacroActionTree.EditList(Remove(macro, actionId), slot, list => MacroActionTree.InsertAt(list, index, moved));
    }

    /// <summary>
    /// Replaces the action with the same id (a per-kind action editor's result). Requires: an action with <c>replacement.Id</c> exists.
    /// Ensures: an If replacement keeps its branches as given (the per-kind If editor edits the condition only and passes the branches through).
    /// Requires: the ids of the replacement tree (its If branches too) are not used elsewhere in the macro (else <see cref="ArgumentException"/>). An <see cref="UnsupportedMacroAction"/>
    /// replacement gets its <c>id</c>, <c>enabled</c>, and <c>note</c> written into its raw JSON, the only thing the file keeps of it (I164).
    /// </summary>
    public static MacroDefinition Replace(MacroDefinition macro, MacroAction replacement)
    {
        ArgumentNullException.ThrowIfNull(macro);
        ArgumentNullException.ThrowIfNull(replacement);
        MacroAction replaced = MacroActionTree.Find(macro.Actions, replacement.Id) ?? throw MacroActionTree.Unknown(replacement.Id);
        HashSet<string> own = MacroActionTree.IdList([replaced]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        MacroActionTree.EnsureUnique(MacroActionTree.IdList(macro.Actions).Where(id => !own.Contains(id)), replacement);
        return MacroActionTree.Splice(macro.Actions, replacement.Id, _ => [MacroActionTree.SyncRaw(replacement)]) is { } actions
            ? macro with { Actions = actions }
            : throw MacroActionTree.Unknown(replacement.Id);
    }

    /// <summary>
    /// Copies an action after itself. Ensures: the copy and every action in its If branches get new GUID string ids; references to other macros are kept.
    /// </summary>
    public static MacroDefinition DuplicateAction(MacroDefinition macro, string actionId)
    {
        ArgumentNullException.ThrowIfNull(macro);
        return MacroActionTree.Splice(macro.Actions, actionId, found => [found, MacroActionTree.WithFreshIds(found)]) is { } actions
            ? macro with { Actions = actions }
            : throw MacroActionTree.Unknown(actionId);
    }

    /// <summary>Sets <see cref="MacroAction.Enabled"/> of one action. For an <see cref="UnsupportedMacroAction"/> the raw JSON gets the same <c>enabled</c> value (I164).</summary>
    public static MacroDefinition SetEnabled(MacroDefinition macro, string actionId, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(macro);
        return MacroActionTree.Splice(macro.Actions, actionId, found => [MacroActionTree.SyncRaw(found with { Enabled = enabled })]) is { } actions
            ? macro with { Actions = actions }
            : throw MacroActionTree.Unknown(actionId);
    }
}

/// <summary>The recursive list helpers behind <see cref="MacroDraftEdits"/>. Pure; every rewrite builds new lists and records.</summary>
internal static class MacroActionTree
{
    /// <summary>Throws when an id of <paramref name="action"/>'s tree is in <paramref name="taken"/> or used twice in the tree.</summary>
    public static void EnsureUnique(IEnumerable<string> taken, MacroAction action)
    {
        HashSet<string> others = taken.ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<string> added = IdList([action]);
        if (added.Any(others.Contains) || added.Distinct(StringComparer.OrdinalIgnoreCase).Count() != added.Count)
            throw new ArgumentException($"The action id '{action.Id}' is already in the macro.", nameof(action));
    }

    public static ArgumentException Unknown(string? id) => new($"No action has the id '{id}'.", nameof(id));

    /// <summary>Every action id of the lists, depth first, If branches included.</summary>
    public static List<string> IdList(IEnumerable<MacroAction> actions) =>
        [.. actions.SelectMany(action => action is IfAction branch
            ? new[] { action.Id }.Concat(IdList(branch.Then)).Concat(IdList(branch.Else ?? []))
            : [action.Id])];

    /// <summary>The action with the id at any depth, or null.</summary>
    public static MacroAction? Find(IEnumerable<MacroAction> actions, string? id)
    {
        foreach (MacroAction action in actions)
        {
            if (string.Equals(action.Id, id, StringComparison.OrdinalIgnoreCase))
                return action;

            if (action is IfAction branch && (Find(branch.Then, id) ?? Find(branch.Else ?? [], id)) is { } inner)
                return inner;
        }

        return null;
    }

    /// <summary>Replaces the action with the id by the actions <paramref name="replace"/> returns. Returns null when no action has the id.</summary>
    public static List<MacroAction>? Splice(IReadOnlyList<MacroAction> list, string? id, Func<MacroAction, IEnumerable<MacroAction>> replace)
    {
        for (int i = 0; i < list.Count; i++)
        {
            MacroAction action = list[i];
            IEnumerable<MacroAction>? middle = string.Equals(action.Id, id, StringComparison.OrdinalIgnoreCase)
                ? replace(action)
                : SpliceBranches(action, id, replace) is { } changed ? [changed] : null;
            if (middle is not null)
                return [.. list.Take(i), .. middle, .. list.Skip(i + 1)];
        }

        return null;
    }

    /// <summary>Applies <paramref name="edit"/> to the list of <paramref name="slot"/>.</summary>
    /// <exception cref="ArgumentException">The If action of the slot does not exist or is not an If action.</exception>
    public static MacroDefinition EditList(MacroDefinition macro, MacroActionSlot slot, Func<List<MacroAction>, List<MacroAction>> edit)
    {
        if (slot.IfActionId is null)
            return macro with { Actions = edit([.. macro.Actions]) };

        return Splice(macro.Actions, slot.IfActionId, found => [EditBranch(found, slot.Branch, edit)]) is { } actions
            ? macro with { Actions = actions }
            : throw Unknown(slot.IfActionId);
    }

    /// <summary>Inserts into a copy of the list.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside 0 to the count.</exception>
    public static List<MacroAction> InsertAt(List<MacroAction> list, int index, MacroAction action)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, list.Count);
        list.Insert(index, action);
        return list;
    }

    /// <summary>
    /// A copy of the action (and its branches) with new GUID string ids. An <see cref="UnsupportedMacroAction"/> gets a new top-level <c>id</c> in its raw JSON;
    /// ids nested inside that raw JSON are not known to the editor and are copied as they are (I164).
    /// </summary>
    public static MacroAction WithFreshIds(MacroAction action)
    {
        MacroAction copy = action with { Id = Guid.NewGuid().ToString("N") };
        return copy switch
        {
            IfAction branch => branch with { Then = [.. branch.Then.Select(WithFreshIds)], Else = branch.Else?.Select(WithFreshIds).ToList() },
            UnsupportedMacroAction => SyncRaw(copy),
            _ => copy,
        };
    }

    private static MacroAction? SpliceBranches(MacroAction action, string? id, Func<MacroAction, IEnumerable<MacroAction>> replace)
    {
        if (action is not IfAction branch)
            return null;

        if (Splice(branch.Then, id, replace) is { } then)
            return branch with { Then = then };

        return branch.Else is not null && Splice(branch.Else, id, replace) is { } other ? branch with { Else = other } : null;
    }

    private static IfAction EditBranch(MacroAction found, MacroIfBranch branch, Func<List<MacroAction>, List<MacroAction>> edit)
    {
        if (found is not IfAction ifAction)
            throw new ArgumentException($"The action '{found.Id}' is not an If action.", nameof(found));

        return branch == MacroIfBranch.Then
            ? ifAction with { Then = edit([.. ifAction.Then]) }
            : ifAction with { Else = edit([.. ifAction.Else ?? []]) };
    }

    /// <summary>
    /// An unsupported action writes its raw JSON back as it is, so its id, enabled flag, and note must be in that JSON too (I164).
    /// Returns the action unchanged when it is not unsupported or its raw JSON is not an object.
    /// </summary>
    public static MacroAction SyncRaw(MacroAction action)
    {
        if (action is not UnsupportedMacroAction unsupported)
            return action;

        try
        {
            if (JsonNode.Parse(unsupported.RawJson) is not JsonObject node)
                return action;

            node["id"] = unsupported.Id;
            SetOrRemove(node, "enabled", unsupported.Enabled ? null : JsonValue.Create(false));
            SetOrRemove(node, "note", unsupported.Note is null ? null : JsonValue.Create(unsupported.Note));
            return unsupported with { RawJson = node.ToJsonString() };
        }
        catch (JsonException)
        {
            return action;
        }
    }

    private static void SetOrRemove(JsonObject node, string name, JsonNode? value)
    {
        if (value is null)
            node.Remove(name);
        else
            node[name] = value;
    }}

/// <summary>Whether the stored macro changed under an open editor.</summary>
public enum MacroEditorConflict
{
    /// <summary>No change, or the editor took the stored version (the draft had no edits).</summary>
    None,

    /// <summary>The stored macro changed (another editor, a file edit, an import) while the draft has edits. A save overwrites it.</summary>
    ChangedOnDisk,

    /// <summary>The stored macro was deleted while the draft is open. A save creates it again.</summary>
    DeletedOnDisk,
}

/// <summary>
/// One open macro editor: the stored macro, the draft, and its validation (C808). Holds no UI type. Created by <see cref="IMacroEditorService"/>.
/// Ensures: the draft never reaches the library or the engine before <see cref="SaveAsync"/>; a run from the editor (Run button) runs the STORED macro (I172).
/// </summary>
public interface IMacroEditorSession : IDisposable
{
    /// <summary>The stored macro when the session opened or last saved; null for a new macro that was never saved.</summary>
    MacroDefinition? Stored { get; }

    /// <summary>The draft the editor shows.</summary>
    MacroDefinition Draft { get; }

    /// <summary>True when <see cref="Draft"/> differs from <see cref="Stored"/> (record value equality of the definition, actions included), or the macro is new.</summary>
    bool IsDirty { get; }

    /// <summary>
    /// <see cref="IMacroValidator.Validate"/> of the draft against <c>IMacroLibraryService.Current</c> with the draft in place of the stored macro.
    /// Ensures: recomputed after each <see cref="Update"/> and each library change. Errors disable Save in the host; warnings show per action.
    /// </summary>
    MacroValidationResult Validation { get; }

    /// <summary>The conflict state. See <see cref="MacroEditorConflict"/>.</summary>
    MacroEditorConflict Conflict { get; }

    /// <summary>
    /// Action ids of <see cref="Draft"/>'s macro that active runs are on now (<see cref="MacroRunHighlight.ActiveActionIds"/>), for the active-run highlight.
    /// Ensures: updated on <c>IMacroAutomationService.RunStatusChanged</c>.
    /// </summary>
    IReadOnlySet<string> ActiveActionIds { get; }

    /// <summary>
    /// Raised after <see cref="Draft"/>, <see cref="Validation"/>, <see cref="Conflict"/>, or <see cref="ActiveActionIds"/> changes. May be raised on any thread;
    /// the host view model marshals to the UI thread.
    /// </summary>
    event EventHandler? Changed;

    /// <summary>
    /// Applies an edit to the draft (<see cref="MacroDraftEdits"/>, or a <c>with</c> expression for name, color, icon, collections, run on startup,
    /// retrigger, and event triggers). Requires: <paramref name="edit"/> keeps <see cref="MacroDefinition.Id"/> (else <see cref="ArgumentException"/> and no change).
    /// Ensures: changes nothing in the library.
    /// </summary>
    void Update(Func<MacroDefinition, MacroDefinition> edit);

    /// <summary>
    /// Saves the draft with <c>IMacroLibraryService.SaveMacroAsync</c>. Ensures: on success <see cref="Stored"/> = the saved macro, <see cref="IsDirty"/> false,
    /// <see cref="Conflict"/> None; on a refusal (Invalid, InvalidId, SaveFailed) the draft stays and the result says why. A save with
    /// <see cref="MacroEditorConflict.ChangedOnDisk"/> overwrites the stored macro (last writer wins; the host asks first).
    /// </summary>
    Task<MacroLibraryResult> SaveAsync(CancellationToken cancellationToken = default);

    /// <summary>Sets the draft back to <see cref="Stored"/> (a new macro: back to the new-macro default). Ensures: <see cref="Conflict"/> None.</summary>
    void Revert();
}

/// <summary>
/// Opens macro editors and passes library-level editor commands through (C808).
/// </summary>
public interface IMacroEditorService
{
    /// <summary>
    /// Opens an editor on a stored macro. Ensures: FIRST awaits <see cref="IMacroReferenceRefresh.RefreshMediaAsync"/> (a failure is ignored and the
    /// session still opens; C817), then reads <c>IMacroLibraryService.Current</c>. Returns null for an unknown id and for an unreadable macro (the host shows its reason).
    /// </summary>
    Task<IMacroEditorSession?> OpenAsync(string macroId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens an editor on a new, unsaved macro. Ensures: refreshes media first, as <see cref="OpenAsync"/>; the draft has a new GUID string id, the
    /// name "New Macro", the generated color (<see cref="MacroAutoStyle.ColorFor"/>), an automatic icon (null), no actions, Retrigger Restart,
    /// RunOnStartup false, and <paramref name="collectionId"/> as its only collection when not null.
    /// </summary>
    Task<IMacroEditorSession> CreateAsync(string? collectionId = null, CancellationToken cancellationToken = default);
}

/// <summary>Opens <see cref="IMacroEditorSession"/>s over the library, the validator, the reference refresh, and the run engine (C808).</summary>
/// <param name="library">Read and save path; the only writer (I167).</param>
/// <param name="validator">Draft validation.</param>
/// <param name="references">Media id refresh on open (C817).</param>
/// <param name="macros">Active runs for the highlight.</param>
public sealed class MacroEditorService(
    IMacroLibraryService library,
    IMacroValidator validator,
    IMacroReferenceRefresh references,
    IMacroAutomationService macros) : IMacroEditorService
{
    private readonly IMacroLibraryService _library = library ?? throw new ArgumentNullException(nameof(library));
    private readonly IMacroValidator _validator = validator ?? throw new ArgumentNullException(nameof(validator));
    private readonly IMacroReferenceRefresh _references = references ?? throw new ArgumentNullException(nameof(references));
    private readonly IMacroAutomationService _macros = macros ?? throw new ArgumentNullException(nameof(macros));

    /// <inheritdoc />
    public async Task<IMacroEditorSession?> OpenAsync(string macroId, CancellationToken cancellationToken = default)
    {
        await RefreshMediaAsync(cancellationToken).ConfigureAwait(false);
        MacroDefinition? stored = MacroValidationWalk.Find(_library.Current, macroId);
        return stored is null ? null : new MacroEditorSession(_library, _validator, _macros, stored, stored);
    }

    /// <inheritdoc />
    public async Task<IMacroEditorSession> CreateAsync(string? collectionId = null, CancellationToken cancellationToken = default)
    {
        await RefreshMediaAsync(cancellationToken).ConfigureAwait(false);
        string id = Guid.NewGuid().ToString("N");
        // The color generator sets the color once, here; the icon stays automatic (null) and follows the actions.
        var draft = new MacroDefinition
        {
            Id = id,
            Name = "New Macro",
            Color = MacroAutoStyle.ColorFor(_library.Current, id),
            CollectionIds = collectionId is null ? [] : [collectionId],
        };
        return new MacroEditorSession(_library, _validator, _macros, null, draft);
    }

    private async Task RefreshMediaAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _references.RefreshMediaAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A stale media snapshot only changes validator warnings (C817); the editor still opens.
        }
    }
}

/// <summary>One open editor: stored macro, draft, validation, conflict, and run highlight. Holds no UI type.</summary>
internal sealed class MacroEditorSession : IMacroEditorSession
{
    private readonly object _gate = new();
    private readonly IMacroLibraryService _library;
    private readonly IMacroValidator _validator;
    private readonly IMacroAutomationService _macros;
    private readonly MacroDefinition _initialDraft;
    private readonly string _id;
    private MacroDefinition? _stored;
    private MacroDefinition _draft;
    private MacroValidationResult _validation;
    private MacroEditorConflict _conflict;
    private IReadOnlySet<string> _active;
    private bool _disposed;
    private int _saving;

    public MacroEditorSession(IMacroLibraryService library, IMacroValidator validator, IMacroAutomationService macros, MacroDefinition? stored, MacroDefinition draft)
    {
        _library = library;
        _validator = validator;
        _macros = macros;
        _stored = stored;
        _draft = draft;
        _initialDraft = draft;
        _id = draft.Id;
        _validation = Validate(draft, library.Current);
        _active = MacroRunHighlight.ActiveActionIds(macros.ActiveRuns, _id);
        library.Changed += OnLibraryChanged;
        macros.RunStatusChanged += OnRunStatusChanged;
    }

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public MacroDefinition? Stored { get { lock (_gate) return _stored; } }

    /// <inheritdoc />
    public MacroDefinition Draft { get { lock (_gate) return _draft; } }

    /// <inheritdoc />
    public bool IsDirty { get { lock (_gate) return IsDirtyLocked(); } }

    /// <inheritdoc />
    public MacroValidationResult Validation { get { lock (_gate) return _validation; } }

    /// <inheritdoc />
    public MacroEditorConflict Conflict { get { lock (_gate) return _conflict; } }

    /// <inheritdoc />
    public IReadOnlySet<string> ActiveActionIds { get { lock (_gate) return _active; } }

    /// <inheritdoc />
    public void Update(Func<MacroDefinition, MacroDefinition> edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        while (true)
        {
            MacroDefinition basis = Draft;
            MacroDefinition next = edit(basis) ?? throw new ArgumentException("The edit returned no macro.", nameof(edit));
            if (!string.Equals(next.Id, _id, StringComparison.Ordinal))
                throw new ArgumentException("An edit cannot change the macro id.", nameof(edit));

            MacroValidationResult validation = Validate(next, _library.Current);
            lock (_gate)
            {
                ThrowIfDisposed();
                if (!ReferenceEquals(_draft, basis))
                    continue;

                _draft = next;
                _validation = validation;
                break;
            }
        }

        Raise();
    }
    /// <inheritdoc />
    public async Task<MacroLibraryResult> SaveAsync(CancellationToken cancellationToken = default)
    {
        MacroDefinition snapshot;
        lock (_gate)
        {
            ThrowIfDisposed();
            snapshot = _draft;
            _saving++;
        }

        MacroLibraryResult result;
        try
        {
            result = await _library.SaveMacroAsync(snapshot, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            FinishSave(snapshot, null);
            throw;
        }

        FinishSave(snapshot, result);
        Raise();
        return result;
    }
    /// <inheritdoc />
    public void Revert()
    {
        lock (_gate)
        {
            _draft = _stored ?? _initialDraft;
            _conflict = MacroEditorConflict.None;
            _validation = Validate(_draft, _library.Current);
        }

        Raise();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
        }

        _library.Changed -= OnLibraryChanged;
        _macros.RunStatusChanged -= OnRunStatusChanged;
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    // The library raises Changed for our own write before SaveMacroAsync returns: that event is not a conflict (I172). Commit settles the state.
    private void FinishSave(MacroDefinition snapshot, MacroLibraryResult? result)
    {
        lock (_gate)
        {
            _saving--;
            if (result is { Succeeded: true })
                Commit(snapshot, result.Catalog);
            else if (_stored is not null)
                ResolveStored(MacroValidationWalk.Find(_library.Current, _id));
        }
    }

    private bool IsDirtyLocked() => _stored is null || !MacroDefinitionEquality.Same(_draft, _stored);

    private MacroValidationResult Validate(MacroDefinition draft, MacroCatalog catalog)
    {
        var macros = new Dictionary<string, MacroDefinition>(catalog.Macros, StringComparer.OrdinalIgnoreCase) { [draft.Id] = draft };
        return _validator.Validate(draft.Id, catalog with { Macros = macros });
    }

    // The library saved a (possibly normalized) macro: it is now the stored one, and the draft follows it unless the user kept typing.
    private void Commit(MacroDefinition snapshot, MacroCatalog catalog)
    {
        MacroDefinition saved = MacroValidationWalk.Find(catalog, snapshot.Id) ?? snapshot;
        _stored = saved;
        if (ReferenceEquals(_draft, snapshot))
            _draft = saved;

        _conflict = MacroEditorConflict.None;
        _validation = Validate(_draft, catalog);
    }

    private void OnLibraryChanged(object? sender, MacroCatalog catalog)
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            if (_stored is not null && _saving == 0)
                ResolveStored(MacroValidationWalk.Find(catalog, _id));

            _validation = Validate(_draft, catalog);
        }

        Raise();
    }

    private void ResolveStored(MacroDefinition? now)
    {
        if (now is null)
            _conflict = MacroEditorConflict.DeletedOnDisk;
        else if (MacroDefinitionEquality.Same(now, _stored!))
            _conflict = MacroEditorConflict.None;
        else if (MacroDefinitionEquality.Same(now, _draft) || !IsDirtyLocked())
            TakeStored(now);
        else
            _conflict = MacroEditorConflict.ChangedOnDisk;
    }

    private void TakeStored(MacroDefinition now)
    {
        bool follow = !IsDirtyLocked();
        _stored = now;
        if (follow)
            _draft = now;

        _conflict = MacroEditorConflict.None;
    }

    private void OnRunStatusChanged(object? sender, MacroRunStatusChangedEventArgs e)
    {
        IReadOnlySet<string> next = MacroRunHighlight.ActiveActionIds(_macros.ActiveRuns, _id);
        lock (_gate)
        {
            if (_disposed || _active.SetEquals(next))
                return;

            _active = next;
        }

        Raise();
    }

    private void Raise() => Changed?.Invoke(this, EventArgs.Empty);
}

/// <summary>Content equality of two macros by their stored JSON: <see cref="MacroDefinition"/> holds lists, which record equality compares by reference.</summary>
internal static class MacroDefinitionEquality
{
    public static bool Same(MacroDefinition left, MacroDefinition right)
    {
        if (ReferenceEquals(left, right))
            return true;

        try
        {
            return string.Equals(Json(left), Json(right), StringComparison.Ordinal);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string Json(MacroDefinition macro)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
            MacroDefinitionJson.Write(writer, macro);

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}

/// <summary>Maps active runs to the actions to highlight.</summary>
public static class MacroRunHighlight
{
    /// <summary>
    /// Ensures: the <see cref="MacroRunStatus.CurrentActionId"/> of every status whose <see cref="MacroRunStatus.CurrentMacroId"/> equals
    /// <paramref name="macroId"/> (case-insensitive), so a macro nested through <see cref="RunMacroAction"/> highlights in its own editor too;
    /// a status between actions (null ids) adds nothing. Pure.
    /// </summary>
    public static IReadOnlySet<string> ActiveActionIds(IReadOnlyList<MacroRunStatus> active, string macroId)
    {
        ArgumentNullException.ThrowIfNull(active);
        return active
            .Where(status => status.CurrentActionId is not null && string.Equals(status.CurrentMacroId, macroId, StringComparison.OrdinalIgnoreCase))
            .Select(status => status.CurrentActionId!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
