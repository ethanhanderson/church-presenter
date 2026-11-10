using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class InspectorShadowEntryView : UserControl
{
    public InspectorShadowEntryView()
    {
        InitializeComponent();
        PaintRow.RemoveRequested += (_, _) => ViewModel?.RemoveCommand.Execute(null);
        PaintRow.RowActivateRequested += (_, _) => ViewModel?.Select();
        PaintRow.RowDismissRequested += (_, _) => ViewModel?.Deselect();
    }

    public EditorInspectorShadowRowViewModel? ViewModel => DataContext as EditorInspectorShadowRowViewModel;
}
