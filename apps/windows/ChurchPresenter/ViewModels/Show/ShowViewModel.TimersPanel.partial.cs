using Microsoft.UI.Dispatching;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// The Timers panel's live values. Each row holds the timer snapshot from the last live-session change; a one-second UI tick only recomputes the shown value
/// from that snapshot (<c>EndsAt</c> minus now) and never reads the pipeline (I3, I9, I11). The tick runs only while a view shows the rows
/// (<see cref="AttachTimersView"/> to <see cref="DetachTimersView"/>) and a row is ticking; the view model stops it on dispose.
/// </summary>
public partial class ShowViewModel : IDisposable
{
    private DispatcherQueueTimer? _timerPanelTick;
    private int _timersViewCount;

    /// <summary>A view that shows the timer rows calls this when it loads, and <see cref="DetachTimersView"/> when it unloads.</summary>
    public void AttachTimersView()
    {
        _timersViewCount++;
        RefreshTimerPanel();
    }

    /// <summary>Pairs with <see cref="AttachTimersView"/>. Stops the tick when no view shows the rows.</summary>
    public void DetachTimersView()
    {
        _timersViewCount = Math.Max(0, _timersViewCount - 1);
        UpdateTimerPanelTick();
    }

    /// <summary>Stops and detaches the one-second tick.</summary>
    public void Dispose()
    {
        _timersViewCount = 0;
        if (_timerPanelTick is { } tick)
        {
            tick.Stop();
            tick.Tick -= OnTimerPanelTick;
            _timerPanelTick = null;
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>Recomputes every row at the current time, then starts or stops the one-second tick.</summary>
    private void RefreshTimerPanel()
    {
        DateTimeOffset now = _clock.GetUtcNow();
        foreach (ShowTimerPanelItem row in ShowTimers)
            row.Refresh(now);

        UpdateTimerPanelTick();
    }

    private void OnTimerPanelTick(DispatcherQueueTimer sender, object args) => RefreshTimerPanel();

    private void UpdateTimerPanelTick()
    {
        if (_timersViewCount == 0 || !ShowTimers.Any(static row => row.IsTicking))
        {
            _timerPanelTick?.Stop();
            return;
        }

        if (_timerPanelTick is null)
        {
            DispatcherQueue? queue = App.MainWindow?.DispatcherQueue ?? DispatcherQueue.GetForCurrentThread();
            if (queue is null)
                return;

            _timerPanelTick = queue.CreateTimer();
            _timerPanelTick.Interval = TimeSpan.FromSeconds(1);
            _timerPanelTick.Tick += OnTimerPanelTick;
        }

        if (!_timerPanelTick.IsRunning)
            _timerPanelTick.Start();
    }
}
