using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls;
using ChurchPresenter.Services.Editor;
using ChurchPresenter.ViewModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

using Windows.Foundation;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class EditorCanvasViewport : UserControl
{
    private const double ScrollBarOverlayThickness = 12;

    /// <summary>
    /// The add-object bar floats over the bottom of the viewport. Fit zoom keeps this band free above and
    /// below the slide, so the slide stays centered and the bar sits in the pasteboard under it.
    /// </summary>
    internal const double AddObjectBarReserve = 30;

    private double _lastArtboardBottomBand = double.NaN;

    /// <summary>
    /// Ensures: raised with the free height in DIPs between the artboard bottom edge and the viewport bottom edge
    /// (negative when the artboard runs past it), so the host can center the add-object bar in that band.
    /// </summary>
    public event EventHandler<double>? ArtboardBottomBandChanged;

    private readonly IEditorCanvasGeometryService _geometry;
    private readonly IEditorCanvasViewportService _viewport;
    private EditorCanvasGestureCoordinator? _gestureCoordinator;
    private EditorWorkspaceViewModel? _boundWorkspace;
    private EditorViewportLayout? _layout;

    private bool _isSyncingScrollView;
    private bool _isUpdatingViewportLayout;
    private bool _layoutUpdateQueued;
    private bool _hasRememberedLayout;
    private Size _viewportRootSize;
    private double _lastLayoutZoom;
    private double _lastArtboardScreenWidth;
    private double _lastArtboardScreenHeight;
    private bool _lastShowGrid;
    private bool _lastShowGuidelines;
    private bool _lastShowCheckerboard;

    public EditorCanvasViewport()
    {
        _geometry = App.Services.GetRequiredService<IEditorCanvasGeometryService>();
        _viewport = App.Services.GetRequiredService<IEditorCanvasViewportService>();
        InitializeComponent();
        Loaded += EditorCanvasViewport_Loaded;
        Unloaded += EditorCanvasViewport_Unloaded;
        DataContextChanged += EditorCanvasViewport_DataContextChanged;
        SizeChanged += EditorCanvasViewport_SizeChanged;
    }

    private EditorWorkspaceViewModel? ViewModel => DataContext as EditorWorkspaceViewModel;

    private void EditorCanvasViewport_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        if (_boundWorkspace != null)
        {
            _boundWorkspace.MeasureTextBox = null;
            _boundWorkspace.RefitCanvasTextEditor = null;
            _boundWorkspace = null;
        }

        if (args.NewValue is EditorWorkspaceViewModel viewModel)
        {
            viewModel.PropertyChanged -= ViewModel_PropertyChanged;
            viewModel.PropertyChanged += ViewModel_PropertyChanged;
            viewModel.MeasureTextBox = MeasureFittedTextBox;
            viewModel.RefitCanvasTextEditor = RefitOpenCanvasTextEditor;
            viewModel.ViewportFitVerticalReserve = AddObjectBarReserve;
            _boundWorkspace = viewModel;
            Artboard.SyncFromViewModel(viewModel);
            if (_gestureCoordinator != null)
            {
                _gestureCoordinator.ViewModel = viewModel;
                _gestureCoordinator.CommitCanvasTextEdit = CommitOpenCanvasTextEditor;
                _gestureCoordinator.IsCanvasTextEditorSource = IsCanvasTextEditorSource;
            }
            UpdateViewportLayout();
        }
    }

    private void EditorCanvasViewport_Loaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
            ViewModel.PropertyChanged += ViewModel_PropertyChanged;
            Artboard.SyncFromViewModel(ViewModel);
        }

        _gestureCoordinator ??= new EditorCanvasGestureCoordinator(
            _viewport,
            InputLayer,
            GetContentViewportWidth,
            GetContentViewportHeight,
            GetRulerInset,
            ToContentViewportPoint,
            UpdateViewportLayout);
        _gestureCoordinator.ViewModel = ViewModel;
        _gestureCoordinator.CommitCanvasTextEdit = CommitOpenCanvasTextEditor;
        _gestureCoordinator.IsCanvasTextEditorSource = IsCanvasTextEditorSource;
        _gestureCoordinator.MarqueeChanged -= GestureCoordinator_MarqueeChanged;
        _gestureCoordinator.MarqueeChanged += GestureCoordinator_MarqueeChanged;

        UpdateViewportLayout();
    }

    private void EditorCanvasViewport_Unloaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
            ViewModel.PropertyChanged -= ViewModel_PropertyChanged;

        if (_gestureCoordinator != null)
        {
            _gestureCoordinator.MarqueeChanged -= GestureCoordinator_MarqueeChanged;
            _gestureCoordinator.Detach();
            _gestureCoordinator = null;
        }
    }

    private void GestureCoordinator_MarqueeChanged(object? sender, MarqueeState state)
    {
        if (!state.IsVisible)
        {
            MarqueeRect.Visibility = Visibility.Collapsed;
            return;
        }

        Canvas.SetLeft(MarqueeRect, state.Left);
        Canvas.SetTop(MarqueeRect, state.Top);
        MarqueeRect.Width = state.Width;
        MarqueeRect.Height = state.Height;
        MarqueeRect.Visibility = Visibility.Visible;
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(EditorWorkspaceViewModel.ZoomPercent)
            or nameof(EditorWorkspaceViewModel.ViewOffsetX)
            or nameof(EditorWorkspaceViewModel.ViewOffsetY))
        {
            RequestViewportLayoutUpdate();
            return;
        }

        if (e.PropertyName is nameof(EditorWorkspaceViewModel.ShowGrid)
            or nameof(EditorWorkspaceViewModel.ShowGuidelines)
            or nameof(EditorWorkspaceViewModel.ShowCheckerboard)
            or nameof(EditorWorkspaceViewModel.Project)
            or nameof(EditorWorkspaceViewModel.SelectedSlide))
        {
            if (e.PropertyName is nameof(EditorWorkspaceViewModel.Project))
                _hasRememberedLayout = false;

            UpdateViewportLayout();
        }
        else if (e.PropertyName is nameof(EditorWorkspaceViewModel.ShowRulers))
        {
            UpdateViewportLayout();
        }
        else if (e.PropertyName is nameof(EditorWorkspaceViewModel.RulerHighlights))
        {
            ViewportMetrics metrics = ReadViewportMetrics();
            UpdateRulerOverlay(metrics.HostWidth, metrics.HostHeight, metrics.RulerInset);
        }
        else if (e.PropertyName is nameof(EditorWorkspaceViewModel.ActiveSnapGuideSegments)
                 or nameof(EditorWorkspaceViewModel.ActiveDistanceMarkers))
        {
            UpdateSnapOverlay();
        }
        else if (e.PropertyName is nameof(EditorWorkspaceViewModel.SelectedLayer)
                 or nameof(EditorWorkspaceViewModel.SelectedSlide))
        {
            CommitCanvasTextEditIfSelectionLeft();
        }
        else if (ViewModel?.SuppressCanvasTextEditorSync == true)
        {
            return;
        }
        else if (e.PropertyName is nameof(EditorWorkspaceViewModel.IsCanvasTextEditing)
                 or nameof(EditorWorkspaceViewModel.CanvasTextEditingLayerId)
                 or nameof(EditorWorkspaceViewModel.SelectedTextFontFamily)
                 or nameof(EditorWorkspaceViewModel.SelectedTextFontSize)
                 or nameof(EditorWorkspaceViewModel.SelectedTextColor)
                 or nameof(EditorWorkspaceViewModel.SelectedLayerX)
                 or nameof(EditorWorkspaceViewModel.SelectedLayerY)
                 or nameof(EditorWorkspaceViewModel.SelectedLayerWidth)
                 or nameof(EditorWorkspaceViewModel.SelectedLayerHeight)
                 or nameof(EditorWorkspaceViewModel.SelectedLayerRotation))
        {
            SyncCanvasTextEditor();
        }
    }

    private void EditorCanvasViewport_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        _viewportRootSize = e.NewSize;
        ViewportMetrics metrics = ReadViewportMetrics();
        ViewModel?.OnViewportSizeChanged(metrics.ContentWidth, metrics.ContentHeight);
        UpdateViewportLayout();
    }

    private void CanvasScrollView_ViewChanged(object sender, ScrollViewerViewChangedEventArgs args)
    {
        if (_isSyncingScrollView)
        {
            if (!args.IsIntermediate)
                _isSyncingScrollView = false;
            return;
        }

        if (_isUpdatingViewportLayout
            || ViewModel?.IsCanvasPanDragging == true
            || ViewModel?.IsSpacePanActive == true
            || ViewModel == null
            || _layout == null
            || _layout.Zoom <= 0)
        {
            return;
        }

        ViewportMetrics metrics = ReadViewportMetrics();
        double offsetX = CanvasScrollView.HorizontalOffset / _layout.Zoom;
        double offsetY = CanvasScrollView.VerticalOffset / _layout.Zoom;

        if (Math.Abs(offsetX - ViewModel.ViewOffsetX) < 0.01
            && Math.Abs(offsetY - ViewModel.ViewOffsetY) < 0.01)
        {
            return;
        }

        ViewModel.ApplyDragPan(offsetX, offsetY, metrics.ContentWidth, metrics.ContentHeight);
        RequestViewportLayoutUpdate();
    }

    private double GetContentViewportWidth() => ReadViewportMetrics().ContentWidth;

    private double GetContentViewportHeight() => ReadViewportMetrics().ContentHeight;

    private double GetRulerInset() => ReadViewportMetrics().RulerInset;

    private Point ToContentViewportPoint(Point inputLayerPoint)
    {
        ViewportMetrics metrics = ReadViewportMetrics();
        return new Point(
            Math.Clamp(inputLayerPoint.X, 0, metrics.ContentWidth),
            Math.Clamp(inputLayerPoint.Y, 0, metrics.ContentHeight));
    }

    private ViewportMetrics ReadViewportMetrics()
    {
        double hostW = ViewportHost.ActualWidth > 1
            ? ViewportHost.ActualWidth
            : Math.Max(1, _viewportRootSize.Width);
        double hostH = ViewportHost.ActualHeight > 1
            ? ViewportHost.ActualHeight
            : Math.Max(1, _viewportRootSize.Height);

        double inset = ViewModel?.ShowRulers == true ? EditorCanvasRulerOverlay.RulerThickness : 0;
        double rightInset = _layout?.CanScrollVertically == true ? ScrollBarOverlayThickness : 0;
        double bottomInset = _layout?.CanScrollHorizontally == true ? ScrollBarOverlayThickness : 0;

        double contentW = Math.Max(1, hostW - inset - rightInset);
        double contentH = Math.Max(1, hostH - inset - bottomInset);
        return new ViewportMetrics(contentW, contentH, hostW, hostH, inset);
    }

    private void RequestViewportLayoutUpdate()
    {
        if (_layoutUpdateQueued)
            return;

        _layoutUpdateQueued = true;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Normal, () =>
        {
            _layoutUpdateQueued = false;
            UpdateViewportLayout();
        });
    }

    private void UpdateViewportLayout()
    {
        if (_isUpdatingViewportLayout)
            return;

        if (ViewModel?.Project?.Manifest.SlideSize is not { Width: > 0, Height: > 0 } slideSize)
            return;

        _isUpdatingViewportLayout = true;
        try
        {
            UpdateViewportLayoutCore(slideSize.Width, slideSize.Height);
            SyncCanvasTextEditor();
        }
        finally
        {
            _isUpdatingViewportLayout = false;
        }
    }

    private void UpdateViewportLayoutCore(double slideWidth, double slideHeight)
    {
        ViewportMetrics metrics = ReadViewportMetrics();
        ViewModel!.ViewportContentInset = metrics.RulerInset;

        if (!ViewModel.HasViewportBeenInitialized
            && metrics.ContentWidth >= 32
            && metrics.ContentHeight >= 32)
        {
            ViewModel.InitializeViewportFit(metrics.ContentWidth, metrics.ContentHeight);
        }

        _layout = _viewport.CreateLayout(
            metrics.ContentWidth,
            metrics.ContentHeight,
            slideWidth,
            slideHeight,
            ViewModel.ZoomPercent,
            ViewModel.ViewOffsetX,
            ViewModel.ViewOffsetY);

        if (Math.Abs(_layout.ViewOffsetX - ViewModel.ViewOffsetX) > 0.01
            || Math.Abs(_layout.ViewOffsetY - ViewModel.ViewOffsetY) > 0.01)
        {
            ViewModel.SetViewOffsetsQuiet(_layout.ViewOffsetX, _layout.ViewOffsetY);
        }

        UpdateViewportChrome(metrics, _layout);

        XamlLayoutSize.Lock(PasteboardHost, _layout.PasteboardScreenWidth, _layout.PasteboardScreenHeight);
        PasteboardHost.UpdateLayout();

        (double artboardX, double artboardY) = EditorCanvasCoordinateMapper.MapArtboardOrigin(
            _layout,
            EditorCanvasSurfaceKind.ContentViewport);
        (double artboardW, double artboardH) = LastMileRasterBudget.SnapDisplayedArtboardSize(
            _layout.ArtboardScreenWidth,
            _layout.ArtboardScreenHeight);
        XamlLayoutSize.Lock(ArtboardSlot, artboardW, artboardH);
        ArtboardSlot.Clip = new RectangleGeometry { Rect = new Rect(0, 0, artboardW, artboardH) };
        Canvas.SetLeft(ArtboardSlot, Math.Round(artboardX));
        Canvas.SetTop(ArtboardSlot, Math.Round(artboardY));
        PublishArtboardBottomBand(metrics.HostHeight - (metrics.RulerInset + Math.Round(artboardY) + artboardH));
        PositionAdornerHost(
            Math.Round(artboardX),
            Math.Round(artboardY),
            artboardW,
            artboardH);

        bool panOnly = IsPanOnlyLayoutChange(_layout, ViewModel);
        DipRect visibleTile = LastMileRasterBudget.IntersectArtboardWithViewport(
            artboardW,
            artboardH,
            Math.Round(artboardX),
            Math.Round(artboardY),
            metrics.ContentWidth,
            metrics.ContentHeight);
        Artboard.ApplyLayout(_layout, ViewModel, visibleTile);
        if (panOnly)
        {
            ViewModel.StoreViewportLayoutQuiet(_layout);
            SyncScrollViewFromLayout(_layout);
            UpdateRulerOverlay(metrics.HostWidth, metrics.HostHeight, metrics.RulerInset);
            RememberLayoutState(_layout, ViewModel);
            return;
        }

        ViewModel.ApplyViewportLayout(_layout);
        SyncScrollViewFromLayout(_layout);
        UpdateRulerOverlay(metrics.HostWidth, metrics.HostHeight, metrics.RulerInset);
        UpdateSnapOverlay();
        SelectionAdorner.RefreshLayout();
        RememberLayoutState(_layout, ViewModel);
    }

    private void PublishArtboardBottomBand(double band)
    {
        if (Math.Abs(band - _lastArtboardBottomBand) < 0.5)
            return;

        _lastArtboardBottomBand = band;
        ArtboardBottomBandChanged?.Invoke(this, band);
    }

    private void UpdateViewportChrome(ViewportMetrics metrics, EditorViewportLayout layout)
    {
        double rightInset = layout.CanScrollVertically ? ScrollBarOverlayThickness : 0;
        double bottomInset = layout.CanScrollHorizontally ? ScrollBarOverlayThickness : 0;
        Thickness contentMargin = new(metrics.RulerInset, metrics.RulerInset, rightInset, bottomInset);

        CanvasScrollView.Margin = contentMargin;
        ArtboardLayer.Margin = contentMargin;
        InputLayer.Margin = contentMargin;
        InputCanvas.Width = Math.Max(1, metrics.ContentWidth);
        InputCanvas.Height = Math.Max(1, metrics.ContentHeight);
        ArtboardLayer.Clip = new RectangleGeometry
        {
            Rect = new Rect(0, 0, Math.Max(1, metrics.ContentWidth), Math.Max(1, metrics.ContentHeight)),
        };
    }

    /// <summary>
    /// Maps pasteboard view offsets to <see cref="ScrollViewer"/> scroll offsets in screen DIPs.
    /// </summary>
    private void SyncScrollViewFromLayout(EditorViewportLayout layout)
    {
        if (layout.Zoom <= 0)
            return;

        double targetHorizontal = layout.ViewOffsetX * layout.Zoom;
        double targetVertical = layout.ViewOffsetY * layout.Zoom;

        if (Math.Abs(CanvasScrollView.HorizontalOffset - targetHorizontal) < 0.5
            && Math.Abs(CanvasScrollView.VerticalOffset - targetVertical) < 0.5)
        {
            _isSyncingScrollView = false;
            return;
        }

        _isSyncingScrollView = true;
        CanvasScrollView.ChangeView(
            targetHorizontal,
            targetVertical,
            zoomFactor: 1f,
            disableAnimation: true);
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => _isSyncingScrollView = false);
    }

    private bool IsPanOnlyLayoutChange(EditorViewportLayout layout, EditorWorkspaceViewModel viewModel) =>
        _hasRememberedLayout
        && Math.Abs(_lastLayoutZoom - layout.Zoom) < 0.0001
        && Math.Abs(_lastArtboardScreenWidth - layout.ArtboardScreenWidth) < 0.5
        && Math.Abs(_lastArtboardScreenHeight - layout.ArtboardScreenHeight) < 0.5
        && _lastShowGrid == viewModel.ShowGrid
        && _lastShowGuidelines == viewModel.ShowGuidelines
        && _lastShowCheckerboard == viewModel.ShowCheckerboard;

    private void RememberLayoutState(EditorViewportLayout layout, EditorWorkspaceViewModel viewModel)
    {
        _hasRememberedLayout = true;
        _lastLayoutZoom = layout.Zoom;
        _lastArtboardScreenWidth = layout.ArtboardScreenWidth;
        _lastArtboardScreenHeight = layout.ArtboardScreenHeight;
        _lastShowGrid = viewModel.ShowGrid;
        _lastShowGuidelines = viewModel.ShowGuidelines;
        _lastShowCheckerboard = viewModel.ShowCheckerboard;
    }

    private void UpdateRulerOverlay(double hostW, double hostH, double inset)
    {
        if (_layout == null || ViewModel == null)
            return;

        double tickStep = _geometry.ComputeRulerTickStep(_layout.Zoom);
        RulerOverlay.Update(_layout, tickStep, ViewModel.RulerHighlights, ViewModel.ShowRulers, hostW, hostH, inset);
    }

    private void UpdateSnapOverlay()
    {
        if (_layout == null || ViewModel == null)
            return;

        SnapOverlay.Update(ViewModel, _layout);
    }

    private void PositionAdornerHost(double hostX, double hostY, double width, double height)
    {
        Canvas.SetLeft(AdornerHost, hostX);
        Canvas.SetTop(AdornerHost, hostY);
        AdornerHost.Width = width;
        AdornerHost.Height = height;
        SelectionAdorner.Width = width;
        SelectionAdorner.Height = height;
    }

    private readonly record struct ViewportMetrics(
        double ContentWidth,
        double ContentHeight,
        double HostWidth,
        double HostHeight,
        double RulerInset);
}
