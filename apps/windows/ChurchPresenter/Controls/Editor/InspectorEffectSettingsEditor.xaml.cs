using ChurchPresenter.ViewModels;

using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class InspectorEffectSettingsEditor : UserControl
{
    private bool _retainAfterNestedPopup;
    private bool _kindChoiceOpen;
    private bool _suppressDismiss;

    public InspectorEffectSettingsEditor()
    {
        InitializeComponent();
        AddHandler(UIElement.PreviewKeyDownEvent, new KeyEventHandler(Editor_PreviewKeyDown), true);
    }

    internal bool SuppressDismiss => _suppressDismiss;

    internal void ClearSuppressDismiss() => _suppressDismiss = false;

    public event EventHandler? CloseRequested;

    internal bool KeepHostFlyoutOpen =>
        _retainAfterNestedPopup
        || KindBox is { IsDropDownOpen: true }
        || PrimaryColorField is { KeepHostFlyoutOpen: true }
        || SecondaryColorField is { KeepHostFlyoutOpen: true };

    internal bool HasNestedPopup => KeepHostFlyoutOpen;

    private void Editor_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter)
            return;

        // Enter commits a number field. It must not light-dismiss this flyout.
        _suppressDismiss = true;
        DispatcherQueue.TryEnqueue(() => _suppressDismiss = false);
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) =>
        CloseRequested?.Invoke(this, EventArgs.Empty);

    private void ColorButton_Click(object sender, RoutedEventArgs e)
    {
        PrimaryColorField?.OpenPicker();
    }

    private void PrimaryColorField_PreviewColor(object sender, Color color)
    {
        if (DataContext is EditorInspectorEffectRowViewModel row)
            row.ColorText = EditorColorHex.FormatRgb(color);
    }

    private void SecondaryColorField_PreviewColor(object sender, Color color)
    {
        if (DataContext is EditorInspectorEffectRowViewModel row)
            row.SecondaryColor = EditorColorHex.FormatRgb(color);
    }

    private void NestedComboBox_DropDownOpened(object sender, object e)
    {
        _kindChoiceOpen = true;
        _retainAfterNestedPopup = true;
    }

    private void KindBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_kindChoiceOpen)
            return;

        if (DataContext is EditorInspectorEffectRowViewModel row && KindBox.SelectedItem is string name)
            row.SelectedKindName = name;
    }

    private void NestedComboBox_DropDownClosed(object sender, object e)
    {
        _kindChoiceOpen = false;
        _retainAfterNestedPopup = true;
        DispatcherQueue.TryEnqueue(
            DispatcherQueuePriority.Low,
            () => _retainAfterNestedPopup = false);
    }
}
