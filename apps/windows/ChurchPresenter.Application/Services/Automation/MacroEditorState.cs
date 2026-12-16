using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.Services.Automation;

// The macro editor's state rules, testable without WinUI (C808). The host view models in ViewModels/Show/Macros/ only adapt these
// to bindable properties: the unsaved prompt, the pending switch or close, the save outcome, the status texts, and the property edits.

/// <summary>What waits for the operator's unsaved-changes decision.</summary>
public enum MacroPendingKind
{
    /// <summary>Nothing waits.</summary>
    None,

    /// <summary>Open another macro.</summary>
    Switch,

    /// <summary>Open a new macro.</summary>
    Create,

    /// <summary>Close the editor.</summary>
    Close,
}

/// <summary>The action that waits for the unsaved prompt.</summary>
/// <param name="Kind">The action.</param>
/// <param name="MacroId">The macro to open, for <see cref="MacroPendingKind.Switch"/> only.</param>
public sealed record MacroPendingAction(MacroPendingKind Kind, string? MacroId = null)
{
    /// <summary>Nothing waits.</summary>
    public static MacroPendingAction None { get; } = new(MacroPendingKind.None);
}

/// <summary>How a save attempt ended.</summary>
public enum MacroSaveOutcome
{
    /// <summary>The draft is stored.</summary>
    Saved,

    /// <summary>Validation has an error; nothing was written.</summary>
    Invalid,

    /// <summary>The stored macro changed or was deleted; the operator must choose Reload or Overwrite.</summary>
    Conflict,

    /// <summary>The library refused the save.</summary>
    Failed,
}

/// <summary>
/// The unsaved-changes prompt of the macro editor: one pending action at most (switch, create, or close).
/// Ensures: a request with no unsaved changes goes on at once and leaves no pending action; with unsaved changes the prompt opens and
/// the action waits. Every exit that does not go on (Stay, a failed or invalid save, Reload, a replaced editor) clears the action.
/// A save that hits a conflict keeps the action until the operator overwrites (then it goes on) or reloads (then it is cleared).
/// </summary>
public sealed class MacroEditorPrompts
{
    /// <summary>True while the operator must decide about unsaved changes.</summary>
    public bool HasUnsavedPrompt { get; private set; }

    /// <summary>The waiting action.</summary>
    public MacroPendingAction Pending { get; private set; } = MacroPendingAction.None;

    /// <summary>Returns true when the switch may go on now.</summary>
    public bool RequestSwitch(string macroId, bool dirty) => Request(new MacroPendingAction(MacroPendingKind.Switch, macroId), dirty);

    /// <summary>Returns true when the new macro may open now.</summary>
    public bool RequestCreate(bool dirty) => Request(new MacroPendingAction(MacroPendingKind.Create), dirty);

    /// <summary>Returns true when the editor may close now.</summary>
    public bool RequestClose(bool dirty) => Request(new MacroPendingAction(MacroPendingKind.Close), dirty);

    /// <summary>Closes the prompt and returns the waiting action, which is cleared (Discard).</summary>
    public MacroPendingAction Take()
    {
        MacroPendingAction pending = Pending;
        Cancel();
        return pending;
    }

    /// <summary>Closes the prompt and clears the waiting action (Stay, Reload, or a replaced editor).</summary>
    public void Cancel()
    {
        Pending = MacroPendingAction.None;
        HasUnsavedPrompt = false;
    }

    /// <summary>
    /// Applies a save outcome. Returns the action to do now: the waiting action after <see cref="MacroSaveOutcome.Saved"/>, else none.
    /// A conflict closes the prompt and keeps the action; an invalid or failed save clears it.
    /// </summary>
    public MacroPendingAction AfterSave(MacroSaveOutcome outcome)
    {
        switch (outcome)
        {
            case MacroSaveOutcome.Saved:
                return Take();
            case MacroSaveOutcome.Conflict:
                HasUnsavedPrompt = false;
                return MacroPendingAction.None;
            default:
                Cancel();
                return MacroPendingAction.None;
        }
    }

    private bool Request(MacroPendingAction action, bool dirty)
    {
        if (!dirty)
        {
            Cancel();
            return true;
        }

        Pending = action;
        HasUnsavedPrompt = true;
        return false;
    }
}

/// <summary>The macro editor's status rules and texts. Pure.</summary>
public static class MacroEditorStatus
{
    /// <summary>
    /// Ensures: a stored macro is dirty when the session says so; a new macro (never saved) is dirty only when its draft differs from
    /// the draft it opened with, so an untouched new macro closes without a prompt.
    /// </summary>
    public static bool IsDirty(MacroDefinition? stored, MacroDefinition draft, MacroDefinition initialDraft, bool sessionDirty) =>
        stored is null ? !Equals(draft, initialDraft) : sessionDirty;

    /// <summary>Ensures: Save is allowed when validation has no error and the draft has changes, or the macro was never saved.</summary>
    public static bool CanSave(bool isNew, bool dirty, MacroValidationResult validation)
    {
        ArgumentNullException.ThrowIfNull(validation);
        return validation.IsValid && (dirty || isNew);
    }

    /// <summary>The validation error that blocks Save, or null.</summary>
    public static string? ValidationError(MacroValidationResult validation)
    {
        ArgumentNullException.ThrowIfNull(validation);
        return validation.IsValid ? null : validation.Message ?? validation.Error.ToString();
    }

    /// <summary>
    /// Ensures: the "Cannot save" bar is open exactly when there is error text to show. The host binds the bar's IsOpen to this bool, not to a
    /// function of the nullable text: x:Bind does not call a function when its argument path is null, so the bar would stay open.
    /// </summary>
    public static bool ShowsValidationBar(string? validationError) => !string.IsNullOrWhiteSpace(validationError);

    /// <summary>The conflict bar text. It names the two actions the bar offers: Reload and Overwrite.</summary>
    public static string? ConflictText(MacroEditorConflict conflict) => conflict switch
    {
        MacroEditorConflict.ChangedOnDisk => "This macro changed outside this editor. Reload takes the stored version; Overwrite saves your changes over it.",
        MacroEditorConflict.DeletedOnDisk => "This macro was deleted outside this editor. Reload closes it; Overwrite saves your version again.",
        _ => null,
    };

    /// <summary>The save outcome of a library result.</summary>
    public static MacroSaveOutcome OutcomeOf(MacroLibraryResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Succeeded ? MacroSaveOutcome.Saved : MacroSaveOutcome.Failed;
    }

    /// <summary>The save message of a library result.</summary>
    public static string SaveMessage(MacroLibraryResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Succeeded ? "Saved." : $"Not saved: {Detail(result)}";
    }

    /// <summary>The status text of a library edit: null on success, else "Could not {verb}: ...".</summary>
    public static string? Failure(MacroLibraryResult result, string verb)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Succeeded ? null : $"Could not {verb}: {Detail(result)}";
    }

    /// <summary>The delete prompt text. It names the stored macro (not the draft); a never-saved macro is only discarded.</summary>
    public static string DeletePrompt(MacroDefinition? stored) =>
        stored is null
            ? "Discard this new macro? It was never saved."
            : $"Delete \"{(string.IsNullOrWhiteSpace(stored.Name) ? "Macro" : stored.Name)}\"? This cannot be undone.";

    private static string Detail(MacroLibraryResult result) =>
        $"{result.Error}{(result.Validation?.Message is { } detail ? $" ({detail})" : string.Empty)}";
}

/// <summary>Macro-level property edits of the editor (name, color, collections). Pure.</summary>
public static class MacroPropertyEdits
{
    /// <summary>The color error text.</summary>
    public const string ColorError = "Use #RRGGBB (for example #3A7BD5), or leave it empty.";

    /// <summary>
    /// Ensures: a property edit keeps the draft's id, actions, and event triggers, whatever <paramref name="changed"/> holds.
    /// </summary>
    public static MacroDefinition KeepStructure(MacroDefinition draft, MacroDefinition changed)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(changed);
        return changed with { Id = draft.Id, Actions = draft.Actions, EventTriggers = draft.EventTriggers };
    }

    /// <summary>Ensures: adds or removes one collection id (case-insensitive, no duplicates); other ids keep their order.</summary>
    public static MacroDefinition WithCollection(MacroDefinition draft, string collectionId, bool member)
    {
        ArgumentNullException.ThrowIfNull(draft);
        IEnumerable<string> others = draft.CollectionIds.Where(id => !string.Equals(id, collectionId, StringComparison.OrdinalIgnoreCase));
        return draft with { CollectionIds = (member ? others.Append(collectionId) : others).ToArray() };
    }

    /// <summary>Parses color text. Empty is no color (null). Returns false for any text that is not <c>#RRGGBB</c>.</summary>
    public static bool TryParseColor(string? text, out string? color)
    {
        string value = text?.Trim() ?? string.Empty;
        color = value.Length == 0 ? null : value.ToUpperInvariant();
        return value.Length == 0 || (value.Length == 7 && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit));
    }

    /// <summary>
    /// Ensures: true when typed color text must stay in the box after a reload: it does not parse (the operator is still typing,
    /// the error shows), or it parses to the stored color. Replacing it would move the caret.
    /// </summary>
    public static bool KeepColorText(string typed, string? stored) =>
        !TryParseColor(typed, out string? color) || string.Equals(color, stored, StringComparison.OrdinalIgnoreCase);
}

/// <summary>What Revert does.</summary>
public enum MacroRevertStep
{
    /// <summary>Restore the draft from the session (<c>IMacroEditorSession.Revert</c>).</summary>
    RevertDraft,

    /// <summary>Open the stored macro again: during a conflict the session's own Revert would restore the older stored copy.</summary>
    Reload,
}

/// <summary>What to do with an editor that finished opening.</summary>
public enum MacroOpenDecision
{
    /// <summary>Show it.</summary>
    Apply,

    /// <summary>A later selection replaced this open: close it unseen.</summary>
    Discard,

    /// <summary>The open editor got edits while this one opened: close it and ask about the edits first.</summary>
    Prompt,
}

/// <summary>Why Save is blocked.</summary>
/// <param name="Outcome">The outcome to report without saving.</param>
/// <param name="Message">The text that says why.</param>
public sealed record MacroSaveBlock(MacroSaveOutcome Outcome, string Message);

/// <summary>
/// Orders editor opens: each selection takes a ticket; only the latest ticket may show its editor. Ensures: the latest selection wins.
/// </summary>
public sealed class MacroOpenGate
{
    private int _latest;

    /// <summary>Takes the ticket of a new open.</summary>
    public int Begin() => ++_latest;

    /// <summary>True when no later open began after <paramref name="ticket"/>.</summary>
    public bool IsLatest(int ticket) => ticket == _latest;
}

/// <summary>The decisions of the editor's delete, revert, discard, save, and open flows. Pure.</summary>
public static class MacroEditorDecisions
{
    /// <summary>Ensures: Reload during a conflict when the editor can reopen the macro; otherwise the session's Revert.</summary>
    public static MacroRevertStep Revert(MacroEditorConflict conflict, bool canReload) =>
        conflict != MacroEditorConflict.None && canReload ? MacroRevertStep.Reload : MacroRevertStep.RevertDraft;

    /// <summary>
    /// Ensures: after Discard and the waiting action, the draft is reverted (conflict-aware, <see cref="Revert"/>) only when the editor stayed
    /// open: a switch or a new macro that could not open. A replaced editor, or one that closes with the dialog, is disposed unsaved.
    /// </summary>
    public static bool RevertAfterDiscard(MacroPendingKind pending, bool editorReplaced) => pending != MacroPendingKind.Close && !editorReplaced;

    /// <summary>Ensures: only a stored macro is deleted from the library; a never-saved one is only closed.</summary>
    public static bool DeleteFromLibrary(bool isNew) => !isNew;

    /// <summary>Ensures: the editor closes after Delete only when the macro was never saved or the library deleted it.</summary>
    public static bool CloseAfterDelete(bool isNew, bool deleted) => isNew || deleted;

    /// <summary>
    /// Ensures: Save is blocked, in this order, by color text that is not a color, a validation error, and an open conflict. Null when
    /// nothing blocks it.
    /// </summary>
    public static MacroSaveBlock? SaveBlock(string? colorError, MacroValidationResult validation, MacroEditorConflict conflict)
    {
        ArgumentNullException.ThrowIfNull(validation);
        if (colorError is not null)
            return new MacroSaveBlock(MacroSaveOutcome.Invalid, $"Fix the color first: {colorError}");

        if (!validation.IsValid)
            return new MacroSaveBlock(MacroSaveOutcome.Invalid, $"Fix the error first: {MacroEditorStatus.ValidationError(validation)}");

        return conflict == MacroEditorConflict.None ? null : new MacroSaveBlock(MacroSaveOutcome.Conflict, "Choose Reload or Overwrite first.");
    }

    /// <summary>Ensures: Save is enabled when <see cref="MacroEditorStatus.CanSave"/> allows it and the color text is valid.</summary>
    public static bool CanSave(bool isNew, bool dirty, MacroValidationResult validation, string? colorError) =>
        colorError is null && MacroEditorStatus.CanSave(isNew, dirty, validation);

    /// <summary>Ensures: a stale open is discarded; edits made while it opened are never lost (the prompt asks first).</summary>
    public static MacroOpenDecision AfterOpen(bool isLatest, bool editedWhileOpening) =>
        !isLatest ? MacroOpenDecision.Discard : editedWhileOpening ? MacroOpenDecision.Prompt : MacroOpenDecision.Apply;
}
