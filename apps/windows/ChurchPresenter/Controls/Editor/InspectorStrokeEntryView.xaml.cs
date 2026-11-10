using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

using Windows.System;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class InspectorStrokeEntryView : UserControl
{
    private bool _hideFromEditorClose;
    private bool _ownsInteractivePreview;

    public InspectorStrokeEntryView()
    {
        InitializeComponent();
        PaintRow.RemoveRequested += (_, _) => ViewModel?.RemoveCommand.Execute(null);
        PaintRow.RowActivateRequested += (_, _) => ViewModel?.Select();
        PaintRow.RowDismissRequested += (_, _) => ViewModel?.Deselect();
        PaintRow.AddGradientStopRequested += (_, _) => ViewModel?.AddGradientStopCommand.Execute(null);
        PaintRow.AddGradientStopAtRequested += (_, position) => ViewModel?.AddGradientStopAt(position);
        PaintRow.ReverseGradientRequested += (_, _) => ViewModel?.ReverseGradient();
        PaintRow.RotateGradientRequested += (_, _) => ViewModel?.RotateGradient();
        PaintRow.RemoveGradientStopRequested += (_, stopIndex) => ViewModel?.RemoveGradientStop(stopIndex);
        PaintRow.GradientStopPositionChanged += (_, e) => ViewModel?.SetGradientStopPosition(e.Index, e.Position);
        PaintRow.GradientStopOpacityChanged += (_, e) => ViewModel?.SetGradientStopOpacity(e.Index, e.Opacity);
        PaintRow.GradientStopHexChanged += (_, e) => ViewModel?.SetGradientStopColor(e.Index, e.Hex);
        StrokeSettingsEditor.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(StrokeSettings_KeyDown), true);
        DataContextChanged += (_, _) => BindStrokeSettingsEditor();
        Loaded += (_, _) => BindStrokeSettingsEditor();
    }

    public EditorInspectorStrokeRowViewModel? ViewModel => DataContext as EditorInspectorStrokeRowViewModel;

    private void BindStrokeSettingsEditor()
    {
        if (StrokeSettingsEditor is not null)
            StrokeSettingsEditor.DataContext = ViewModel;
    }

    private void StrokeSettingsFlyout_Opening(object sender, object e)
    {
        BindStrokeSettingsEditor();
        PaintRow.SetAuxiliaryCustomize(
            true,
            () => StrokeSettingsEditor.HasNestedPopup,
            CloseStrokeSettingsFlyout);
        ViewModel?.Select();
        BeginStrokeSettingsPreview();
    }

    private void StrokeSettingsFlyout_Closed(object sender, object e)
    {
        _hideFromEditorClose = false;
        EndStrokeSettingsPreview();
        PaintRow.SetAuxiliaryCustomize(false, null, null);
    }

    private void StrokeSettingsFlyout_Closing(FlyoutBase sender, FlyoutBaseClosingEventArgs args)
    {
        if (_hideFromEditorClose)
        {
            _hideFromEditorClose = false;
            return;
        }

        if (StrokeSettingsEditor.KeepHostFlyoutOpen)
            args.Cancel = true;
    }

    private void StrokeSettingsEditor_CloseRequested(object? sender, EventArgs e)
    {
        _hideFromEditorClose = true;
        StrokeSettingsFlyout.Hide();
    }

    private void CloseStrokeSettingsFlyout()
    {
        if (!StrokeSettingsFlyout.IsOpen)
            return;

        _hideFromEditorClose = true;
        StrokeSettingsFlyout.Hide();
    }

    private void StrokeSettings_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Handled || e.Key != VirtualKey.Escape || StrokeSettingsEditor.HasNestedPopup)
            return;

        PaintRow.DismissFromEscape();
        e.Handled = true;
    }

    private void BeginStrokeSettingsPreview()
    {
        if (InspectorNumberScrubber.FindWorkspace(this) is not EditorWorkspaceViewModel workspace)
            return;

        bool already = workspace.IsInteractiveGeometryPreview;
        workspace.BeginInteractiveGeometryPreview();
        workspace.ArmInteractivePaintPreview(InspectorGeometryComponent.StrokeWidth, ViewModel?.Index ?? -1);
        _ownsInteractivePreview = !already && workspace.IsInteractiveGeometryPreview;
    }

    private void EndStrokeSettingsPreview()
    {
        if (!_ownsInteractivePreview)
            return;

        _ownsInteractivePreview = false;
        InspectorNumberScrubber.FindWorkspace(this)?.EndInteractiveGeometryPreview();
    }
}
