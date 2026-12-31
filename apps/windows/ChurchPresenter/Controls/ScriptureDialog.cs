using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>
/// The planning form of the scripture lookup: a dialog that adds a passage to the end of the service.
/// Live use goes through the title bar search instead, because a dialog would block the show.
/// </summary>
public static class ScriptureDialog
{
    public static async Task<ServiceItem?> AddAsync(XamlRoot root, string service, ServiceSection? under = null, int? index = null)
    {
        var lookup = new ScriptureLookup { Width = 460, Height = 440 };
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = "Add scripture",
            Content = lookup,
            PrimaryButtonText = $"Add to {service}",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            // A dialog sits in the popup layer, so it does not inherit the theme that Settings puts on the window content.
            RequestedTheme = (root.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default,
        };
        lookup.SelectionChanged += () => dialog.IsPrimaryButtonEnabled = lookup.HasSelection;
        if (await dialog.AskAsync() != ContentDialogResult.Primary) return null;
        return LiveState.Current.AddScripture(lookup.Reference, lookup.TranslationName, lookup.SelectedVerses, lookup.Options, under, index);
    }
}
