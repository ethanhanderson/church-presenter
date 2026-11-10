using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

using Windows.Foundation;

namespace ChurchPresenter.Features.Editor.Inspector;

public sealed partial class RightInspectorPanel : UserControl
{
    private const double SplitThumbDimmedOpacity = 0.35;
    private const double SplitThumbHoverOpacity = 1;
    private const double DefaultLayersPanelHeight = 300;
    private const double MaxLayersPanelHeight = 480;
    private const double MinLayersPanelHeight = 220;

    private bool _isDraggingSplit;
    private double _layersPanelHeight = DefaultLayersPanelHeight;

    public RightInspectorPanel()
    {
        InitializeComponent();
        Loaded += RightInspectorPanel_Loaded;
        SplitThumb.PointerEntered += SplitThumb_PointerEntered;
        SplitThumb.PointerExited += SplitThumb_PointerExited;
        SplitThumb.PointerPressed += SplitThumb_PointerPressed;
        SplitThumb.PointerMoved += SplitThumb_PointerMoved;
        SplitThumb.PointerReleased += SplitThumb_PointerReleased;
        SplitThumb.PointerCaptureLost += SplitThumb_PointerCaptureLost;
    }

    internal LayersTreeView LayersTreeView => LayersTree;

    private void RightInspectorPanel_Loaded(object sender, RoutedEventArgs e) => ApplyLayersPanelHeight(DefaultLayersPanelHeight);

    private void SplitThumb_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeNorthSouth);
        SplitThumbLine.Opacity = SplitThumbHoverOpacity;
    }

    private void SplitThumb_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDraggingSplit)
            ProtectedCursor = null;
        if (!_isDraggingSplit)
            SplitThumbLine.Opacity = SplitThumbDimmedOpacity;
    }

    private void SplitThumb_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _isDraggingSplit = true;
        SplitThumb.CapturePointer(e.Pointer);
        SplitThumbLine.Opacity = SplitThumbHoverOpacity;
        e.Handled = true;
    }

    private void SplitThumb_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDraggingSplit)
            return;

        Point current = e.GetCurrentPoint(SplitHost).Position;
        ApplyLayersPanelHeight(current.Y);
        e.Handled = true;
    }

    private void SplitThumb_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_isDraggingSplit)
            return;

        _isDraggingSplit = false;
        SplitThumb.ReleasePointerCapture(e.Pointer);
        e.Handled = true;
    }

    private void SplitThumb_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        _isDraggingSplit = false;
        if (sender is FrameworkElement element)
        {
            Point position = e.GetCurrentPoint(element).Position;
            bool inside = new Rect(0, 0, element.ActualWidth, element.ActualHeight).Contains(position);
            ProtectedCursor = inside
                ? InputSystemCursor.Create(InputSystemCursorShape.SizeNorthSouth)
                : null;
            SplitThumbLine.Opacity = inside ? SplitThumbHoverOpacity : SplitThumbDimmedOpacity;
        }
    }

    private void SplitThumb_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        e.Handled = true;
        _isDraggingSplit = false;
        ProtectedCursor = null;
        SplitThumb.ReleasePointerCaptures();
        ApplyLayersPanelHeight(DefaultLayersPanelHeight);
    }

    private void ApplyLayersPanelHeight(double height)
    {
        _layersPanelHeight = Math.Clamp(height, MinLayersPanelHeight, MaxLayersPanelHeight);
        SplitHost.RowDefinitions[0].Height = new GridLength(_layersPanelHeight, GridUnitType.Pixel);
        SplitHost.RowDefinitions[2].Height = new GridLength(1, GridUnitType.Star);
    }
}
