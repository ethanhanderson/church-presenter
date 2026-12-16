#nullable enable

using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

using ChurchPresenter.Hosting;

using Microsoft.UI.Dispatching;

namespace ChurchPresenter.Controls;

/// <summary>
/// Deck slide thumbnail: checkerboard and optional tint sit behind a crossfading slide image.
/// The inner canvas uses 1:1 card-scale pixel dimensions; this surface stretches uniformly in its slot.
/// </summary>
public sealed class SlideDeckThumbnailSurface : Grid
{
    private static readonly TimeSpan CrossfadeDuration = TimeSpan.FromMilliseconds(150);

    public static readonly DependencyProperty UseInstantImageSwapProperty =
        DependencyProperty.Register(
            nameof(UseInstantImageSwap),
            typeof(bool),
            typeof(SlideDeckThumbnailSurface),
            new PropertyMetadata(false));

    private readonly ThemeTransparencyPaperHost _checkerboardHost;
    private readonly Border _backdropHost;
    private readonly Viewbox _imageHostA;
    private readonly Viewbox _imageHostB;
    private readonly Grid _imageCanvasA;
    private readonly Grid _imageCanvasB;
    private readonly Image _imageA;
    private readonly Image _imageB;
    private bool _frontIsA = true;
    private int _crossfadeGeneration;

    // The running crossfade. A later image must stop it: a finished fade flips to its own target, which is wrong once the
    // card shows another image.
    private Storyboard? _crossfade;

    // The data item that owned the last image. A recycled card gets a new item and swaps at once instead of fading.
    private object? _imageOwner;
    private string _lastFitSignature = string.Empty;

    public SlideDeckThumbnailSurface()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        LayoutUpdated += OnLayoutUpdated;

        _checkerboardHost = new ThemeTransparencyPaperHost();
        _backdropHost = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        _imageA = CreateImage();
        _imageB = CreateImage();
        _imageCanvasA = CreateImageCanvas(_imageA);
        _imageCanvasB = CreateImageCanvas(_imageB);
        _imageHostA = CreateImageHost(_imageCanvasA);
        _imageHostB = CreateImageHost(_imageCanvasB);
        _imageHostB.Opacity = 0;
        _imageB.Opacity = 0;

        Children.Add(_checkerboardHost);
        Children.Add(_backdropHost);
        Children.Add(_imageHostA);
        Children.Add(_imageHostB);

        Loaded += (_, _) =>
        {
            UpdateRoundedClip();
        };
        SizeChanged += (_, _) =>
        {
            UpdateRoundedClip();
        };
        Unloaded += OnClipUnloaded;
    }

    private static Viewbox CreateImageHost(Grid canvas) =>
        new()
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Stretch = Stretch.Uniform,
            Child = canvas,
        };

    public static readonly DependencyProperty SlideImageProperty =
        DependencyProperty.Register(
            nameof(SlideImage),
            typeof(ImageSource),
            typeof(SlideDeckThumbnailSurface),
            new PropertyMetadata(null, OnSlideImageChanged));

    public static readonly DependencyProperty SlidePixelWidthProperty =
        DependencyProperty.Register(
            nameof(SlidePixelWidth),
            typeof(int),
            typeof(SlideDeckThumbnailSurface),
            new PropertyMetadata(0, OnSlidePixelSizeChanged));

    public static readonly DependencyProperty SlidePixelHeightProperty =
        DependencyProperty.Register(
            nameof(SlidePixelHeight),
            typeof(int),
            typeof(SlideDeckThumbnailSurface),
            new PropertyMetadata(0, OnSlidePixelSizeChanged));

    public static readonly DependencyProperty CheckerboardBrushProperty =
        DependencyProperty.Register(
            nameof(CheckerboardBrush),
            typeof(Brush),
            typeof(SlideDeckThumbnailSurface),
            new PropertyMetadata(null, OnCheckerboardBrushChanged));

    public static readonly DependencyProperty BackdropBrushProperty =
        DependencyProperty.Register(
            nameof(BackdropBrush),
            typeof(Brush),
            typeof(SlideDeckThumbnailSurface),
            new PropertyMetadata(null, OnBackdropBrushChanged));

    public static readonly DependencyProperty ShowsCheckerboardProperty =
        DependencyProperty.Register(
            nameof(ShowsCheckerboard),
            typeof(bool),
            typeof(SlideDeckThumbnailSurface),
            new PropertyMetadata(true, OnShowsCheckerboardChanged));

    public static readonly DependencyProperty ShowsBackdropProperty =
        DependencyProperty.Register(
            nameof(ShowsBackdrop),
            typeof(bool),
            typeof(SlideDeckThumbnailSurface),
            new PropertyMetadata(false, OnShowsBackdropChanged));

    public static readonly DependencyProperty DiagnosticSlideIdProperty =
        DependencyProperty.Register(
            nameof(DiagnosticSlideId),
            typeof(string),
            typeof(SlideDeckThumbnailSurface),
            new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ImageStretchProperty =
        DependencyProperty.Register(
            nameof(ImageStretch),
            typeof(Stretch),
            typeof(SlideDeckThumbnailSurface),
            new PropertyMetadata(Stretch.Fill, OnImageStretchChanged));

    public static readonly DependencyProperty ClipCornerRadiusProperty =
        DependencyProperty.Register(
            nameof(ClipCornerRadius),
            typeof(CornerRadius),
            typeof(SlideDeckThumbnailSurface),
            new PropertyMetadata(default(CornerRadius), OnClipCornerRadiusChanged));

    public static readonly DependencyProperty CheckerboardIsDarkProperty =
        DependencyProperty.Register(
            nameof(CheckerboardIsDark),
            typeof(bool),
            typeof(SlideDeckThumbnailSurface),
            new PropertyMetadata(false, OnCheckerboardIsDarkChanged));

    private RectangleClip? _roundedClip;
    private RectangleClip? _imageHostAClip;
    private RectangleClip? _imageHostBClip;

    public ImageSource? SlideImage
    {
        get => (ImageSource?)GetValue(SlideImageProperty);
        set => SetValue(SlideImageProperty, value);
    }

    public int SlidePixelWidth
    {
        get => (int)GetValue(SlidePixelWidthProperty);
        set => SetValue(SlidePixelWidthProperty, value);
    }

    public int SlidePixelHeight
    {
        get => (int)GetValue(SlidePixelHeightProperty);
        set => SetValue(SlidePixelHeightProperty, value);
    }

    public Brush? CheckerboardBrush
    {
        get => (Brush?)GetValue(CheckerboardBrushProperty);
        set => SetValue(CheckerboardBrushProperty, value);
    }

    public Brush? BackdropBrush
    {
        get => (Brush?)GetValue(BackdropBrushProperty);
        set => SetValue(BackdropBrushProperty, value);
    }

    public bool ShowsCheckerboard
    {
        get => (bool)GetValue(ShowsCheckerboardProperty);
        set => SetValue(ShowsCheckerboardProperty, value);
    }

    public bool ShowsBackdrop
    {
        get => (bool)GetValue(ShowsBackdropProperty);
        set => SetValue(ShowsBackdropProperty, value);
    }

    public Stretch ImageStretch
    {
        get => (Stretch)GetValue(ImageStretchProperty);
        set => SetValue(ImageStretchProperty, value);
    }

    public CornerRadius ClipCornerRadius
    {
        get => (CornerRadius)GetValue(ClipCornerRadiusProperty);
        set => SetValue(ClipCornerRadiusProperty, value);
    }

    public bool CheckerboardIsDark
    {
        get => (bool)GetValue(CheckerboardIsDarkProperty);
        set => SetValue(CheckerboardIsDarkProperty, value);
    }

    public bool UseInstantImageSwap
    {
        get => (bool)GetValue(UseInstantImageSwapProperty);
        set => SetValue(UseInstantImageSwapProperty, value);
    }

    public string DiagnosticSlideId
    {
        get => (string)GetValue(DiagnosticSlideIdProperty);
        set => SetValue(DiagnosticSlideIdProperty, value);
    }

    private static Grid CreateImageCanvas(Image image)
    {
        var canvas = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        canvas.Children.Add(image);
        return canvas;
    }

    private static Image CreateImage() =>
        new()
        {
            Stretch = Stretch.Fill,
        };

    private static void OnSlideImageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var surface = (SlideDeckThumbnailSurface)d;
        surface.ApplySlideImage(e.NewValue as ImageSource);
        surface._lastFitSignature = string.Empty;
        surface.InvalidateMeasure();
        surface.InvalidateArrange();
    }

    private static void OnSlidePixelSizeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var surface = (SlideDeckThumbnailSurface)d;
        surface.ApplyImageCanvasSize();
        if (surface.SlideImage is not null)
        {
            surface.InvalidateMeasure();
            surface.InvalidateArrange();
        }

        surface._lastFitSignature = string.Empty;
    }

    private void ApplyImageCanvasSize()
    {
        double width = SlidePixelWidth > 0 ? SlidePixelWidth : double.NaN;
        double height = SlidePixelHeight > 0 ? SlidePixelHeight : double.NaN;
        _imageCanvasA.Width = width;
        _imageCanvasA.Height = height;
        _imageCanvasB.Width = width;
        _imageCanvasB.Height = height;
    }

    private void OnLayoutUpdated(object? sender, object e) => LogLayoutFitIfChanged();

    private void LogLayoutFitIfChanged()
    {
        if (SlideImage is null || ActualWidth <= 0 || ActualHeight <= 0)
            return;

        Grid canvas = _frontIsA ? _imageCanvasA : _imageCanvasB;
        Viewbox host = _frontIsA ? _imageHostA : _imageHostB;
        Image image = _frontIsA ? _imageA : _imageB;
        if (host.Opacity < 0.01)
            return;

        string signature =
            $"{ActualWidth:F1}x{ActualHeight:F1}|{canvas.Width}|{canvas.Height}|" +
            $"{host.ActualWidth:F1}x{host.ActualHeight:F1}|{image.ActualWidth:F1}x{image.ActualHeight:F1}|{ImageStretch}";
        if (signature == _lastFitSignature)
            return;

        _lastFitSignature = signature;
        DeckThumbnailLayoutDiagnostics.LogSurfaceFit(
            DiagnosticSlideId,
            ActualWidth,
            ActualHeight,
            host.ActualWidth,
            host.ActualHeight,
            image.ActualWidth,
            image.ActualHeight,
            ImageStretch);
    }

    private static void OnCheckerboardBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        _ = d;
        _ = e;
    }

    private static void OnCheckerboardIsDarkChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        _ = d;
        _ = e;
    }

    private static void OnBackdropBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var surface = (SlideDeckThumbnailSurface)d;
        surface._backdropHost.Background = e.NewValue as Brush;
    }

    private static void OnShowsCheckerboardChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var surface = (SlideDeckThumbnailSurface)d;
        surface._checkerboardHost.Visibility = (bool)e.NewValue ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void OnShowsBackdropChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var surface = (SlideDeckThumbnailSurface)d;
        surface._backdropHost.Visibility = (bool)e.NewValue ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void OnImageStretchChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var surface = (SlideDeckThumbnailSurface)d;
        var stretch = (Stretch)e.NewValue;
        surface._imageA.Stretch = stretch;
        surface._imageB.Stretch = stretch;
    }

    private static void OnClipCornerRadiusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        _ = e;
        if (d is SlideDeckThumbnailSurface surface)
            surface.UpdateRoundedClip();
    }

    private void UpdateRoundedClip()
    {
        CornerRadius cornerRadius = ClipCornerRadius;
        _checkerboardHost.PaperCornerRadius = cornerRadius;
        _backdropHost.CornerRadius = cornerRadius;
        RoundedCompositionClip.Update(this, cornerRadius, ref _roundedClip);
        RoundedCompositionClip.Update(_imageHostA, cornerRadius, ref _imageHostAClip);
        RoundedCompositionClip.Update(_imageHostB, cornerRadius, ref _imageHostBClip);
    }

    private void OnClipUnloaded(object sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        _checkerboardHost.PaperCornerRadius = default;
        _backdropHost.CornerRadius = default;
        RoundedCompositionClip.Clear(this, ref _roundedClip);
        RoundedCompositionClip.Clear(_imageHostA, ref _imageHostAClip);
        RoundedCompositionClip.Clear(_imageHostB, ref _imageHostBClip);
    }

    private void ApplySlideImage(ImageSource? newSource)
    {
        Image front = _frontIsA ? _imageA : _imageB;
        Image back = _frontIsA ? _imageB : _imageA;
        Viewbox frontHost = _frontIsA ? _imageHostA : _imageHostB;
        Viewbox backHost = _frontIsA ? _imageHostB : _imageHostA;

        bool sameOwner = ReferenceEquals(_imageOwner, DataContext);
        _imageOwner = DataContext;

        ApplyImageCanvasSize();
        if (newSource is not null)
            RetryCanvasSizeWhenUnknown();

        if (newSource is null)
        {
            _crossfadeGeneration++;
            StopCrossfade();
            front.Source = null;
            back.Source = null;
            front.Opacity = 1;
            back.Opacity = 0;
            frontHost.Opacity = 1;
            backHost.Opacity = 0;
            return;
        }

        if (front.Source is null && back.Source is null)
        {
            front.Source = newSource;
            front.Opacity = 1;
            back.Opacity = 0;
            frontHost.Opacity = 1;
            backHost.Opacity = 0;
            return;
        }

        if (ReferenceEquals(front.Source, newSource))
        {
            SwapInstant(newSource);
            return;
        }

        if (ReferenceEquals(back.Source, newSource) && backHost.Opacity > 0.99)
        {
            _frontIsA = !_frontIsA;
            return;
        }

        if (UseInstantImageSwap || !sameOwner)
        {
            SwapInstant(newSource);
            return;
        }

        _ = CrossfadeAsync(newSource);
    }

    // The pixel size binding can arrive after the image; apply the canvas size again once it has.
    private void RetryCanvasSizeWhenUnknown()
    {
        if (SlidePixelWidth > 0 && SlidePixelHeight > 0)
            return;

        DispatcherQueue.GetForCurrentThread()?.TryEnqueue(
            DispatcherQueuePriority.Low,
            () =>
            {
                ApplyImageCanvasSize();
                InvalidateMeasure();
                InvalidateArrange();
            });
    }

    private void SwapInstant(ImageSource newSource)
    {
        _crossfadeGeneration++;
        StopCrossfade();
        Image front = _frontIsA ? _imageA : _imageB;
        Image back = _frontIsA ? _imageB : _imageA;
        Viewbox frontHost = _frontIsA ? _imageHostA : _imageHostB;
        Viewbox backHost = _frontIsA ? _imageHostB : _imageHostA;
        back.Source = null;
        back.Opacity = 0;
        backHost.Opacity = 0;
        front.Source = newSource;
        front.Opacity = 1;
        frontHost.Opacity = 1;
    }

    // Stop holds the animated opacity; the callers set the final opacity values right after.
    private void StopCrossfade()
    {
        _crossfade?.Stop();
        _crossfade = null;
    }

    private async Task CrossfadeAsync(ImageSource newSource)
    {
        int generation = ++_crossfadeGeneration;
        Image front = _frontIsA ? _imageA : _imageB;
        Image back = _frontIsA ? _imageB : _imageA;
        Viewbox frontHost = _frontIsA ? _imageHostA : _imageHostB;
        Viewbox backHost = _frontIsA ? _imageHostB : _imageHostA;

        back.Source = newSource;
        back.Opacity = 1;
        backHost.Opacity = 0;

        var storyboard = new Storyboard();
        var fadeIn = new DoubleAnimation
        {
            From = 0,
            To = 1,
            Duration = CrossfadeDuration,
            EnableDependentAnimation = true,
        };
        Storyboard.SetTarget(fadeIn, backHost);
        Storyboard.SetTargetProperty(fadeIn, nameof(Opacity));
        storyboard.Children.Add(fadeIn);

        var fadeOut = new DoubleAnimation
        {
            From = 1,
            To = 0,
            Duration = CrossfadeDuration,
            EnableDependentAnimation = true,
        };
        Storyboard.SetTarget(fadeOut, frontHost);
        Storyboard.SetTargetProperty(fadeOut, nameof(Opacity));
        storyboard.Children.Add(fadeOut);

        var tcs = new TaskCompletionSource<bool>();
        storyboard.Completed += (_, _) => tcs.TrySetResult(true);
        StopCrossfade();
        _crossfade = storyboard;
        storyboard.Begin();

        try
        {
            await tcs.Task.ConfigureAwait(true);
        }
        catch (Exception)
        {
            return;
        }

        if (generation != _crossfadeGeneration)
            return;

        _crossfade = null;
        _frontIsA = !_frontIsA;
        front.Source = null;
        front.Opacity = 0;
        frontHost.Opacity = 0;
        back.Opacity = 1;
        backHost.Opacity = 1;
    }
}
