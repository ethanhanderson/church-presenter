using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Editor.Inspector.Sections;

public sealed partial class PositionSectionView : UserControl
{
    public PositionSectionView()
    {
        InitializeComponent();
    }

    private void AlignmentMoreFlyout_Opening(object sender, object e)
    {
        if (DataContext is EditorWorkspaceViewModel viewModel)
            viewModel.NotifyAlignmentCommandsCanExecuteChanged();
    }
}
