using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Editor;
using ChurchPresenter.Services.Editor;
using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class EditorCanvasArtboard : Grid
{
    private double _lastOverlayZoom;
    private double _lastOverlayWidth;
    private double _lastOverlayHeight;
    private double _artboardWidth;
    private double _artboardHeight;
    private bool _lastShowCheckerboard;
    private bool _lastShowGrid;
    private bool _lastShowGuidelines;

    public EditorCanvasArtboard()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => RebuildOverlays();
    }

    public void ApplyLayout(
        EditorViewportLayout layout,
        EditorWorkspaceViewModel viewModel,
        DipRect? visibleTile = null)
    {
        (double width, double height) = LastMileRasterBudget.SnapDisplayedArtboardSize(
            layout.ArtboardScreenWidth,
            layout.ArtboardScreenHeight);
        bool sizeChanged = Math.Abs(_artboardWidth - width) > 0.5
            || Math.Abs(_artboardHeight - height) > 0.5;

        _artboardWidth = width;
        _artboardHeight = height;
        XamlLayoutSize.Lock(this, width, height);
        XamlLayoutSize.Lock(PaperHost, width, height);
        XamlLayoutSize.Lock(GridCanvas, width, height);
        XamlLayoutSize.Lock(GuidesCanvas, width, height);
        Clip = new RectangleGeometry { Rect = new Rect(0, 0, width, height) };
        SceneCanvas.ApplyArtboardLayoutSize(width, height, visibleTile);
        InvalidateMeasure();
        InvalidateArrange();

        bool overlaysNeedRebuild = sizeChanged
            || Math.Abs(_lastOverlayZoom - layout.Zoom) > 0.0001
            || viewModel.ShowCheckerboard != _lastShowCheckerboard
            || viewModel.ShowGrid != _lastShowGrid
            || viewModel.ShowGuidelines != _lastShowGuidelines;

        if (!overlaysNeedRebuild)
            return;

        RebuildOverlays(viewModel, layout);
        _lastOverlayZoom = layout.Zoom;
        _lastOverlayWidth = layout.ArtboardScreenWidth;
        _lastOverlayHeight = layout.ArtboardScreenHeight;
        _lastShowCheckerboard = viewModel.ShowCheckerboard;
        _lastShowGrid = viewModel.ShowGrid;
        _lastShowGuidelines = viewModel.ShowGuidelines;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_artboardWidth > 1 && _artboardHeight > 1)
        {
            var size = new Size(_artboardWidth, _artboardHeight);
            MeasureLockedChildren(size);
            return size;
        }

        return base.MeasureOverride(availableSize);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_artboardWidth > 1 && _artboardHeight > 1)
        {
            var size = new Size(_artboardWidth, _artboardHeight);
            ArrangeLockedChildren(size);
            return size;
        }

        return base.ArrangeOverride(finalSize);
    }

    private void MeasureLockedChildren(Size size)
    {
        int count = VisualTreeHelper.GetChildrenCount(this);
        for (int i = 0; i < count; i++)
        {
            if (VisualTreeHelper.GetChild(this, i) is UIElement child)
                child.Measure(size);
        }
    }

    private void ArrangeLockedChildren(Size size)
    {
        var slot = new Rect(0, 0, size.Width, size.Height);
        int count = VisualTreeHelper.GetChildrenCount(this);
        for (int i = 0; i < count; i++)
        {
            if (VisualTreeHelper.GetChild(this, i) is UIElement child)
                child.Arrange(slot);
        }
    }

    public void SyncFromViewModel(EditorWorkspaceViewModel viewModel)
    {
        DataContext = viewModel;
        _lastOverlayZoom = 0;
        RebuildOverlays(viewModel, null);
    }

    private void RebuildOverlays(EditorWorkspaceViewModel? viewModel = null, EditorViewportLayout? layout = null)
    {
        viewModel ??= DataContext as EditorWorkspaceViewModel;
        if (viewModel == null)
            return;

        RebuildGrid(viewModel, layout);
        RebuildGuides(viewModel, layout);
    }

    private void RebuildGrid(EditorWorkspaceViewModel viewModel, EditorViewportLayout? layout)
    {
        GridCanvas.Children.Clear();
        double width = _artboardWidth > 1 ? _artboardWidth : ActualWidth;
        double height = _artboardHeight > 1 ? _artboardHeight : ActualHeight;
        if (!viewModel.ShowGrid || layout == null || width <= 0 || height <= 0)
            return;

        double gridSize = Math.Max(1, viewModel.GridSize);
        double step = gridSize * layout.Zoom;
        Brush brush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255));
        for (double x = step; x < width; x += step)
        {
            GridCanvas.Children.Add(new Line
            {
                X1 = x,
                X2 = x,
                Y1 = 0,
                Y2 = height,
                Stroke = brush,
                StrokeThickness = 1,
            });
        }

        for (double y = step; y < height; y += step)
        {
            GridCanvas.Children.Add(new Line
            {
                X1 = 0,
                X2 = width,
                Y1 = y,
                Y2 = y,
                Stroke = brush,
                StrokeThickness = 1,
            });
        }
    }

    private void RebuildGuides(EditorWorkspaceViewModel viewModel, EditorViewportLayout? layout)
    {
        GuidesCanvas.Children.Clear();
        PresentationSlide? selectedSlide = viewModel.SelectedSlide;
        if (!viewModel.ShowGuidelines || layout == null || selectedSlide == null)
            return;

        Brush brush = new SolidColorBrush(Color.FromArgb(200, 0, 120, 212));
        foreach (SlideGuide guide in selectedSlide.Guides ?? [])
        {
            bool horizontal = SlideGuideAxisExtensions.ParseAxis(guide.Axis) == SlideGuideAxis.Horizontal;
            double screenPos = guide.Position * layout.Zoom;
            double extentWidth = _artboardWidth > 1 ? _artboardWidth : ActualWidth;
            double extentHeight = _artboardHeight > 1 ? _artboardHeight : ActualHeight;
            if (horizontal)
            {
                GuidesCanvas.Children.Add(new Line
                {
                    X1 = 0,
                    X2 = extentWidth,
                    Y1 = screenPos,
                    Y2 = screenPos,
                    Stroke = brush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 4, 4 },
                });
            }
            else
            {
                GuidesCanvas.Children.Add(new Line
                {
                    X1 = screenPos,
                    X2 = screenPos,
                    Y1 = 0,
                    Y2 = extentHeight,
                    Stroke = brush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 4, 4 },
                });
            }
        }
    }
}
