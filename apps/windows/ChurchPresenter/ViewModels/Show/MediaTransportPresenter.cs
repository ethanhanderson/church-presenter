using ChurchPresenter.Services.Media;
using ChurchPresenter.Services.Pipeline;

using CommunityToolkit.Mvvm.ComponentModel;

using Microsoft.UI.Dispatching;

namespace ChurchPresenter.ViewModels;

/// <summary>
/// Observable transport state for the Show output panel. Lane snapshots come from
/// <see cref="IMediaTransportService"/> (MED-020–021); occupancy-only live-session query
/// events do not carry playback position (REQ-WIN-005).
/// </summary>
public sealed partial class MediaTransportPresenter : ObservableObject
{
    private readonly IMediaTransportService _transport;
    private readonly ILiveSessionQueryService _liveSessionQuery;
    private readonly DispatcherQueue? _dispatcherQueue;
    private readonly DispatcherQueueTimer? _clockTimer;
    private MediaPlaybackTarget _selectedTransportTarget = MediaPlaybackTarget.MediaFiles;
    private bool _isScrubbing;

    public MediaTransportPresenter(IMediaTransportService transport, ILiveSessionQueryService liveSessionQuery)
    {
        _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        _liveSessionQuery = liveSessionQuery ?? throw new ArgumentNullException(nameof(liveSessionQuery));
        _dispatcherQueue = App.MainWindow?.DispatcherQueue ?? DispatcherQueue.GetForCurrentThread();
        _transport.Changed += (_, _) => Refresh();
        _liveSessionQuery.Changed += (_, _) => Refresh();
        if (_dispatcherQueue is not null)
        {
            _clockTimer = _dispatcherQueue.CreateTimer();
            _clockTimer.Interval = TimeSpan.FromMilliseconds(100);
            _clockTimer.IsRepeating = true;
            _clockTimer.Tick += (_, _) => RefreshCore();
        }

        Refresh();
    }

    public MediaPlaybackTarget SelectedTransportTarget
    {
        get => _selectedTransportTarget;
        set
        {
            if (SetProperty(ref _selectedTransportTarget, value))
                Refresh();
        }
    }

    public bool IsScrubbing => _isScrubbing;

    /// <summary>
    /// The live media layers (built-in and custom) a transport picker lists, newest take first (C737).
    /// The Media lane acts on the layer marked active; the picker sets <see cref="SelectedMediaLayer"/>.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<LiveMediaLayerOption> LiveMediaLayers { get; set; } = [];

    /// <summary>The media layer the operator chose for the Media lane, or null to follow the most recent live media layer.</summary>
    public ChurchPresenter.Backend.Layers.LayerId? SelectedMediaLayer
    {
        get => _transport.SelectedMediaLayer;
        set
        {
            _transport.SelectedMediaLayer = value;
            OnPropertyChanged();
            Refresh();
        }
    }

    [ObservableProperty]
    public partial bool HasActiveCue { get; set; }

    [ObservableProperty]
    public partial bool CanControlTransport { get; set; }

    [ObservableProperty]
    public partial bool IsPlaying { get; set; }

    [ObservableProperty]
    public partial string TransportCueName { get; set; } = "No media";

    [ObservableProperty]
    public partial string TransportPositionLabel { get; set; } = "0:00";

    [ObservableProperty]
    public partial string TransportRemainingLabel { get; set; } = "0:00";

    [ObservableProperty]
    public partial double TransportSliderMaximum { get; set; } = 1;

    [ObservableProperty]
    public partial double TransportSliderValue { get; set; }

    public void Refresh()
    {
        if (_dispatcherQueue == null || _dispatcherQueue.HasThreadAccess)
        {
            RefreshCore();
            return;
        }

        _ = _dispatcherQueue.TryEnqueue(RefreshCore);
    }

    private void RefreshCore()
    {
        // One transport read for each tick: the display and the picker list come from the same layer (C737).
        TransportSnapshot snapshot = _transport.GetSnapshot(SelectedTransportTarget);
        if (!snapshot.LiveMediaLayers.SequenceEqual(LiveMediaLayers))
            LiveMediaLayers = snapshot.LiveMediaLayers;

        TransportDisplaySnapshot display = snapshot.Display;
        HasActiveCue = display.HasActiveCue;
        CanControlTransport = display.IsEnabled;
        IsPlaying = display.IsPlaying;
        TransportCueName = string.IsNullOrWhiteSpace(display.Name) ? ResolveEmptyCueName(SelectedTransportTarget) : display.Name;
        TransportPositionLabel = display.PositionLabel;
        TransportRemainingLabel = display.DurationSeconds.HasValue
            ? FormatRemaining(display.DurationSeconds.Value - display.PositionSeconds)
            : "0:00";
        TransportSliderMaximum = display.DurationSeconds.GetValueOrDefault() > 0
            ? display.DurationSeconds.GetValueOrDefault()
            : 1;
        if (!_isScrubbing)
            TransportSliderValue = display.PositionSeconds;

        UpdateClockTimer(display.IsPlaying && display.IsEnabled);
    }

    public void BeginScrub()
    {
        _isScrubbing = true;
        _transport.BeginScrub(SelectedTransportTarget);
    }

    public void UpdateScrubPosition(double positionSeconds)
    {
        _transport.UpdateScrub(positionSeconds);
        TransportSliderValue = Math.Max(0, positionSeconds);
    }

    public void CommitScrubPosition(double positionSeconds)
    {
        _transport.UpdateScrub(positionSeconds);
        _ = _transport.CommitScrubAsync(SelectedTransportTarget);
        _isScrubbing = false;
        Refresh();
    }

    public void CancelScrub()
    {
        _isScrubbing = false;
        Refresh();
    }

    private void UpdateClockTimer(bool running)
    {
        if (_clockTimer is null)
            return;

        if (running)
        {
            if (!_clockTimer.IsRunning)
                _clockTimer.Start();
            return;
        }

        if (_clockTimer.IsRunning)
            _clockTimer.Stop();
    }

    private static string FormatRemaining(double remainingSeconds)
    {
        int seconds = Math.Max(0, (int)Math.Floor(remainingSeconds));
        int minutes = seconds / 60;
        seconds %= 60;
        return $"-{minutes}:{seconds:00}";
    }

    private static string ResolveEmptyCueName(MediaPlaybackTarget target) =>
        target switch
        {
            MediaPlaybackTarget.AudioFiles => "No audio",
            MediaPlaybackTarget.Announcements => "No announcement",
            _ => "No presentation media",
        };
}
