using ChurchPresenter.Backend.Rendering;
using ChurchPresenter.Hosting;
using ChurchPresenter.Services.Show;
using ChurchPresenter.Services.SlideCard;

using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Dispatching;

using Windows.UI;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// One slide in the Show deck grid: one rounded group-color card behind inset thumb + footer.
/// </summary>
public sealed partial class ShowSlideDeckItem : SlideCardItem
{
    public ShowSlideDeckItem(PresentationSlide slide, int ordinal)
        : this(slide, ordinal, null, null, null)
    {
    }

    /// <param name="slide">Slide model.</param>
    /// <param name="ordinal">1-based index in the deck.</param>
    /// <param name="presentationPath">When set (browse stack), selection matches this path plus slide id.</param>
    /// <param name="thumbnailProject">Project used by <c>ThumbnailEngine</c> to rasterize deck thumbnails; required for thumbnails.</param>
    /// <param name="instanceKey">Stable playback instance key; null falls back to slide ID.</param>
    public ShowSlideDeckItem(PresentationSlide slide, int ordinal, string? presentationPath, PresentationProject? thumbnailProject, string? instanceKey = null)
        : base(
            slide,
            ordinal,
            thumbnailProject,
            instanceKey ?? slide.Id,
            SlideCardThumbnailScope.ShowGrid)
    {
        PresentationPath = presentationPath;
    }

    /// <summary>Parent .cpres path when shown in the multi-presentation browse stack; otherwise null.</summary>
    public string? PresentationPath { get; }

    protected override bool UsesListThumbnailLayout =>
        App.Services?.GetService<ShowViewModel>()?.ShowListMode == true;

    /// <summary>True when this row is the current operator selection.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>True when this row matches the current program payload on the slide output layer.</summary>
    [ObservableProperty]
    public partial bool IsLive { get; set; }

    public override bool ShowSelectedOutline => IsSelected;

    public override bool ShowLiveSlideOutputOutline => IsLive;

    protected override bool IsAudienceOutputEnabled =>
        App.Services?.GetService<ShowViewModel>()?.AudienceOutputEnabled == true;

    /// <summary>
    /// Concatenated visible text-layer content from the slide, used in the text-only and list deck views.
    /// </summary>
    public string RawText => BuildRawText(Slide);

    partial void OnIsSelectedChanged(bool value) => NotifySelectionChromeChanged();

    partial void OnIsLiveChanged(bool value) => NotifySelectionChromeChanged();

    public new void NotifyThemeChromeChanged()
    {
        base.NotifyThemeChromeChanged();
        OnPropertyChanged(nameof(RawText));
    }

    public override void ApplySlideModel(PresentationSlide slide)
    {
        base.ApplySlideModel(slide);
        OnPropertyChanged(nameof(RawText));
    }

    protected override int GetThumbnailRequestGeneration() =>
        App.Services?.GetService<IShowRenderSession>()?.Generation ?? 0;

    protected override CancellationToken GetNavigationWorkToken() =>
        App.Services?.GetService<IShowRenderSession>()?.NavigationWorkToken ?? CancellationToken.None;

    protected override bool ShouldPublishThumbnailBinding()
    {
        if (App.Services?.GetService<IShowRenderSession>() is not { } session)
            return true;

        return session.ThumbnailRasterPhase is DeckThumbnailRasterPhase.Returning
            or DeckThumbnailRasterPhase.OnFrameReady;
    }

    protected override bool IsThumbnailRequestCurrent(int requestGeneration, int contentRevision)
    {
        if (!base.IsThumbnailRequestCurrent(requestGeneration, contentRevision))
            return false;

        if (App.Services?.GetService<IShowRenderSession>() is not { } session)
            return true;

        return session.Generation == requestGeneration
            && session.ThumbnailRasterPhase != DeckThumbnailRasterPhase.Blocked;
    }

    protected override string BuildThumbnailCacheKeyModeSegment()
    {
        ShowViewModel? show = App.Services?.GetService<ShowViewModel>();
        return show?.ShowListMode == true ? "list" : "grid";
    }

    protected override int GetThumbnailCacheDeckStep() =>
        App.Services?.GetService<ShowViewModel>()?.DeckScaleStep ?? 2;

    protected override bool TryResolveThumbnailRasterLayout(out DeckThumbnailRasterLayout layout)
    {
        layout = null!;
        if (!DeckThumbnailRasterMetrics.TryResolveAudienceRasterTarget(out MonitorInfoDto referenceMonitor, out PixelSize audienceSurface))
            return false;

        ShowViewModel? show = App.Services?.GetService<ShowViewModel>();
        PixelSize slideNativeSize = new(ThumbnailStageWidth, ThumbnailStageHeight);
        if (UsesListThumbnailLayout)
        {
            layout = DeckThumbnailRasterMetrics.CreateLayout(
                DeckListThumbWidth,
                DeckListItemHeight,
                slideNativeSize,
                audienceSurface,
                referenceMonitor);
            return true;
        }

        double layoutScale = show is null
            ? 1.0
            : show.DeckMinItemWidth / ThumbnailCardOuterWidth;
        layout = DeckThumbnailRasterMetrics.CreateLayout(
            ThumbnailPreviewWidth * layoutScale,
            ThumbnailPreviewHeight * layoutScale,
            slideNativeSize,
            audienceSurface,
            referenceMonitor);
        return true;
    }

    protected override void RequestThumbnailRefresh(string moment)
    {
        if (IsThumbnailRefreshSuppressed)
            return;

        if (App.Services?.GetService<IShowDeckThumbnailService>() is not { } thumbnails
            || App.Services?.GetService<ShowViewModel>() is not { } show)
        {
            return;
        }

        if (IsSmoothContentRefreshMoment(moment))
            thumbnails.RefreshDeckThumbnailContent(show, this, moment);
        else
            thumbnails.RefreshDeckThumbnail(show, this, moment);
    }

    private static bool IsSmoothContentRefreshMoment(string moment) =>
        moment is "preview.changed.commit" or "slide.updated";
}
