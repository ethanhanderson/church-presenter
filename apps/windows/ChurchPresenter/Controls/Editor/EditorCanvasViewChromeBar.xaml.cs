using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class EditorCanvasViewChromeBar : UserControl
{
    public EditorCanvasViewChromeBar()
    {
        InitializeComponent();
    }

    private void ZoomLevelFlyout_Opening(object sender, object e)
    {
        if (DataContext is not EditorWorkspaceViewModel viewModel || sender is not MenuFlyout flyout)
            return;

        foreach (var item in flyout.Items)
        {
            if (item is not MenuFlyoutItem menuItem)
                continue;

            menuItem.Icon = IsZoomFlyoutItemSelected(menuItem.Tag, viewModel)
                ? new SymbolIcon(Symbol.Accept)
                : null;
        }
    }

    private static bool IsZoomFlyoutItemSelected(object? tag, EditorWorkspaceViewModel viewModel)
    {
        if (tag is string tagText && string.Equals(tagText, "Fit", StringComparison.Ordinal))
            return viewModel.FollowFitZoom;

        if (tag is string presetText
            && double.TryParse(presetText, out double presetPercent)
            && !viewModel.FollowFitZoom)
        {
            return Math.Abs(viewModel.ZoomPercent - presetPercent) < 0.5;
        }

        return false;
    }
}
