#nullable enable

using System.Numerics;
using System.Threading;

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.Editor;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

using Windows.Foundation;
using Windows.UI;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Render-only preview surface built on the rendering core. Compiles a <see cref="PresentationSlide"/>
/// to a <see cref="SlideScene"/> and rasterizes it with the shared <see cref="ThumbnailEngine"/>
/// (same compiler + <see cref="SceneSurfaceRenderer"/> as live output), Uniform-letterboxed to the
/// slide aspect (centered artboard, no Viewbox upsample) with an optional safe-area overlay. Reactive: any change to <see cref="Project"/>,
/// <see cref="Slide"/>, <see cref="Intent"/>, or <see cref="VisibleLayerIds"/> recompiles and
/// re-rasterizes. Interactive editor and preview intents use <see cref="SceneCompositor"/> so vector
/// layers stay sharp at the viewport size while raster media decodes at full quality. Thumbnail intent
/// keeps the flat bitmap path for lightweight slide-list tiles. Bump <see cref="RenderRevision"/> when
/// slide geometry mutates in place without changing the bound <see cref="Slide"/> instance.
/// </summary>
public sealed class SceneCanvasView : UserControl
{
    /// <summary>Identifies the <see cref="Project"/> property.</summary>
    public static readonly DependencyProperty ProjectProperty = DependencyProperty.Register(
        nameof(Project), typeof(PresentationProject), typeof(SceneCanvasView), new PropertyMetadata(null, OnRenderInputChanged));

    /// <summary>Identifies the <see cref="Slide"/> property.</summary>
    public static readonly DependencyProperty SlideProperty = DependencyProperty.Register(
        nameof(Slide), typeof(PresentationSlide), typeof(SceneCanvasView), new PropertyMetadata(null, OnRenderInputChanged));

    /// <summary>Identifies the <see cref="Intent"/> property.</summary>
    public static readonly DependencyProperty IntentProperty = DependencyProperty.Register(
        nameof(Intent), typeof(RenderIntent), typeof(SceneCanvasView), new PropertyMetadata(RenderIntent.Preview, OnRenderInputChanged));

    /// <summary>Identifies the <see cref="ShowSafeArea"/> property.</summary>
    public static readonly DependencyProperty ShowSafeAreaProperty = DependencyProperty.Register(
        nameof(ShowSafeArea), typeof(bool), typeof(SceneCanvasView), new PropertyMetadata(false, OnSafeAreaChanged));

    /// <summary>Identifies the <see cref="VisibleLayerIds"/> property.</summary>
    public static readonly DependencyProperty VisibleLayerIdsProperty = DependencyProperty.Register(
        nameof(VisibleLayerIds), typeof(IEnumerable<string>), typeof(SceneCanvasView), new PropertyMetadata(null, OnRenderInputChanged));

    /// <summary>Identifies the <see cref="RenderRevision"/> property.</summary>
    public static readonly DependencyProperty RenderRevisionProperty = DependencyProperty.Register(
        nameof(RenderRevision), typeof(int), typeof(SceneCanvasView), new PropertyMetadata(0, OnRenderInputChanged));

    public static readonly DependencyProperty ShowTransparencyPatternProperty = DependencyProperty.Register(
        nameof(ShowTransparencyPattern),
        typeof(bool),
        typeof(SceneCanvasView),
        new PropertyMetadata(true, OnRenderInputChanged));

    public static readonly DependencyProperty InteractiveGeometryPreviewProperty = DependencyProperty.Register(
        nameof(InteractiveGeometryPreview),
        typeof(bool),
        typeof(SceneCanvasView),
        new PropertyMetadata(false, OnInteractiveGeometryPreviewChanged));

    public static readonly DependencyProperty InteractiveGeometryLayerIdsProperty = DependencyProperty.Register(
        nameof(InteractiveGeometryLayerIds),
        typeof(IEnumerable<string>),
        typeof(SceneCanvasView),
        new PropertyMetadata(null));

    public static readonly DependencyProperty InteractionLayerIdsProperty = DependencyProperty.Register(
        nameof(InteractionLayerIds),
        typeof(IEnumerable<string>),
        typeof(SceneCanvasView),
        new PropertyMetadata(null));

    public static readonly DependencyProperty ArtboardLayoutWidthProperty = DependencyProperty.Register(
        nameof(ArtboardLayoutWidth),
        typeof(double),
        typeof(SceneCanvasView),
        new PropertyMetadata(0d, OnArtboardLayoutSizeChanged));

    public static readonly DependencyProperty ArtboardLayoutHeightProperty = DependencyProperty.Register(
        nameof(ArtboardLayoutHeight),
        typeof(double),
        typeof(SceneCanvasView),
        new PropertyMetadata(0d, OnArtboardLayoutSizeChanged));

    private readonly Grid _canvas = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly Grid _compositionHost = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly Image _image = new()
    {
        Stretch = Stretch.Uniform,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly Border _safeArea = new()
    {
        BorderBrush = new SolidColorBrush(Color.FromArgb(140, 255, 255, 255)),
        BorderThickness = new Thickness(1),
        Visibility = Visibility.Collapsed,
        IsHitTestVisible = false,
    };
    private SceneCompositor? _compositor;
    private GpuDeviceContext? _device;
    private PreloadedSceneImageSource? _preparedImages;
    private SlideScene? _lastScene;
    private SceneDrawOptions _lastDrawOptions;
    private readonly Dictionary<string, GeometryPreviewSnapshot> _previewStartTransforms =
        new(StringComparer.OrdinalIgnoreCase);
    private GeometryPreviewSnapshot? _lastPreviewApplied;
    private SlideLayer? _previewSlideLayer;
    private string[] _cachedPreviewLayerIds = [];
    private HashSet<string>? _visibleLayerIdSet;
    private IEnumerable<string>? _visibleLayerIdsSource;
    private bool _previewPumpActive;
    private int _renderToken;
    private CancellationTokenSource? _renderCts;
    private string _lastCompositionViewportSignature = string.Empty;
    private string? _interactionCompileKey;
    private bool _compositionDirty;
    private bool _compositionRefreshScheduled;
    private double _lockedLayoutWidth;
    private double _lockedLayoutHeight;
    private DipRect? _preferredVisibleTile;

    /// <summary>Initializes the render-only scene canvas.</summary>
    public SceneCanvasView()
    {
        _canvas.Children.Add(_compositionHost);
        _canvas.Children.Add(_image);
        _canvas.Children.Add(_safeArea);

        var root = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        root.Children.Add(_canvas);

        Content = root;
        Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
        Loaded += (_, _) => QueueRender();
        Unloaded += (_, _) =>
        {
            StopPreviewPump();
            CancelRender();
        };
        ActualThemeChanged += (_, _) => QueueRender();
        SizeChanged += (_, _) =>
        {
            SyncCanvasToDisplayedSize(_lastScene?.RenderSize);
            QueueCompositionViewportRefresh();
        };
    }

    /// <summary>
    /// Pins this view to the Uniform artboard box (slide × zoom). Hosts that letterbox inside a
    /// non-matching slot should leave Width/Height unset so <see cref="Microsoft.UI.Xaml.FrameworkElement.ActualWidth"/> is used.
    /// </summary>
    public void ApplyArtboardLayoutSize(double widthDip, double heightDip, DipRect? visibleTile = null)
    {
        (double width, double height) = LastMileRasterBudget.SnapDisplayedArtboardSize(widthDip, heightDip);
        _lockedLayoutWidth = width;
        _lockedLayoutHeight = height;
        if (visibleTile is { Width: > 1, Height: > 1 } tile)
            _preferredVisibleTile = tile;
        XamlLayoutSize.Lock(this, width, height);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        HorizontalContentAlignment = HorizontalAlignment.Left;
        VerticalContentAlignment = VerticalAlignment.Top;
        _canvas.HorizontalAlignment = HorizontalAlignment.Left;
        _canvas.VerticalAlignment = VerticalAlignment.Top;
        _compositionHost.HorizontalAlignment = HorizontalAlignment.Left;
        _compositionHost.VerticalAlignment = VerticalAlignment.Top;
        _image.HorizontalAlignment = HorizontalAlignment.Left;
        _image.VerticalAlignment = VerticalAlignment.Top;
        SyncCanvasToDisplayedSize(_lastScene?.RenderSize);
        PushPreferredLayoutSize(_lastScene?.RenderSize);
        QueueCompositionViewportRefresh();
        InvalidateMeasure();
        InvalidateArrange();
    }

    /// <summary>
    /// When true, pointer-driven geometry changes update a frozen overlay transform while the
    /// layer stays fully inside the last-mile clip; otherwise the overlay re-rasters (REQ-EDT-009).
    /// </summary>
    public bool InteractiveGeometryPreview
    {
        get => (bool)GetValue(InteractiveGeometryPreviewProperty);
        set => SetValue(InteractiveGeometryPreviewProperty, value);
    }

    /// <summary>Layer ids participating in the interactive overlay. Empty when idle.</summary>
    public IEnumerable<string>? InteractiveGeometryLayerIds
    {
        get => (IEnumerable<string>?)GetValue(InteractiveGeometryLayerIdsProperty);
        set => SetValue(InteractiveGeometryLayerIdsProperty, value);
    }

    /// <summary>
    /// Selected layer ids. The editor compiles those nodes, including resolved text, as soon as
    /// selection changes so the interactive overlay can start on the first drag frame (REQ-SEL-066).
    /// </summary>
    public IEnumerable<string>? InteractionLayerIds
    {
        get => (IEnumerable<string>?)GetValue(InteractionLayerIdsProperty);
        set => SetValue(InteractionLayerIdsProperty, value);
    }

    /// <summary>Slide × zoom width in DIPs. Zero lets the view Uniform-letterbox into ActualSize (Themes/Reflow).</summary>
    public double ArtboardLayoutWidth
    {
        get => (double)GetValue(ArtboardLayoutWidthProperty);
        set => SetValue(ArtboardLayoutWidthProperty, value);
    }

    /// <summary>Slide × zoom height in DIPs.</summary>
    public double ArtboardLayoutHeight
    {
        get => (double)GetValue(ArtboardLayoutHeightProperty);
        set => SetValue(ArtboardLayoutHeightProperty, value);
    }

    private static void OnArtboardLayoutSizeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (SceneCanvasView)d;
        if (view.ArtboardLayoutWidth > 1 && view.ArtboardLayoutHeight > 1)
            view.ApplyArtboardLayoutSize(view.ArtboardLayoutWidth, view.ArtboardLayoutHeight);
    }

    /// <summary>Presentation project providing theme resolution.</summary>
    public PresentationProject? Project
    {
        get => (PresentationProject?)GetValue(ProjectProperty);
        set => SetValue(ProjectProperty, value);
    }

    /// <summary>Slide to render.</summary>
    public PresentationSlide? Slide
    {
        get => (PresentationSlide?)GetValue(SlideProperty);
        set => SetValue(SlideProperty, value);
    }

    /// <summary>Render intent (defaults to Preview).</summary>
    public RenderIntent Intent
    {
        get => (RenderIntent)GetValue(IntentProperty);
        set => SetValue(IntentProperty, value);
    }

    /// <summary>Whether to draw the title/action safe-area guide.</summary>
    public bool ShowSafeArea
    {
        get => (bool)GetValue(ShowSafeAreaProperty);
        set => SetValue(ShowSafeAreaProperty, value);
    }

    /// <summary>Optional set of layer ids to render (for Looks/visibility filtering).</summary>
    public IEnumerable<string>? VisibleLayerIds
    {
        get => (IEnumerable<string>?)GetValue(VisibleLayerIdsProperty);
        set => SetValue(VisibleLayerIdsProperty, value);
    }

    /// <summary>Bump to re-render when slide content mutates without changing the <see cref="Slide"/> reference.</summary>
    public int RenderRevision
    {
        get => (int)GetValue(RenderRevisionProperty);
        set => SetValue(RenderRevisionProperty, value);
    }

    /// <summary>
    /// Editor-only layer id whose glyphs are left out of this raster while in-place text edit is open.
    /// The document string is unchanged; the host draws that string in the layer box.
    /// </summary>
    public string? SuppressedTextLayerId
    {
        get => (string?)GetValue(SuppressedTextLayerIdProperty);
        set => SetValue(SuppressedTextLayerIdProperty, value);
    }

    public static readonly DependencyProperty SuppressedTextLayerIdProperty = DependencyProperty.Register(
        nameof(SuppressedTextLayerId),
        typeof(string),
        typeof(SceneCanvasView),
        new PropertyMetadata(null, OnRenderInputChanged));

    /// <summary>
    /// When false, transparent slide areas stay alpha so a host checkerboard can show through.
    /// </summary>
    public bool ShowTransparencyPattern
    {
        get => (bool)GetValue(ShowTransparencyPatternProperty);
        set => SetValue(ShowTransparencyPatternProperty, value);
    }

    private SceneDrawOptions ApplyHostTransparencyOptions(SceneDrawOptions options)
    {
        options = options.WithTransparencyPattern(ShowTransparencyPattern);
        if (ShowTransparencyPattern)
            options = options.WithCheckerboardPatternFill(ThemeTransparencyPaper.ResolvePatternCellColor(this));
        return options;
    }

    /// <summary>
    /// Clones the slide for the editor raster and clears one text layer so its glyphs are not painted
    /// under the in-place editor. The live document is not modified.
    /// </summary>
    private PresentationSlide SlideForEditorRaster(PresentationSlide slide)
    {
        if (Intent != RenderIntent.Editor || string.IsNullOrWhiteSpace(SuppressedTextLayerId))
            return slide;

        PresentationSlide? clone = PresentationModelUtilities.DeepClone(slide);
        if (clone == null)
            return slide;

        TextLayer? layer = clone.Layers.OfType<TextLayer>().FirstOrDefault(candidate =>
            string.Equals(candidate.Id, SuppressedTextLayerId, StringComparison.OrdinalIgnoreCase));
        if (layer == null)
            return slide;

        PresentationModelUtilities.ApplyTextLayerContent(clone, layer, string.Empty);
        return clone;
    }

    private static void OnRenderInputChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (SceneCanvasView)d;
        if (e.Property == RenderRevisionProperty
            && view.InteractiveGeometryPreview
            && view._compositor?.IsInteractivePreviewActive == true)
        {
            // Paint/geometry fields (corner radius, fill/stroke opacity) mutate the slide in place
            // without changing the transform snapshot, so rebake the overlay instead of affine nudge.
            if (!view.TryRerasterInteractiveOverlay())
                view.UpdateInteractivePreviewFromSlide();
            return;
        }

        if (e.Property == RenderRevisionProperty && view.CanUseCompositionRefresh())
        {
            view.MarkCompositionDirty();
            return;
        }

        view.QueueRender();
    }

    private static void OnInteractiveGeometryPreviewChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (SceneCanvasView)d;
        if (view.InteractiveGeometryPreview)
        {
            view.TryStartInteractivePreview();
            view.StartPreviewPump();
            return;
        }

        view.StopPreviewPump();
        view._compositor?.EndInteractiveLayerPreview();
        view._previewStartTransforms.Clear();
        view._previewSlideLayer = null;
        view._lastPreviewApplied = null;
        view._cachedPreviewLayerIds = [];
        if (view.CanUseCompositionRefresh())
            view.RefreshCompositionFromSlide();
        else
            view.QueueRender();
    }

    private bool CanUseCompositionRefresh() =>
        UsesCompositionSurface(Intent)
        && Slide is not null
        && _compositor?.IsAttached == true
        && _preparedImages is not null;

    private static void OnSafeAreaChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var view = (SceneCanvasView)d;
        view._safeArea.Visibility = view.ShowSafeArea ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Cancels in-flight raster work and releases the rendered image before another page (for example the
    /// Show page) attaches its own GPU surfaces on the shared Win2D device. Called from the owning page's
    /// <c>OnNavigatedFrom</c> so editor/theme/reflow GPU work stops before Show output composition starts.
    /// </summary>
    public void TeardownForNavigation()
    {
        CancelRender();
        StopPreviewPump();
        _image.Source = null;
        _compositor?.Detach();
        _device?.Dispose();
        _device = null;
        _compositor = null;
        _preparedImages?.Dispose();
        _preparedImages = null;
        _lastScene = null;
        _interactionCompileKey = null;
        _previewStartTransforms.Clear();
        _previewSlideLayer = null;
        _lastPreviewApplied = null;
        _cachedPreviewLayerIds = [];
    }

    private void CancelRender()
    {
        _renderToken++;
        _renderCts?.Cancel();
        _renderCts = null;
    }

    private void QueueRender()
    {
        _compositionDirty = false;
        _compositionRefreshScheduled = false;
        int token = ++_renderToken;
        _renderCts?.Cancel();
        var cts = new CancellationTokenSource();
        _renderCts = cts;
        _lastCompositionViewportSignature = string.Empty;
        _ = RenderAsync(token, cts.Token);
    }

    private void MarkCompositionDirty()
    {
        _compositionDirty = true;
        if (_compositionRefreshScheduled)
            return;

        _compositionRefreshScheduled = true;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Normal, ProcessCompositionDirty);
    }

    private void ProcessCompositionDirty()
    {
        _compositionRefreshScheduled = false;
        if (!_compositionDirty)
            return;

        _compositionDirty = false;
        RefreshCompositionFromSlide();

        if (_compositionDirty)
            MarkCompositionDirty();
    }

    private void RefreshCompositionFromSlide()
    {
        if (!CanUseCompositionRefresh())
            return;

        if (InteractiveGeometryPreview && _compositor?.IsInteractivePreviewActive == true)
        {
            UpdateInteractivePreviewFromSlide();
            return;
        }

        try
        {
            ThumbnailEngine engine = GetThumbnailEngine();
            PresentationSlide renderSlide = SlideForEditorRaster(Slide!);
            (SlideScene scene, SceneDrawOptions options) = engine.PrepareSceneCompositionRefresh(
                Project,
                renderSlide,
                Intent,
                ResolveVisibleLayerIdSet(),
                isDarkTheme: SlideCheckerboardTone.UseDarkCheckerboard(Slide));
            options = ApplyHostTransparencyOptions(options);
            _lastCompositionViewportSignature = BuildCompositionViewportSignature();
            _lastScene = scene;
            _lastDrawOptions = options;
            PushPreferredLayoutSize(_lastScene?.RenderSize);
            _compositor!.Render(scene, _preparedImages, options);
            if (InteractiveGeometryPreview)
                TryStartInteractivePreview();
        }
        catch (Exception)
        {
        }
    }

    private void QueueCompositionViewportRefresh()
    {
        if (!UsesCompositionSurface(Intent) || Slide is null)
            return;

        string signature = BuildCompositionViewportSignature();
        if (signature == _lastCompositionViewportSignature)
            return;

        _lastCompositionViewportSignature = signature;
        _ = RefreshCompositionViewportAsync();
    }

    private string BuildCompositionViewportSignature()
    {
        double width = Math.Max(1, ResolveHostWidth());
        double height = Math.Max(1, ResolveHostHeight());
        double scale = XamlRoot?.RasterizationScale ?? 1.0;
        DipRect tile = ResolveVisibleArtboardTile();
        return $"{width:F0}x{height:F0}:{tile.X:F0},{tile.Y:F0},{tile.Width:F0}x{tile.Height:F0}@{scale:F2}";
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (ArtboardLayoutWidth > 1 && ArtboardLayoutHeight > 1)
            return base.MeasureOverride(new Size(ArtboardLayoutWidth, ArtboardLayoutHeight));
        if (_lockedLayoutWidth > 1 && _lockedLayoutHeight > 1)
            return base.MeasureOverride(new Size(_lockedLayoutWidth, _lockedLayoutHeight));

        return base.MeasureOverride(availableSize);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (ArtboardLayoutWidth > 1 && ArtboardLayoutHeight > 1)
            return base.ArrangeOverride(new Size(ArtboardLayoutWidth, ArtboardLayoutHeight));
        if (_lockedLayoutWidth > 1 && _lockedLayoutHeight > 1)
            return base.ArrangeOverride(new Size(_lockedLayoutWidth, _lockedLayoutHeight));

        return base.ArrangeOverride(finalSize);
    }

    /// <summary>
    /// Size the inner canvas to the on-screen artboard (Uniform letterbox of the slide into this view)
    /// so composition rasters at displayed DIPs × DPI. Center the artboard in leftover space instead
    /// of wrapping a document-sized canvas in a Viewbox (REQ-RND-037, REQ-RND-038).
    /// </summary>
    private void SyncCanvasToDisplayedSize(PixelSize? sceneSize)
    {
        if (sceneSize is not { } size || !size.IsConfigured)
            return;

        double viewW = ResolveHostWidth();
        double viewH = ResolveHostHeight();
        (double canvasW, double canvasH) = viewW > 1 && viewH > 1
            ? LastMileRasterBudget.ResolveDisplayedArtboardSize(size, viewW, viewH)
            : (Math.Max(1, size.Width), Math.Max(1, size.Height));
        (canvasW, canvasH) = LastMileRasterBudget.SnapDisplayedArtboardSize(canvasW, canvasH);

        _canvas.MaxWidth = double.PositiveInfinity;
        _canvas.MaxHeight = double.PositiveInfinity;
        _canvas.MinWidth = 0;
        _canvas.MinHeight = 0;
        _compositionHost.MaxWidth = double.PositiveInfinity;
        _compositionHost.MaxHeight = double.PositiveInfinity;
        _compositionHost.MinWidth = 0;
        _compositionHost.MinHeight = 0;

        if (Math.Abs(_canvas.Width - canvasW) > 0.5 || Math.Abs(_canvas.Height - canvasH) > 0.5)
        {
            _canvas.Width = canvasW;
            _canvas.Height = canvasH;
        }

        _canvas.MinWidth = canvasW;
        _canvas.MinHeight = canvasH;
        _canvas.MaxWidth = canvasW;
        _canvas.MaxHeight = canvasH;

        if (Math.Abs(_compositionHost.Width - canvasW) > 0.5
            || Math.Abs(_compositionHost.Height - canvasH) > 0.5
            || double.IsNaN(_compositionHost.Width)
            || double.IsNaN(_compositionHost.Height))
        {
            _compositionHost.Width = canvasW;
            _compositionHost.Height = canvasH;
        }

        _compositionHost.MinWidth = canvasW;
        _compositionHost.MinHeight = canvasH;
        _compositionHost.MaxWidth = canvasW;
        _compositionHost.MaxHeight = canvasH;
        _image.Width = canvasW;
        _image.Height = canvasH;
    }

    private double ResolveHostWidth()
    {
        if (ArtboardLayoutWidth > 1)
            return ArtboardLayoutWidth;
        if (_lockedLayoutWidth > 1)
            return _lockedLayoutWidth;
        if (!double.IsNaN(Width) && Width > 1)
            return Width;
        return ActualWidth;
    }

    private double ResolveHostHeight()
    {
        if (ArtboardLayoutHeight > 1)
            return ArtboardLayoutHeight;
        if (_lockedLayoutHeight > 1)
            return _lockedLayoutHeight;
        if (!double.IsNaN(Height) && Height > 1)
            return Height;
        return ActualHeight;
    }

    private void PushPreferredLayoutSize(PixelSize? sceneSize)
    {
        if (_compositor is null)
            return;

        double width = ResolveHostWidth();
        double height = ResolveHostHeight();
        if (sceneSize is { IsConfigured: true } size && width > 1 && height > 1)
        {
            (width, height) = LastMileRasterBudget.ResolveDisplayedArtboardSize(size, width, height);
            (width, height) = LastMileRasterBudget.SnapDisplayedArtboardSize(width, height);
        }

        _compositor.PreferredLayoutDip = new Vector2((float)Math.Max(1, width), (float)Math.Max(1, height));
        _compositor.PreferredVisibleTile = ResolveVisibleArtboardTile();
    }

    private DipRect ResolveVisibleArtboardTile()
    {
        if (_preferredVisibleTile is { Width: > 1, Height: > 1 } preferred)
            return preferred;

        double width = Math.Max(1, ResolveHostWidth());
        double height = Math.Max(1, ResolveHostHeight());
        FrameworkElement? clipHost = FindViewportClipHost();
        if (clipHost is null || !IsLoaded)
            return new DipRect(0, 0, width, height);

        try
        {
            GeneralTransform toHost = TransformToVisual(clipHost);
            Rect inHost = toHost.TransformBounds(new Rect(0, 0, width, height));
            var hostBounds = new Rect(0, 0, Math.Max(1, clipHost.ActualWidth), Math.Max(1, clipHost.ActualHeight));
            inHost.Intersect(hostBounds);
            if (inHost.IsEmpty || inHost.Width < 1 || inHost.Height < 1)
                return new DipRect(0, 0, width, height);

            GeneralTransform fromHost = clipHost.TransformToVisual(this);
            Rect visible = fromHost.TransformBounds(inHost);
            visible.Intersect(new Rect(0, 0, width, height));
            if (visible.IsEmpty || visible.Width < 1 || visible.Height < 1)
                return new DipRect(0, 0, width, height);

            return new DipRect(
                Math.Max(0, Math.Floor(visible.X)),
                Math.Max(0, Math.Floor(visible.Y)),
                Math.Max(1, Math.Ceiling(visible.Width)),
                Math.Max(1, Math.Ceiling(visible.Height)));
        }
        catch (Exception)
        {
            return new DipRect(0, 0, width, height);
        }
    }

    private FrameworkElement? FindViewportClipHost()
    {
        double width = ResolveHostWidth();
        double height = ResolveHostHeight();
        DependencyObject? current = VisualTreeHelper.GetParent(this);
        while (current is FrameworkElement element)
        {
            if (element.ActualWidth > 1
                && element.ActualHeight > 1
                && (element.ActualWidth + 8 < width || element.ActualHeight + 8 < height))
            {
                return element;
            }

            current = VisualTreeHelper.GetParent(element);
        }

        return null;
    }

    private async Task RefreshCompositionViewportAsync()
    {
        if (_compositor is null || _preparedImages is null || Slide is null)
            return;

        _compositor.EndInteractiveLayerPreview();
        RefreshCompositionFromSlide();
        await Task.CompletedTask;
    }

    private async Task RenderAsync(int token, CancellationToken cancellationToken)
    {
        PresentationSlide? slide = Slide;
        if (slide == null)
        {
            _image.Source = null;
            _image.Visibility = Visibility.Collapsed;
            _compositionHost.Visibility = Visibility.Collapsed;
            return;
        }

        ThumbnailEngine engine = GetThumbnailEngine();
        PresentationSlide renderSlide = SlideForEditorRaster(slide);

        try
        {
            if (UsesCompositionSurface(Intent))
            {
                await RenderCompositionAsync(engine, renderSlide, token, cancellationToken).ConfigureAwait(true);
                return;
            }

            await RenderFlatAsync(engine, renderSlide, token, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _ = ex;
            if (token == _renderToken)
            {
                _image.Source = null;
                _image.Visibility = Visibility.Collapsed;
            }
        }
    }

    private async Task RenderCompositionAsync(
        ThumbnailEngine engine,
        PresentationSlide slide,
        int token,
        CancellationToken cancellationToken)
    {
        (SlideScene scene, PreloadedSceneImageSource images, SceneDrawOptions options) =
            await engine.PrepareSceneRenderAsync(
                Project,
                slide,
                Intent,
                VisibleLayerIds?.ToArray(),
                isDarkTheme: SlideCheckerboardTone.UseDarkCheckerboard(slide),
                cancellationToken: cancellationToken).ConfigureAwait(true);
        options = ApplyHostTransparencyOptions(options);

        if (token != _renderToken || cancellationToken.IsCancellationRequested)
        {
            images.Dispose();
            return;
        }

        _preparedImages?.Dispose();
        _preparedImages = images;

        EnsureCompositorAttached();
        SyncCanvasToDisplayedSize(scene.RenderSize);
        UpdateSafeAreaInsets();
        _image.Visibility = Visibility.Collapsed;
        _image.Source = null;
        _compositionHost.Visibility = Visibility.Visible;

        _lastCompositionViewportSignature = BuildCompositionViewportSignature();
        _lastScene = scene;
        _lastDrawOptions = options;
        PushPreferredLayoutSize(scene.RenderSize);
        _compositor?.Render(scene, images, options);
        if (InteractiveGeometryPreview)
            TryStartInteractivePreview();
    }

    private async Task RenderFlatAsync(
        ThumbnailEngine engine,
        PresentationSlide slide,
        int token,
        CancellationToken cancellationToken)
    {
        PixelSize? targetRasterSize = null;
        if (Intent == RenderIntent.Thumbnail && TryGetViewportPixels(out PixelSize viewportPixels))
            targetRasterSize = SlideSceneFitter.ResolveUniformContentSize(
                new PixelSize(Math.Max(1, (int)_canvas.Width), Math.Max(1, (int)_canvas.Height)),
                viewportPixels);

        (Microsoft.UI.Xaml.Media.Imaging.SoftwareBitmapSource image, PixelSize size) = targetRasterSize is { } target
            ? await RenderFlatSizedAsync(engine, slide, target, cancellationToken).ConfigureAwait(true)
            : await engine.RenderSlideSizedAsync(
                Project,
                slide,
                Intent,
                VisibleLayerIds?.ToArray(),
                isDarkTheme: SlideCheckerboardTone.UseDarkCheckerboard(slide),
                cancellationToken: cancellationToken).ConfigureAwait(true);

        if (token != _renderToken || cancellationToken.IsCancellationRequested)
            return;

        PixelSize artboardScene = _lastScene?.RenderSize is { IsConfigured: true } configured
            ? configured
            : size;
        SyncCanvasToDisplayedSize(artboardScene);
        UpdateSafeAreaInsets();
        _compositionHost.Visibility = Visibility.Collapsed;
        _image.Visibility = Visibility.Visible;
        _image.Source = image;
    }

    private async Task<(Microsoft.UI.Xaml.Media.Imaging.SoftwareBitmapSource Image, PixelSize Size)> RenderFlatSizedAsync(
        ThumbnailEngine engine,
        PresentationSlide slide,
        PixelSize targetRasterSize,
        CancellationToken cancellationToken)
    {
        Microsoft.UI.Xaml.Media.Imaging.SoftwareBitmapSource image = await engine.RenderSlideAsync(
            Project,
            slide,
            Intent,
            VisibleLayerIds?.ToArray(),
            isDarkTheme: SlideCheckerboardTone.UseDarkCheckerboard(slide),
            targetRasterSize: targetRasterSize,
            cancellationToken: cancellationToken).ConfigureAwait(true);
        return (image, targetRasterSize);
    }

    private void EnsureCompositorAttached()
    {
        if (_compositor is not null && _compositor.IsAttached)
            return;

        _device?.Dispose();
        _compositor?.Dispose();
        _device = new GpuDeviceContext(ElementCompositionPreview.GetElementVisual(_compositionHost).Compositor);
        _compositor = new SceneCompositor(_device);
        _compositor.Attach(_compositionHost);
    }

    private bool TryGetViewportPixels(out PixelSize viewportPixels)
    {
        double width = ResolveHostWidth();
        double height = ResolveHostHeight();
        if (width <= 0 || height <= 0)
        {
            viewportPixels = PixelSize.Unconfigured;
            return false;
        }

        double scale = XamlRoot?.RasterizationScale ?? 1.0;
        viewportPixels = new PixelSize(
            Math.Max(1, (int)Math.Round(width * scale)),
            Math.Max(1, (int)Math.Round(height * scale)));
        return true;
    }

    private void UpdateSafeAreaInsets()
    {
        double insetX = _canvas.Width * 0.05;
        double insetY = _canvas.Height * 0.05;
        _safeArea.Margin = new Thickness(insetX, insetY, insetX, insetY);
    }

    private static bool UsesCompositionSurface(RenderIntent intent) =>
        intent is RenderIntent.Editor or RenderIntent.Preview;

    private void StartPreviewPump()
    {
        if (_previewPumpActive)
            return;

        _previewPumpActive = true;
        CompositionTarget.Rendering += OnPreviewRendering;
    }

    private void StopPreviewPump()
    {
        if (!_previewPumpActive)
            return;

        _previewPumpActive = false;
        CompositionTarget.Rendering -= OnPreviewRendering;
    }

    private void OnPreviewRendering(object? sender, object e)
    {
        if (!InteractiveGeometryPreview)
        {
            StopPreviewPump();
            return;
        }

        if (_compositor?.IsInteractivePreviewActive != true)
        {
            TryStartInteractivePreview();
            return;
        }

        UpdateInteractivePreviewFromSlide();
    }

    /// <summary>
    /// Compiles the current slide when a drag is about to show the overlay and the stored
    /// scene is missing a selected layer. Selection does not call this. The compile does not
    /// rasterize, and it does not start while the opening render has not stored its scene
    /// (REQ-SEL-066).
    /// </summary>
    private void EnsureEditorSceneForInteraction(IEnumerable<string>? extraLayerIds = null)
    {
        if (Intent != RenderIntent.Editor || Slide is null)
            return;

        string[] ids = ReadLayerIds(InteractionLayerIds)
            .Concat(ReadLayerIds(extraLayerIds))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (ids.Length == 0)
            ids = ReadLayerIds(InteractiveGeometryLayerIds);
        if (ids.Length == 0 || SceneCoversLayers(_lastScene, ids))
            return;

        // The opening render will store the scene. A second compile here blocks the press.
        if (_lastScene is null && _renderCts is not null)
            return;

        string compileKey = Slide.Id + "\n" + string.Join("\n", ids);
        if (string.Equals(compileKey, _interactionCompileKey, StringComparison.Ordinal))
            return;

        _interactionCompileKey = compileKey;

        try
        {
            ThumbnailEngine engine = GetThumbnailEngine();
            PresentationSlide renderSlide = SlideForEditorRaster(Slide);
            (SlideScene scene, SceneDrawOptions options) = engine.PrepareSceneCompositionRefresh(
                Project,
                renderSlide,
                Intent,
                ResolveVisibleLayerIdSet(),
                isDarkTheme: SlideCheckerboardTone.UseDarkCheckerboard(Slide));
            options = ApplyHostTransparencyOptions(options);
            _lastScene = scene;
            _lastDrawOptions = options;
        }
        catch (Exception)
        {
            _interactionCompileKey = null;
        }
    }

    private static string[] ReadLayerIds(IEnumerable<string>? ids)
    {
        if (ids is null)
            return [];

        return ids
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static bool SceneCoversLayers(SlideScene? scene, IReadOnlyList<string> layerIds)
    {
        if (scene is null)
            return false;

        foreach (string layerId in layerIds)
        {
            if (ScenePaintClassification.FindNodeById(scene, layerId) is null)
                return false;
        }

        return true;
    }

    private void TryStartInteractivePreview()
    {
        if (Intent == RenderIntent.Editor)
            EnsureEditorSceneForInteraction(InteractiveGeometryLayerIds);

        if (!InteractiveGeometryPreview
            || _compositor?.IsAttached != true
            || _compositor.IsInteractivePreviewActive
            || _lastScene is null
            || Slide is null)
        {
            return;
        }

        CachePreviewLayerIds();
        HashSet<string> overlayIds = CollectPreviewSubtreeIds(_lastScene, _cachedPreviewLayerIds);
        if (overlayIds.Count == 0)
            return;

        (HashSet<string> belowIds, HashSet<string> aboveIds) = PartitionStationaryIds(_lastScene, overlayIds);
        if (!_compositor.TryBeginInteractiveLayerPreview(
            _lastScene,
            _preparedImages,
            _lastDrawOptions,
            belowIds,
            overlayIds,
            aboveIds))
        {
            return;
        }

        CapturePreviewStartTransforms(overlayIds);
        _lastPreviewApplied = null;
        BindPreviewSlideLayer();
        UpdateInteractivePreviewFromSlide();
    }

    private void UpdateInteractivePreviewFromSlide()
    {
        if (_compositor?.IsInteractivePreviewActive != true || Slide is null)
            return;

        if (_cachedPreviewLayerIds.Length == 0)
            CachePreviewLayerIds();
        if (_cachedPreviewLayerIds.Length == 0)
            return;

        SlideLayer? layer = _previewSlideLayer;
        if (layer is null
            || !string.Equals(layer.Id, _cachedPreviewLayerIds[0], StringComparison.OrdinalIgnoreCase))
        {
            BindPreviewSlideLayer();
            layer = _previewSlideLayer;
        }

        if (layer?.Transform is not LayerTransformModel current)
            return;

        if (!_previewStartTransforms.TryGetValue(layer.Id, out GeometryPreviewSnapshot start))
            return;

        var preview = new GeometryPreviewSnapshot(
            current.X,
            current.Y,
            current.Width,
            current.Height,
            current.Rotation,
            current.Opacity);
        if (_lastPreviewApplied == preview)
            return;

        if (OverlayRequiresVectorReraster(start, preview))
        {
            if (!TryRerasterInteractiveOverlay())
                return;

            _lastPreviewApplied = preview;
            return;
        }

        _lastPreviewApplied = preview;
        Matrix3x2 delta = _cachedPreviewLayerIds.Length == 1
            ? ChurchPresenter.Services.Editor.InteractiveGeometryPreview.CreateFrameDelta(start, preview)
            : ChurchPresenter.Services.Editor.InteractiveGeometryPreview.CreateTranslation(
                current.X - start.X,
                current.Y - start.Y);
        float opacityScale = ChurchPresenter.Services.Editor.InteractiveGeometryPreview.OpacityScale(
            start.Opacity,
            current.Opacity);
        _compositor.UpdateInteractiveLayerPreview(delta, opacityScale);
    }

    private bool OverlayRequiresVectorReraster(in GeometryPreviewSnapshot start, in GeometryPreviewSnapshot preview)
    {
        GeometryPreviewClip clip = ResolvePreviewRasterClip();
        if (ChurchPresenter.Services.Editor.InteractiveGeometryPreview.RequiresVectorReraster(start, preview, clip))
            return true;

        if (_cachedPreviewLayerIds.Length < 2 || Slide is null)
            return false;

        for (int i = 1; i < _cachedPreviewLayerIds.Length; i++)
        {
            string id = _cachedPreviewLayerIds[i];
            if (!_previewStartTransforms.TryGetValue(id, out GeometryPreviewSnapshot overlayStart))
                continue;

            SlideLayer? overlayLayer = Slide.Layers.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase));
            if (overlayLayer?.Transform is not LayerTransformModel transform)
                continue;

            var overlayPreview = new GeometryPreviewSnapshot(
                transform.X,
                transform.Y,
                transform.Width,
                transform.Height,
                transform.Rotation,
                transform.Opacity);
            if (ChurchPresenter.Services.Editor.InteractiveGeometryPreview.RequiresVectorReraster(overlayStart, overlayPreview, clip))
                return true;
        }

        return false;
    }

    private GeometryPreviewClip ResolvePreviewRasterClip()
    {
        if (_lastScene is not { RenderSize.Width: > 0, RenderSize.Height: > 0 } scene)
            return GeometryPreviewClip.Unspecified;

        PixelSize native = scene.RenderSize;
        double layoutW = ResolveHostWidth();
        double zoom = native.Width > 0 && layoutW > 1 ? layoutW / native.Width : 1.0;
        DipRect visible = ResolveVisibleArtboardTile();
        double docX = zoom > 0 ? visible.X / zoom : 0;
        double docY = zoom > 0 ? visible.Y / zoom : 0;
        double docW = zoom > 0 ? visible.Width / zoom : native.Width;
        double docH = zoom > 0 ? visible.Height / zoom : native.Height;
        double left = Math.Max(0, docX);
        double top = Math.Max(0, docY);
        double right = Math.Min(native.Width, docX + docW);
        double bottom = Math.Min(native.Height, docY + docH);
        double width = right - left;
        double height = bottom - top;
        if (width < 1 || height < 1)
            return new GeometryPreviewClip(0, 0, native.Width, native.Height);

        return new GeometryPreviewClip(left, top, width, height);
    }

    private bool TryRerasterInteractiveOverlay()
    {
        if (_compositor?.IsInteractivePreviewActive != true || Slide is null)
            return false;

        try
        {
            ThumbnailEngine engine = GetThumbnailEngine();
            PresentationSlide renderSlide = SlideForEditorRaster(Slide);
            (SlideScene scene, SceneDrawOptions options) = engine.PrepareSceneCompositionRefresh(
                Project,
                renderSlide,
                Intent,
                ResolveVisibleLayerIdSet(),
                isDarkTheme: SlideCheckerboardTone.UseDarkCheckerboard(Slide));
            options = ApplyHostTransparencyOptions(options);
            if (!_compositor.RefreshInteractiveOverlay(scene, _preparedImages, options))
                return false;

            RebakePreviewStartTransforms(scene);
            if (_previewSlideLayer?.Transform is LayerTransformModel transform)
            {
                _lastPreviewApplied = new GeometryPreviewSnapshot(
                    transform.X,
                    transform.Y,
                    transform.Width,
                    transform.Height,
                    transform.Rotation,
                    transform.Opacity);
            }

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void RebakePreviewStartTransforms(SlideScene scene)
    {
        foreach (SlideSceneNode node in ScenePaintClassification.EnumerateNodes(scene))
        {
            if (!_previewStartTransforms.ContainsKey(node.Id))
                continue;

            SceneNodeTransform transform = node.Transform;
            _previewStartTransforms[node.Id] = new GeometryPreviewSnapshot(
                transform.X,
                transform.Y,
                transform.Width,
                transform.Height,
                transform.Rotation,
                transform.Opacity);
        }
    }

    private IReadOnlyCollection<string>? ResolveVisibleLayerIdSet()
    {
        IEnumerable<string>? ids = VisibleLayerIds;
        if (ids is null)
            return null;

        if (ReferenceEquals(ids, _visibleLayerIdsSource) && _visibleLayerIdSet is not null)
            return _visibleLayerIdSet;

        _visibleLayerIdsSource = ids;
        _visibleLayerIdSet = ids as HashSet<string> ?? ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return _visibleLayerIdSet;
    }

    private void CachePreviewLayerIds()
    {
        if (InteractiveGeometryLayerIds is null)
        {
            _cachedPreviewLayerIds = [];
            return;
        }

        _cachedPreviewLayerIds = InteractiveGeometryLayerIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private void BindPreviewSlideLayer()
    {
        _previewSlideLayer = null;
        if (Slide is null || _cachedPreviewLayerIds.Length == 0)
            return;

        string layerId = _cachedPreviewLayerIds[0];
        _previewSlideLayer = Slide.Layers.FirstOrDefault(candidate =>
            string.Equals(candidate.Id, layerId, StringComparison.OrdinalIgnoreCase));
    }

    private void CapturePreviewStartTransforms(HashSet<string> overlayIds)
    {
        _previewStartTransforms.Clear();
        if (_lastScene is null)
            return;

        foreach (SlideSceneNode node in ScenePaintClassification.EnumerateNodes(_lastScene))
        {
            if (!overlayIds.Contains(node.Id))
                continue;

            SceneNodeTransform transform = node.Transform;
            _previewStartTransforms[node.Id] = new GeometryPreviewSnapshot(
                transform.X,
                transform.Y,
                transform.Width,
                transform.Height,
                transform.Rotation,
                transform.Opacity);
        }
    }

    private static HashSet<string> CollectPreviewSubtreeIds(SlideScene scene, IEnumerable<string>? layerIds)
    {
        var overlayIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (layerIds is null)
            return overlayIds;

        foreach (string layerId in layerIds)
        {
            SlideSceneNode? node = ScenePaintClassification.FindNodeById(scene, layerId);
            if (node is null)
                continue;

            CollectSubtreeIds(node, overlayIds);
        }

        return overlayIds;
    }

    private static (HashSet<string> Below, HashSet<string> Above) PartitionStationaryIds(
        SlideScene scene,
        HashSet<string> overlayIds)
    {
        var below = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var above = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<SlideSceneNode> ordered = ScenePaintClassification.EnumeratePaintableNodes(scene).ToList();
        int first = ordered.FindIndex(node => overlayIds.Contains(node.Id));
        int last = ordered.FindLastIndex(node => overlayIds.Contains(node.Id));
        if (first < 0)
            return (below, above);

        bool contiguous = true;
        for (int i = first; i <= last; i++)
        {
            if (!overlayIds.Contains(ordered[i].Id))
            {
                contiguous = false;
                break;
            }
        }

        if (!contiguous)
        {
            foreach (SlideSceneNode node in ScenePaintClassification.EnumerateNodes(scene))
            {
                if (!overlayIds.Contains(node.Id))
                    below.Add(node.Id);
            }

            return (below, above);
        }

        for (int i = 0; i < ordered.Count; i++)
        {
            if (overlayIds.Contains(ordered[i].Id))
                continue;

            SlideSceneNode? root = ScenePaintClassification.FindNodeById(scene, ordered[i].Id);
            if (root is null)
                continue;

            if (i < first)
                CollectSubtreeIds(root, below);
            else
                CollectSubtreeIds(root, above);
        }

        return (below, above);
    }

    private static void CollectSubtreeIds(SlideSceneNode node, HashSet<string> ids)
    {
        ids.Add(node.Id);
        if (node is not GroupSceneNode group)
            return;

        foreach (SlideSceneNode child in group.Children)
            CollectSubtreeIds(child, ids);
    }

    private static ThumbnailEngine GetThumbnailEngine() =>
        App.Services?.GetService<ThumbnailEngine>()
        ?? throw new InvalidOperationException("ThumbnailEngine is not registered.");
}
