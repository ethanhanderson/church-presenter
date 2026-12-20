using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Pages;

/// <summary>Settings › Audio › one output. The parameter is the <see cref="AudioOutput"/>.</summary>
public sealed partial class AudioOutputPage : Page
{
    AudioOutput _o = null!;
    bool _filling;

    public AudioOutputPage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        _o = e.Parameter as AudioOutput ?? AudioSetup.Current.Output("main");
        SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Audio, SettingsNav.Output(_o));
        _filling = true;
        OnCard.Visibility = Ui.Vis(_o.CanTurnOff);
        DelayCard.Visibility = Ui.Vis(_o.HasDelay);
        DeviceBox.ItemsSource = _o.Devices;
        DeviceBox.SelectedItem = _o.Device;
        VolumeSlider.Value = _o.Volume;
        MuteSwitch.IsOn = _o.IsMuted;
        DelayBox.Value = _o.DelayMs;
        OnSwitch.IsOn = _o.IsOn;
        _filling = false;
        Refresh();
    }

    /// <summary>The routing summary, the volume figure, and which cards apply while the output is off or follows Main.</summary>
    void Refresh()
    {
        VolumeText.Text = $"{_o.Volume:0}";
        RoutingCard.IsEnabled = !_o.FollowsMain && _o.IsOn;
        RoutingCard.Description = _o.FollowsMain ? "Uses Main's routing"
            : _o.RouteCount == 0 ? "No channels routed: nothing is heard"
            : IsOneToOne() ? $"Channel 1 to 1, 2 to 2, up to {_o.RouteCount}"
            : $"{_o.RouteCount} routes";
        foreach (var card in new Control[] { DeviceBox, VolumeSlider, MuteSwitch, DelayBox, TestButton }) card.IsEnabled = _o.IsOn;
    }

    bool IsOneToOne()
    {
        for (int i = 1; i <= _o.RouteCount; i++) if (!_o.IsRouted(i, i)) return false;
        return true;
    }

    void OnOnToggled(object sender, RoutedEventArgs e) { if (_filling) return; _o.IsOn = OnSwitch.IsOn; Refresh(); }

    void OnDeviceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || DeviceBox.SelectedItem is not AudioDevice d) return;
        _o.Device = d;
        // A new device starts with the plain 1:1 routing, as it would after "Auto".
        if (_o.RouteCount == 0 && d.Channels > 0) _o.AutoRoute();
        Refresh();
    }

    void OnVolumeChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_filling) return;
        _o.Volume = e.NewValue;
        Refresh();
    }

    void OnMuteToggled(object sender, RoutedEventArgs e) { if (!_filling) _o.IsMuted = MuteSwitch.IsOn; }

    void OnDelayChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_filling) return;
        _o.DelayMs = double.IsNaN(args.NewValue) ? 0 : args.NewValue;
        if (DelayBox.Value != _o.DelayMs) DelayBox.Value = _o.DelayMs;
    }

    void OnRoutingClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(AudioRoutingPage), _o);

    /// <summary>The prototype plays no sound, so the button shows the tone playing for as long as a real one lasts.</summary>
    async void OnTest(object sender, RoutedEventArgs e)
    {
        TestButton.Content = "Playing";
        TestButton.IsEnabled = false;
        await Task.Delay(1500);
        TestButton.Content = "Play";
        TestButton.IsEnabled = _o.IsOn;
    }
}
