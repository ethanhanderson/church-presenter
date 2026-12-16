using ChurchPresenter.Features.Show.Output;
using ChurchPresenter.Hosting;
using ChurchPresenter.ViewModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace ChurchPresenter.Features.Show.Shell;

internal interface IShowNavigationLifecycleHost
{
    int DiagnosticsInstanceId { get; }

    ShowViewModel ViewModel { get; }

    ProgramOutputSurface? ProgramOutputSurfaceHost { get; }

    DispatcherQueue DispatcherQueue { get; }

    void OnCachedRevisitLayoutRefresh();

    void OnCachedRevisitFinished();

    void OnStartupCompositorReady();

    void RestoreKeyboardFocus();
}

/// <summary>
/// Show page navigation lifecycle: render session phases, deck thumbnails, and preview attach timing.
/// Deck thumbnails bind cached pixels and warm on <see cref="FrameworkElement.Loaded"/> with at most one
/// dispatcher pass for layout; operator preview attach stays on the compositor-settle path.
/// </summary>
internal sealed class ShowNavigationLifecycle
{
    private const int PreviewCompositorSettlePasses = 4;

    private readonly IShowNavigationLifecycleHost _host;

    public ShowNavigationLifecycle(IShowNavigationLifecycleHost host)
    {
        _host = host;
    }

    public void TeardownForNavigation()
    {
        ShowNavigationDiagnostics.Log(
            "TeardownForNavigation",
            $"bisect={ShowRenderBisect.DescribeActiveFlags()}",
            _host.DiagnosticsInstanceId);
        App.Services?.GetService<IShowRenderSession>()?.BeginShowNavigationTeardown();
        App.Services?.GetService<ISlideDeckThumbnailCache>()?.CancelInflight();
        App.Services?.GetService<IShowDeckThumbnailService>()?.PrepareForNavigationThumbnails(_host.ViewModel);
        App.Services?.GetService<IShowDeckThumbnailService>()?.CancelWarm();
        _host.ProgramOutputSurfaceHost?.TeardownForNavigation();
    }

    public void OnNavigatedTo()
    {
        IShowRenderSession? session = App.Services?.GetService<IShowRenderSession>();
        if (session?.ThumbnailRasterPhase == DeckThumbnailRasterPhase.Blocked)
            session.MarkShowReturning();

        App.Services?.GetService<IShowDeckThumbnailService>()?
            .BindVisibleCachedThumbnails(_host.ViewModel, "navigatedTo");
    }

    public void OnLoaded()
    {
        IShowRenderSession? session = App.Services?.GetService<IShowRenderSession>();
        session?.MarkShowReturning();
        ShowNavigationDiagnostics.Log(
            "Loaded",
            $"revisit={session?.HasCompletedInitialShowLoad == true}",
            _host.DiagnosticsInstanceId);

        if (session?.HasCompletedInitialShowLoad == true)
        {
            BeginReturnShowLoad();
            return;
        }

        _ = RunFirstShowLoadAsync(session);
    }

    public void OnUnloaded()
    {
        ShowNavigationDiagnostics.Log("Unloaded", $"instance={_host.DiagnosticsInstanceId}", _host.DiagnosticsInstanceId);
        App.Services?.GetService<IShowDeckThumbnailService>()?.OnShowUnloaded(_host.ViewModel);
    }

    private async Task RunFirstShowLoadAsync(IShowRenderSession? session)
    {
        try
        {
            DeckThumbnailVisibilityDiagnostics.LogMoment("startup.beforeInit", _host.ViewModel);
            await _host.ViewModel.InitializeAsync().ConfigureAwait(true);
            session?.MarkInitialShowLoadComplete();
            DeckThumbnailVisibilityDiagnostics.LogMoment("startup.afterInit", _host.ViewModel);

            App.Services?.GetService<IShowDeckThumbnailService>()?.BeginCachePrefetch(_host.ViewModel);

            ScheduleDeckThumbnailsOnLoaded(() =>
            {
                ScheduleOperatorPreviewAttach();
                _host.RestoreKeyboardFocus();
            });

            _ = _host.ViewModel.LoadShowControlsAsync();
        }
        catch (Exception ex)
        {
            _host.ViewModel.ReportAlert(OperatorAlertArea.ShowSidebar, OperatorAlert.Failure($"Show startup failed: {ex.Message}"));
        }
    }

    private void BeginReturnShowLoad()
    {
        ShowNavigationDiagnostics.Log("ReturnShowLoad", "refresh presentation + deck thumbnails", _host.DiagnosticsInstanceId);
        _ = RunReturnShowLoadAsync();
    }

    private async Task RunReturnShowLoadAsync()
    {
        try
        {
            await _host.ViewModel.RefreshOpenPresentationOnShowReturnAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _host.ViewModel.ReportAlert(OperatorAlertArea.ShowSidebar, OperatorAlert.Failure($"Show reload failed: {ex.Message}"));
            ShowNavigationDiagnostics.Log("ReloadFailed", ex.Message, _host.DiagnosticsInstanceId);
        }

        _host.OnCachedRevisitLayoutRefresh();
        ScheduleDeckThumbnailsOnLoaded(() =>
        {
            _host.OnCachedRevisitFinished();
            ScheduleOperatorPreviewAttach();
            _host.RestoreKeyboardFocus();
        });
    }

    private void ScheduleDeckThumbnailsOnLoaded(Action? afterBind = null)
    {
        _host.DispatcherQueue.TryEnqueue(
            DispatcherQueuePriority.Normal,
            () =>
            {
                App.Services?.GetService<IShowDeckThumbnailService>()?
                    .OnShowPageReady(_host.ViewModel, afterBind);
            });
    }

    private void ScheduleAfterCompositorSettled(Action action, int passes = 4)
    {
        ShowNavigationDiagnostics.Log("CompositorSettled", $"defer dispatcher passes={passes}", _host.DiagnosticsInstanceId);

        void EnqueuePass(int remaining)
        {
            if (remaining > 1)
            {
                _host.DispatcherQueue.TryEnqueue(
                    DispatcherQueuePriority.Low,
                    () => EnqueuePass(remaining - 1));
                return;
            }

            ShowNavigationDiagnostics.Log("CompositorSettled", "completed", _host.DiagnosticsInstanceId);
            try
            {
                action();
            }
            catch (Exception ex)
            {
                _host.ViewModel.ReportAlert(OperatorAlertArea.ShowSidebar, OperatorAlert.Failure($"Show reload failed: {ex.Message}"));
                ShowNavigationDiagnostics.Log("ReloadFailed", ex.Message, _host.DiagnosticsInstanceId);
            }
        }

        EnqueuePass(passes);
    }

    private void ScheduleOperatorPreviewAttach()
    {
        ScheduleAfterCompositorSettled(
            () =>
            {
                App.Services?.GetService<IShowRenderSession>()?.MarkShowOnFrameCompositorReady();
                _host.ProgramOutputSurfaceHost?.SchedulePreviewAttachWhenCompositorReady();
            },
            passes: PreviewCompositorSettlePasses);
    }
}
