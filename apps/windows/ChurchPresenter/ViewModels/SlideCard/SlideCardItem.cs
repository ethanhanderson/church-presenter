using System.Globalization;
using System.Text;

using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Controls.Rendering.Engine;
using ChurchPresenter.Hosting;
using ChurchPresenter.Services.Documents;
using ChurchPresenter.Services.Show;
using ChurchPresenter.Services.Show.Deck;
using ChurchPresenter.Services.SlideCard;

using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

using Windows.UI;

using Colors = Microsoft.UI.Colors;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// Shared slide card chrome and raster thumbnail state used by Show and workspace pages.
/// </summary>
public abstract partial class SlideCardItem : ObservableObject
{
    public const double EditorNavigatorThumbnailWidthValue = 232;

    public const double ThumbnailCardInnerWidthValue = 228;
    public const double ThumbnailCardOuterInsetValue = 6;
    public const double ThumbnailPreviewInsetValue = 4;
    public const double ThumbnailFooterHeightValue = 30;

    private ImageSource? _thumbnail;
    private int _thumbnailRasterWidth;
    private int _thumbnailRasterHeight;
    private bool _thumbnailRequested;
    private int _thumbnailRequestGeneration = -1;
    private bool _suppressThumbnailRefresh;
    private bool _thumbnailContentRefreshPending;
    private int _thumbnailContentRevision;
    private bool _thumbnailPreviewInstantSwap;
    private bool _previewRefreshEnqueuePending;
    private bool _skipPreviewSlideThumbnailRefresh;
    private Brush? _thumbnailBackdropBrush;
    private Brush? _neutralCardBackgroundBrush;
    private Brush? _neutralFooterForegroundBrush;
    private Brush? _groupContainerBrush;
    private Color _groupBaseColor;

    protected SlideCardItem(
        PresentationSlide slide,
        int ordinal,
        PresentationProject? thumbnailProject,
        string instanceKey,
        SlideCardThumbnailScope thumbnailScope)
    {
        Slide = slide;
        _skipPreviewSlideThumbnailRefresh = true;
        ThumbnailPreviewSlide = slide;
        _skipPreviewSlideThumbnailRefresh = false;
        Ordinal = ordinal;
        ThumbnailProject = thumbnailProject;
        InstanceKey = instanceKey;
        ThumbnailScope = thumbnailScope;
        FooterLabel = BuildFooterLabel(slide);
        _groupBaseColor = ParseHex(SlideGroupThumbnailColors.GetHexColorForSlide(slide));
        ShowFooterSectionLabel = HasSlideGroup;
        UpdateThumbnailBackdropChrome();
    }

    public PresentationSlide Slide { get; protected set; }

    public string InstanceKey { get; }

    public PresentationProject? ThumbnailProject { get; private set; }

    public SlideCardThumbnailScope ThumbnailScope { get; }

    public int ThumbnailStageWidth => GetThumbnailBaseSize().Width;

    public int ThumbnailStageHeight => GetThumbnailBaseSize().Height;

    public int ThumbnailRasterWidth => _thumbnailRasterWidth;

    public int ThumbnailRasterHeight => _thumbnailRasterHeight;

    public double ThumbnailCardOuterWidth => ThumbnailCardInnerWidth + (ThumbnailCardOuterInset * 2);

    public double ThumbnailCardOuterHeight => ThumbnailCardInnerHeight + (ThumbnailCardOuterInset * 2);

    public double ThumbnailCardInnerWidth => ThumbnailCardInnerWidthValue;

    public double ThumbnailCardInnerHeight => ThumbnailPreviewInset + ThumbnailPreviewHeight + ThumbnailFooterHeight;

    public double ThumbnailPreviewWidth => ThumbnailCardInnerWidth - (ThumbnailPreviewInset * 2);

    public double ThumbnailPreviewHeight =>
        ThumbnailStageWidth > 0
            ? ThumbnailPreviewWidth * ThumbnailStageHeight / ThumbnailStageWidth
            : ThumbnailPreviewWidth * 9.0 / 16.0;

    public double ThumbnailFooterHeight => ThumbnailFooterHeightValue;

    public double ThumbnailCardOuterInset => ThumbnailCardOuterInsetValue;

    public double ThumbnailPreviewInset => ThumbnailPreviewInsetValue;

    public int Ordinal { get; private set; }

    public string OrdinalBadgeText => $"{Ordinal}.";

    [ObservableProperty]
    public partial bool ShowFooterSectionLabel { get; set; }

    public string FooterLabel { get; protected set; }

    public bool HasSlideGroup => PresentationModelUtilities.SlideHasGroup(Slide);

    public MediaLayersState ThumbnailMediaLayers => SlideMediaLayerBuilder.Build(Slide);

    public ImageSource? Thumbnail => _thumbnail;

    public bool ThumbnailPreviewInstantSwap => _thumbnailPreviewInstantSwap;

    public Brush? ThumbnailBackdropBrush => _thumbnailBackdropBrush;

    public bool ThumbnailShowsCheckerboard => ThumbnailBgColor.A < 255;

    public bool ThumbnailShowsBackdrop => ThumbnailBgColor.A > 0;

    internal bool IsThumbnailContentRefreshPending => _thumbnailContentRefreshPending;

    [ObservableProperty]
    public partial PresentationSlide ThumbnailPreviewSlide { get; set; }

    [ObservableProperty]
    public partial Color ThumbnailBgColor { get; set; } = Colors.Transparent;

    [ObservableProperty]
    public partial double DeckListItemHeight { get; set; } = 70;

    public Brush ThumbnailContainerBrush =>
        HasSlideGroup
            ? _groupContainerBrush ??= new SolidColorBrush(_groupBaseColor)
            : ResolveNeutralCardBackgroundBrush();

    public Brush ThumbnailContainerBorderBrush => TransparentBrush;

    public Thickness ThumbnailContainerBorderThickness => ZeroThickness;

    public Brush FooterForegroundBrush =>
        HasSlideGroup
            ? new SolidColorBrush(ContrastForeground(_groupBaseColor))
            : ResolveNeutralFooterForegroundBrush();

    private static readonly SolidColorBrush TransparentBrush = new(Colors.Transparent);
    private static readonly Thickness ZeroThickness = new(0);

    public virtual bool ShowSelectedOutline => false;

    public virtual bool ShowLiveSlideOutputOutline => false;

    /// <summary>Selected, not live: Windows accent ring.</summary>
    public bool ShowAccentSelectionOutline => ShowSelectedOutline && !ShowLiveSlideOutputOutline;

    /// <summary>Selected and live: indigo ring that stays distinct from orange and green live rings.</summary>
    public bool ShowLiveContrastSelectionOutline => ShowSelectedOutline && ShowLiveSlideOutputOutline;

    /// <summary>Live ring while audience output is off (orange).</summary>
    public bool ShowLiveOutlineWhenAudienceOff =>
        ShowLiveSlideOutputOutline && !IsAudienceOutputEnabled;

    /// <summary>Live ring while audience output is on (green).</summary>
    public bool ShowLiveOutlineWhenAudienceOn =>
        ShowLiveSlideOutputOutline && IsAudienceOutputEnabled;

    protected virtual bool IsAudienceOutputEnabled => false;

    protected void NotifySelectionChromeChanged()
    {
        OnPropertyChanged(nameof(ShowSelectedOutline));
        OnPropertyChanged(nameof(ShowLiveSlideOutputOutline));
        OnPropertyChanged(nameof(ShowAccentSelectionOutline));
        OnPropertyChanged(nameof(ShowLiveContrastSelectionOutline));
        OnPropertyChanged(nameof(ShowLiveOutlineWhenAudienceOff));
        OnPropertyChanged(nameof(ShowLiveOutlineWhenAudienceOn));
    }

    public void NotifyLiveOutputChromeChanged() => NotifySelectionChromeChanged();

    public bool IsDisabled => Slide.Disabled;

    public double CardOpacity => IsDisabled ? 0.45 : 1;

    public virtual bool HasSlideTransitionOverride =>
        !string.IsNullOrWhiteSpace(Slide.Animations?.Transition?.Type);

    public virtual string SlideTransitionOverrideBadgeText
    {
        get
        {
            var label = MediaCueTransitionFormatter.FormatLabel(Slide.Animations?.Transition);
            return string.IsNullOrWhiteSpace(label) ? "Transition" : label;
        }
    }

    public double DeckListThumbWidth => DeckListItemHeight * 16.0 / 9.0;

    public void UpdateOrdinal(int ordinal)
    {
        if (Ordinal == ordinal)
            return;

        Ordinal = ordinal;
        OnPropertyChanged(nameof(Ordinal));
        OnPropertyChanged(nameof(OrdinalBadgeText));
    }

    public bool ApplyCachedThumbnail() => TryBindCachedPixels("apply.cached");

    internal string GetThumbnailCacheKey() => BuildThumbnailCacheKey();

    internal string GetThumbnailCacheKeyPrefix() => BuildThumbnailCacheKeyPrefix();

    internal bool TryBindCachedPixels(string moment)
    {
        if (_thumbnail is not null && !NeedsThumbnailRasterRefresh())
            return true;

        if (App.Services?.GetService<ISlideDeckThumbnailCache>() is not { } cache)
            return false;

        string cacheKey = BuildThumbnailCacheKey();
        if (!cache.HasPixels(cacheKey))
            return false;

        if (!TryGetExpectedCardRasterSize(out PixelSize expected)
            || !cache.TryGetPixelSize(cacheKey, out int width, out int height)
            || width != expected.Width
            || height != expected.Height)
        {
            return false;
        }

        _ = BindCachedPixelsAsync(cache, cacheKey, moment);
        return true;
    }

    internal void BindThumbnail(ImageSource source, string moment, int rasterWidth = 0, int rasterHeight = 0)
    {
        ArgumentNullException.ThrowIfNull(source);
        _thumbnailRequested = false;
        _thumbnailRequestGeneration = -1;
        _thumbnailContentRefreshPending = false;
        if (rasterWidth > 0)
            _thumbnailRasterWidth = rasterWidth;
        if (rasterHeight > 0)
            _thumbnailRasterHeight = rasterHeight;
        _thumbnail = source;
        ThumbnailSlotMetrics metrics = GetThumbnailSlotMetrics();
        if (rasterWidth > 0 && rasterHeight > 0)
        {
            DeckThumbnailLayoutDiagnostics.LogRaster(
                Slide.Id,
                moment,
                rasterWidth,
                rasterHeight,
                metrics.SlotWidth,
                metrics.SlotHeight);
        }

        OnPropertyChanged(nameof(ThumbnailRasterWidth));
        OnPropertyChanged(nameof(ThumbnailRasterHeight));
        OnPropertyChanged(nameof(ThumbnailShowsCheckerboard));
        PublishThumbnailBinding();
        ScheduleThumbnailLayoutRefresh();
        DeckThumbnailVisibilityDiagnostics.LogItem(moment, this);
    }

    public void ReleasePublishedThumbnail(string moment)
    {
        bool hadPublished = _thumbnail is not null;
        _thumbnailRequested = false;
        _thumbnailRequestGeneration = -1;
        _thumbnail = null;
        _thumbnailRasterWidth = 0;
        _thumbnailRasterHeight = 0;
        if (hadPublished)
        {
            PublishThumbnailBinding();
            OnPropertyChanged(nameof(ThumbnailRasterWidth));
            OnPropertyChanged(nameof(ThumbnailRasterHeight));
            DeckThumbnailVisibilityDiagnostics.LogItem(moment, this);
        }
    }

    internal async Task WarmThumbnailCacheAsync(CancellationToken cancellationToken)
    {
        bool needsRefresh = _thumbnailContentRefreshPending || NeedsThumbnailRasterRefresh();

        if (_thumbnailRequested && !needsRefresh)
            return;

        if (_thumbnail is not null && !needsRefresh)
            return;

        if (ShowRenderBisect.SuppressSlideDeckThumbnails)
            return;

        if (!TryGetThumbnailRasterLayout(out _))
            return;

        if (needsRefresh && _thumbnail is not null)
        {
            App.Services?.GetService<ISlideDeckThumbnailCache>()?.InvalidatePrefix(GetThumbnailCacheKeyPrefix());
            ReleasePublishedThumbnail("raster.refresh");
        }

        if (!needsRefresh && ApplyCachedThumbnail())
            return;

        cancellationToken.ThrowIfCancellationRequested();

        int requestGeneration = GetThumbnailRequestGeneration();
        _thumbnailRequested = true;
        _thumbnailRequestGeneration = requestGeneration;
        await LoadThumbnailAsync(requestGeneration, cancellationToken).ConfigureAwait(true);
    }

    internal void InvalidateForThumbnailRerender() => MarkThumbnailContentStale();

    internal bool NeedsThumbnailRasterRefresh()
    {
        if (_thumbnail is null)
            return false;

        if (!TryGetExpectedCardRasterSize(out PixelSize expected))
            return false;

        return _thumbnailRasterWidth != expected.Width || _thumbnailRasterHeight != expected.Height;
    }

    internal bool TryGetThumbnailRasterLayout(out DeckThumbnailRasterLayout layout) =>
        TryResolveThumbnailRasterLayout(out layout);

    public void NotifyThemeChromeChanged()
    {
        _neutralCardBackgroundBrush = null;
        _neutralFooterForegroundBrush = null;
        _groupContainerBrush = null;
        OnPropertyChanged(nameof(HasSlideGroup));
        OnPropertyChanged(nameof(ThumbnailContainerBrush));
        OnPropertyChanged(nameof(ThumbnailContainerBorderBrush));
        OnPropertyChanged(nameof(ThumbnailContainerBorderThickness));
        OnPropertyChanged(nameof(FooterForegroundBrush));
        OnPropertyChanged(nameof(IsDisabled));
        OnPropertyChanged(nameof(CardOpacity));
        NotifySelectionChromeChanged();
    }

    private void UpdateGroupChromeFromSlide(PresentationSlide slide)
    {
        bool hadGroup = HasSlideGroup;
        Color nextColor = ParseHex(SlideGroupThumbnailColors.GetHexColorForSlide(slide));
        bool groupChanged = hadGroup != PresentationModelUtilities.SlideHasGroup(slide);
        bool colorChanged = nextColor != _groupBaseColor;

        if (!colorChanged && !groupChanged)
            return;

        _groupBaseColor = nextColor;
        _groupContainerBrush = null;
        if (groupChanged && !PresentationModelUtilities.SlideHasGroup(slide))
            ShowFooterSectionLabel = false;

        OnPropertyChanged(nameof(HasSlideGroup));
        OnPropertyChanged(nameof(ThumbnailContainerBrush));
        OnPropertyChanged(nameof(ThumbnailContainerBorderBrush));
        OnPropertyChanged(nameof(ThumbnailContainerBorderThickness));
        OnPropertyChanged(nameof(FooterForegroundBrush));
        UpdateThumbnailBackdropChrome();
    }

    public virtual void ApplySlideModel(PresentationSlide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        Slide = slide;
        FooterLabel = BuildFooterLabel(slide);
        OnPropertyChanged(nameof(FooterLabel));
        OnPropertyChanged(nameof(HasSlideGroup));
        UpdateGroupChromeFromSlide(slide);
        _skipPreviewSlideThumbnailRefresh = true;
        try
        {
            ThumbnailPreviewSlide = slide;
        }
        finally
        {
            _skipPreviewSlideThumbnailRefresh = false;
        }

        OnPropertyChanged(nameof(Slide));
        OnPropertyChanged(nameof(ThumbnailMediaLayers));
        OnPropertyChanged(nameof(IsDisabled));
        OnPropertyChanged(nameof(CardOpacity));
        OnPropertyChanged(nameof(HasSlideTransitionOverride));
        OnPropertyChanged(nameof(SlideTransitionOverrideBadgeText));
        RequestThumbnailContentRefresh("slide.updated");
    }

    internal void SyncThumbnailProject(PresentationProject? project)
    {
        if (ReferenceEquals(ThumbnailProject, project))
            return;

        ThumbnailProject = project;
    }

    public void SetTransientThumbnailPreview(IEnumerable<TextLayer> editableTextLayers, IDictionary<string, string> textUpdates)
    {
        ArgumentNullException.ThrowIfNull(editableTextLayers);
        ArgumentNullException.ThrowIfNull(textUpdates);

        var preview = PresentationModelUtilities.CloneSlide(Slide);
        foreach (var editableLayer in editableTextLayers)
        {
            if (preview.Layers.OfType<TextLayer>().Any(layer => string.Equals(layer.Id, editableLayer.Id, StringComparison.OrdinalIgnoreCase)))
                continue;

            preview.Layers.Add(PresentationModelUtilities.DeepClone(editableLayer) ?? editableLayer);
        }

        foreach (var textLayer in preview.Layers.OfType<TextLayer>())
        {
            if (textUpdates.TryGetValue(textLayer.Id, out var content))
                textLayer.Content = content;
        }

        ThumbnailPreviewSlide = preview;
    }

    public void ResetTransientThumbnailPreview() => ThumbnailPreviewSlide = Slide;

    public void NotifyMediaCueChanged()
    {
        OnPropertyChanged(nameof(ThumbnailMediaLayers));
        OnPropertyChanged(nameof(ThumbnailPreviewSlide));
        UpdateThumbnailBackdropChrome();
        RequestThumbnailContentRefresh("media.cue");
    }

    internal void CancelPendingThumbnailPreviewRefresh() => _previewRefreshEnqueuePending = false;

    internal void SetThumbnailBgColorForDeckPref(Color color)
    {
        _suppressThumbnailRefresh = true;
        try
        {
            if (ThumbnailBgColor == color)
                return;

            ThumbnailBgColor = color;
        }
        finally
        {
            _suppressThumbnailRefresh = false;
        }
    }

    partial void OnThumbnailPreviewSlideChanged(PresentationSlide value)
    {
        _ = value;
        UpdateThumbnailBackdropChrome();
        if (_skipPreviewSlideThumbnailRefresh)
            return;

        RequestThumbnailContentRefresh("preview.changed");
    }

    partial void OnThumbnailBgColorChanged(Color value)
    {
        _ = value;
        UpdateThumbnailBackdropChrome();
    }

    partial void OnDeckListItemHeightChanged(double value)
    {
        OnPropertyChanged(nameof(DeckListThumbWidth));
        UpdateThumbnailBackdropChrome();
    }

    protected virtual bool UsesListThumbnailLayout => false;

    protected virtual int GetThumbnailRequestGeneration() => 0;

    protected virtual CancellationToken GetNavigationWorkToken() => CancellationToken.None;

    protected virtual bool ShouldPublishThumbnailBinding() => true;

    protected virtual bool IsThumbnailRequestCurrent(int requestGeneration, int contentRevision) =>
        _thumbnailContentRevision == contentRevision && _thumbnailRequestGeneration == requestGeneration;

    protected virtual bool TryResolveThumbnailRasterLayout(out DeckThumbnailRasterLayout layout)
    {
        layout = null!;
        if (!DeckThumbnailRasterMetrics.TryResolveAudienceRasterTarget(out MonitorInfoDto referenceMonitor, out PixelSize audienceSurface))
            return false;

        PixelSize slideNativeSize = new(GetThumbnailBaseSize().Width, GetThumbnailBaseSize().Height);
        layout = DeckThumbnailRasterMetrics.CreateLayout(
            ThumbnailPreviewWidth,
            ThumbnailPreviewHeight,
            slideNativeSize,
            audienceSurface,
            referenceMonitor);
        return true;
    }

    protected virtual string BuildThumbnailCacheKeyModeSegment() => ThumbnailScope.ToString().ToLowerInvariant();

    protected virtual int GetThumbnailCacheDeckStep() => 0;

    protected bool IsThumbnailRefreshSuppressed => _suppressThumbnailRefresh;

    protected virtual void RequestThumbnailRefresh(string moment)
    {
        if (_suppressThumbnailRefresh)
            return;

        if (this is WorkspaceSlideCardItem workspace)
            App.Services?.GetService<ISlideCardThumbnailService>()?.RefreshItem(workspace, moment);
    }

    private async Task BindCachedPixelsAsync(ISlideDeckThumbnailCache cache, string cacheKey, string moment)
    {
        try
        {
            ImageSource? display = await cache
                .CreateDisplaySourceAsync(
                    cacheKey,
                    diagnosticSlideId: Slide.Id,
                    cancellationToken: CancellationToken.None)
                .ConfigureAwait(true);
            if (display is null || _thumbnail is not null)
                return;

            cache.TryGetPixelSize(cacheKey, out int width, out int height);
            BindThumbnail(display, moment, width, height);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            // Cached thumbnail bind is best-effort; faults must not become unobserved tasks.
        }
    }

    private async Task LoadThumbnailAsync(int requestGeneration, CancellationToken cancellationToken)
    {
        if (App.Services?.GetService<ISlideDeckThumbnailCache>() is not { } cache
            || App.Services?.GetService<ThumbnailEngine>() is not { } engine)
        {
            return;
        }

        if (!TryGetThumbnailRasterLayout(out DeckThumbnailRasterLayout? rasterLayout))
            return;

        string cacheKey = BuildThumbnailCacheKey();
        CancellationToken navigationToken = GetNavigationWorkToken();
        int contentRevision = _thumbnailContentRevision;
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            navigationToken);

        try
        {
            if (_thumbnailContentRefreshPending)
            {
                bool respectShowNavigationBlockedPhase = ThumbnailScope
                    is SlideCardThumbnailScope.ShowGrid
                    or SlideCardThumbnailScope.ShowList;
                DeckThumbnailRasterBundle bundle = await engine.RenderDeckThumbnailBundleAsync(
                    ThumbnailProject,
                    ThumbnailPreviewSlide,
                    rasterLayout,
                    respectShowNavigationBlockedPhase: respectShowNavigationBlockedPhase,
                    cancellationToken: linked.Token).ConfigureAwait(true);

                if (!IsThumbnailRequestCurrent(requestGeneration, contentRevision))
                    return;

                cache.StorePixels(cacheKey, bundle);

                if (!ShouldPublishThumbnailBinding())
                {
                    _thumbnailRequested = false;
                    _thumbnailRequestGeneration = -1;
                    _thumbnailContentRefreshPending = false;
                    return;
                }

                ImageSource? display = await cache
                    .CreateDisplaySourceAsync(
                        cacheKey,
                        diagnosticSlideId: Slide.Id,
                        cancellationToken: linked.Token)
                    .ConfigureAwait(true);
                if (display is null)
                    return;

                BindThumbnail(display, "content.refresh", bundle.Width, bundle.Height);
                return;
            }

            ImageSource? rendered = await cache.GetOrRenderAsync(
                cacheKey,
                async renderToken =>
                {
                    bool respectShowNavigationBlockedPhase = ThumbnailScope
                        is SlideCardThumbnailScope.ShowGrid
                        or SlideCardThumbnailScope.ShowList;
                    return await engine.RenderDeckThumbnailBundleAsync(
                        ThumbnailProject,
                        ThumbnailPreviewSlide,
                        rasterLayout,
                        respectShowNavigationBlockedPhase: respectShowNavigationBlockedPhase,
                        cancellationToken: renderToken).ConfigureAwait(true);
                },
                diagnosticSlideId: Slide.Id,
                cancellationToken: linked.Token).ConfigureAwait(true);

            if (!IsThumbnailRequestCurrent(requestGeneration, contentRevision))
                return;

            if (rendered is null)
            {
                _thumbnailRequested = false;
                _thumbnailRequestGeneration = -1;
                return;
            }

            if (ShouldPublishThumbnailBinding())
            {
                cache.TryGetPixelSize(cacheKey, out int width, out int height);
                BindThumbnail(rendered, "warm.bind", width, height);
                return;
            }

            _thumbnailRequested = false;
            _thumbnailRequestGeneration = -1;
        }
        catch (OperationCanceledException)
        {
            _thumbnailRequested = false;
            _thumbnailRequestGeneration = -1;
        }
        catch (Exception)
        {
            _thumbnailRequested = false;
            _thumbnailRequestGeneration = -1;
        }
    }

    private void PublishThumbnailBinding() => OnPropertyChanged(nameof(Thumbnail));

    private void ScheduleThumbnailLayoutRefresh()
    {
        if (App.MainWindow?.DispatcherQueue is not { } queue)
            return;

        queue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (_thumbnail is null)
                return;

            PublishThumbnailBinding();
            OnPropertyChanged(nameof(ThumbnailShowsCheckerboard));
        });
    }

    private string BuildThumbnailCacheKeyPrefix()
    {
        string projectKey = ThumbnailProject?.SourcePath
            ?? ThumbnailProject?.Manifest.PresentationId
            ?? "none";
        return string.Join('|', ThumbnailPreviewSlide.Id, InstanceKey, projectKey, ThumbnailScope) + "|";
    }

    private string BuildThumbnailCacheKey()
    {
        if (!TryGetThumbnailRasterLayout(out DeckThumbnailRasterLayout? layout))
            return string.Join('|', BuildThumbnailCacheKeyPrefix().TrimEnd('|'), "unconfigured");

        string mode = BuildThumbnailCacheKeyModeSegment();
        int deckStep = GetThumbnailCacheDeckStep();
        int displayBucket = (int)Math.Round(layout.DisplayScale * 100, MidpointRounding.AwayFromZero);
        return string.Join(
            '|',
            BuildThumbnailCacheKeyPrefix().TrimEnd('|'),
            layout.PixelSize.Width,
            layout.PixelSize.Height,
            mode,
            deckStep,
            displayBucket,
            layout.ReferenceMonitorIndex,
            RenderProfileConstants.ThumbnailVectorSupersampleFactor,
            "cb-host-theme");
    }

    private bool TryGetExpectedCardRasterSize(out PixelSize expected)
    {
        expected = PixelSize.Unconfigured;
        if (!TryGetThumbnailRasterLayout(out DeckThumbnailRasterLayout? layout))
            return false;

        PixelSize slideNativeSize = new(GetThumbnailBaseSize().Width, GetThumbnailBaseSize().Height);
        expected = DeckThumbnailRasterMetrics.ResolveDeckThumbnailCardRasterSize(layout, slideNativeSize);
        return expected.IsConfigured;
    }

    private void MarkThumbnailContentStale()
    {
        _thumbnailContentRevision++;
        _thumbnailContentRefreshPending = true;
        _thumbnailRequested = false;
        _thumbnailRequestGeneration = -1;
    }

    private void RequestThumbnailContentRefresh(string moment)
    {
        MarkThumbnailContentStale();
        SetThumbnailPreviewInstantSwap(true);

        if (moment == "preview.changed")
        {
            ScheduleCoalescedPreviewRefresh();
            return;
        }

        RequestThumbnailRefresh(moment);
    }

    private void SetThumbnailPreviewInstantSwap(bool enabled)
    {
        if (_thumbnailPreviewInstantSwap == enabled)
            return;

        _thumbnailPreviewInstantSwap = enabled;
        OnPropertyChanged(nameof(ThumbnailPreviewInstantSwap));
    }

    private void ScheduleCoalescedPreviewRefresh()
    {
        if (_previewRefreshEnqueuePending)
            return;

        DispatcherQueue? queue = App.MainWindow?.DispatcherQueue;
        if (queue is null)
        {
            RequestThumbnailRefresh("preview.changed.commit");
            return;
        }

        _previewRefreshEnqueuePending = true;
        queue.TryEnqueue(DispatcherQueuePriority.Normal, CoalescedPreviewRefreshTick);
    }

    private void CoalescedPreviewRefreshTick()
    {
        _previewRefreshEnqueuePending = false;
        if (!_thumbnailContentRefreshPending)
            return;

        SetThumbnailPreviewInstantSwap(true);
        RequestThumbnailRefresh("preview.changed.commit");
    }

    private void UpdateThumbnailBackdropChrome()
    {
        bool showsBackdrop = ThumbnailBgColor.A > 0;
        _thumbnailBackdropBrush = showsBackdrop
            ? new SolidColorBrush(ThumbnailBgColor)
            : null;

        OnPropertyChanged(nameof(ThumbnailBackdropBrush));
        OnPropertyChanged(nameof(ThumbnailShowsCheckerboard));
        OnPropertyChanged(nameof(ThumbnailShowsBackdrop));
    }

    private readonly record struct ThumbnailSlotMetrics(int SlotWidth, int SlotHeight);

    private ThumbnailSlotMetrics GetThumbnailSlotMetrics()
    {
        double scale = 1.0;
        if (TryGetThumbnailRasterLayout(out DeckThumbnailRasterLayout? layout))
            scale = layout.DisplayScale;

        int slotWidth;
        int slotHeight;
        SlideSizeDto slideNative = GetThumbnailBaseSize();
        if (UsesListThumbnailLayout)
        {
            slotWidth = Math.Max(1, (int)Math.Round(DeckListThumbWidth * scale));
            slotHeight = slideNative.Width > 0
                ? Math.Max(1, (int)Math.Round(slotWidth * slideNative.Height / (double)slideNative.Width))
                : Math.Max(1, (int)Math.Round(DeckListItemHeight * scale));
        }
        else
        {
            slotWidth = Math.Max(1, (int)Math.Round(ThumbnailPreviewWidth * scale));
            slotHeight = slideNative.Width > 0
                ? Math.Max(1, (int)Math.Round(slotWidth * slideNative.Height / (double)slideNative.Width))
                : Math.Max(1, (int)Math.Round(ThumbnailPreviewHeight * scale));
        }

        return new ThumbnailSlotMetrics(slotWidth, slotHeight);
    }

    private SlideSizeDto GetThumbnailBaseSize() =>
        PresentationModelUtilities.GetBaseSlideSize(
            ThumbnailProject?.Manifest.AspectRatio,
            ThumbnailProject?.Manifest.SlideSize);

    protected static string BuildFooterLabel(PresentationSlide slide)
    {
        if (!PresentationModelUtilities.SlideHasGroup(slide))
            return string.Empty;

        if (!string.IsNullOrWhiteSpace(slide.SectionLabel))
            return slide.SectionLabel.Trim();
        if (!string.IsNullOrWhiteSpace(slide.Section))
            return PresentationModelUtilities.FormatSectionLabel(slide.Section, slide.SectionIndex);
        return string.Empty;
    }

    private static Brush ResolveThemeBrush(string key, Brush fallback)
    {
        if (Application.Current?.Resources.TryGetValue(key, out object? resource) == true
            && resource is Brush brush)
        {
            return brush;
        }

        return fallback;
    }

    private Brush ResolveNeutralCardBackgroundBrush() =>
        _neutralCardBackgroundBrush ??= ResolveThemeBrush(
            "SlideCardUngroupedFillBrush",
            new SolidColorBrush(Color.FromArgb(255, 60, 60, 60)));

    private Brush ResolveNeutralFooterForegroundBrush() =>
        _neutralFooterForegroundBrush ??= ResolveThemeBrush(
            "TextFillColorPrimaryBrush",
            new SolidColorBrush(Colors.White));

    protected static Color ParseHex(string hex)
    {
        hex = hex.Trim().TrimStart('#');
        if (hex.Length != 6)
            return Color.FromArgb(255, 100, 116, 139);

        return Color.FromArgb(
            255,
            byte.Parse(hex[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(hex.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    private static Color ContrastForeground(Color background)
    {
        var lum = (0.299 * background.R + 0.587 * background.G + 0.114 * background.B) / 255.0;
        return lum > 0.55 ? Color.FromArgb(255, 15, 23, 42) : Color.FromArgb(255, 255, 255, 255);
    }

    public static string BuildRawText(PresentationSlide slide)
    {
        var sb = new StringBuilder();
        foreach (var layer in slide.Layers)
        {
            if (!layer.Visible || layer is not TextLayer textLayer)
                continue;
            if (string.IsNullOrWhiteSpace(textLayer.Content))
                continue;
            if (sb.Length > 0)
                sb.Append('\n');
            sb.Append(textLayer.Content.Trim());
        }

        return sb.ToString();
    }
}
