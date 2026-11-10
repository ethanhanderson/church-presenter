using ChurchPresenter.ViewModels;

using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class InspectorStrokeSettingsEditor : UserControl
{
    private EditorInspectorStrokeRowViewModel? _row;
    private bool _retainAfterNestedPopup;

    public InspectorStrokeSettingsEditor()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => SyncJoinToggles();
    }

    public event EventHandler? CloseRequested;

    internal bool KeepHostFlyoutOpen =>
        _retainAfterNestedPopup
        || StyleBox is { IsDropDownOpen: true }
        || ProfileBox is { IsDropDownOpen: true }
        || HasPointerCaptureInSubtree(this);

    internal bool HasNestedPopup =>
        _retainAfterNestedPopup
        || StyleBox is { IsDropDownOpen: true }
        || ProfileBox is { IsDropDownOpen: true };

    public EditorInspectorStrokeRowViewModel? ViewModel =>
        DataContext as EditorInspectorStrokeRowViewModel;

    private void CloseButton_Click(object sender, RoutedEventArgs e) =>
        CloseRequested?.Invoke(this, EventArgs.Empty);

    private void NestedComboBox_DropDownOpened(object sender, object e) =>
        _retainAfterNestedPopup = true;

    private void NestedComboBox_DropDownClosed(object sender, object e)
    {
        _retainAfterNestedPopup = true;
        DispatcherQueue.TryEnqueue(
            DispatcherQueuePriority.Low,
            () => _retainAfterNestedPopup = false);
    }

    private void JoinButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string join } || ViewModel is null)
            return;

        ViewModel.Join = join;
        DispatcherQueue.TryEnqueue(SyncJoinToggles);
    }

    private void OnDataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        if (_row is not null)
            _row.PropertyChanged -= OnRowPropertyChanged;

        _row = args.NewValue as EditorInspectorStrokeRowViewModel;
        if (_row is not null)
            _row.PropertyChanged += OnRowPropertyChanged;

        SyncJoinToggles();
    }

    private void OnRowPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(EditorInspectorStrokeRowViewModel.Join)
            or nameof(EditorInspectorStrokeRowViewModel.IsMiterJoin)
            or null)
        {
            SyncJoinToggles();
        }
    }

    private void SyncJoinToggles()
    {
        if (MiterJoinButton is null)
            return;

        string join = ViewModel?.Join ?? "round";
        MiterJoinButton.IsChecked = string.Equals(join, "miter", StringComparison.Ordinal);
        RoundJoinButton.IsChecked = string.Equals(join, "round", StringComparison.Ordinal);
        BevelJoinButton.IsChecked = string.Equals(join, "bevel", StringComparison.Ordinal);
        ApplyJoinGlyphForeground(MiterJoinButton, MiterJoinGlyph);
        ApplyJoinGlyphForeground(RoundJoinButton, RoundJoinGlyph);
        ApplyJoinGlyphForeground(BevelJoinButton, BevelJoinGlyph);
    }

    private static void ApplyJoinGlyphForeground(ToggleButton button, Microsoft.UI.Xaml.Shapes.Path glyph)
    {
        if (glyph is null)
            return;

        string key = button.IsChecked == true
            ? "TextOnAccentFillColorPrimaryBrush"
            : "TextFillColorPrimaryBrush";
        if (Application.Current.Resources.TryGetValue(key, out object resource)
            && resource is Brush brush)
        {
            glyph.Stroke = brush;
        }
    }

    private static bool HasPointerCaptureInSubtree(DependencyObject root)
    {
        if (root is UIElement { PointerCaptures.Count: > 0 })
            return true;

        int childCount = VisualTreeHelper.GetChildrenCount(root);
        for (int index = 0; index < childCount; index++)
        {
            if (HasPointerCaptureInSubtree(VisualTreeHelper.GetChild(root, index)))
                return true;
        }

        return false;
    }
}
