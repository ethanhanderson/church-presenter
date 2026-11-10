using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Editor.Inspector.Sections;

public sealed partial class TypographySectionView : UserControl
{
    private static readonly double[] FontSizes = [8, 10, 12, 14, 18, 24, 36, 48, 60, 72, 96, 120, 144, 180, 240, 288];

    public TypographySectionView()
    {
        InitializeComponent();
    }

    private void FontSizeMenu_Opening(object sender, object e)
    {
        if (sender is not MenuFlyout menu || menu.Items.Count > 0)
            return;

        foreach (double size in FontSizes)
        {
            var item = new MenuFlyoutItem
            {
                Text = size.ToString("0"),
                Tag = size,
            };
            item.Click += FontSizeItem_Click;
            menu.Items.Add(item);
        }
    }

    private void TypeSettings_CloseRequested(object sender, EventArgs e) =>
        TypeSettingsFlyout.Hide();

    private void FontSizeItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: double size } || DataContext is not EditorWorkspaceViewModel workspace)
            return;

        if (!workspace.IsInteractiveGeometryPreview)
            workspace.BeginInteractiveGeometryPreview();

        workspace.SelectedTextFontSize = size;
        if (workspace.IsInteractiveGeometryPreview)
            workspace.EndInteractiveGeometryPreview();
    }
}
