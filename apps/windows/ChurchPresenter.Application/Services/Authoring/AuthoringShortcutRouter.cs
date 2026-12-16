namespace ChurchPresenter.Services.Authoring;

/// <summary>Where keyboard focus is when an authoring shortcut fires.</summary>
public enum AuthoringFocusScope
{
    /// <summary>Outside the Editor (Show, Library, any other page).</summary>
    Shell,

    EditorCanvas,
    EditorNavigator,
    EditorObjectList,

    /// <summary>A focused text or number field. Field keys win over canvas keys (REQ-EDT-023).</summary>
    EditorField,

    /// <summary>Canvas text edit is active (REQ-EDT-027).</summary>
    EditorTextEdit,

    Reflow,
}

/// <summary>The command an authoring shortcut maps to.</summary>
public enum AuthoringShortcutCommand
{
    None,
    OpenSlideEditor,
    OpenReflow,
    Undo,
    Redo,
    Save,
    SaveAs,
    DuplicateObjects,
    DuplicateSlide,
    DeleteObjects,
    DeleteSlide,
    FlipHorizontal,
    FlipVertical,
    ReflowSlideBreak,
}

/// <summary>A key chord with modifiers. <c>Key</c> is the virtual-key name, for example "E", "Z", "Enter".</summary>
public readonly record struct AuthoringKeyChord(string Key, bool Ctrl, bool Shift, bool Alt);

/// <summary>
/// Maps key chords to authoring commands (AUTH-066, AUTH-037, GUD-EDT-002b, REQ-SEL-062). The host wires accelerators
/// and calls this map; Application holds the table so it is testable without WinUI.
/// Gap: C420 (Ctrl+E, Ctrl+R, Ctrl+Z, Ctrl+Y, Shift+H, Shift+V are not wired; Ctrl+S/Ctrl+Shift+S/Ctrl+D/Del are wired in the
/// Editor page directly).
/// </summary>
public static class AuthoringShortcutRouter
{
    /// <summary>
    /// Ensures: Ctrl+E → <see cref="AuthoringShortcutCommand.OpenSlideEditor"/> in every scope except
    /// <see cref="AuthoringFocusScope.EditorTextEdit"/> and <see cref="AuthoringFocusScope.EditorField"/> (Ctrl+E is never Bold).
    /// Ensures: Ctrl+R → <see cref="AuthoringShortcutCommand.OpenReflow"/> under the same scope rule.
    /// Ensures: Ctrl+Z / Ctrl+Y → Undo / Redo in Editor and Reflow scopes; never in <see cref="AuthoringFocusScope.Shell"/>
    /// (undo never undoes live takes).
    /// Ensures: Ctrl+D and Delete → slide commands with Navigator focus, object commands with canvas or Object List focus.
    /// Ensures: Shift+H / Shift+V → flips only on the canvas; Alt+Shift+H stays distribute (documented conflict, REQ-SEL-062).
    /// Ensures: Ctrl+Enter in <see cref="AuthoringFocusScope.Reflow"/> → <see cref="AuthoringShortcutCommand.ReflowSlideBreak"/>.
    /// Ensures: any other chord → <see cref="AuthoringShortcutCommand.None"/>. Pure function.
    /// </summary>
    public static AuthoringShortcutCommand Resolve(AuthoringKeyChord chord, AuthoringFocusScope scope) =>
        throw new NotImplementedException("Skeleton stub: AuthoringShortcutRouter.Resolve.");
}
