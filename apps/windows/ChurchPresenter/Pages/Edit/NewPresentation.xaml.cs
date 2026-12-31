using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages.Edit;

/// <summary>Asks for the name, the theme and the slide size of a new presentation. Nothing is in the library until the user accepts.</summary>
public sealed partial class NewPresentation : UserControl
{
    readonly ThemePicker _themes;

    NewPresentation()
    {
        InitializeComponent();
        Themes.Content = _themes = ThemePicker.ForNew();
    }

    static bool _open;

    /// <summary>Returns an item that is in no list yet, or null when the user cancels.</summary>
    public static async Task<ServiceItem?> ShowAsync(XamlRoot root)
    {
        if (_open) return null; // WinUI allows one open dialog in a window.
        var content = new NewPresentation { Width = Math.Clamp(root.Size.Width - 160, 700, 884), Height = Math.Clamp(root.Size.Height - 240, 360, 520) };
        var dialog = new ContentDialog
        {
            XamlRoot = root, Title = "New presentation", Content = content, PrimaryButtonText = "Create", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary,
            RequestedTheme = App.Theme, Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
        };
        dialog.Resources["ContentDialogMaxWidth"] = 1000.0;
        dialog.Resources["ContentDialogMaxHeight"] = 860.0;
        dialog.Opened += (_, _) => content.NameBox.Focus(FocusState.Programmatic);
        _open = true;
        try { return await dialog.AskAsync() == ContentDialogResult.Primary ? content.Make() : null; }
        finally { _open = false; }
    }

    ServiceItem Make()
    {
        var (theme, slide) = _themes.Chosen;
        return DocumentChooser.NewItem(NameBox.Text, Size.Value, theme, slide);
    }
}
