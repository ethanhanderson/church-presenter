namespace ChurchPresenter.Features.Editor.Shells;

/// <summary>
/// A page that hosts the shared Editor core for one shell. Navigation keys on page type, so each shell has its own thin page type
/// (<c>EditorWorkspacePage</c> for Presentation, <c>ThemeEditorPage</c> for Theme).
/// </summary>
public interface IEditorShellPage
{
    /// <summary>The shell this page hosts.</summary>
    IEditorShellPlugin Plugin { get; }

    /// <summary>The shared Editor view model of this page. Closing the window flushes it with <c>FlushPendingSaveAsync</c> (no prompt).</summary>
    ViewModels.EditorWorkspaceViewModel ViewModel { get; }

    /// <summary>The shared host control on the page.</summary>
    EditorShellHost ShellHost { get; }

    /// <summary>
    /// Leave guard for the shell navigation coordinator (AUTH-005): flush through the plugin commit; if still dirty, show the plugin leave prompt.
    /// Ensures: returns false only when the user cancels or the commit fails; true otherwise.
    /// </summary>
    Task<bool> CanLeaveAsync();
}
