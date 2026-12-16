using ChurchPresenter.ViewModels;
using ChurchPresenter.Views;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Show.ShowControls.Macros;

/// <summary>
/// Hosts <see cref="MacroEditorView"/> in a large <see cref="ContentDialog"/>, opened from the Show page's Macros panel (C808).
/// Ensures: closing never saves; with unsaved changes the close waits for the editor's own prompt (Save, Discard, or Keep editing);
/// the given library view model and its open session are disposed when the dialog closes.
/// </summary>
internal static class MacroEditorDialog
{
    /// <summary>Opens the editor over the XAML root of <paramref name="anchor"/>, on <paramref name="macroId"/> when set, and waits until it closes.</summary>
    public static async Task ShowAsync(FrameworkElement anchor, MacroLibraryViewModel library, string? macroId = null)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(library);
        using (library)
        {
            ContentDialog dialog = Create(anchor, library);
            await library.InitializeAsync();
            if (macroId is not null)
                await library.SelectAsync(macroId);

            await dialog.ShowAsync();
        }
    }

    private static ContentDialog Create(FrameworkElement anchor, MacroLibraryViewModel library)
    {
        // ConfigureForPage gives the dialog the window's theme. A dialog opens in the popup layer, outside the window root that holds the
        // operator's theme, so without it the dialog mixed light and dark brushes (white tab text and chevrons on a light dialog).
        var dialog = new ContentDialog
        {
            Title = "Macro Editor",
            Content = new MacroEditorView { Library = library },
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.None,
        }.ConfigureForPage(anchor);
        dialog.Resources["ContentDialogMaxWidth"] = 1400d;
        dialog.Resources["ContentDialogMaxHeight"] = 1000d;
        AutomationProperties.SetAutomationId(dialog, MacroEditorAutomationIds.Dialog);

        bool confirmed = false;
        library.CloseConfirmed += (_, _) =>
        {
            confirmed = true;
            dialog.Hide();
        };
        dialog.Closing += (_, args) => args.Cancel = !confirmed && !library.RequestClose();
        return dialog;
    }
}
