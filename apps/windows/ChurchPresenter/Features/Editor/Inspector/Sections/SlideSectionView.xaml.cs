using ChurchPresenter.Features.Common;
using ChurchPresenter.Services.Output;
using ChurchPresenter.ViewModels;
using ChurchPresenter.Controls.Editor;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Editor.Inspector.Sections;

public sealed partial class SlideSectionView : UserControl
{
    public SlideSectionView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => ApplySectionRowWidths();
        Loaded += (_, _) => ApplySectionRowWidths();
    }

    // The plugin labels say whether the group choice needs more than half of the row; the presentation editor keeps two equal columns.
    private void ApplySectionRowWidths()
    {
        bool wide = ViewModel?.Labels.WideSectionField == true;
        SectionRow.ColumnDefinitions[0].Width = new GridLength(wide ? 1.7 : 1, GridUnitType.Star);
    }

    public EditorWorkspaceViewModel? ViewModel => DataContext as EditorWorkspaceViewModel;

    private void ThemePreviewPicker_ThemeChosen(ThemePreviewPicker sender, ThemeTemplate theme) =>
        ViewModel?.SelectThemeForSlide(theme.Id);

    private void ThemePreviewPicker_ThemeSlideChosen(ThemePreviewPicker sender, ThemeTemplateSlide slide) =>
        ViewModel?.SelectThemeSlideForSlide(slide.Id);

    private async void ChooseThemeButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel == null)
            return;

        if (ViewModel.AvailableThemes.Count == 0)
        {
            var dialog = new ContentDialog
            {
                Title = "No themes yet",
                Content = "Create a theme in Theme Editor before adding one to this slide.",
                PrimaryButtonText = "Open Theme Editor",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Primary,
            }.ConfigureForPage(this);

            if (await dialog.ShowAsync() == ContentDialogResult.Primary
                && App.MainWindow is MainWindow window)
            {
                window.NavigateToThemeLibraryPage();
            }

            return;
        }

        ThemeInstancePicker.ShowPicker(sender as FrameworkElement);
    }

    private void AddSlideTransitionButton_Click(object sender, RoutedEventArgs e) =>
        ViewModel?.AddSelectedSlideTransition();

    private void SlideTransitionRow_RemoveRequested(object sender, EventArgs e) =>
        ViewModel?.RemoveSelectedSlideTransition();

    private void SlideTransitionRow_RowActivateRequested(object sender, EventArgs e) =>
        ViewModel?.SelectSlideTransitionRow();

    private void SlideTransitionRow_RowDismissRequested(object sender, EventArgs e) =>
        ViewModel?.ClearSlideTransitionRowSelection();

    private void PresentationSizeMenuFlyout_Opening(object sender, object e)
    {
        PresentationSizeMenuFlyout.Items.Clear();
        if (ViewModel?.Project == null)
            return;

        var current = PresentationModelUtilities.GetBaseSlideSize(
            ViewModel.Project.Manifest.AspectRatio,
            ViewModel.Project.Manifest.SlideSize);
        PresentationSizeChoices.FillResizeMenu(
            PresentationSizeMenuFlyout.Items,
            PresentationSizeChoices.FromConfiguredScreens(App.Services?.GetService<IOutputTopologyService>()),
            choice => ViewModel.ApplySlideSize(choice.Size),
            async () =>
            {
                var custom = await PresentationSizeChoices.PromptCustomAsync(
                    this,
                    PresentationSizeChoices.Create("Current", current.Width, current.Height));
                if (custom != null)
                    ViewModel.ApplySlideSize(custom.Size);
            });
        PresentationSizeChoices.MarkSelected(PresentationSizeMenuFlyout.Items, current);
    }

    private void AddSlideBackgroundButton_Click(object sender, RoutedEventArgs e) =>
        ViewModel?.AddSlideBackground();

    private void SlideBackgroundRow_RemoveRequested(object sender, EventArgs e) =>
        ViewModel?.RemoveSlideBackground();

    private void SlideBackgroundRow_RowActivateRequested(object sender, EventArgs e) =>
        ViewModel?.SelectSlideBackgroundRow();

    private void SlideBackgroundRow_RowDismissRequested(object sender, EventArgs e) =>
        ViewModel?.ClearSlideBackgroundRowSelection();
}
