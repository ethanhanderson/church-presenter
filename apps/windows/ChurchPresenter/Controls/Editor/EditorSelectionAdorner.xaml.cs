using ChurchPresenter.Services.Editor;
using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

using Windows.Foundation;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// Visual-only selection chrome. Pointer input is handled by <see cref="EditorCanvasGestureCoordinator"/>.
/// Draws only Application-computed points and never calls geometry mutators (INF-SEL-002); never serialized (I75).
/// During canvas text edit, handles and badge hide and the outline stays (REQ-SEL-065).
/// Gap: C413 (target: <c>ContentControl</c> with <c>UpdateChrome(EditorSelectionChromeModel model, double strokeDip, double handleSizeDip)</c>).
/// </summary>
public sealed partial class EditorSelectionAdorner : UserControl
{
    private const double HandleSize = 8;
    private const double HoverStrokeDip = 3.0;
    private readonly List<Polygon> _selectionOutlines = new();
    private readonly List<Border> _squareHandles = new();
    private readonly List<Line> _hoverUnderlines = new();
    private Polygon? _hoverOutline;
    private Rectangle? _unionOutline;
    private Border? _sizeChip;
    private TextBlock? _sizeLabel;
    private EditorWorkspaceViewModel? _subscribedViewModel;
    private Brush? _accentBrush;

    public EditorSelectionAdorner()
    {
        InitializeComponent();
        Loaded += (_, _) => RebuildAdorner();
        Unloaded += (_, _) => UnsubscribeViewModel();
        DataContextChanged += EditorSelectionAdorner_DataContextChanged;
    }

    private void EditorSelectionAdorner_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        UnsubscribeViewModel();
        if (args.NewValue is EditorWorkspaceViewModel viewModel)
        {
            _subscribedViewModel = viewModel;
            viewModel.PropertyChanged += ViewModel_PropertyChanged;
        }

        RebuildAdorner();
    }

    private void UnsubscribeViewModel()
    {
        if (_subscribedViewModel == null)
            return;

        _subscribedViewModel.PropertyChanged -= ViewModel_PropertyChanged;
        _subscribedViewModel = null;
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(EditorWorkspaceViewModel.AdornerRevision)
            or nameof(EditorWorkspaceViewModel.IsAdornerChromeVisible))
        {
            RefreshLayout();
        }
    }

    private static double ResolveHairlineDip() => 1.0;

    private EditorWorkspaceViewModel? ViewModel => DataContext as EditorWorkspaceViewModel;

    public void RefreshLayout()
    {
        if (ViewModel == null || !ViewModel.IsAdornerChromeVisible)
        {
            Visibility = Visibility.Collapsed;
            return;
        }

        Visibility = Visibility.Visible;
        if (_sizeChip == null)
            RebuildAdorner();
        else
            UpdateLayoutFromViewModel();
    }

    private void RebuildAdorner()
    {
        AdornerCanvas.Children.Clear();
        _selectionOutlines.Clear();
        _squareHandles.Clear();
        _hoverUnderlines.Clear();
        _hoverOutline = null;
        _unionOutline = null;
        _sizeChip = null;
        _sizeLabel = null;
        _accentBrush = null;

        if (ViewModel == null || !ViewModel.IsAdornerChromeVisible)
        {
            Visibility = Visibility.Collapsed;
            return;
        }

        Visibility = Visibility.Visible;
        _sizeChip = new Border
        {
            Padding = new Thickness(6, 2, 6, 2),
            Background = (Brush)Application.Current.Resources["AcrylicBackgroundFillColorDefaultBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            IsHitTestVisible = false,
        };
        AutomationProperties.SetName(_sizeChip, "Dimension badge");
        AutomationProperties.SetAutomationId(_sizeChip, "EditorDimensionBadge");
        _sizeLabel = new TextBlock
        {
            FontSize = 11,
            Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
        };
        _sizeChip.Child = _sizeLabel;
        AdornerCanvas.Children.Add(_sizeChip);

        UpdateLayoutFromViewModel();
    }

    private void UpdateLayoutFromViewModel()
    {
        if (ViewModel == null || _sizeChip == null || _sizeLabel == null)
            return;

        _accentBrush ??= (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
        Brush accentBrush = _accentBrush;
        double hairline = ResolveHairlineDip();

        UpdateHoverChrome(
            ViewModel.HoveredLayerOutline,
            ViewModel.HoveredTextUnderlines,
            accentBrush);
        SyncSelectionOutlines(ViewModel.SelectionPerObjectOutlines, accentBrush, hairline);
        UpdateUnionOutline(ViewModel.SelectionHandleLayout?.UnionAabb, accentBrush, hairline);
        UpdateHandles(
            ViewModel.SelectionHandleLayout,
            ViewModel.SelectionHandlesDisabled || ViewModel.IsCanvasTextEditing,
            accentBrush);

        UpdateDimensionBadge(
            ViewModel.IsCanvasTextEditing ? null : ViewModel.SelectionHandleLayout?.DimensionBadge,
            ViewModel.IsCanvasTextEditing ? string.Empty : ViewModel.AdornerSizeLabel);
    }

    private void UpdateDimensionBadge(EditorDimensionBadgePlacement? placement, string sizeLabel)
    {
        if (_sizeChip == null || _sizeLabel == null)
            return;

        if (!placement.HasValue || string.IsNullOrEmpty(sizeLabel))
        {
            _sizeChip.Visibility = Visibility.Collapsed;
            return;
        }

        EditorDimensionBadgePlacement badge = placement.Value;
        _sizeLabel.Text = sizeLabel;
        // Collapsed elements do not participate in layout (DesiredSize is 0). Show first, then measure.
        _sizeChip.Visibility = Visibility.Visible;
        _sizeChip.RenderTransform = null;
        _sizeChip.InvalidateMeasure();
        _sizeLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _sizeChip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Size chipSize = ResolveChipSize(_sizeChip, _sizeLabel, sizeLabel);

        const double gapDip = 8;
        double offset = (chipSize.Height / 2) + gapDip;
        double centerX = badge.EdgeMidpoint.X + (badge.OutwardUnit.X * offset);
        double centerY = badge.EdgeMidpoint.Y + (badge.OutwardUnit.Y * offset);
        Canvas.SetLeft(_sizeChip, centerX - (chipSize.Width / 2));
        Canvas.SetTop(_sizeChip, centerY - (chipSize.Height / 2));
        _sizeChip.RenderTransformOrigin = new Point(0.5, 0.5);
        _sizeChip.RenderTransform = new RotateTransform { Angle = badge.RotationDegrees };
    }

    private static Size ResolveChipSize(Border chip, TextBlock label, string sizeLabel)
    {
        if (chip.DesiredSize.Width >= 1 && chip.DesiredSize.Height >= 1)
            return chip.DesiredSize;
        if (label.DesiredSize.Width >= 1 && label.DesiredSize.Height >= 1)
        {
            return new Size(
                label.DesiredSize.Width + chip.Padding.Left + chip.Padding.Right + 2,
                label.DesiredSize.Height + chip.Padding.Top + chip.Padding.Bottom + 2);
        }

        return new Size(Math.Max(48, (sizeLabel.Length * 7) + 14), 22);
    }

    private void UpdateHoverChrome(
        OrientedBox? hoverObb,
        IReadOnlyList<EditorHoverUnderline> underlines,
        Brush accentBrush)
    {
        bool hasUnderlines = underlines.Count > 0;
        if (hasUnderlines)
        {
            if (_hoverOutline != null)
                _hoverOutline.Visibility = Visibility.Collapsed;

            while (_hoverUnderlines.Count < underlines.Count)
                _hoverUnderlines.Add(CreateHoverUnderline(accentBrush));

            for (int i = 0; i < _hoverUnderlines.Count; i++)
            {
                Line line = _hoverUnderlines[i];
                if (i >= underlines.Count)
                {
                    line.Visibility = Visibility.Collapsed;
                    continue;
                }

                EditorHoverUnderline underline = underlines[i];
                line.Visibility = Visibility.Visible;
                line.Stroke = accentBrush;
                line.StrokeThickness = HoverStrokeDip;
                line.X1 = underline.Start.X;
                line.Y1 = underline.Start.Y;
                line.X2 = underline.End.X;
                line.Y2 = underline.End.Y;
            }

            return;
        }

        foreach (Line line in _hoverUnderlines)
            line.Visibility = Visibility.Collapsed;

        if (hoverObb is not OrientedBox obb)
        {
            if (_hoverOutline != null)
                _hoverOutline.Visibility = Visibility.Collapsed;
            return;
        }

        _hoverOutline ??= CreateOutlinePolygon(accentBrush, HoverStrokeDip, opacity: 0.85, insertAt: 0);
        _hoverOutline.Visibility = Visibility.Visible;
        _hoverOutline.Stroke = accentBrush;
        _hoverOutline.StrokeThickness = HoverStrokeDip;
        _hoverOutline.StrokeLineJoin = PenLineJoin.Miter;
        _hoverOutline.StrokeMiterLimit = 4;
        _hoverOutline.Opacity = 0.85;
        SetPolygonPoints(_hoverOutline, obb);
    }

    private Line CreateHoverUnderline(Brush stroke)
    {
        var line = new Line
        {
            Stroke = stroke,
            StrokeThickness = HoverStrokeDip,
            StrokeStartLineCap = PenLineCap.Flat,
            StrokeEndLineCap = PenLineCap.Flat,
            Opacity = 0.85,
            IsHitTestVisible = false,
        };
        AdornerCanvas.Children.Insert(0, line);
        return line;
    }

    private void SyncSelectionOutlines(
        IReadOnlyList<(string Id, OrientedBox Obb)> outlines,
        Brush accentBrush,
        double hairline)
    {
        while (_selectionOutlines.Count < outlines.Count)
            _selectionOutlines.Add(CreateOutlinePolygon(accentBrush, hairline, opacity: 1, insertAt: AdornerCanvas.Children.Count - 1));

        for (int i = 0; i < _selectionOutlines.Count; i++)
        {
            Polygon polygon = _selectionOutlines[i];
            if (i >= outlines.Count)
            {
                polygon.Visibility = Visibility.Collapsed;
                continue;
            }

            polygon.Visibility = Visibility.Visible;
            polygon.Stroke = accentBrush;
            polygon.StrokeThickness = hairline;
            SetPolygonPoints(polygon, outlines[i].Obb);
        }
    }

    private void UpdateUnionOutline(LayerBounds? unionAabb, Brush accentBrush, double hairline)
    {
        if (unionAabb is not LayerBounds bounds)
        {
            if (_unionOutline != null)
                _unionOutline.Visibility = Visibility.Collapsed;
            return;
        }

        _unionOutline ??= CreateUnionRectangle(accentBrush, hairline);
        _unionOutline.Visibility = Visibility.Visible;
        _unionOutline.Stroke = accentBrush;
        _unionOutline.Width = Math.Max(1, bounds.Width);
        _unionOutline.Height = Math.Max(1, bounds.Height);
        Canvas.SetLeft(_unionOutline, bounds.X);
        Canvas.SetTop(_unionOutline, bounds.Y);
    }

    private void UpdateHandles(EditorHandleLayout? layout, bool handlesDisabled, Brush accentBrush)
    {
        if (layout == null || handlesDisabled)
        {
            foreach (Border handle in _squareHandles)
                handle.Visibility = Visibility.Collapsed;
            return;
        }

        int needed = layout.ResizeHandles.Count + layout.LineEndpoints.Count;
        while (_squareHandles.Count < needed)
            _squareHandles.Add(CreateSquareHandle(accentBrush));

        int index = 0;
        foreach ((double x, double y) in layout.ResizeHandles)
            PlaceSquareHandle(_squareHandles[index++], x, y, "Resize handle");
        foreach ((double x, double y) in layout.LineEndpoints)
            PlaceSquareHandle(_squareHandles[index++], x, y, "Line endpoint");

        for (int i = needed; i < _squareHandles.Count; i++)
            _squareHandles[i].Visibility = Visibility.Collapsed;
    }

    private Polygon CreateOutlinePolygon(Brush stroke, double thickness, double opacity, int insertAt)
    {
        var polygon = new Polygon
        {
            Fill = null,
            Stroke = stroke,
            StrokeThickness = thickness,
            Opacity = opacity,
            IsHitTestVisible = false,
        };
        int index = Math.Clamp(insertAt, 0, AdornerCanvas.Children.Count);
        AdornerCanvas.Children.Insert(index, polygon);
        return polygon;
    }

    private Rectangle CreateUnionRectangle(Brush stroke, double thickness)
    {
        var rectangle = new Rectangle
        {
            Fill = null,
            Stroke = stroke,
            StrokeThickness = thickness,
            IsHitTestVisible = false,
        };
        AdornerCanvas.Children.Insert(Math.Max(0, AdornerCanvas.Children.Count - 1), rectangle);
        return rectangle;
    }

    private Border CreateSquareHandle(Brush accentBrush)
    {
        var handle = new Border
        {
            Width = HandleSize,
            Height = HandleSize,
            Background = new SolidColorBrush(Microsoft.UI.Colors.White),
            BorderBrush = accentBrush,
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false,
        };
        AdornerCanvas.Children.Insert(Math.Max(0, AdornerCanvas.Children.Count - 1), handle);
        return handle;
    }

    private static void PlaceSquareHandle(Border handle, double centerX, double centerY, string automationName)
    {
        handle.Visibility = Visibility.Visible;
        AutomationProperties.SetName(handle, automationName);
        Canvas.SetLeft(handle, centerX - HandleSize / 2);
        Canvas.SetTop(handle, centerY - HandleSize / 2);
    }

    private static void SetPolygonPoints(Polygon polygon, OrientedBox obb)
    {
        PointCollection points = polygon.Points;
        points.Clear();
        points.Add(ToPoint(obb.TopLeft));
        points.Add(ToPoint(obb.TopRight));
        points.Add(ToPoint(obb.BottomRight));
        points.Add(ToPoint(obb.BottomLeft));
    }

    private static Point ToPoint((double X, double Y) point) => new(point.X, point.Y);
}
