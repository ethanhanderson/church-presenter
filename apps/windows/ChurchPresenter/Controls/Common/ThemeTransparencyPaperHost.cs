using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

using Windows.UI;

namespace ChurchPresenter.Controls;

/// <summary>
/// Host paper for transparent slides: <c>LayerFillColorDefaultBrush</c> with
/// <c>SubtleFillColorSecondaryBrush</c> pattern cells at a constant on-screen DIP size.
/// </summary>
public sealed class ThemeTransparencyPaperHost : Grid
{
    private readonly Border _paper = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
        IsHitTestVisible = false,
    };
    private readonly Border _pattern = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
        IsHitTestVisible = false,
    };

    private double _dipWidth;
    private double _dipHeight;
    private double _visualScale;
    private bool _applied;

    public ThemeTransparencyPaperHost()
    {
        IsHitTestVisible = false;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        Children.Add(_paper);
        Children.Add(_pattern);
        Loaded += (_, _) => Rebuild();
        SizeChanged += (_, _) => Rebuild();
        ActualThemeChanged += (_, _) => Rebuild(force: true);
        LayoutUpdated += (_, _) => Rebuild();
    }

    public CornerRadius PaperCornerRadius
    {
        get => _paper.CornerRadius;
        set
        {
            _paper.CornerRadius = value;
            _pattern.CornerRadius = value;
        }
    }

    public void Rebuild(bool force = false)
    {
        _paper.Background = ThemeTransparencyPaper.ResolveAlternateBrush(this);

        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0)
        {
            _pattern.Background = null;
            _applied = false;
            return;
        }

        // TransformToVisual is DIP-space (Viewbox / RenderTransform). Display rasterization
        // scale must not change cell DIP size — WriteableBitmap pixels are already DIPs.
        double visualScale = ThemeTransparencyPaper.ResolveVisualScale(this);
        if (!force
            && _applied
            && Math.Abs(_dipWidth - width) < 0.5
            && Math.Abs(_dipHeight - height) < 0.5
            && Math.Abs(_visualScale - visualScale) < 0.001
            && _pattern.Background is not null)
        {
            return;
        }

        _dipWidth = width;
        _dipHeight = height;
        _visualScale = visualScale;
        _applied = true;
        _pattern.Background = CheckerboardPatternBrush.CreateLogicalBrush(
            width,
            height,
            XamlRoot?.RasterizationScale ?? 1.0,
            ThemeTransparencyPaper.ResolvePatternCellColor(this),
            Color.FromArgb(0, 0, 0, 0),
            visualScale);
    }
}
