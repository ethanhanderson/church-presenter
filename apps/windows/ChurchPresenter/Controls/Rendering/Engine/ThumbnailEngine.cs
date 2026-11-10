#nullable enable

using ChurchPresenter.Adapters.FileSystem;
using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls;
using ChurchPresenter.Hosting;
using ChurchPresenter.Models.Documents;
using ChurchPresenter.Models.Themes;
using ChurchPresenter.Services.Show;
using ChurchPresenter.Services.Themes;

using Microsoft.Extensions.DependencyInjection;

using Microsoft.Graphics.Canvas;
using Microsoft.UI.Xaml.Media.Imaging;

using System.Runtime.InteropServices.WindowsRuntime;

using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace ChurchPresenter.Controls.Rendering.Engine;

/// <summary>
/// Offscreen rasterizer for slide thumbnails and image export. Compiles a presentation slide to a
/// <see cref="SlideScene"/> and draws it onto a headless Win2D <see cref="CanvasRenderTarget"/> via
/// the shared <see cref="SceneSurfaceRenderer"/>, so thumbnails and exports use the exact same
/// rasterizer as live output instead of a parallel XAML rendering path. Video, live-video, and web
/// layers are not rasterized here; callers that need those composite them on top (parity with the
/// legacy thumbnail path).
/// </summary>
public sealed class ThumbnailEngine(
    ISlideSceneCompiler sceneCompiler,
    IThemeResolutionService themeResolution,
    IBundleAssetCacheService assetCache)
{
    private readonly ISlideSceneCompiler _sceneCompiler = sceneCompiler ?? throw new ArgumentNullException(nameof(sceneCompiler));
    private readonly IThemeResolutionService _themeResolution = themeResolution ?? throw new ArgumentNullException(nameof(themeResolution));
    private readonly IBundleAssetCacheService _assetCache = assetCache ?? throw new ArgumentNullException(nameof(assetCache));
    private PresentationProject? _cachedThemeProject;
    private PresentationSlide? _cachedThemeSlide;
    private ThemeTemplateSlide? _cachedThemeTemplateSlide;

    /// <summary>
    /// Compiles a slide, preloads its background/media images (video first-frames included), and
    /// renders it to a XAML image source. The one-call path deck, editor, and theme-picker
    /// thumbnails use. Thumbnail rasters stay alpha for transparent slides so host theme paper
    /// can show through (REQ-RND-040). Must run on the UI thread.
    /// </summary>
    public async Task<SoftwareBitmapSource> RenderSlideAsync(
        PresentationProject? project,
        PresentationSlide slide,
        RenderIntent intent,
        IReadOnlyCollection<string>? visibleLayerIds = null,
        Windows.UI.Color? previewBackgroundFill = null,
        bool isDarkTheme = false,
        PixelSize? targetRasterSize = null,
        DeckThumbnailRasterLayout? targetLayout = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfShowDeckThumbnailRasterBlocked(cancellationToken);
        if (intent == RenderIntent.Thumbnail)
        {
            ShowNavigationDiagnostics.Log(
                "ThumbnailEngine.RenderSlide",
                $"slide={slide.Id} phase={App.Services?.GetService<IShowRenderSession>()?.ThumbnailRasterPhase}");
        }
        SlideScene scene = CompileScene(project, slide, intent, visibleLayerIds);
        RenderProfile profile = ResolveProfile(intent, targetLayout, targetRasterSize, scene);
        int mediaDecodeSize = MediaDecodePolicy.ResolveMaxEdge(
            profile,
            scene.RenderSize,
            referenceMonitorMaxEdge: targetLayout?.MediaDecodeMaxEdge ?? 0);
        using PreloadedSceneImageSource images = await SceneImageSourceFactory
            .CreateAsync(scene, _assetCache, project, mediaDecodeSize, cancellationToken: cancellationToken)
            .ConfigureAwait(true);
        ThrowIfShowDeckThumbnailRasterBlocked(cancellationToken);
        SceneDrawOptions options = CreateDrawOptions(profile, scene.RenderSize, previewBackgroundFill, isDarkTheme, targetLayout);
        return await RenderToImageSourceAsync(scene, images, options, profile, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Deck-thumbnail path that also returns a pixel buffer for navigation display copies.</summary>
    public async Task<DeckThumbnailRasterBundle> RenderSlideBundleAsync(
        PresentationProject? project,
        PresentationSlide slide,
        RenderIntent intent,
        IReadOnlyCollection<string>? visibleLayerIds = null,
        Windows.UI.Color? previewBackgroundFill = null,
        bool isDarkTheme = false,
        DeckThumbnailRasterLayout? targetLayout = null,
        PixelSize? targetRasterSize = null,
        CancellationToken cancellationToken = default)
    {
        ThrowIfShowDeckThumbnailRasterBlocked(cancellationToken);
        if (intent == RenderIntent.Thumbnail)
        {
            ShowNavigationDiagnostics.Log(
                "ThumbnailEngine.RenderSlide",
                $"slide={slide.Id} phase={App.Services?.GetService<IShowRenderSession>()?.ThumbnailRasterPhase} target={targetLayout?.PixelSize.Width}x{targetLayout?.PixelSize.Height} dpi={targetLayout?.Dpi}");
        }

        SlideScene scene = CompileScene(project, slide, intent, visibleLayerIds);
        RenderProfile profile = ResolveProfile(intent, targetLayout, targetRasterSize, scene);
        int mediaDecodeSize = MediaDecodePolicy.ResolveMaxEdge(
            profile,
            scene.RenderSize,
            referenceMonitorMaxEdge: targetLayout?.MediaDecodeMaxEdge ?? 0);
        using PreloadedSceneImageSource images = await SceneImageSourceFactory
            .CreateAsync(scene, _assetCache, project, mediaDecodeSize, cancellationToken: cancellationToken)
            .ConfigureAwait(true);
        ThrowIfShowDeckThumbnailRasterBlocked(cancellationToken);
        SceneDrawOptions options = CreateDrawOptions(profile, scene.RenderSize, previewBackgroundFill, isDarkTheme, targetLayout);
        return await RenderToImageSourceBundleAsync(scene, images, options, profile, cancellationToken: cancellationToken).ConfigureAwait(true);
    }

    /// <summary>
    /// Show deck thumbnail path: hybrid vector+raster compositing at 2× card-slot scale with
    /// full-quality media decode. Requires <paramref name="layout"/> for slot sizing. Must run on the UI thread.
    /// </summary>
    public async Task<DeckThumbnailRasterBundle> RenderDeckThumbnailBundleAsync(
        PresentationProject? project,
        PresentationSlide slide,
        DeckThumbnailRasterLayout layout,
        bool isDarkTheme = false,
        bool respectShowNavigationBlockedPhase = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ThrowIfShowDeckThumbnailRasterBlocked(cancellationToken, respectShowNavigationBlockedPhase);

        const RenderIntent intent = RenderIntent.Thumbnail;
        PixelSize slotPixels = DeckThumbnailRasterMetrics.ResolveSlotPixelSize(layout);
        ShowNavigationDiagnostics.Log(
            "ThumbnailEngine.RenderDeck",
            $"slide={slide.Id} phase={App.Services?.GetService<IShowRenderSession>()?.ThumbnailRasterPhase} " +
            $"slot={slotPixels.Width}x{slotPixels.Height} mediaMax={layout.MediaDecodeMaxEdge}");

        SlideScene scene = CompileScene(project, slide, intent);
        RenderProfile profile = RenderProfileResolver.ForDeckThumbnail(
            layout.LogicalWidth,
            layout.LogicalHeight,
            layout.DisplayScale,
            scene.RenderSize);
        int mediaDecodeSize = MediaDecodePolicy.ResolveDeckThumbnailMaxEdge(
            profile,
            scene.RenderSize,
            layout.MediaDecodeMaxEdge);
        using PreloadedSceneImageSource images = await SceneImageSourceFactory
            .CreateAsync(scene, _assetCache, project, mediaDecodeSize, cancellationToken: cancellationToken)
            .ConfigureAwait(true);
        ThrowIfShowDeckThumbnailRasterBlocked(cancellationToken, respectShowNavigationBlockedPhase);

        SceneDrawOptions options = SceneDrawOptionsFactory.ForDeckThumbnail(
            profile,
            scene.RenderSize,
            isDarkTheme,
            layout.MediaDecodeMaxEdge);

        DeckThumbnailRasterBundle bundle = await RenderToImageSourceBundleAsync(
            scene,
            images,
            options,
            profile,
            cancellationToken).ConfigureAwait(true);

        _ = DeckThumbnailVectorCompositeDiagnostics.LogComposite(
            slide.Id,
            "deck.render",
            scene,
            layout,
            options,
            bundle.Width,
            bundle.Height,
            mediaDecodeSize);

        return bundle;
    }

    /// <summary>
    /// Compiles and renders a slide to an image source and reports its native render size, so
    /// preview surfaces can letterbox the result to the slide aspect ratio. Pass
    /// <paramref name="isDarkTheme"/> true when the host UI is in dark mode so the transparency
    /// checkerboard uses dark tones. Must run on the UI thread.
    /// </summary>
    public async Task<(SoftwareBitmapSource Image, PixelSize Size)> RenderSlideSizedAsync(
        PresentationProject? project,
        PresentationSlide slide,
        RenderIntent intent,
        IReadOnlyCollection<string>? visibleLayerIds = null,
        Windows.UI.Color? previewBackgroundFill = null,
        bool isDarkTheme = false,
        CancellationToken cancellationToken = default)
    {
        ThrowIfBlockedDuringCachedShowRevisit(cancellationToken);
        SlideScene scene = CompileScene(project, slide, intent, visibleLayerIds);
        RenderProfile profile = ResolveProfile(intent, targetLayout: null, targetRasterSize: null, scene);
        int mediaDecodeSize = MediaDecodePolicy.ResolveMaxEdge(profile, scene.RenderSize);
        using PreloadedSceneImageSource images = await SceneImageSourceFactory
            .CreateAsync(scene, _assetCache, project, mediaDecodeSize, cancellationToken: cancellationToken)
            .ConfigureAwait(true);
        ThrowIfBlockedDuringCachedShowRevisit(cancellationToken);
        SceneDrawOptions options = CreateDrawOptions(profile, scene.RenderSize, previewBackgroundFill, isDarkTheme);
        SoftwareBitmapSource image = await RenderToImageSourceAsync(scene, images, options, profile).ConfigureAwait(true);
        return (image, scene.RenderSize);
    }

    /// <summary>Resolves the theme and compiles a slide into a render-ready scene.</summary>
    public SlideScene CompileScene(
        PresentationProject? project,
        PresentationSlide slide,
        RenderIntent intent,
        IReadOnlyCollection<string>? visibleLayerIds = null)
    {
        ArgumentNullException.ThrowIfNull(slide);

        ThemeResolutionResult theme = _themeResolution.ResolveThemeSlide(project, slide);
        _cachedThemeProject = project;
        _cachedThemeSlide = slide;
        _cachedThemeTemplateSlide = theme.ThemeSlide;
        return CompileScene(project, slide, intent, visibleLayerIds, theme.ThemeSlide);
    }

    private SlideScene CompileScene(
        PresentationProject? project,
        PresentationSlide slide,
        RenderIntent intent,
        IReadOnlyCollection<string>? visibleLayerIds,
        ThemeTemplateSlide? themeSlide)
    {
        SceneCompileResult result = _sceneCompiler.Compile(new SceneCompileRequest
        {
            Project = project,
            Slide = slide,
            ThemeSlide = themeSlide,
            BuildIndex = intent is RenderIntent.Editor or RenderIntent.Thumbnail or RenderIntent.Preview
                ? -1
                : 0,
            VisibleLayerIds = visibleLayerIds as HashSet<string>
                ?? visibleLayerIds?.ToHashSet(StringComparer.OrdinalIgnoreCase),
            Intent = intent,
        });

        return result.Scene;
    }

    private ThemeTemplateSlide? ResolveCachedThemeSlide(PresentationProject? project, PresentationSlide slide)
    {
        if (ReferenceEquals(project, _cachedThemeProject) && ReferenceEquals(slide, _cachedThemeSlide))
            return _cachedThemeTemplateSlide;

        ThemeResolutionResult theme = _themeResolution.ResolveThemeSlide(project, slide);
        _cachedThemeProject = project;
        _cachedThemeSlide = slide;
        _cachedThemeTemplateSlide = theme.ThemeSlide;
        return _cachedThemeTemplateSlide;
    }

    /// <summary>
    /// Compiles a slide, preloads media at full quality, and returns draw options for interactive
    /// composition hosts. Must run on the UI thread.
    /// </summary>
    public async Task<(SlideScene Scene, PreloadedSceneImageSource Images, SceneDrawOptions Options)> PrepareSceneRenderAsync(
        PresentationProject? project,
        PresentationSlide slide,
        RenderIntent intent,
        IReadOnlyCollection<string>? visibleLayerIds = null,
        Windows.UI.Color? previewBackgroundFill = null,
        bool isDarkTheme = false,
        CancellationToken cancellationToken = default)
    {
        ThrowIfBlockedDuringCachedShowRevisit(cancellationToken);
        SlideScene scene = CompileScene(project, slide, intent, visibleLayerIds);
        RenderProfile profile = ResolveProfile(intent, targetLayout: null, targetRasterSize: null, scene);
        int mediaDecodeSize = MediaDecodePolicy.ResolveMaxEdge(profile, scene.RenderSize);
        PreloadedSceneImageSource images = await SceneImageSourceFactory
            .CreateAsync(scene, _assetCache, project, mediaDecodeSize, cancellationToken: cancellationToken)
            .ConfigureAwait(true);
        SceneDrawOptions options = CreateDrawOptions(profile, scene.RenderSize, previewBackgroundFill, isDarkTheme);
        return (scene, images, options);
    }

    /// <summary>
    /// Recompiles slide geometry for an already-attached composition host without reloading media.
    /// Must run on the UI thread.
    /// </summary>
    public (SlideScene Scene, SceneDrawOptions Options) PrepareSceneCompositionRefresh(
        PresentationProject? project,
        PresentationSlide slide,
        RenderIntent intent,
        IReadOnlyCollection<string>? visibleLayerIds = null,
        Windows.UI.Color? previewBackgroundFill = null,
        bool isDarkTheme = false)
    {
        SlideScene scene = CompileScene(
            project,
            slide,
            intent,
            visibleLayerIds,
            ResolveCachedThemeSlide(project, slide));
        RenderProfile profile = ResolveProfile(intent, targetLayout: null, targetRasterSize: null, scene);
        SceneDrawOptions options = CreateDrawOptions(profile, scene.RenderSize, previewBackgroundFill, isDarkTheme);
        return (scene, options);
    }

    /// <summary>Draws a scene onto a new offscreen render target sized for the requested output.</summary>
    public CanvasRenderTarget RenderToTarget(
        SlideScene scene,
        ISceneImageSource? images = null,
        SceneDrawOptions options = default,
        RenderProfile? profile = null,
        float dpi = 96f,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scene);
        cancellationToken.ThrowIfCancellationRequested();

        CanvasDevice device = CanvasDevice.GetSharedDevice();
        profile ??= RenderProfileResolver.ForExport(scene.RenderSize);

        return SceneSurfaceRenderer.RenderFittedSceneToCanvasRenderTarget(
            device,
            scene,
            profile,
            images,
            options);
    }

    /// <summary>Renders a scene to a XAML <see cref="SoftwareBitmapSource"/> for an Image control. Must run on the UI thread.</summary>
    public async Task<SoftwareBitmapSource> RenderToImageSourceAsync(
        SlideScene scene,
        ISceneImageSource? images = null,
        SceneDrawOptions options = default,
        RenderProfile? profile = null,
        CancellationToken cancellationToken = default)
    {
        DeckThumbnailRasterBundle bundle =
            await RenderToImageSourceBundleAsync(scene, images, options, profile, cancellationToken: cancellationToken).ConfigureAwait(true);
        return (SoftwareBitmapSource)bundle.Source;
    }

    private async Task<DeckThumbnailRasterBundle> RenderToImageSourceBundleAsync(
        SlideScene scene,
        ISceneImageSource? images,
        SceneDrawOptions options,
        RenderProfile? profile,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        profile ??= RenderProfileResolver.ForExport(scene.RenderSize);
        using CanvasRenderTarget target = RenderToTarget(
            scene,
            images,
            options,
            profile,
            dpi: 96f,
            cancellationToken);
        int width = (int)target.SizeInPixels.Width;
        int height = (int)target.SizeInPixels.Height;
        byte[] pixels = target.GetPixelBytes();

        ShowNavigationDiagnostics.Log(
            "ThumbnailEngine.Raster",
            $"scene={scene.RenderSize.Width}x{scene.RenderSize.Height} " +
            $"raster={width}x{height} intent={profile.Intent}");

        SoftwareBitmapSource displaySource = await DeckThumbnailPixelSnapshot
            .CreateDisplaySourceAsync(pixels, width, height, cancellationToken: cancellationToken)
            .ConfigureAwait(true) ?? throw new InvalidOperationException("Deck thumbnail display source creation failed.");

        return new DeckThumbnailRasterBundle(displaySource, pixels, width, height);
    }

    private static RenderProfile ResolveProfile(
        RenderIntent intent,
        DeckThumbnailRasterLayout? targetLayout,
        PixelSize? targetRasterSize,
        SlideScene scene)
    {
        if (intent == RenderIntent.Thumbnail && targetLayout is not null)
        {
            return RenderProfileResolver.ForDeckThumbnail(
                targetLayout.LogicalWidth,
                targetLayout.LogicalHeight,
                targetLayout.DisplayScale,
                scene.RenderSize);
        }

        if (targetRasterSize is { Width: > 0, Height: > 0 } raster)
        {
            return new RenderProfile(
                intent,
                raster,
                SlideSceneFitter.ResolveUniformContentSize(scene.RenderSize, raster));
        }

        return intent switch
        {
            RenderIntent.Export => RenderProfileResolver.ForExport(scene.RenderSize),
            RenderIntent.AudienceOutput or RenderIntent.StagePreview =>
                RenderProfileResolver.ForLiveOutput(scene.RenderSize, scene.RenderSize),
            _ => new RenderProfile(
                intent,
                scene.RenderSize,
                scene.RenderSize),
        };
    }

    private static SceneDrawOptions CreateDrawOptions(
        RenderProfile profile,
        PixelSize sceneNativeSize,
        Windows.UI.Color? previewBackgroundFill,
        bool isDarkTheme,
        DeckThumbnailRasterLayout? deckLayout = null)
    {
        if (deckLayout is not null && profile.Intent == RenderIntent.Thumbnail)
        {
            return SceneDrawOptionsFactory.ForDeckThumbnail(
                profile,
                sceneNativeSize,
                isDarkTheme,
                deckLayout.MediaDecodeMaxEdge);
        }

        return profile.Intent switch
        {
            RenderIntent.Export or RenderIntent.AudienceOutput or RenderIntent.StagePreview or RenderIntent.Benchmark
                => SceneDrawOptionsFactory.ForLiveOutput(profile, sceneNativeSize),
            RenderIntent.Thumbnail => SceneDrawOptionsFactory.FromProfile(
                profile,
                sceneNativeSize,
                isDarkTheme: isDarkTheme,
                checkerboardCellSizePx: CheckerboardPatternBrush.ResolvePixelCellSize(
                    profile.DisplayScale,
                    profile.VectorSupersampleFactor)),
            RenderIntent.Editor => SceneDrawOptionsFactory.FromProfile(
                profile,
                sceneNativeSize,
                isDarkTheme: isDarkTheme,
                previewBackgroundFill: previewBackgroundFill,
                checkerboardCellSizePx: CheckerboardPatternBrush.ResolvePixelCellSize(
                    profile.DisplayScale,
                    profile.VectorSupersampleFactor)),
            _ => SceneDrawOptionsFactory.FromProfile(
                profile,
                sceneNativeSize,
                isDarkTheme: isDarkTheme,
                previewBackgroundFill: previewBackgroundFill,
                checkerboardCellSizePx: CheckerboardPatternBrush.ResolvePixelCellSize(
                    profile.DisplayScale,
                    profile.VectorSupersampleFactor)),
        };
    }

    /// <summary>Renders a scene to a PNG stream for image export.</summary>
    public async Task SavePngAsync(
        SlideScene scene,
        IRandomAccessStream stream,
        ISceneImageSource? images = null,
        SceneDrawOptions options = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        RenderProfile profile = RenderProfileResolver.ForExport(scene.RenderSize);
        using CanvasRenderTarget target = RenderToTarget(scene, images, options, profile);
        await target.SaveAsync(stream, CanvasBitmapFileFormat.Png);
    }

    /// <summary>
    /// Compiles a slide, preloads its background/media images (video first-frames included), and
    /// writes it to a PNG stream. The one-call path slide image export uses, sharing the live
    /// rasterizer instead of a parallel <c>SlideStageView</c> + <c>RenderTargetBitmap</c> capture.
    /// </summary>
    public async Task SaveSlidePngAsync(
        PresentationProject? project,
        PresentationSlide slide,
        RenderIntent intent,
        IRandomAccessStream stream,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        SlideScene scene = CompileScene(project, slide, intent);
        using PreloadedSceneImageSource images = await SceneImageSourceFactory
            .CreateAsync(scene, _assetCache, project, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        await SavePngAsync(scene, stream, images, SceneDrawOptionsFactory.ForLiveOutput(
            RenderProfileResolver.ForExport(scene.RenderSize),
            scene.RenderSize)).ConfigureAwait(false);
    }

    /// <summary>Show deck thumbnails must not raster while Show navigation teardown is active.</summary>
    private static void ThrowIfShowDeckThumbnailRasterBlocked(
        CancellationToken cancellationToken,
        bool respectShowNavigationBlockedPhase = true)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!respectShowNavigationBlockedPhase)
            return;

        if (App.Services?.GetService<IShowRenderSession>()?.ThumbnailRasterPhase
            == DeckThumbnailRasterPhase.Blocked)
            throw new OperationCanceledException();
    }

    /// <summary>Editor/theme GPU previews must not continue while cached Show is sliding in.</summary>
    private static void ThrowIfBlockedDuringCachedShowRevisit(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (App.Services?.GetService<IShowRenderSession>()?.ThumbnailRasterPhase
            == DeckThumbnailRasterPhase.Returning)
            throw new OperationCanceledException();
    }
}
