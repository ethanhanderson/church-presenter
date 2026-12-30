using ChurchPresenter.Data;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Controls;

/// <summary>
/// The level of what the room hears on Main: songs, videos and audio inputs together. It is there while something plays, also when that is
/// silent, so an operator can tell a silent video from no video. Else it is clear, and its place stays free, so nothing moves.
/// </summary>
public sealed partial class RoomMeter : UserControl
{
    readonly LevelMeter _meter = new() { VerticalAlignment = VerticalAlignment.Center };
    /// <summary>A jump and the next song end one sound before the other starts. The meter stays for that time.</summary>
    readonly DispatcherTimer _gone;

    public RoomMeter()
    {
        AutomationProperties.SetName(_meter, "Sound in the room");
        AutomationProperties.SetAutomationId(_meter, "RoomLevel");
        var place = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Children = { _meter } };
        ToolTipService.SetToolTip(place, "Sound in the room");
        (Content, IsTabStop, Opacity, OpacityTransition) = (place, false, 0, new ScalarTransition());
        _gone = Ui.Pause(500, () => { if (LiveSignals.RoomLevel is null) Rest(); });
        Loaded += (_, _) => { LiveSignals.RoomChanged += Later; Update(); };
        Unloaded += (_, _) => { LiveSignals.RoomChanged -= Later; _gone.Stop(); };
    }

    /// <summary>The sounds have threads of their own.</summary>
    void Later() => DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Normal, Update);

    void Update()
    {
        if (!IsLoaded) return;
        if (LiveSignals.RoomLevel is null) { if (Opacity > 0) _gone.Start(); return; }
        _gone.Stop();
        Opacity = 1;
        _meter.Source ??= () => LiveSignals.RoomLevel ?? 0;
    }

    void Rest() { Opacity = 0; _meter.Source = null; }
}
