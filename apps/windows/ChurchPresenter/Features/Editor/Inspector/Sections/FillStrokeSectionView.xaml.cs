using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Windows.ApplicationModel.DataTransfer;

namespace ChurchPresenter.Features.Editor.Inspector.Sections;

public sealed partial class FillStrokeSectionView : UserControl
{
    public FillStrokeSectionView()
    {
        InitializeComponent();
    }

    private EditorWorkspaceViewModel? Workspace => DataContext as EditorWorkspaceViewModel;

    private void AddFillButton_Click(object sender, RoutedEventArgs e) =>
        Workspace?.AddFill();

    private void AddStrokeButton_Click(object sender, RoutedEventArgs e) =>
        Workspace?.AddStroke();

    private void FillList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is EditorInspectorFillRowViewModel row)
            Workspace?.SelectFillRow(row.Index);
    }

    private void StrokeList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is EditorInspectorStrokeRowViewModel row)
            Workspace?.SelectStrokeRow(row.Index);
    }

    private void FillList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        if (Workspace is not { } vm)
            return;

        if (args.DropResult == DataPackageOperation.None)
        {
            vm.RefreshInspectorPaintRows();
            return;
        }

        vm.ReorderFills(vm.FillRows.Select(row => row.Index).ToList());
    }

    private void StrokeList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        if (Workspace is not { } vm)
            return;

        if (args.DropResult == DataPackageOperation.None)
        {
            vm.RefreshInspectorPaintRows();
            return;
        }

        vm.ReorderStrokes(vm.StrokeRows.Select(row => row.Index).ToList());
    }
}
