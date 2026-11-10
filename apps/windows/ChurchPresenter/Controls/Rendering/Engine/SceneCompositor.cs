#nullable enable

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls;
using ChurchPresenter.Services.Editor;

using Microsoft.Graphics.Canvas.UI.Composition;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

using System.Numerics;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Viewport-sized composition host for interactive editor and preview surfaces. Renders vector
/// geometry at the host pixel size and composites full-quality raster media in z-order via the
/// shared <see cref="SceneSurfaceRenderer"/>.
/// </summary>
public sealed class SceneCompositor : IDisposable
{
    private readonly SceneSurfaceRenderer _renderer;
    private FrameworkElement? _hostElement;
    private ContainerVisual? _rootVisual;
    private SpriteVisual? _sceneVisual;
    private SpriteVisual? _previewVisual;
    private SpriteVisual? _aboveVisual;
    private SlideScene? _previewScene;
    private HashSet<string>? _overlayIds;
    private bool _interactivePreviewActive;
    private bool _isDetached;

    /// <summary>Initializes a compositor over a shared GPU device context.</summary>
    public SceneCompositor(GpuDeviceContext device)
    {
        ArgumentNullException.ThrowIfNull(device);
        _renderer = new SceneSurfaceRenderer(device);
        Device = device;
    }

    /// <summary>Shared GPU device context backing this compositor.</summary>
    public GpuDeviceContext Device { get; }

    /// <summary>Whether the compositor is attached to a XAML host element.</summary>
    public bool IsAttached => _rootVisual != null && !_isDetached;

    /// <summary>Whether an interactive overlay transform preview is currently showing.</summary>
    public bool IsInteractivePreviewActive => _interactivePreviewActive && !_isDetached;

    public Vector2? PreferredLayoutDip { get; set; }

    /// <summary>Visible Figma-style crop of the zoomed artboard, in artboard-local DIPs.</summary>
    public DipRect? PreferredVisibleTile { get; set; }

    /// <summary>Attaches the composition tree to a XAML host element.</summary>
    public void Attach(FrameworkElement hostElement)
    {
        ArgumentNullException.ThrowIfNull(hostElement);
        _isDetached = false;
        _hostElement = hostElement;

        if (_rootVisual != null)
        {
            ElementCompositionPreview.SetElementChildVisual(hostElement, _rootVisual);
            return;
        }

        Compositor compositor = ElementCompositionPreview.GetElementVisual(hostElement).Compositor;
        _rootVisual = compositor.CreateContainerVisual();
        _sceneVisual = compositor.CreateSpriteVisual();
        _previewVisual = compositor.CreateSpriteVisual();
        _aboveVisual = compositor.CreateSpriteVisual();
        _previewVisual.IsVisible = false;
        _aboveVisual.IsVisible = false;
        _rootVisual.Children.InsertAtTop(_sceneVisual);
        _rootVisual.Children.InsertAtTop(_previewVisual);
        _rootVisual.Children.InsertAtTop(_aboveVisual);
        ElementCompositionPreview.SetElementChildVisual(hostElement, _rootVisual);
        SyncRootSize(hostElement);
    }

    /// <summary>Detaches and releases the composition tree.</summary>
    public void Detach()
    {
        _isDetached = true;
        _interactivePreviewActive = false;
        _previewScene = null;
        _overlayIds = null;
        if (_hostElement != null)
            ElementCompositionPreview.SetElementChildVisual(_hostElement, null);

        _sceneVisual = null;
        _previewVisual = null;
        _aboveVisual = null;
        _rootVisual = null;
        _hostElement = null;
    }

    /// <summary>
    /// Renders a scene into the host slide canvas using hybrid vector/raster compositing at native
    /// presentation coordinates. Must run on the UI thread.
    /// </summary>
    public void Render(SlideScene scene, ISceneImageSource? images, SceneDrawOptions options)
    {
        EndInteractiveLayerPreview();
        if (_sceneVisual == null)
            return;

        RenderToVisual(_sceneVisual, scene, images, options, options);
    }

    /// <summary>
    /// Rasterizes below / overlay / above bands. Fully in-clip move and rotation-only then update
    /// the overlay <see cref="Visual.TransformMatrix"/>; width/height changes and pose changes
    /// that leave the last-mile clip re-draw the overlay band (REQ-SEL-043, REQ-RND-039).
    /// </summary>
    public bool TryBeginInteractiveLayerPreview(
        SlideScene scene,
        ISceneImageSource? images,
        SceneDrawOptions options,
        IReadOnlySet<string> belowIds,
        IReadOnlySet<string> overlayIds,
        IReadOnlySet<string> aboveIds)
    {
        if (_sceneVisual == null || _previewVisual == null || _aboveVisual == null || _isDetached)
            return false;

        ArgumentNullException.ThrowIfNull(scene);
        if (overlayIds.Count == 0)
            return false;

        EndInteractiveLayerPreview();

        SceneDrawOptions belowOptions = options
            .WithIncludeNodeIds(belowIds)
            .WithDrawSlideBackground(true);
        SceneDrawOptions overlayOptions = options
            .WithIncludeNodeIds(overlayIds)
            .WithDrawSlideBackground(false)
            .WithTransparencyPattern(false);
        SceneDrawOptions aboveOptions = options
            .WithIncludeNodeIds(aboveIds)
            .WithDrawSlideBackground(false)
            .WithTransparencyPattern(false);

        RenderToVisual(_sceneVisual, scene, images, options, belowOptions);
        RenderBand(_previewVisual, scene, images, options, overlayOptions, visible: true);
        RenderBand(_aboveVisual, scene, images, options, aboveOptions, visible: aboveIds.Count > 0);

        ResetPreviewTransform();
        _overlayIds = new HashSet<string>(overlayIds, StringComparer.OrdinalIgnoreCase);
        _previewScene = scene;
        _interactivePreviewActive = true;
        return true;
    }

    /// <summary>
    /// Re-draws overlay nodes from a live-compiled scene at current local bounds (REQ-SEL-043).
    /// Below/above bands stay frozen. Resets the overlay transform so the new raster is identity.
    /// </summary>
    public bool RefreshInteractiveOverlay(SlideScene scene, ISceneImageSource? images, SceneDrawOptions options)
    {
        if (!_interactivePreviewActive
            || _previewVisual == null
            || _overlayIds is not { Count: > 0 }
            || _isDetached)
        {
            return false;
        }

        ArgumentNullException.ThrowIfNull(scene);

        SceneDrawOptions overlayOptions = options
            .WithIncludeNodeIds(_overlayIds)
            .WithDrawSlideBackground(false)
            .WithTransparencyPattern(false);

        CompositionBrush? previousBrush = _previewVisual.Brush;
        RenderBand(_previewVisual, scene, images, options, overlayOptions, visible: true);
        if (previousBrush is not null && !ReferenceEquals(previousBrush, _previewVisual.Brush))
            previousBrush.Dispose();

        ResetPreviewTransform();
        _previewScene = scene;
        return true;
    }

    /// <summary>Applies a slide-space delta to the overlay visual. No raster work.</summary>
    public void UpdateInteractiveLayerPreview(Matrix3x2 slideDelta, float opacityScale = 1f)
    {
        if (!_interactivePreviewActive || _previewVisual == null || _previewScene == null || _isDetached)
            return;

        Vector2 size = _previewVisual.Size;
        if (size.X <= 0 || size.Y <= 0)
            return;

        Vector2 artboard = PreferredLayoutDip is { } preferred && preferred.X > 1
            ? preferred
            : size;
        Matrix3x2 visualDelta = InteractiveGeometryPreview.ToVisualSpace(
            slideDelta,
            _previewScene.RenderSize.Width,
            _previewScene.RenderSize.Height,
            artboard.X,
            artboard.Y);
        Vector3 tileOrigin = _previewVisual.Offset;
        if (Math.Abs(tileOrigin.X) > 0.01f || Math.Abs(tileOrigin.Y) > 0.01f)
        {
            Matrix3x2 fromTile = Matrix3x2.CreateTranslation(tileOrigin.X, tileOrigin.Y);
            Matrix3x2 toTile = Matrix3x2.CreateTranslation(-tileOrigin.X, -tileOrigin.Y);
            visualDelta = fromTile * visualDelta * toTile;
        }

        _previewVisual.RotationAngleInDegrees = 0;
        _previewVisual.Opacity = Math.Clamp(opacityScale, 0f, 1f);
        _previewVisual.TransformMatrix = ToMatrix4x4(visualDelta);
    }

    /// <summary>Hides the overlay/above bands. The caller must <see cref="Render"/> the committed scene.</summary>
    public void EndInteractiveLayerPreview()
    {
        if (!_interactivePreviewActive)
            return;

        _interactivePreviewActive = false;
        _previewScene = null;
        _overlayIds = null;
        ResetPreviewTransform();
        if (_previewVisual != null)
        {
            _previewVisual.IsVisible = false;
            _previewVisual.Brush = null;
        }

        if (_aboveVisual != null)
        {
            _aboveVisual.IsVisible = false;
            _aboveVisual.Brush = null;
        }
    }

    /// <summary>
    /// Updates the root clip box when the host element resizes. Sprite size and uniform scale stay
    /// with <see cref="SceneSurfaceRenderer"/> so a DIP resize cannot smash 1:1 square pixels.
    /// </summary>
    public void SyncRootSize(FrameworkElement hostElement)
    {
        if (_rootVisual == null || _sceneVisual == null)
            return;

        Vector2 size = ResolveLayoutSize(hostElement, sceneWidth: 1, sceneHeight: 1);
        _rootVisual.Size = size;
    }

    /// <inheritdoc />
    public void Dispose() => Detach();

    private void RenderToVisual(
        SpriteVisual target,
        SlideScene scene,
        ISceneImageSource? images,
        SceneDrawOptions sourceOptions,
        SceneDrawOptions drawOptions)
    {
        if (_hostElement == null || _isDetached)
            return;

        Vector2 layoutSizeDip = ResolveLayoutSize(_hostElement, scene.RenderSize.Width, scene.RenderSize.Height);
        if (PreferredLayoutDip is { } preferred && preferred.X > 1 && preferred.Y > 1)
            layoutSizeDip = preferred;
        EditorCanvasTile tile = ResolveVisibleTile(layoutSizeDip, scene.RenderSize, _hostElement);
        (RenderProfile profile, SceneDrawOptions hybridOptions) = ResolveHybridOptions(
            scene,
            sourceOptions,
            drawOptions,
            new Vector2((float)tile.WidthDip, (float)tile.HeightDip));

        CompositionSurfaceBrush brush = _renderer.RenderSceneToBrushNativeSlideCanvas(
            scene,
            target,
            layoutSizeDip,
            profile,
            images,
            hybridOptions,
            tile);

        target.Brush = brush;
        if (_rootVisual != null)
        {
            _rootVisual.Size = layoutSizeDip;
            _rootVisual.Clip ??= _rootVisual.Compositor.CreateInsetClip();
        }
    }

    private void RenderBand(
        SpriteVisual target,
        SlideScene scene,
        ISceneImageSource? images,
        SceneDrawOptions sourceOptions,
        SceneDrawOptions drawOptions,
        bool visible)
    {
        if (!visible)
        {
            target.IsVisible = false;
            target.Brush = null;
            return;
        }

        RenderToVisual(target, scene, images, sourceOptions, drawOptions);
        target.IsVisible = true;
    }

    private (RenderProfile Profile, SceneDrawOptions Options) ResolveHybridOptions(
        SlideScene scene,
        SceneDrawOptions sourceOptions,
        SceneDrawOptions drawOptions,
        Vector2 layoutSizeDip)
    {
        double rasterizationScale = _hostElement?.XamlRoot?.RasterizationScale ?? 1.0;
        RenderProfile profile = RenderProfileResolver.ForEditorViewport(
            layoutSizeDip.X,
            layoutSizeDip.Y,
            rasterizationScale,
            scene.RenderSize);
        SceneDrawOptions hybridOptions = SceneDrawOptionsFactory.FromProfile(
            profile,
            scene.RenderSize,
            isDarkTheme: sourceOptions.IsDarkTheme,
            previewBackgroundFill: sourceOptions.PreviewBackgroundFill,
            checkerboardCellSizePx: CheckerboardPatternBrush.ResolvePixelCellSize(
                rasterizationScale,
                profile.VectorSupersampleFactor))
            .WithTransparencyPattern(drawOptions.ShowTransparencyPattern)
            .WithCheckerboardPatternFill(sourceOptions.CheckerboardPatternFill)
            .WithIncludeNodeIds(drawOptions.IncludeNodeIds)
            .WithDrawSlideBackground(drawOptions.DrawSlideBackground);
        return (profile, hybridOptions);
    }

    private Vector2 ResolveLayoutSize(FrameworkElement hostElement, double sceneWidth, double sceneHeight)
    {
        if (PreferredLayoutDip is { } preferred && preferred.X > 1 && preferred.Y > 1)
            return preferred;

        double width = ResolveExtent(hostElement.Width, hostElement.ActualWidth, sceneWidth);
        double height = ResolveExtent(hostElement.Height, hostElement.ActualHeight, sceneHeight);
        if (sceneWidth > 1 && sceneHeight > 1)
        {
            var scene = new PixelSize(
                Math.Max(1, (int)Math.Round(sceneWidth)),
                Math.Max(1, (int)Math.Round(sceneHeight)));
            (width, height) = LastMileRasterBudget.ResolveDisplayedArtboardSize(scene, width, height);
            (width, height) = LastMileRasterBudget.SnapDisplayedArtboardSize(width, height);
        }

        return new Vector2((float)width, (float)height);
    }

    private EditorCanvasTile ResolveVisibleTile(Vector2 layoutSizeDip, PixelSize sceneNative, FrameworkElement hostElement)
    {
        double rasterizationScale = hostElement.XamlRoot?.RasterizationScale ?? 1.0;
        DipRect visible = PreferredVisibleTile is { Width: > 1, Height: > 1 } tile
            ? tile
            : new DipRect(0, 0, layoutSizeDip.X, layoutSizeDip.Y);
        return LastMileRasterBudget.ResolveEditorCanvasTile(
            layoutSizeDip.X,
            layoutSizeDip.Y,
            visible,
            rasterizationScale,
            sceneNative);
    }

    private static double ResolveExtent(double explicitLength, double actualLength, double fallback)
    {
        if (!double.IsNaN(explicitLength) && explicitLength > 1)
            return explicitLength;
        if (actualLength > 1)
            return actualLength;
        return Math.Max(1, fallback);
    }

    private void ResetPreviewTransform()
    {
        if (_previewVisual == null)
            return;

        _previewVisual.RotationAngleInDegrees = 0;
        _previewVisual.Opacity = 1f;
        _previewVisual.TransformMatrix = Matrix4x4.Identity;
    }

    private static Matrix4x4 ToMatrix4x4(Matrix3x2 matrix) =>
        new(
            matrix.M11, matrix.M12, 0, 0,
            matrix.M21, matrix.M22, 0, 0,
            0, 0, 1, 0,
            matrix.M31, matrix.M32, 0, 1);
}
