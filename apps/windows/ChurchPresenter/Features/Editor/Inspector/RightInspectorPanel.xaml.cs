using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Editor.Inspector;

public sealed partial class RightInspectorPanel : UserControl
{
    private const double DefaultLayersPanelHeight = 300;
    private const double MaxLayersPanelHeight = 480;
    private const double MinLayersPanelHeight = 220;

    private double _dragStartHeight = DefaultLayersPanelHeight;

    public RightInspectorPanel()
    {
        InitializeComponent();
        Loaded += (_, _) => ApplyLayersPanelHeight(DefaultLayersPanelHeight);
        SplitThumb.DragStarted += (_, _) => _dragStartHeight = SplitHost.RowDefinitions[0].ActualHeight;
        SplitThumb.DragDelta += (_, delta) => ApplyLayersPanelHeight(_dragStartHeight + delta);
        SplitThumb.ResetRequested += (_, _) => ApplyLayersPanelHeight(DefaultLayersPanelHeight);
    }

    internal LayersTreeView LayersTreeView => LayersTree;

    private void ApplyLayersPanelHeight(double height)
    {
        double clamped = Math.Clamp(height, MinLayersPanelHeight, MaxLayersPanelHeight);
        SplitHost.RowDefinitions[0].Height = new GridLength(clamped, GridUnitType.Pixel);
        SplitHost.RowDefinitions[2].Height = new GridLength(1, GridUnitType.Star);
    }
}
