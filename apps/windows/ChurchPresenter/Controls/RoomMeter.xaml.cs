using ChurchPresenter.Data;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>
/// What the room hears on Main, over the picture of the preview: songs, videos and audio inputs together, with one upright meter for each
/// channel of the app that Main sends to its device. Each pair stands together. It is there while something plays, also when that is
/// silent, so an operator can tell a silent video from no video. Else it is clear, so it covers nothing.
/// </summary>
public sealed partial class RoomMeter : UserControl
{
    /// <summary>A jump and the next song end one sound before the other starts. The meters stay for that time.</summary>
    readonly DispatcherTimer _gone;
    /// <summary>The numbers of the channels that have a meter now.</summary>
    int[] _shown = [];

    public RoomMeter()
    {
        InitializeComponent();
        _gone = Ui.Pause(500, () => { if (!LiveSignals.IsRoomOn) Turn(false); });
        Loaded += (_, _) => { LiveSignals.RoomChanged += Later; AudioSetup.Current.SoundChanged += Later; Update(); };
        Unloaded += (_, _) => { LiveSignals.RoomChanged -= Later; AudioSetup.Current.SoundChanged -= Later; _gone.Stop(); };
    }

    /// <summary>The sounds have threads of their own.</summary>
    void Later() => DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Normal, Update);

    void Update()
    {
        if (!IsLoaded) return;
        if (!LiveSignals.IsRoomOn) { if (Opacity > 0) _gone.Start(); return; }
        _gone.Stop();
        Build(AudioSetup.Current.RoomChannels);
        if (Opacity < 1) Turn(true);
    }

    void Turn(bool on)
    {
        (Opacity, IsHitTestVisible) = (on ? 1 : 0, on);
        foreach (var (bar, channel) in Bars.Children.Cast<LevelMeter>().Zip(_shown)) bar.Source = on ? () => LiveSignals.RoomLevel(channel) : null;
    }

    void Build(IReadOnlyList<AudioChannel> channels)
    {
        ToolTipService.SetToolTip(Back, $"Sound in the room: {string.Join(", ", channels.Select(c => c.Name))}");
        if (!channels.Select(c => c.Number).SequenceEqual(_shown))
        {
            _shown = channels.Select(c => c.Number).ToArray();
            Bars.Children.Clear();
            // Many channels are thinner, so sixteen take less than a third of the preview.
            var (width, gap) = channels.Count switch { <= 4 => (6, 4), <= 8 => (4, 3), _ => (3, 2) };
            for (int i = 0; i < channels.Count; i++)
                Bars.Children.Add(new LevelMeter(width) { Margin = new(i == 0 ? 0 : (_shown[i] - 1) / 2 == (_shown[i - 1] - 1) / 2 ? gap : 2 * gap, 0, 0, 0) });
            if (Opacity > 0) Turn(true);
        }
        foreach (var (bar, channel) in Bars.Children.Cast<LevelMeter>().Zip(channels))
        {
            AutomationProperties.SetName(bar, $"{channel.Name} in the room");
            AutomationProperties.SetAutomationId(bar, $"RoomLevel{channel.Number}");
        }
    }
}
