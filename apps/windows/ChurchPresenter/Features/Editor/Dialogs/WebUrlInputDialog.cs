using ChurchPresenter.Views;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Editor.Dialogs;

public static class WebUrlInputDialog
{
    public static async Task<string?> ShowAsync(XamlRoot xamlRoot)
    {
        var urlBox = new TextBox
        {
            Header = "URL",
            PlaceholderText = "https://example.com",
            Text = "https://",
        };

        var dialog = new ContentDialog
        {
            Title = "Add web layer",
            PrimaryButtonText = "Add",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            Content = urlBox,
            XamlRoot = xamlRoot,
        };

        if (App.MainWindow?.Content is FrameworkElement owner)
            dialog.ConfigureForPage(owner);

        ContentDialogResult result = await dialog.ShowAsync();
        return result == ContentDialogResult.Primary ? urlBox.Text : null;
    }
}
