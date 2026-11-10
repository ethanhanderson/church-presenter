using ChurchPresenter.Services.Editor;
using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Windows.ApplicationModel.DataTransfer;

namespace ChurchPresenter.Features.Editor.Inspector.Sections;

public sealed partial class ShadowFeatherSectionView : UserControl
{
    public ShadowFeatherSectionView()
    {
        InitializeComponent();
    }

    private EditorWorkspaceViewModel? Workspace => DataContext as EditorWorkspaceViewModel;

    private void AddEffectMenu_Opening(object sender, object e)
    {
        AddEffectMenu.Items.Clear();
        IReadOnlyList<ChurchPresenter.Models.Documents.LayerEffectModel> effects =
            Workspace?.SelectedLayer?.Effects ?? [];
        foreach (string kind in LayerEffectStack.Kinds)
        {
            var item = new MenuFlyoutItem
            {
                Text = LayerEffectStack.DisplayName(kind),
                Tag = kind,
                IsEnabled = LayerEffectStack.CanAdd(effects, kind),
            };
            item.Click += EffectKind_Click;
            AddEffectMenu.Items.Add(item);
        }

        AddEffectMenu.Items.Add(new MenuFlyoutItem
        {
            Text = "Shader",
            IsEnabled = false,
            KeyboardAcceleratorTextOverride = "Beta",
        });
    }

    private void EffectKind_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem { Tag: string kind })
            Workspace?.AddEffect(kind);
    }

    private void EffectList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is EditorInspectorEffectRowViewModel row)
            Workspace?.SelectEffectRow(row.Index);
    }

    private void EffectList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        if (Workspace is not { } vm)
            return;

        if (args.DropResult == DataPackageOperation.None)
        {
            vm.RefreshInspectorPaintRows();
            return;
        }

        vm.ReorderEffects(vm.EffectRows.Select(row => row.Index).ToList());
    }
}
