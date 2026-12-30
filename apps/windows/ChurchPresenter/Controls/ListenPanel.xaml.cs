using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace ChurchPresenter.Controls;

/// <summary>
/// The flyout that plays a file or an audio input on Preview. Ensures: the sound ends when the flyout closes, and it starts only when Preview
/// has a device, so nothing comes out of a device that the operator did not choose.
/// </summary>
public sealed partial class ListenPanel : UserControl
{
    readonly BinItem? _item;
    readonly AudioInput? _input;
    readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(100) }, _sought;
    bool _filling;

    static AudioOutput Preview => AudioSetup.Current.Output("preview");

    public static void Open(FrameworkElement at, BinItem item) => Show(at, new(item, null));
    public static void Open(FrameworkElement at, AudioInput input) => Show(at, new(null, input));

    static void Show(FrameworkElement at, ListenPanel panel)
    {
        var flyout = new Flyout { Content = panel, Placement = FlyoutPlacementMode.Bottom };
        flyout.Closed += (_, _) => panel.End();
        flyout.ShowAt(at);
        panel.Begin();
    }

    ListenPanel(BinItem? item, AudioInput? input)
    {
        InitializeComponent();
        (_item, _input) = (item, input);
        Title.Text = item?.Name ?? input!.Name;
        Transport.Visibility = Ui.Vis(item is not null);
        Meter.Visibility = Ui.Vis(input is not null);
        if (input is not null) Meter.Source = () => InputSounds.LevelOf(input);
        Scrub.Maximum = Math.Max(1, item?.Seconds ?? 1);
        _clock.Tick += (_, _) => ShowTime();
        // A drag gives many places, and each one is a new start of the sound.
        _sought = Ui.Pause(120, () => PreviewSound.Seek(Scrub.Value));
    }

    void Begin()
    {
        Preview.PropertyChanged += OnPreview;
        PreviewSound.Changed += Fill;
        if (Preview.HasDevice) Play();
        Fill();
        if (_item is not null) _clock.Start();
    }

    void End()
    {
        _clock.Stop();
        _sought.Stop();
        Preview.PropertyChanged -= OnPreview;
        PreviewSound.Changed -= Fill;
        PreviewSound.Stop();
        InputSounds.Listen(null);
    }

    void Play()
    {
        if (_item is not null) PreviewSound.Start(_item);
        else InputSounds.Listen(_input);
    }

    void OnPreview(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Fill();

    void Fill()
    {
        _filling = true;
        bool has = Preview.HasDevice;
        var devices = Preview.Devices.Where(d => d != AudioDevice.None).ToArray();
        if (!devices.SequenceEqual(DeviceBox.ItemsSource as AudioDevice[] ?? [])) DeviceBox.ItemsSource = devices;
        DeviceBox.SelectedItem = Preview.Device == AudioDevice.None ? null : Preview.Device;
        VolumeSlider.Value = Preview.Volume;
        Hint.Visibility = Ui.Lacks(PreviewSound.Problem);
        Hint.Text = !has ? "Choose the headphones first. It then plays there, and the room does not hear it." 
            : (SoundDevices.SharedWith(Preview) is null ? "Only you hear it" : "It plays on Preview") + (_item is null ? ", also while it is off or muted for the room." : ". It stops when you close this.");
        bool plays = PreviewSound.IsPlaying;
        PlayIcon.Glyph = plays ? "\uE769" : "\uE768";
        PlayButton.IsEnabled = Scrub.IsEnabled = has && PreviewSound.Problem.Length == 0;
        AutomationProperties.SetName(PlayButton, plays ? "Pause" : "Play");
        ToolTipService.SetToolTip(PlayButton, plays ? "Pause" : "Play");
        ShowCaution();
        _filling = false;
        ShowTime();
    }

    /// <summary>What went wrong, or who else hears it.</summary>
    void ShowCaution()
    {
        var (severity, text) =
            PreviewSound.Problem is { Length: > 0 } problem ? (problem == PreviewSound.NoSound ? InfoBarSeverity.Informational : InfoBarSeverity.Error, problem)
            : !Preview.Device.IsConnected ? (InfoBarSeverity.Warning, $"{Preview.Device.Name} is not connected. Nothing plays until it is back.")
            : SoundDevices.SharedWith(Preview) is { } other ? (InfoBarSeverity.Warning, $"{other.Title} plays on the same device, so others can hear this.")
            : Preview.IsMuted ? (InfoBarSeverity.Informational, "Preview is muted.")
            : (InfoBarSeverity.Informational, "");
        // A closed bar still takes the space between two controls.
        (Caution.Severity, Caution.Message, Caution.IsOpen, Caution.Visibility) = (severity, text, text.Length > 0, Ui.Has(text));
    }

    void ShowTime()
    {
        if (_item is null || _sought.IsEnabled) return;
        _filling = true;
        Scrub.Value = PreviewSound.Position;
        _filling = false;
        Time.Text = $"{BinItem.Time(Math.Floor(Scrub.Value))} / {BinItem.Time(_item.Seconds)}";
    }

    void OnPlay(object sender, RoutedEventArgs e) => PreviewSound.Toggle();

    void OnScrub(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_filling) return;
        _sought.Stop();
        _sought.Start();
        Time.Text = $"{BinItem.Time(Math.Floor(e.NewValue))} / {BinItem.Time(_item?.Seconds ?? 0)}";
    }

    void OnDevice(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || DeviceBox.SelectedItem is not AudioDevice device || device == Preview.Device) return;
        bool had = Preview.HasDevice;
        Preview.Choose(device);
        if (!had && Preview.HasDevice) Play();
        Fill();
    }

    void OnVolume(object sender, RangeBaseValueChangedEventArgs e) { if (!_filling) Preview.Volume = e.NewValue; }
}
