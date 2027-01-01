using ChurchPresenter.Data;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>
/// What the room hears on Main: songs, videos and audio inputs together, with one upright meter for each channel of the app that Main
/// sends to its device. Each pair stands together. It belongs beside the picture of a preview for the operator, never over it, and never
/// in an output. Ensures: it is always there, and empty in silence; while nothing plays, no meter runs.
/// </summary>
public sealed partial class RoomMeter : UserControl
{
    /// <summary>A jump and the next song end one sound before the other starts. The meters run on for that time, so they fall and do not blink.</summary>
    readonly DispatcherTimer _rest;
    bool _runs;
    /// <summary>The numbers of the channels that have a meter now.</summary>
    int[] _shown = [];

    public RoomMeter()
    {
        InitializeComponent();
        _rest = Ui.Pause(500, () => { if (!LiveSignals.IsRoomOn) Turn(false); });
        Loaded += (_, _) => { LiveSignals.RoomChanged += Later; AudioSetup.Current.SoundChanged += Later; Update(); };
        Unloaded += (_, _) => { LiveSignals.RoomChanged -= Later; AudioSetup.Current.SoundChanged -= Later; _rest.Stop(); };
    }

    /// <summary>The sounds have threads of their own.</summary>
    void Later() => DispatcherQueue.Post(DispatcherQueuePriority.Normal, Update);

    void Update()
    {
        if (!IsLoaded) return;
        Build(AudioSetup.Current.RoomChannels);
        if (!LiveSignals.IsRoomOn) { if (_runs) _rest.Start(); return; }
        _rest.Stop();
        if (!_runs) Turn(true);
    }

    void Turn(bool on)
    {
        _runs = on;
        foreach (var (bar, channel) in Bars.Children.Cast<LevelMeter>().Zip(_shown)) bar.Source = on ? () => LiveSignals.RoomLevel(channel) : null;
    }

    void Build(IReadOnlyList<AudioChannel> channels)
    {
        ToolTipService.SetToolTip(Bars, $"Sound in the room: {string.Join(", ", channels.Select(c => c.Name))}");
        if (!channels.Select(c => c.Number).SequenceEqual(_shown))
        {
            _shown = channels.Select(c => c.Number).ToArray();
            Bars.Children.Clear();
            // Many channels are thinner, so sixteen still leave most of the column to the picture.
            var (width, gap) = channels.Count switch { <= 4 => (6, 4), <= 8 => (4, 2), _ => (2, 1) };
            for (int i = 0; i < channels.Count; i++)
                Bars.Children.Add(new LevelMeter(width) { Margin = new(i == 0 ? 0 : (_shown[i] - 1) / 2 == (_shown[i - 1] - 1) / 2 ? gap : 2 * gap, 0, 0, 0) });
            if (_runs) Turn(true);
        }
        foreach (var (bar, channel) in Bars.Children.Cast<LevelMeter>().Zip(channels))
        {
            AutomationProperties.SetName(bar, $"{channel.Name} in the room");
            AutomationProperties.SetAutomationId(bar, $"RoomLevel{channel.Number}");
        }
    }
}
