using System.Globalization;

using ChurchPresenter.Services.Editor;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

using Windows.Foundation;

namespace ChurchPresenter.Controls.Editor;

public sealed partial class EditorCanvasRulerOverlay : UserControl
{
    public const double RulerThickness = 24;

    private const double MinSelectionBandPixels = 2;
    private const double LabelGap = 4;
    private const double LabeledTickHeight = 6;
    private const double HorizontalLabelTop = 1;
    private const double VerticalLabelLeft = 1;
    private const double LayoutEpsilon = 0.0001;
    private const double ObscuredTickOpacity = 0;
    private const double NormalTickOpacity = 1;
    private const double LabelProximityFadeDistance = 10;
    private const double HighlightEdgeLabelY = 4;

    private readonly TextBlock _horizontalMeasureLabel = new() { FontSize = 10 };

    private readonly List<Line> _horizontalTickLines = new();
    private readonly List<TextBlock> _horizontalTickLabels = new();
    private readonly List<Line> _verticalTickLines = new();
    private readonly List<TextBlock> _verticalTickLabels = new();

    private HorizontalHighlightVisuals? _horizontalHighlights;
    private VerticalHighlightVisuals? _verticalHighlights;

    private bool _tracksBuilt;
    private double _cachedHostWidth;
    private double _cachedHostHeight;
    private double _cachedZoom;
    private double _cachedTickStep;
    private double _cachedViewOffsetX;
    private double _cachedViewOffsetY;
    private double _cachedSlideOriginX;
    private double _cachedSlideOriginY;
    private double _cachedContentInset;
    private EditorRulerHighlights _cachedHighlights = new();

    private Brush? _tickBrush;
    private Brush? _labelBrush;
    private Brush? _trackFillBrush;
    private Brush? _dividerBrush;
    private Brush? _accentFillBrush;

    public EditorCanvasRulerOverlay()
    {
        InitializeComponent();
    }

    public void Update(
        EditorViewportLayout layout,
        double tickStep,
        EditorRulerHighlights highlights,
        bool showRulers,
        double hostViewportWidth,
        double hostViewportHeight,
        double contentInset = 0)
    {
        if (!showRulers)
        {
            Visibility = Visibility.Collapsed;
            return;
        }

        Visibility = Visibility.Visible;
        Width = hostViewportWidth;
        Height = hostViewportHeight;
        RootGrid.Width = hostViewportWidth;
        RootGrid.Height = hostViewportHeight;

        EnsureThemeBrushes();

        bool hostSizeChanged = !_tracksBuilt
            || Math.Abs(_cachedHostWidth - hostViewportWidth) > 0.5
            || Math.Abs(_cachedHostHeight - hostViewportHeight) > 0.5;
        bool zoomChanged = Math.Abs(_cachedZoom - layout.Zoom) > LayoutEpsilon;
        bool tickStepChanged = Math.Abs(_cachedTickStep - tickStep) > LayoutEpsilon;
        bool highlightsChanged = !HighlightsEqual(_cachedHighlights, highlights);
        bool layoutChanged = Math.Abs(_cachedViewOffsetX - layout.ViewOffsetX) > LayoutEpsilon
            || Math.Abs(_cachedViewOffsetY - layout.ViewOffsetY) > LayoutEpsilon
            || Math.Abs(_cachedSlideOriginX - layout.SlideOriginX) > LayoutEpsilon
            || Math.Abs(_cachedSlideOriginY - layout.SlideOriginY) > LayoutEpsilon
            || Math.Abs(_cachedContentInset - contentInset) > LayoutEpsilon;
        bool ticksNeedRebuild = hostSizeChanged || zoomChanged || tickStepChanged;

        if (hostSizeChanged)
        {
            if (_tracksBuilt)
                UpdateTrackSizes(hostViewportWidth, hostViewportHeight);
            else
                EnsureTracks(hostViewportWidth, hostViewportHeight);
        }

        if (ticksNeedRebuild || highlightsChanged || layoutChanged)
        {
            RebuildHighlights(layout, highlights, contentInset);
            _cachedHighlights = highlights;
        }
        else
        {
            RepositionHighlights(layout, highlights, contentInset);
        }

        if (ticksNeedRebuild)
        {
            RebuildHorizontalTicks(layout, tickStep, hostViewportWidth, contentInset, highlights);
            RebuildVerticalTicks(layout, tickStep, hostViewportHeight, contentInset, highlights);
        }
        else
        {
            RepositionHorizontalTicks(layout, tickStep, hostViewportWidth, contentInset, highlights);
            RepositionVerticalTicks(layout, tickStep, hostViewportHeight, contentInset, highlights);
        }

        _cachedHostWidth = hostViewportWidth;
        _cachedHostHeight = hostViewportHeight;
        _cachedZoom = layout.Zoom;
        _cachedTickStep = tickStep;
        _cachedViewOffsetX = layout.ViewOffsetX;
        _cachedViewOffsetY = layout.ViewOffsetY;
        _cachedSlideOriginX = layout.SlideOriginX;
        _cachedSlideOriginY = layout.SlideOriginY;
        _cachedContentInset = contentInset;
    }

    public static string FormatRulerPixel(double presentationValue) =>
        Math.Round(presentationValue, MidpointRounding.AwayFromZero)
            .ToString("0", CultureInfo.InvariantCulture);

    private void EnsureThemeBrushes()
    {
        _tickBrush ??= (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"];
        _labelBrush ??= (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
        _trackFillBrush ??= (Brush)Application.Current.Resources["ControlFillColorDefaultBrush"];
        _dividerBrush ??= (Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"];
        _accentFillBrush ??= (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
    }

    private void EnsureTracks(double viewportW, double viewportH)
    {
        if (_tracksBuilt)
            return;

        TracksCanvas.Children.Add(new Rectangle
        {
            Width = viewportW,
            Height = RulerThickness,
            Fill = _trackFillBrush,
        });

        TracksCanvas.Children.Add(new Rectangle
        {
            Width = RulerThickness,
            Height = viewportH,
            Fill = _trackFillBrush,
        });

        TracksCanvas.Children.Add(new Line
        {
            X1 = RulerThickness,
            X2 = viewportW,
            Y1 = RulerThickness,
            Y2 = RulerThickness,
            Stroke = _dividerBrush,
            StrokeThickness = 1,
        });

        TracksCanvas.Children.Add(new Line
        {
            X1 = RulerThickness,
            X2 = RulerThickness,
            Y1 = RulerThickness,
            Y2 = viewportH,
            Stroke = _dividerBrush,
            StrokeThickness = 1,
        });

        _tracksBuilt = true;
    }

    private void UpdateTrackSizes(double viewportW, double viewportH)
    {
        if (TracksCanvas.Children.Count < 4)
            return;

        if (TracksCanvas.Children[0] is Rectangle horizontalTrack)
        {
            horizontalTrack.Width = viewportW;
            horizontalTrack.Height = RulerThickness;
        }

        if (TracksCanvas.Children[1] is Rectangle verticalTrack)
        {
            verticalTrack.Width = RulerThickness;
            verticalTrack.Height = viewportH;
        }

        if (TracksCanvas.Children[2] is Line horizontalDivider)
            horizontalDivider.X2 = viewportW;

        if (TracksCanvas.Children[3] is Line verticalDivider)
            verticalDivider.Y2 = viewportH;
    }

    private void RebuildHorizontalTicks(
        EditorViewportLayout layout,
        double tickStep,
        double hostViewportW,
        double contentInset,
        EditorRulerHighlights highlights)
    {
        var tickCoords = ComputeTickPresentationCoords(
            layout.ViewportWidth,
            layout.SlideOriginX,
            layout.ViewOffsetX,
            layout.Zoom,
            tickStep);
        EnsureHorizontalTickPool(tickCoords.Count);
        ApplyHorizontalTicks(layout, tickCoords, hostViewportW, contentInset, tickStep, highlights);
    }

    private void RepositionHorizontalTicks(
        EditorViewportLayout layout,
        double tickStep,
        double hostViewportW,
        double contentInset,
        EditorRulerHighlights highlights)
    {
        var tickCoords = ComputeTickPresentationCoords(
            layout.ViewportWidth,
            layout.SlideOriginX,
            layout.ViewOffsetX,
            layout.Zoom,
            tickStep);

        if (tickCoords.Count != _horizontalTickLines.Count)
        {
            RebuildHorizontalTicks(layout, tickStep, hostViewportW, contentInset, highlights);
            return;
        }

        ApplyHorizontalTicks(layout, tickCoords, hostViewportW, contentInset, tickStep, highlights);
    }

    private void ApplyHorizontalTicks(
        EditorViewportLayout layout,
        IReadOnlyList<double> tickCoords,
        double hostSpan,
        double contentInset,
        double tickStep,
        EditorRulerHighlights highlights)
    {
        IReadOnlyList<Rect> edgeLabelObstacles = GetHorizontalEdgeLabelObstacles(layout, highlights, contentInset);

        for (int i = 0; i < tickCoords.Count; i++)
        {
            double presentationCoord = tickCoords[i];
            double viewportCoord = EditorCanvasCoordinateMapper.MapPresentationAxisToHost(
                presentationCoord,
                layout.SlideOriginX,
                layout.ViewOffsetX,
                layout.Zoom,
                contentInset);
            bool visible = viewportCoord >= RulerThickness && viewportCoord <= hostSpan + tickStep;

            Line line = _horizontalTickLines[i];
            line.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (!visible)
            {
                _horizontalTickLabels[i].Visibility = Visibility.Collapsed;
                continue;
            }

            line.X1 = viewportCoord;
            line.X2 = viewportCoord;
            line.Y1 = RulerThickness - LabeledTickHeight;
            line.Y2 = RulerThickness;

            TextBlock label = _horizontalTickLabels[i];
            label.Visibility = Visibility.Visible;
            string text = FormatRulerPixel(presentationCoord);
            if (!string.Equals(label.Text, text, StringComparison.Ordinal))
            {
                label.Text = text;
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            }

            Canvas.SetLeft(label, viewportCoord - (label.DesiredSize.Width / 2.0));
            Canvas.SetTop(label, HorizontalLabelTop);

            Rect tickLabelBounds = GetHorizontalTickLabelBounds(label, viewportCoord);
            double tickOpacity = ComputeLabelProximityOpacity(tickLabelBounds, edgeLabelObstacles);
            line.Opacity = tickOpacity;
            label.Opacity = tickOpacity;
        }

        for (int i = tickCoords.Count; i < _horizontalTickLines.Count; i++)
        {
            _horizontalTickLines[i].Visibility = Visibility.Collapsed;
            _horizontalTickLabels[i].Visibility = Visibility.Collapsed;
        }
    }

    private void RebuildVerticalTicks(
        EditorViewportLayout layout,
        double tickStep,
        double hostViewportH,
        double contentInset,
        EditorRulerHighlights highlights)
    {
        var tickCoords = ComputeTickPresentationCoords(
            layout.ViewportHeight,
            layout.SlideOriginY,
            layout.ViewOffsetY,
            layout.Zoom,
            tickStep);
        EnsureVerticalTickPool(tickCoords.Count);
        ApplyVerticalTicks(layout, tickCoords, hostViewportH, contentInset, tickStep, highlights);
    }

    private void RepositionVerticalTicks(
        EditorViewportLayout layout,
        double tickStep,
        double hostViewportH,
        double contentInset,
        EditorRulerHighlights highlights)
    {
        var tickCoords = ComputeTickPresentationCoords(
            layout.ViewportHeight,
            layout.SlideOriginY,
            layout.ViewOffsetY,
            layout.Zoom,
            tickStep);

        if (tickCoords.Count != _verticalTickLines.Count)
        {
            RebuildVerticalTicks(layout, tickStep, hostViewportH, contentInset, highlights);
            return;
        }

        ApplyVerticalTicks(layout, tickCoords, hostViewportH, contentInset, tickStep, highlights);
    }

    private void ApplyVerticalTicks(
        EditorViewportLayout layout,
        IReadOnlyList<double> tickCoords,
        double hostSpan,
        double contentInset,
        double tickStep,
        EditorRulerHighlights highlights)
    {
        IReadOnlyList<Rect> edgeLabelObstacles = GetVerticalEdgeLabelObstacles(layout, highlights, contentInset);

        for (int i = 0; i < tickCoords.Count; i++)
        {
            double presentationCoord = tickCoords[i];
            double viewportCoord = EditorCanvasCoordinateMapper.MapPresentationAxisToHost(
                presentationCoord,
                layout.SlideOriginY,
                layout.ViewOffsetY,
                layout.Zoom,
                contentInset);
            bool visible = viewportCoord >= RulerThickness && viewportCoord <= hostSpan + tickStep;

            Line line = _verticalTickLines[i];
            line.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (!visible)
            {
                _verticalTickLabels[i].Visibility = Visibility.Collapsed;
                continue;
            }

            line.X1 = RulerThickness - LabeledTickHeight;
            line.X2 = RulerThickness;
            line.Y1 = viewportCoord;
            line.Y2 = viewportCoord;

            TextBlock label = _verticalTickLabels[i];
            label.Visibility = Visibility.Visible;
            string text = FormatRulerPixel(presentationCoord);
            if (!string.Equals(label.Text, text, StringComparison.Ordinal))
            {
                label.Text = text;
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            }

            PositionVerticalLabel(label, viewportCoord);

            Rect tickLabelBounds = GetVerticalTickLabelBounds(label, viewportCoord);
            double tickOpacity = ComputeLabelProximityOpacity(tickLabelBounds, edgeLabelObstacles);
            line.Opacity = tickOpacity;
            label.Opacity = tickOpacity;
        }

        for (int i = tickCoords.Count; i < _verticalTickLines.Count; i++)
        {
            _verticalTickLines[i].Visibility = Visibility.Collapsed;
            _verticalTickLabels[i].Visibility = Visibility.Collapsed;
        }
    }

    private void EnsureHorizontalTickPool(int requiredCount)
    {
        while (_horizontalTickLines.Count < requiredCount)
        {
            var line = new Line { Stroke = _tickBrush, StrokeThickness = 1 };
            var label = new TextBlock { FontSize = 10, Foreground = _labelBrush };
            _horizontalTickLines.Add(line);
            _horizontalTickLabels.Add(label);
            HorizontalTicksCanvas.Children.Add(line);
            HorizontalTicksCanvas.Children.Add(label);
        }
    }

    private void EnsureVerticalTickPool(int requiredCount)
    {
        while (_verticalTickLines.Count < requiredCount)
        {
            var line = new Line { Stroke = _tickBrush, StrokeThickness = 1 };
            var label = CreateVerticalTickLabel();
            _verticalTickLines.Add(line);
            _verticalTickLabels.Add(label);
            VerticalTicksCanvas.Children.Add(line);
            VerticalTicksCanvas.Children.Add(label);
        }
    }

    private TextBlock CreateVerticalTickLabel() =>
        new()
        {
            FontSize = 10,
            Foreground = _labelBrush,
        };

    private void PositionVerticalLabel(TextBlock label, double tickY)
    {
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double textWidth = label.DesiredSize.Width;
        double textHeight = label.DesiredSize.Height;

        label.RenderTransformOrigin = new Point(0, 0.5);
        label.RenderTransform = new RotateTransform { Angle = -90 };
        Canvas.SetLeft(label, VerticalLabelLeft + (textHeight / 2.0));
        Canvas.SetTop(label, tickY + (textWidth / 2.0) - (textHeight / 2.0));
    }

    private static List<double> ComputeTickPresentationCoords(
        double viewportSpan,
        double slideOrigin,
        double viewOffset,
        double zoom,
        double tickStep)
    {
        if (tickStep <= 0 || zoom <= 0)
            return new List<double>();

        double presentationStart = EditorCanvasCoordinateMapper.MapContentViewportAxisToPresentation(
            0,
            slideOrigin,
            viewOffset,
            zoom);
        double presentationEnd = EditorCanvasCoordinateMapper.MapContentViewportAxisToPresentation(
            viewportSpan,
            slideOrigin,
            viewOffset,
            zoom);
        if (presentationStart > presentationEnd)
            (presentationStart, presentationEnd) = (presentationEnd, presentationStart);

        double firstTick = Math.Floor(presentationStart / tickStep) * tickStep;
        double lastTick = Math.Ceiling(presentationEnd / tickStep) * tickStep;
        int count = Math.Max(0, (int)Math.Round((lastTick - firstTick) / tickStep) + 1);
        var coords = new List<double>(count);
        for (int i = 0; i < count; i++)
            coords.Add(firstTick + (i * tickStep));

        return coords;
    }

    private void RebuildHighlights(EditorViewportLayout layout, EditorRulerHighlights highlights, double contentInset)
    {
        ClearHighlightVisuals();
        EnsureHighlightVisuals(highlights);
        PositionHighlightVisuals(layout, highlights, contentInset);
    }

    private void RepositionHighlights(EditorViewportLayout layout, EditorRulerHighlights highlights, double contentInset)
    {
        if (_horizontalHighlights == null && highlights.SelectionX != null)
            EnsureHighlightVisuals(highlights);
        else if (_horizontalHighlights != null && highlights.SelectionX == null)
            RemoveHorizontalHighlights();

        if (_verticalHighlights == null && highlights.SelectionY != null)
            EnsureHighlightVisuals(highlights);
        else if (_verticalHighlights != null && highlights.SelectionY == null)
            RemoveVerticalHighlights();

        PositionHighlightVisuals(layout, highlights, contentInset);
    }

    private void ClearHighlightVisuals()
    {
        HighlightsCanvas.Children.Clear();
        _horizontalHighlights = null;
        _verticalHighlights = null;
    }

    private void RemoveHorizontalHighlights()
    {
        if (_horizontalHighlights == null)
            return;

        HighlightsCanvas.Children.Remove(_horizontalHighlights.Band);
        HighlightsCanvas.Children.Remove(_horizontalHighlights.StartLabel);
        HighlightsCanvas.Children.Remove(_horizontalHighlights.EndLabel);
        _horizontalHighlights = null;
    }

    private void RemoveVerticalHighlights()
    {
        if (_verticalHighlights == null)
            return;

        HighlightsCanvas.Children.Remove(_verticalHighlights.Band);
        HighlightsCanvas.Children.Remove(_verticalHighlights.StartLabel);
        HighlightsCanvas.Children.Remove(_verticalHighlights.EndLabel);
        _verticalHighlights = null;
    }

    private void EnsureHighlightVisuals(EditorRulerHighlights highlights)
    {
        if (highlights.SelectionX != null && _horizontalHighlights == null)
        {
            var band = new Rectangle { Height = RulerThickness, Fill = _accentFillBrush, Opacity = 0.38 };
            var startLabel = CreateHighlightLabel(_accentFillBrush!);
            var endLabel = CreateHighlightLabel(_accentFillBrush!);

            _horizontalHighlights = new HorizontalHighlightVisuals
            {
                Band = band,
                StartLabel = startLabel,
                EndLabel = endLabel,
            };

            HighlightsCanvas.Children.Add(band);
            HighlightsCanvas.Children.Add(startLabel);
            HighlightsCanvas.Children.Add(endLabel);
        }

        if (highlights.SelectionY != null && _verticalHighlights == null)
        {
            var band = new Rectangle { Width = RulerThickness, Fill = _accentFillBrush, Opacity = 0.38 };
            var startLabel = CreateVerticalHighlightLabel(_accentFillBrush!);
            var endLabel = CreateVerticalHighlightLabel(_accentFillBrush!);

            _verticalHighlights = new VerticalHighlightVisuals
            {
                Band = band,
                StartLabel = startLabel,
                EndLabel = endLabel,
            };

            HighlightsCanvas.Children.Add(band);
            HighlightsCanvas.Children.Add(startLabel);
            HighlightsCanvas.Children.Add(endLabel);
        }
    }

    private TextBlock CreateHighlightLabel(Brush foreground) =>
        new() { FontSize = 10, Foreground = foreground };

    private TextBlock CreateVerticalHighlightLabel(Brush foreground)
    {
        var label = CreateVerticalTickLabel();
        label.Foreground = foreground;
        return label;
    }

    private void PositionHighlightVisuals(EditorViewportLayout layout, EditorRulerHighlights highlights, double contentInset)
    {
        if (highlights.SelectionX is { } sx && _horizontalHighlights != null)
            PositionHorizontalHighlightVisuals(layout, sx.Start, sx.End, contentInset);

        if (highlights.SelectionY is { } sy && _verticalHighlights != null)
            PositionVerticalHighlightVisuals(layout, sy.Start, sy.End, contentInset);
    }

    private void PositionHorizontalHighlightVisuals(
        EditorViewportLayout layout,
        double presentationStart,
        double presentationEnd,
        double contentInset)
    {
        if (_horizontalHighlights == null)
            return;

        (double left, double width) = EditorCanvasCoordinateMapper.MapPresentationSpanToHostHorizontal(
            presentationStart,
            presentationEnd,
            layout,
            contentInset);
        bool visible = width >= MinSelectionBandPixels;

        _horizontalHighlights.Band.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        _horizontalHighlights.StartLabel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        _horizontalHighlights.EndLabel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (!visible)
            return;

        _horizontalHighlights.Band.Width = width;
        Canvas.SetLeft(_horizontalHighlights.Band, left);
        Canvas.SetTop(_horizontalHighlights.Band, 0);

        double roundedStart = Math.Round(presentationStart, MidpointRounding.AwayFromZero);
        double roundedEnd = Math.Round(presentationEnd, MidpointRounding.AwayFromZero);

        SetHighlightLabelText(_horizontalHighlights.StartLabel, FormatRulerPixel(roundedStart));
        SetHighlightLabelText(_horizontalHighlights.EndLabel, FormatRulerPixel(roundedEnd));

        PositionMeasuredLabel(_horizontalHighlights.StartLabel, left - LabelGap, HighlightEdgeLabelY, HorizontalLabelAlign.Right);
        PositionMeasuredLabel(_horizontalHighlights.EndLabel, left + width + LabelGap, HighlightEdgeLabelY, HorizontalLabelAlign.Left);
    }

    private void PositionVerticalHighlightVisuals(
        EditorViewportLayout layout,
        double presentationStart,
        double presentationEnd,
        double contentInset)
    {
        if (_verticalHighlights == null)
            return;

        (double top, double height) = EditorCanvasCoordinateMapper.MapPresentationSpanToHostVertical(
            presentationStart,
            presentationEnd,
            layout,
            contentInset);
        bool visible = height >= MinSelectionBandPixels;

        _verticalHighlights.Band.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        _verticalHighlights.StartLabel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        _verticalHighlights.EndLabel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (!visible)
            return;

        Canvas.SetLeft(_verticalHighlights.Band, 0);
        Canvas.SetTop(_verticalHighlights.Band, top);
        _verticalHighlights.Band.Width = RulerThickness;
        _verticalHighlights.Band.Height = height;

        double roundedStart = Math.Round(presentationStart, MidpointRounding.AwayFromZero);
        double roundedEnd = Math.Round(presentationEnd, MidpointRounding.AwayFromZero);

        SetHighlightLabelText(_verticalHighlights.StartLabel, FormatRulerPixel(roundedStart));
        SetHighlightLabelText(_verticalHighlights.EndLabel, FormatRulerPixel(roundedEnd));

        PositionVerticalHighlightLabel(_verticalHighlights.StartLabel, top - LabelGap, VerticalLabelAlign.Bottom);
        PositionVerticalHighlightLabel(_verticalHighlights.EndLabel, top + height + LabelGap, VerticalLabelAlign.Top);
    }


    private static void SetHighlightLabelText(TextBlock label, string text)
    {
        if (!string.Equals(label.Text, text, StringComparison.Ordinal))
        {
            label.Text = text;
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        }
    }

    private enum HorizontalLabelAlign
    {
        Left,
        Center,
        Right,
    }

    private enum VerticalLabelAlign
    {
        Top,
        Center,
        Bottom,
    }

    private void PositionVerticalHighlightLabel(TextBlock label, double anchorY, VerticalLabelAlign align)
    {
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double textWidth = label.DesiredSize.Width;
        double tickY = align switch
        {
            VerticalLabelAlign.Top => anchorY + (textWidth / 2.0),
            VerticalLabelAlign.Bottom => anchorY - (textWidth / 2.0),
            _ => anchorY,
        };

        PositionVerticalLabel(label, tickY);
    }

    private void PositionMeasuredLabel(TextBlock label, double anchorX, double anchorY, HorizontalLabelAlign align)
    {
        double width = label.DesiredSize.Width;
        double left = align switch
        {
            HorizontalLabelAlign.Center => anchorX - (width / 2.0),
            HorizontalLabelAlign.Right => anchorX - width,
            _ => anchorX,
        };

        Canvas.SetLeft(label, left);
        Canvas.SetTop(label, anchorY);
    }

    private static Rect GetHorizontalTickLabelBounds(TextBlock label, double viewportCoord)
    {
        double width = label.DesiredSize.Width;
        double height = label.DesiredSize.Height;
        return new Rect(viewportCoord - (width / 2.0), HorizontalLabelTop, width, height);
    }

    private static Rect GetVerticalTickLabelBounds(TextBlock label, double tickY)
    {
        double textWidth = label.DesiredSize.Width;
        double textHeight = label.DesiredSize.Height;
        return new Rect(
            VerticalLabelLeft,
            tickY - (textWidth / 2.0),
            textHeight,
            textWidth);
    }

    private List<Rect> GetHorizontalEdgeLabelObstacles(
        EditorViewportLayout layout,
        EditorRulerHighlights highlights,
        double contentInset)
    {
        var obstacles = new List<Rect>(2);
        if (highlights.SelectionX is not { } span)
            return obstacles;

        (double left, double width) = EditorCanvasCoordinateMapper.MapPresentationSpanToHostHorizontal(span.Start, span.End, layout, contentInset);
        if (width < MinSelectionBandPixels)
            return obstacles;

        double roundedStart = Math.Round(span.Start, MidpointRounding.AwayFromZero);
        double roundedEnd = Math.Round(span.End, MidpointRounding.AwayFromZero);

        obstacles.Add(MeasureHorizontalLabelBounds(
            FormatRulerPixel(roundedStart),
            left - LabelGap,
            HighlightEdgeLabelY,
            HorizontalLabelAlign.Right));
        obstacles.Add(MeasureHorizontalLabelBounds(
            FormatRulerPixel(roundedEnd),
            left + width + LabelGap,
            HighlightEdgeLabelY,
            HorizontalLabelAlign.Left));
        return obstacles;
    }

    private List<Rect> GetVerticalEdgeLabelObstacles(
        EditorViewportLayout layout,
        EditorRulerHighlights highlights,
        double contentInset)
    {
        var obstacles = new List<Rect>(2);
        if (highlights.SelectionY is not { } span)
            return obstacles;

        (double top, double height) = EditorCanvasCoordinateMapper.MapPresentationSpanToHostVertical(span.Start, span.End, layout, contentInset);
        if (height < MinSelectionBandPixels)
            return obstacles;

        double roundedStart = Math.Round(span.Start, MidpointRounding.AwayFromZero);
        double roundedEnd = Math.Round(span.End, MidpointRounding.AwayFromZero);

        obstacles.Add(MeasureVerticalHighlightLabelBounds(
            FormatRulerPixel(roundedStart),
            top - LabelGap,
            VerticalLabelAlign.Bottom));
        obstacles.Add(MeasureVerticalHighlightLabelBounds(
            FormatRulerPixel(roundedEnd),
            top + height + LabelGap,
            VerticalLabelAlign.Top));
        return obstacles;
    }

    private Rect MeasureHorizontalLabelBounds(
        string text,
        double anchorX,
        double anchorY,
        HorizontalLabelAlign align)
    {
        _horizontalMeasureLabel.Text = text;
        _horizontalMeasureLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = _horizontalMeasureLabel.DesiredSize.Width;
        double height = _horizontalMeasureLabel.DesiredSize.Height;
        double left = align switch
        {
            HorizontalLabelAlign.Center => anchorX - (width / 2.0),
            HorizontalLabelAlign.Right => anchorX - width,
            _ => anchorX,
        };

        return new Rect(left, anchorY, width, height);
    }

    private Rect MeasureVerticalHighlightLabelBounds(string text, double anchorY, VerticalLabelAlign align)
    {
        _horizontalMeasureLabel.Text = text;
        _horizontalMeasureLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double textWidth = _horizontalMeasureLabel.DesiredSize.Width;
        double textHeight = _horizontalMeasureLabel.DesiredSize.Height;
        double top = align switch
        {
            VerticalLabelAlign.Top => anchorY,
            VerticalLabelAlign.Bottom => anchorY - textWidth,
            _ => anchorY - (textWidth / 2.0),
        };

        return new Rect(VerticalLabelLeft, top, textHeight, textWidth);
    }

    private static double ComputeLabelProximityOpacity(Rect tickLabelBounds, IReadOnlyList<Rect> obstacles)
    {
        if (obstacles.Count == 0)
            return NormalTickOpacity;

        double opacity = NormalTickOpacity;
        foreach (Rect obstacle in obstacles)
        {
            double gap = MinimumRectGap(tickLabelBounds, obstacle);
            double obstacleOpacity = gap >= LabelProximityFadeDistance
                ? NormalTickOpacity
                : gap <= 0
                    ? ObscuredTickOpacity
                    : gap / LabelProximityFadeDistance;
            opacity = Math.Min(opacity, obstacleOpacity);
        }

        return opacity;
    }

    private static double MinimumRectGap(Rect a, Rect b)
    {
        if (a.Right > b.Left && b.Right > a.Left && a.Bottom > b.Top && b.Bottom > a.Top)
            return 0;

        double gapX = 0;
        if (a.Right <= b.Left)
            gapX = b.Left - a.Right;
        else if (b.Right <= a.Left)
            gapX = a.Left - b.Right;

        double gapY = 0;
        if (a.Bottom <= b.Top)
            gapY = b.Top - a.Bottom;
        else if (b.Bottom <= a.Top)
            gapY = a.Top - b.Bottom;

        if (gapX == 0)
            return gapY;

        if (gapY == 0)
            return gapX;

        return Math.Sqrt((gapX * gapX) + (gapY * gapY));
    }

    private static bool HighlightsEqual(EditorRulerHighlights a, EditorRulerHighlights b) =>
        SpanEqual(a.SelectionX, b.SelectionX) && SpanEqual(a.SelectionY, b.SelectionY);

    private static bool SpanEqual((double Start, double End)? a, (double Start, double End)? b)
    {
        if (a == null && b == null)
            return true;

        if (a == null || b == null)
            return false;

        return Math.Abs(a.Value.Start - b.Value.Start) < 0.01
            && Math.Abs(a.Value.End - b.Value.End) < 0.01;
    }

    private sealed class HorizontalHighlightVisuals
    {
        public required Rectangle Band { get; init; }
        public required TextBlock StartLabel { get; init; }
        public required TextBlock EndLabel { get; init; }
    }

    private sealed class VerticalHighlightVisuals
    {
        public required Rectangle Band { get; init; }
        public required TextBlock StartLabel { get; init; }
        public required TextBlock EndLabel { get; init; }
    }
}
