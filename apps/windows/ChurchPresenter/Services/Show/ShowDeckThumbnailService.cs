using ChurchPresenter.Hosting;
using ChurchPresenter.Services.Pipeline;
using ChurchPresenter.ViewModels;

using Microsoft.UI.Dispatching;

namespace ChurchPresenter.Services.Show;

/// <inheritdoc />
internal sealed class ShowDeckThumbnailService(
    IShowRenderSession renderSession,
    ISlideDeckThumbnailCache thumbnailCache,
    ILiveSessionQueryService liveSession) : IShowDeckThumbnailService
{
    /// <summary>
    /// Rows that render at once. Draws share the UI thread (the scene caches are not thread-safe), so lanes overlap only the
    /// awaited work: media loads and bitmap uploads.
    /// </summary>
    internal const int WarmLanes = 4;

    private const int MaxRasterPhaseWaitIterations = 600;

    private readonly IShowRenderSession _renderSession =
        renderSession ?? throw new ArgumentNullException(nameof(renderSession));

    private readonly ISlideDeckThumbnailCache _thumbnailCache =
        thumbnailCache ?? throw new ArgumentNullException(nameof(thumbnailCache));

    private readonly ILiveSessionQueryService _liveSession =
        liveSession ?? throw new ArgumentNullException(nameof(liveSession));

    private int _warmGeneration;

    // The queue the lanes run now, so a second page-ready call for the same cards does not start the warm again.
    private WarmQueue? _activeWarm;

    // The live presentation's card keys, taken while its cards were shown; they stay pinned while it stays live (I179).
    private string? _livePinPath;
    private string[] _livePinKeys = [];

    // The deck the last pin read, so a take re-pins the live cards at once instead of at the next open or refresh.
    private ShowViewModel? _pinnedShow;
    private bool _liveChangesSubscribed;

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
        DeckThumbnailVisibilityDiagnostics.LogMoment("unload", show, "bindingsKept=true");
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

        if (CanRasterDeckThumbnails() && IsSameWarmRunning(show))
        {
            ShowNavigationDiagnostics.Log("DeckThumb.OnPageReady", "warm already running for these cards");
            return;
        }

        // A newer page-ready call for other cards replaces the older queue instead of running a second one beside it.
        int warmGeneration = Interlocked.Increment(ref _warmGeneration);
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
        StartWarm(show, missing, warmGeneration);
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

            if (_thumbnailCache.HasImage(item.GetThumbnailCacheKey()))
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

        StartWarm(show, new[] { item }, warmGeneration);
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

        PinShownImages(show);
        BindCachedPixels(show, $"refresh.{moment}");
        List<ShowSlideDeckItem> warmTargets = targets
            .Where(static item => item.Thumbnail is null || item.IsThumbnailContentRefreshPending || item.NeedsThumbnailRasterRefresh())
            .ToList();
        if (warmTargets.Count == 0)
            return;

        StartWarm(show, warmTargets, warmGeneration);
    }

    private int BindCachedPixels(ShowViewModel show, string moment)
    {
        int bound = 0;
        foreach (ShowSlideDeckItem item in show.EnumerateDeckThumbnailItems())
        {
            if (item.Thumbnail is not null)
                continue;

            string cacheKey = item.GetThumbnailCacheKey();
            if (!_thumbnailCache.HasImage(cacheKey))
                continue;

            if (item.TryBindCachedPixels(moment))
                bound++;
        }

        return bound;
    }

    // The cards the deck shows now keep their images in the cache; everything else falls under the byte budget (I179).
    private string[] PinShownImages(ShowViewModel show)
    {
        _pinnedShow = show;
        if (!_liveChangesSubscribed)
        {
            _liveChangesSubscribed = true;
            _liveSession.Changed += (_, _) => (App.MainWindow?.DispatcherQueue)?.TryEnqueue(RepinAfterLiveChange);
        }

        List<ShowSlideDeckItem> shown = show.EnumerateDeckThumbnailItems().Distinct().ToList();
        string[] keys = shown.Select(static item => item.GetThumbnailCacheKey()).Distinct().ToArray();
        string? livePath = _liveSession.Current.LivePresentationPath;
        if (livePath is null)
        {
            _livePinPath = null;
            _livePinKeys = [];
        }
        else
        {
            // A playlist shows many presentations; only the cards of the live one are live.
            string[] liveKeys = shown
                .Where(item => IsSamePath(item.ThumbnailProject?.SourcePath, livePath))
                .Select(static item => item.GetThumbnailCacheKey())
                .Distinct()
                .ToArray();
            if (liveKeys.Length > 0)
            {
                _livePinPath = livePath;
                _livePinKeys = liveKeys;
            }
        }

        bool keepLive = _livePinPath is not null && IsSamePath(_livePinPath, livePath);
        _thumbnailCache.PinKeys(keepLive ? keys.Union(_livePinKeys).ToArray() : keys);
        ShowNavigationDiagnostics.Log(
            "DeckThumb.Pin",
            $"count={keys.Length} live={(keepLive ? _livePinKeys.Length : 0)} residentMB={_thumbnailCache.ResidentBytes / (1024 * 1024)}");
        return keys;
    }

    private void RepinAfterLiveChange()
    {
        if (_pinnedShow is { } show && !IsSamePath(_livePinPath, _liveSession.Current.LivePresentationPath))
            PinShownImages(show);
    }

    private static bool IsSamePath(string? a, string? b)
    {
        if (a is null || b is null)
            return false;

        try
        {
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }

    private bool IsSameWarmRunning(ShowViewModel show) =>
        _activeWarm is { IsRunning: true } queue
        && queue.Generation == Volatile.Read(ref _warmGeneration)
        && queue.Shown.SequenceEqual(show.EnumerateDeckThumbnailItems().Distinct());

    private void QueueWarm(ShowViewModel show, int warmGeneration)
    {
        PinShownImages(show);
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
        StartWarm(show, items, warmGeneration);
    }

    private void StartWarm(ShowViewModel show, IReadOnlyList<ShowSlideDeckItem> items, int warmGeneration)
    {
        var queue = new WarmQueue(items, show.EnumerateDeckThumbnailItems().Distinct().ToArray(), warmGeneration);
        _activeWarm = queue;
        int lanes = Math.Min(WarmLanes, items.Count);
        for (int lane = 0; lane < lanes; lane++)
            ScheduleWarm(show, queue, warmGeneration);
    }

    private void ScheduleWarm(ShowViewModel show, WarmQueue queue, int warmGeneration)
    {
        if (!queue.TryTake(out int index))
            return;

        DispatcherQueue? dispatcherQueue =
            DispatcherQueue.GetForCurrentThread() ?? App.MainWindow?.DispatcherQueue;
        if (dispatcherQueue is null)
        {
            _ = WarmLaneAsync(show, queue, index, warmGeneration);
            return;
        }

        // Low: a take, input, and layout queued at Normal or High run before the next image.
        dispatcherQueue.TryEnqueue(
            DispatcherQueuePriority.Low,
            () => _ = WarmLaneAsync(show, queue, index, warmGeneration));
    }

    private async Task WarmLaneAsync(ShowViewModel show, WarmQueue queue, int index, int warmGeneration)
    {
        bool keepGoing;
        try
        {
            keepGoing = await WarmAtAsync(queue.Items, index, warmGeneration).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            // The lanes run fire-and-forget: a fault stops this queue, so the next page-ready starts a new one (C674).
            ShowNavigationDiagnostics.Log("DeckThumb.WarmFault", $"index={index} {ex.GetType().Name}: {ex.Message}");
            keepGoing = false;
        }

        if (!keepGoing)
        {
            queue.Stop();
            return;
        }

        if (queue.CompleteOne())
        {
            ShowNavigationDiagnostics.Log("DeckThumb.WarmComplete", $"count={queue.Items.Count}");
            DeckThumbnailVisibilityDiagnostics.LogMoment("warm.complete", show);
        }

        ScheduleWarm(show, queue, warmGeneration);
    }

    /// <summary>Renders one row. Returns <c>false</c> when the queue must stop (newer queue, phase change, cancel).</summary>
    private async Task<bool> WarmAtAsync(
        IReadOnlyList<ShowSlideDeckItem> items,
        int index,
        int warmGeneration)
    {
        if (warmGeneration != Volatile.Read(ref _warmGeneration))
            return false;

        if (!CanRasterDeckThumbnails())
        {
            ShowNavigationDiagnostics.Log(
                "DeckThumb.WarmAt",
                $"aborted index={index} phase={_renderSession.ThumbnailRasterPhase}");
            return false;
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
                return false;
            }
        }

        return true;
    }

    // Hands out row indexes to the warm lanes in order. Lanes run on the UI thread, so no lock is needed.
    private sealed class WarmQueue(IReadOnlyList<ShowSlideDeckItem> items, IReadOnlyList<ShowSlideDeckItem> shown, int generation)
    {
        private int _next;
        private int _completed;
        private bool _stopped;

        public IReadOnlyList<ShowSlideDeckItem> Items { get; } = items;

        // Every card the deck showed when the queue started, warmed or not.
        public IReadOnlyList<ShowSlideDeckItem> Shown { get; } = shown;

        public int Generation { get; } = generation;

        public bool IsRunning => !_stopped && _completed < Items.Count;

        public void Stop() => _stopped = true;

        public bool TryTake(out int index)
        {
            index = _next;
            if (index >= Items.Count)
                return false;

            _next++;
            return true;
        }

        public bool CompleteOne() => ++_completed == Items.Count;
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
