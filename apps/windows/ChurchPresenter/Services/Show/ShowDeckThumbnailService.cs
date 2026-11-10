using ChurchPresenter.Hosting;
using ChurchPresenter.ViewModels;

using Microsoft.UI.Dispatching;

namespace ChurchPresenter.Services.Show;

/// <inheritdoc />
internal sealed class ShowDeckThumbnailService(
    IShowRenderSession renderSession,
    ISlideDeckThumbnailCache thumbnailCache) : IShowDeckThumbnailService
{
    private const int MaxRasterPhaseWaitIterations = 600;

    private readonly IShowRenderSession _renderSession =
        renderSession ?? throw new ArgumentNullException(nameof(renderSession));

    private readonly ISlideDeckThumbnailCache _thumbnailCache =
        thumbnailCache ?? throw new ArgumentNullException(nameof(thumbnailCache));

    private int _warmGeneration;

    /// <inheritdoc />
    public void CancelWarm()
    {
        int gen = Interlocked.Increment(ref _warmGeneration);
        ShowNavigationDiagnostics.Log("DeckThumb.CancelWarm", $"warmGeneration={gen}");
    }

    /// <inheritdoc />
    public void PrepareForNavigationThumbnails(ShowViewModel show)
    {
        ArgumentNullException.ThrowIfNull(show);
        DeckThumbnailVisibilityDiagnostics.LogMoment("leave.before", show);

        // Keep bound thumbnails visible during the exit slide transition; release only on unload.
        _thumbnailCache.CancelInflight();
        DeckThumbnailVisibilityDiagnostics.LogMoment("leave.after", show, "bindingsKept=true");
    }

    /// <inheritdoc />
    public void OnNavigateToShow(ShowViewModel show)
    {
        ArgumentNullException.ThrowIfNull(show);
        _renderSession.MarkShowReturning();
        int bound = BindCachedPixels(show, "navigate.enter");
        ShowNavigationDiagnostics.Log("DeckThumb.OnNavigateToShow", $"bound={bound} phase={_renderSession.ThumbnailRasterPhase}");
        DeckThumbnailVisibilityDiagnostics.LogMoment("navigate.enter", show, $"earlyBound={bound}");
    }

    /// <inheritdoc />
    public void ScheduleFinalizeAfterLeave(ShowViewModel show)
    {
        ArgumentNullException.ThrowIfNull(show);
    }

    /// <inheritdoc />
    public void FinalizeHiddenThumbnails(ShowViewModel show)
    {
        ArgumentNullException.ThrowIfNull(show);
        DeckThumbnailVisibilityDiagnostics.LogMoment("unload.before", show);
        int released = 0;
        foreach (ShowSlideDeckItem item in show.EnumerateDeckThumbnailItems())
        {
            if (item.Thumbnail is null)
                continue;

            item.ReleasePublishedThumbnail("unload.hidden");
            released++;
        }

        DeckThumbnailVisibilityDiagnostics.LogMoment(
            "unload.after",
            show,
            $"released={released}");
    }

    /// <inheritdoc />
    public void BindVisibleCachedThumbnails(ShowViewModel show, string moment)
    {
        ArgumentNullException.ThrowIfNull(show);
        int bound = BindCachedPixels(show, moment);
        ShowNavigationDiagnostics.Log("DeckThumb.BindVisible", $"moment={moment} bound={bound}");
        DeckThumbnailVisibilityDiagnostics.LogMoment(moment, show, $"earlyBound={bound}");
    }

    /// <inheritdoc />
    public void BeginCachePrefetch(ShowViewModel show)
    {
        ArgumentNullException.ThrowIfNull(show);
        if (ShowRenderBisect.SuppressSlideDeckThumbnails)
        {
            ShowNavigationDiagnostics.Log("DeckThumb.Prefetch", "suppressed by bisect");
            return;
        }

        _ = PrefetchCacheWarmAsync(show);
    }

    /// <inheritdoc />
    public void OnShowUnloaded(ShowViewModel show)
    {
        ArgumentNullException.ThrowIfNull(show);
        if (ShowRenderBisect.SuppressSlideDeckThumbnails)
        {
            ShowNavigationDiagnostics.Log("DeckThumb.OnShowUnloaded", "suppressed by bisect");
            return;
        }

        _renderSession.MarkShowOffFrame();
        FinalizeHiddenThumbnails(show);
    }

    /// <inheritdoc />
    public void OnShowPageReady(ShowViewModel show, Action? onComplete = null)
    {
        ArgumentNullException.ThrowIfNull(show);
        if (ShowRenderBisect.SuppressSlideDeckThumbnails)
        {
            ShowNavigationDiagnostics.Log("DeckThumb.OnPageReady", "suppressed by bisect");
            onComplete?.Invoke();
            return;
        }

        BindVisibleCachedThumbnails(show, "pageReady.sync");
        onComplete?.Invoke();

        int warmGeneration = Volatile.Read(ref _warmGeneration);
        ShowNavigationDiagnostics.Log(
            "DeckThumb.OnPageReady",
            $"warmGeneration={warmGeneration} phase={_renderSession.ThumbnailRasterPhase}");

        if (!CanRasterDeckThumbnails())
        {
            ShowNavigationDiagnostics.Log(
                "DeckThumb.OnPageReady",
                $"warm deferred phase={_renderSession.ThumbnailRasterPhase}");
            return;
        }

        QueueWarm(show, warmGeneration);
    }

    /// <inheritdoc />
    public void BeginRevisitDeckWarm(ShowViewModel show, Action onComplete)
    {
        OnShowPageReady(show, onComplete);
    }

    /// <inheritdoc />
    public void OnRevisitPreviewAttached(ShowViewModel show)
    {
        ArgumentNullException.ThrowIfNull(show);
        ShowNavigationDiagnostics.Log("DeckThumb.OnRevisitPreviewAttached", "noop");
    }

    /// <inheritdoc />
    public void OnThemeChanged(ShowViewModel show)
    {
        ArgumentNullException.ThrowIfNull(show);
        if (ShowRenderBisect.SuppressSlideDeckThumbnails)
        {
            ShowNavigationDiagnostics.Log("DeckThumb.OnThemeChanged", "suppressed by bisect");
            return;
        }

        int bound = BindCachedPixels(show, "theme.changed");
        ShowNavigationDiagnostics.Log(
            "DeckThumb.OnThemeChanged",
            $"bound={bound} phase={_renderSession.ThumbnailRasterPhase}");

        if (!CanRasterDeckThumbnails())
            return;

        List<ShowSlideDeckItem> missing = show.EnumerateDeckThumbnailItems()
            .Where(static item => item.Thumbnail is null)
            .Distinct()
            .ToList();
        if (missing.Count == 0)
            return;

        int warmGeneration = Volatile.Read(ref _warmGeneration);
        ShowNavigationDiagnostics.Log("DeckThumb.OnThemeChanged", $"warmMissing count={missing.Count}");
        ScheduleWarm(show, missing, 0, warmGeneration);
    }

    /// <inheritdoc />
    public void RefreshDeckThumbnails(ShowViewModel show, string moment) =>
        RefreshDeckThumbnailsCore(show, items: null, moment);

    /// <inheritdoc />
    public void RefreshDeckThumbnail(ShowViewModel show, ShowSlideDeckItem item, string moment)
    {
        ArgumentNullException.ThrowIfNull(show);
        ArgumentNullException.ThrowIfNull(item);
        RefreshDeckThumbnailsCore(show, new[] { item }, moment);
    }

    /// <inheritdoc />
    public void RefreshDeckThumbnailContent(ShowViewModel show, ShowSlideDeckItem item, string moment)
    {
        ArgumentNullException.ThrowIfNull(show);
        ArgumentNullException.ThrowIfNull(item);
        RefreshDeckThumbnailContentCore(show, item, moment);
    }

    private async Task PrefetchCacheWarmAsync(ShowViewModel show)
    {
        List<ShowSlideDeckItem> items = show.EnumerateDeckThumbnailItems().Distinct().ToList();
        if (items.Count == 0)
        {
            ShowNavigationDiagnostics.Log("DeckThumb.Prefetch", "no deck items");
            return;
        }

        try
        {
            await WaitForOffFrameRasterPhaseAsync(_renderSession.NavigationWorkToken, _renderSession).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            ShowNavigationDiagnostics.Log("DeckThumb.Prefetch", "cancelled before off-frame phase");
            return;
        }

        await PrefetchOffFrameAsync(show, items).ConfigureAwait(true);
    }

    private async Task PrefetchOffFrameAsync(ShowViewModel show, IReadOnlyList<ShowSlideDeckItem> items)
    {
        int warmGeneration = Volatile.Read(ref _warmGeneration);
        ShowNavigationDiagnostics.Log(
            "DeckThumb.Prefetch",
            $"offFrame count={items.Count} phase={_renderSession.ThumbnailRasterPhase} warmGeneration={warmGeneration}");

        foreach (ShowSlideDeckItem item in items)
        {
            if (warmGeneration != Volatile.Read(ref _warmGeneration))
            {
                ShowNavigationDiagnostics.Log("DeckThumb.Prefetch", "cancelled (warm generation bumped)");
                return;
            }

            if (_thumbnailCache.HasPixels(item.GetThumbnailCacheKey()))
                continue;

            try
            {
                await item.WarmThumbnailCacheAsync(_renderSession.NavigationWorkToken).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                ShowNavigationDiagnostics.Log("DeckThumb.Prefetch", "cancelled");
                return;
            }
        }

        DeckThumbnailVisibilityDiagnostics.LogMoment("prefetch.complete", show);
    }

    private void RefreshDeckThumbnailContentCore(ShowViewModel show, ShowSlideDeckItem item, string moment)
    {
        if (ShowRenderBisect.SuppressSlideDeckThumbnails)
        {
            ShowNavigationDiagnostics.Log("DeckThumb.RefreshContent", $"suppressed moment={moment}");
            return;
        }

        string cacheKey = item.GetThumbnailCacheKey();
        _thumbnailCache.CancelInflight(cacheKey);
        _thumbnailCache.InvalidatePrefix(item.GetThumbnailCacheKeyPrefix());

        DeckThumbnailRasterPhase phase = _renderSession.ThumbnailRasterPhase;
        ShowNavigationDiagnostics.Log(
            "DeckThumb.RefreshContent",
            $"moment={moment} slide={item.Slide.Id} phase={phase}");

        if (phase == DeckThumbnailRasterPhase.Blocked)
            return;

        int warmGeneration = Volatile.Read(ref _warmGeneration);

        if (phase == DeckThumbnailRasterPhase.OffFrame)
        {
            _ = item.WarmThumbnailCacheAsync(_renderSession.NavigationWorkToken);
            return;
        }

        if (!item.IsThumbnailContentRefreshPending)
            return;

        ScheduleWarm(show, new[] { item }, 0, warmGeneration);
    }

    private void RefreshDeckThumbnailsCore(
        ShowViewModel show,
        IReadOnlyList<ShowSlideDeckItem>? items,
        string moment)
    {
        ArgumentNullException.ThrowIfNull(show);
        if (ShowRenderBisect.SuppressSlideDeckThumbnails)
        {
            ShowNavigationDiagnostics.Log("DeckThumb.Refresh", $"suppressed moment={moment}");
            return;
        }

        List<ShowSlideDeckItem> targets = (items ?? show.EnumerateDeckThumbnailItems().ToList())
            .Distinct()
            .ToList();
        if (targets.Count == 0)
            return;

        _thumbnailCache.CancelInflight();
        foreach (ShowSlideDeckItem item in targets)
            _thumbnailCache.InvalidatePrefix(item.GetThumbnailCacheKeyPrefix());

        DeckThumbnailRasterPhase phase = _renderSession.ThumbnailRasterPhase;
        ShowNavigationDiagnostics.Log(
            "DeckThumb.Refresh",
            $"moment={moment} count={targets.Count} phase={phase}");

        if (phase == DeckThumbnailRasterPhase.Blocked)
            return;

        int warmGeneration = Interlocked.Increment(ref _warmGeneration);

        if (phase == DeckThumbnailRasterPhase.OffFrame)
        {
            foreach (ShowSlideDeckItem item in targets)
                _ = item.WarmThumbnailCacheAsync(_renderSession.NavigationWorkToken);
            return;
        }

        BindCachedPixels(show, $"refresh.{moment}");
        List<ShowSlideDeckItem> warmTargets = targets
            .Where(static item => item.Thumbnail is null || item.IsThumbnailContentRefreshPending || item.NeedsThumbnailRasterRefresh())
            .ToList();
        if (warmTargets.Count == 0)
            return;

        ScheduleWarm(show, warmTargets, 0, warmGeneration);
    }

    private int BindCachedPixels(ShowViewModel show, string moment)
    {
        int bound = 0;
        foreach (ShowSlideDeckItem item in show.EnumerateDeckThumbnailItems())
        {
            if (item.Thumbnail is not null)
                continue;

            string cacheKey = item.GetThumbnailCacheKey();
            if (!_thumbnailCache.HasPixels(cacheKey))
                continue;

            if (item.TryBindCachedPixels(moment))
                bound++;
        }

        return bound;
    }

    private void QueueWarm(ShowViewModel show, int warmGeneration)
    {
        List<ShowSlideDeckItem> items = show.EnumerateDeckThumbnailItems()
            .Where(static item => item.Thumbnail is null || item.IsThumbnailContentRefreshPending || item.NeedsThumbnailRasterRefresh())
            .Distinct()
            .ToList();
        if (items.Count == 0)
        {
            ShowNavigationDiagnostics.Log("DeckThumb.QueueWarm", "no deck items");
            return;
        }

        ShowNavigationDiagnostics.Log(
            "DeckThumb.QueueWarm",
            $"count={items.Count} phase={_renderSession.ThumbnailRasterPhase}");
        ScheduleWarm(show, items, 0, warmGeneration);
    }

    private void ScheduleWarm(
        ShowViewModel show,
        IReadOnlyList<ShowSlideDeckItem> items,
        int index,
        int warmGeneration)
    {
        if (index >= items.Count)
        {
            ShowNavigationDiagnostics.Log("DeckThumb.WarmComplete", $"count={items.Count}");
            DeckThumbnailVisibilityDiagnostics.LogMoment("warm.complete", show);
            return;
        }

        DispatcherQueue? dispatcherQueue =
            DispatcherQueue.GetForCurrentThread() ?? App.MainWindow?.DispatcherQueue;
        if (dispatcherQueue is null)
        {
            _ = WarmAtAsync(show, items, index, warmGeneration);
            return;
        }

        dispatcherQueue.TryEnqueue(
            DispatcherQueuePriority.Low,
            () => _ = WarmAtAsync(show, items, index, warmGeneration));
    }

    private async Task WarmAtAsync(
        ShowViewModel show,
        IReadOnlyList<ShowSlideDeckItem> items,
        int index,
        int warmGeneration)
    {
        if (warmGeneration != Volatile.Read(ref _warmGeneration))
            return;

        if (!CanRasterDeckThumbnails())
        {
            ShowNavigationDiagnostics.Log(
                "DeckThumb.WarmAt",
                $"aborted index={index} phase={_renderSession.ThumbnailRasterPhase}");
            return;
        }

        ShowSlideDeckItem item = items[index];
        if (item.Thumbnail is null || item.IsThumbnailContentRefreshPending || item.NeedsThumbnailRasterRefresh())
        {
            ShowNavigationDiagnostics.Log(
                "DeckThumb.WarmAt",
                $"raster slide={item.Slide.Id} index={index}/{items.Count}");
            try
            {
                await item.WarmThumbnailCacheAsync(_renderSession.NavigationWorkToken).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                ShowNavigationDiagnostics.Log("DeckThumb.WarmAt", $"cancelled slide={item.Slide.Id}");
                return;
            }
        }

        ScheduleWarm(show, items, index + 1, warmGeneration);
    }

    private bool CanRasterDeckThumbnails() =>
        _renderSession.ThumbnailRasterPhase is DeckThumbnailRasterPhase.Returning
            or DeckThumbnailRasterPhase.OnFrameReady;

    private static async Task WaitForOffFrameRasterPhaseAsync(
        CancellationToken cancellationToken,
        IShowRenderSession session)
    {
        int iterations = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DeckThumbnailRasterPhase phase = session.ThumbnailRasterPhase;
            if (phase == DeckThumbnailRasterPhase.OffFrame)
                return;

            if (phase == DeckThumbnailRasterPhase.Blocked)
                throw new OperationCanceledException();

            if (++iterations >= MaxRasterPhaseWaitIterations)
                throw new OperationCanceledException();

            await Task.Delay(16, cancellationToken).ConfigureAwait(true);
        }
    }
}
