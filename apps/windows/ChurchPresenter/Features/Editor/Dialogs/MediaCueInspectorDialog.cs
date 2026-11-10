using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Editor.Dialogs;

public static class MediaCueInspectorDialog
{
    public static async Task ShowAsync(PresentationSlide slide, XamlRoot xamlRoot)
    {
        var content = new MediaCueInspectorDialogContent();
        content.Initialize(slide);

        var dialog = new ContentDialog
        {
            Title = "Media Cue Inspector",
            PrimaryButtonText = "Apply",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot,
            Content = content,
        };

        ContentDialogResult result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
            content.ApplyChanges();
    }
}
