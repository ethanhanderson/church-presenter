using ChurchPresenter.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class InspectorFillEntryView : UserControl
{
    public InspectorFillEntryView()
    {
        InitializeComponent();
        PaintRow.RemoveRequested += (_, _) => ViewModel?.RemoveCommand.Execute(null);
        PaintRow.RowActivateRequested += (_, _) => ViewModel?.Select();
        PaintRow.RowDismissRequested += (_, _) => ViewModel?.Deselect();
        PaintRow.PickImageRequested += async (_, _) =>
        {
            if (ViewModel?.PickImageCommand is { } command)
                await command.ExecuteAsync(null);
        };
        PaintRow.AddGradientStopRequested += (_, _) => ViewModel?.AddGradientStopCommand.Execute(null);
        PaintRow.AddGradientStopAtRequested += (_, position) => ViewModel?.AddGradientStopAt(position);
        PaintRow.ReverseGradientRequested += (_, _) => ViewModel?.ReverseGradient();
        PaintRow.RotateGradientRequested += (_, _) => ViewModel?.RotateGradient();
        PaintRow.RemoveGradientStopRequested += (_, stopIndex) => ViewModel?.RemoveGradientStop(stopIndex);
        PaintRow.GradientStopPositionChanged += (_, e) => ViewModel?.SetGradientStopPosition(e.Index, e.Position);
        PaintRow.GradientStopOpacityChanged += (_, e) => ViewModel?.SetGradientStopOpacity(e.Index, e.Opacity);
        PaintRow.GradientStopHexChanged += (_, e) => ViewModel?.SetGradientStopColor(e.Index, e.Hex);
    }

    public EditorInspectorFillRowViewModel? ViewModel => DataContext as EditorInspectorFillRowViewModel;
}
