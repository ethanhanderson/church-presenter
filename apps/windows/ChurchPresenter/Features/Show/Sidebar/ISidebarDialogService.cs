using Microsoft.UI.Xaml;

namespace ChurchPresenter.Features.Show.Sidebar;

/// <summary>Answer of the "remove from playlist" confirm (LIB-019).</summary>
public enum SidebarRemoveChoice
{
    Cancel,
    ThisOccurrence,
    AllOccurrences,
}

/// <summary>
/// Dialogs and pickers the sidebar needs. Host-only: it touches XAML, so it never moves to Application.
/// View models call it for user input, then pass the result to <c>ISidebarCatalogCommands</c>.
/// Every method returns null, false, or an empty list when the operator cancels. Only one dialog shows at a time;
/// a second request while one is open returns the cancel value at once.
/// </summary>
public interface ISidebarDialogService
{
    /// <summary>Sets the root used to show dialogs. The page sets it when it loads.</summary>
    XamlRoot? XamlRoot { get; set; }

    /// <summary>Asks for a name, for example for a new template. The initial text is selected.</summary>
    Task<string?> PromptNameAsync(string title, string? initialName, string primaryText, CancellationToken cancellationToken);

    /// <summary>Asks the operator to confirm an action. <paramref name="message"/> states what changes.</summary>
    Task<bool> ConfirmAsync(string title, string message, string confirmText, CancellationToken cancellationToken);

    /// <summary>Confirm with one check box. Returns whether the operator confirmed and the box state.</summary>
    Task<(bool Confirmed, bool Checked)> ConfirmWithOptionAsync(
        string title,
        string message,
        string optionText,
        bool optionDefault,
        string confirmText,
        CancellationToken cancellationToken);

    /// <summary>Asks how to remove a presentation row when the playlist holds more than one copy (LIB-019).</summary>
    Task<SidebarRemoveChoice> ConfirmRemoveOccurrenceAsync(string label, int instanceCount, CancellationToken cancellationToken);

    /// <summary>Opens a color picker. Returns <c>#RRGGBB</c> (LIB-065).</summary>
    Task<string?> PickColorAsync(string? initialHex, CancellationToken cancellationToken);

    /// <summary>Asks for a stream URL. The command still validates the scheme (LIB-009b).</summary>
    Task<string?> PromptUrlAsync(string title, string? initialUrl, CancellationToken cancellationToken);

    /// <summary>Shows an open picker for the extensions (for example <c>.cpres</c>).</summary>
    Task<IReadOnlyList<string>> PickFilesAsync(IReadOnlyList<string> extensions, bool multiple, CancellationToken cancellationToken);

    /// <summary>
    /// Shows the Media Bin cues with a "Browse files..." button (LIB-063). Returns the chosen cue ids, or file paths when the
    /// operator browses. Returns an empty list when the operator cancels.
    /// </summary>
    Task<IReadOnlyList<string>> PickMediaAsync(IReadOnlyList<SidebarTarget> binItems, IReadOnlyList<string> fileExtensions, CancellationToken cancellationToken);
    /// <summary>Shows a save picker. Returns the chosen path.</summary>
    Task<string?> PickSaveFileAsync(string suggestedName, string extension, string description, CancellationToken cancellationToken);

    /// <summary>Shows a folder picker.</summary>
    Task<string?> PickFolderAsync(CancellationToken cancellationToken);

    /// <summary>Shows a prepared dialog through the one-dialog gate. Returns None when another dialog is open.</summary>
    Task<Microsoft.UI.Xaml.Controls.ContentDialogResult> ShowDialogAsync(Microsoft.UI.Xaml.Controls.ContentDialog dialog);

    /// <summary>Lets the operator pick one entry from a list, for example a template or a library. Returns its id.</summary>
    Task<string?> PickFromListAsync(string title, string primaryText, IReadOnlyList<SidebarTarget> choices, CancellationToken cancellationToken);
}
