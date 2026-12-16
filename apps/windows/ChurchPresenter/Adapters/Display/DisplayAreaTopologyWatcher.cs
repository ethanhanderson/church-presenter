using ChurchPresenter.Services.Output.Displays;

using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.Windows.System.Power;

namespace ChurchPresenter.Adapters.Display;

/// <summary>
/// Display hot-plug adapter over the Windows App SDK <c>DisplayAreaWatcher</c> (REQ-OUT-044, REQ-OUT-092).
/// The one display adapter that owns the watcher.
/// Requires: <c>Start</c> runs on the UI thread (<c>DisplayArea.CreateWatcher()</c>).
/// Ensures: forwards DisplayAreaWatcher Added, Removed, and Updated as one change per burst (300 ms quiet window, inside the 500 ms contract); ignores the initial enumeration; never rewrites screen ids (I20, I148).
/// Ensures: after each burst, and when the displays turn on or the PC resumes, re-reads the monitor list a few times over about 20 s
/// and raises one more change when the list differs from the last one raised, so a monitor that wakes from sleep does not stay Missing (I148).
/// </summary>
internal sealed class DisplayAreaTopologyWatcher(DispatcherQueue dispatcher, IMonitorService monitors) : IDisplayTopologyWatcher
{
    private static readonly TimeSpan DebounceInterval = TimeSpan.FromMilliseconds(300);

    // A monitor that wakes can report its display path some seconds after the watcher event (DisplayPort link training), so the re-reads spread out.
    private static readonly TimeSpan[] SettleDelays =
    [
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(3),
        TimeSpan.FromSeconds(6),
        TimeSpan.FromSeconds(8),
    ];

    private readonly DispatcherQueue _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    private readonly IMonitorService _monitors = monitors ?? throw new ArgumentNullException(nameof(monitors));
    private readonly DisplayChangeAccumulator _pending = new();
    private DisplayAreaWatcher? _watcher;
    private DispatcherQueueTimer? _timer;
    private DispatcherQueueTimer? _settleTimer;
    private int _settleStep;
    private string _lastFingerprint = string.Empty;
    private bool _enumerationCompleted;

    /// <inheritdoc />
    public event EventHandler<DisplayTopologyChange>? Changed;

    /// <inheritdoc />
    public void Start()
    {
        if (_watcher is not null)
            return;

        _enumerationCompleted = false;
        _timer = CreateTimer(Timer_Tick);
        _settleTimer = CreateTimer(SettleTimer_Tick);
        _lastFingerprint = Fingerprint();

        _watcher = DisplayArea.CreateWatcher();
        _watcher.Added += Watcher_Added;
        _watcher.Removed += Watcher_Removed;
        _watcher.Updated += Watcher_Updated;
        _watcher.EnumerationCompleted += Watcher_EnumerationCompleted;
        _watcher.Start();

        PowerManager.DisplayStatusChanged += Power_DisplayStatusChanged;
        PowerManager.SystemSuspendStatusChanged += Power_SystemSuspendStatusChanged;
    }

    /// <inheritdoc />
    public void Stop()
    {
        DisplayAreaWatcher? watcher = _watcher;
        if (watcher is null)
            return;

        PowerManager.DisplayStatusChanged -= Power_DisplayStatusChanged;
        PowerManager.SystemSuspendStatusChanged -= Power_SystemSuspendStatusChanged;

        _watcher = null;
        watcher.Added -= Watcher_Added;
        watcher.Removed -= Watcher_Removed;
        watcher.Updated -= Watcher_Updated;
        watcher.EnumerationCompleted -= Watcher_EnumerationCompleted;
        watcher.Stop();

        StopTimer(ref _timer, Timer_Tick);
        StopTimer(ref _settleTimer, SettleTimer_Tick);
        _pending.Take();
    }

    private DispatcherQueueTimer CreateTimer(Windows.Foundation.TypedEventHandler<DispatcherQueueTimer, object> tick)
    {
        DispatcherQueueTimer timer = _dispatcher.CreateTimer();
        timer.IsRepeating = false;
        timer.Interval = DebounceInterval;
        timer.Tick += tick;
        return timer;
    }

    private static void StopTimer(ref DispatcherQueueTimer? timer, Windows.Foundation.TypedEventHandler<DispatcherQueueTimer, object> tick)
    {
        if (timer is null)
            return;

        timer.Stop();
        timer.Tick -= tick;
        timer = null;
    }

    private void Watcher_EnumerationCompleted(DisplayAreaWatcher sender, object args) => _enumerationCompleted = true;

    private void Watcher_Added(DisplayAreaWatcher sender, DisplayArea args) => Note(args, _pending.NoteAdded);

    private void Watcher_Removed(DisplayAreaWatcher sender, DisplayArea args) => Note(args, _pending.NoteRemoved);

    private void Watcher_Updated(DisplayAreaWatcher sender, DisplayArea args) => Note(args, _pending.NoteUpdated);

    private void Note(DisplayArea area, Action<string> record)
    {
        if (!_enumerationCompleted || _timer is null)
            return;

        record(area.DisplayId.Value.ToString());
        _timer.Stop();
        _timer.Start();
    }

    private void Timer_Tick(DispatcherQueueTimer sender, object args)
    {
        DisplayTopologyChange? change = _pending.Take();
        _lastFingerprint = Fingerprint();
        if (change is not null)
            Changed?.Invoke(this, change);

        BeginSettle();
    }

    // PowerManager raises its events on a background thread; the timers belong to the UI thread.
    private void Power_DisplayStatusChanged(object? sender, object args)
    {
        if (PowerManager.DisplayStatus == DisplayStatus.On)
            _dispatcher.TryEnqueue(BeginSettle);
    }

    private void Power_SystemSuspendStatusChanged(object? sender, object args)
    {
        if (PowerManager.SystemSuspendStatus is SystemSuspendStatus.AutoResume or SystemSuspendStatus.ManualResume)
            _dispatcher.TryEnqueue(BeginSettle);
    }

    private void BeginSettle()
    {
        _settleStep = 0;
        ScheduleSettle();
    }

    private void ScheduleSettle()
    {
        if (_settleTimer is null || _settleStep >= SettleDelays.Length)
            return;

        _settleTimer.Stop();
        _settleTimer.Interval = SettleDelays[_settleStep++];
        _settleTimer.Start();
    }

    private void SettleTimer_Tick(DispatcherQueueTimer sender, object args)
    {
        string fingerprint = Fingerprint();
        if (!string.Equals(fingerprint, _lastFingerprint, StringComparison.Ordinal))
        {
            _lastFingerprint = fingerprint;
            Changed?.Invoke(this, new DisplayTopologyChange([], [], []));
        }

        ScheduleSettle();
    }

    private string Fingerprint()
    {
        try
        {
            return string.Join('|', _monitors.GetMonitors()
                .Select(static monitor => $"{monitor.StableKey}@{monitor.X},{monitor.Y},{monitor.Width}x{monitor.Height}")
                .Order(StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return string.Empty;
        }
    }
}
