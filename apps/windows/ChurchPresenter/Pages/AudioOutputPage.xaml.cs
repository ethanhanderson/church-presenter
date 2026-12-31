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
        NameCard.Visibility = DeleteCard.Visibility = Ui.Vis(_o.IsAdded);
        NameBox.Text = _o.Title;
        DelayCard.Visibility = Ui.Vis(_o.HasDelay);
        DeviceBox.ItemsSource = _o.Devices;
        DeviceBox.SelectedItem = _o.Device;
        VolumeSlider.Value = _o.Volume;
        MuteSwitch.IsOn = _o.IsMuted;
        DelayBox.Value = _o.DelayMs;
        if (!_o.IsMain) DelayCard.Description = "Holds the sound back, for speakers that are far from the ones of Main.";
        OnSwitch.IsOn = _o.IsOn;
        _filling = false;
        _o.PropertyChanged += OnOutputChanged;
        TestCard.Visibility = Ui.Vis(!_o.CanTurnOff);
        BuildPlays();
        Refresh();
    }

    /// <summary>The routing summary, the volume figure, and which cards apply while the output is off or follows Main.</summary>
    void Refresh()
    {
        ShowStatus();
        VolumeText.Text = $"{_o.Volume:0}";
        RoutingCard.IsEnabled = _o.IsOn && _o.DeviceChannels > 0;
        RoutingCard.Description = _o.DeviceChannels == 0 ? "Choose a device first"
            : _o.RouteCount == 0 ? "No channels routed: nothing is heard"
            : _o.IsUsual && _o.RouteCount > _o.DeviceChannels ? "All channels, in turn over the channels of the device"
            : _o.IsUsual ? $"Channel 1 to 1, 2 to 2, up to {_o.RouteCount}"
            : $"{_o.RouteCount} routes";
        foreach (var card in new Control[] { DeviceBox, VolumeSlider, MuteSwitch, DelayBox }) card.IsEnabled = _o.IsOn;
        TestButton.IsEnabled = _o.IsOn && _o.HasDevice;
    }

    // ---- What plays here ----

    /// <summary>A check box for each source and each audio input. Without another output there is no choice, so Main shows none.</summary>
    void BuildPlays()
    {
        PlaysCard.Visibility = Ui.Vis(_o.TakesSources && AudioSetup.Current.HasMore);
        if (PlaysCard.Visibility == Visibility.Collapsed) return;
        PlaysPanel.Children.Clear();
        void Row(string name, Func<IReadOnlyList<string>?> get, Action<IReadOnlyList<string>> set)
        {
            var box = new CheckBox { Content = name, IsChecked = AudioSetup.Current.On(get()).Contains(_o) };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(box, "OutputPlaysSource");
            box.Click += (_, _) => { set(PlaysOnButton.With(get(), _o, box.IsChecked == true)); Summarize(); ShowStatus(); };
            PlaysPanel.Children.Add(box);
        }
        foreach (var s in AudioSetup.Current.Sources(LiveState.Current.Layers)) Row(s.Name, () => s.Outputs, keys => s.Outputs = keys);
        foreach (var i in AudioInputs.All) Row(i.Name, () => i.Outputs, keys => AudioInputPage.ChangeOutputs(i, keys));
        Summarize();
    }

    /// <summary>The names of what plays here.</summary>
    string[] Players => AudioSetup.Current.Sources(LiveState.Current.Layers).Where(s => AudioSetup.Current.On(s.Outputs).Contains(_o)).Select(s => s.Name)
        .Concat(AudioInputs.All.Where(i => AudioSetup.Current.On(i.Outputs).Contains(_o)).Select(i => i.Name)).ToArray();

    void Summarize() => PlaysCard.Description = Players is { Length: > 0 } names ? string.Join(", ", names) : "Nothing yet";

    // ---- Name and delete ----

    void OnNameKey(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e) { if (e.Key == Windows.System.VirtualKey.Enter) Rename(); }
    void OnRename(object sender, RoutedEventArgs e) => Rename();

    void Rename()
    {
        if (!_o.IsAdded) return;
        if (NameBox.Text.Trim() is { Length: > 0 } name && name != _o.Title) _o.Title = AudioSetup.Current.FreeName(name, _o);
        NameBox.Text = _o.Title;
        SettingsNav.Name(Crumbs, _o.Title);
        Refresh();
    }

    void OnDelete(object sender, RoutedEventArgs e)
    {
        var setup = AudioSetup.Current;
        void Go()
        {
            int at = setup.Outputs.IndexOf(_o);
            var output = _o;
            setup.Remove(output);
            Trash.Push("outputs", output.Title, () => setup.Put(output, at));
            SettingsNav.Open(Frame, SettingsNav.Audio);
        }
        // What plays on another output too is still heard.
        var only = setup.Sources(LiveState.Current.Layers).Where(s => setup.On(s.Outputs) is [var one] && one == _o).Select(s => s.Name)
            .Concat(AudioInputs.All.Where(i => setup.On(i.Outputs) is [var one] && one == _o).Select(i => i.Name)).ToArray();
        if (only.Length == 0) Go();
        else Ask.Confirm(DeleteButton, $"{string.Join(", ", only)} {(only.Length == 1 ? "plays" : "play")} only on “{_o.Title}”. If you delete it, nobody hears {(only.Length == 1 ? "it" : "them")} until you choose another output.", "Delete", Go);
    }

    void OnOnToggled(object sender, RoutedEventArgs e) { if (_filling) return; _o.IsOn = OnSwitch.IsOn; Refresh(); }

    void OnDeviceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || DeviceBox.SelectedItem is not AudioDevice d) return;
        _o.Choose(d);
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

    async void OnTest(object sender, RoutedEventArgs e)
    {
        TestButton.Content = "Playing";
        TestButton.IsEnabled = false;
        var problem = await Controls.Rendering.SoundDeck.Test(_o);
        TestButton.Content = "Play";
        TestButton.IsEnabled = _o.IsOn && _o.HasDevice;
        if (problem.Length > 0) (Status.Severity, Status.Title, Status.Message, Status.IsOpen) = (InfoBarSeverity.Error, "The test sound did not play", problem, true);
    }

    /// <summary>What the operator must know about this output: a device that is not there, or an output that plays nothing yet.</summary>
    void ShowStatus()
    {
        var (severity, title, message) =
            _o.CanTurnOff ? (InfoBarSeverity.Informational, $"{_o.Title} plays no sound yet", "The app has no SDI or NDI output now. These choices are kept for when it has one.")
            : !_o.Device.IsConnected ? (InfoBarSeverity.Warning, $"{_o.Device.Name} is not connected", _o.IsMain ? "The sound comes from the Windows default until the device is back." : $"{_o.Title} is silent until the device is back. It never plays on another device.")
            : _o.Device == AudioDevice.None ? _o.IsPreview ? (InfoBarSeverity.Informational, "Preview has no device", "Choose headphones here. Then right-click a song, a video or an audio input and choose “Listen on Preview”.")
                : (InfoBarSeverity.Warning, $"{_o.Title} has no device", "Nothing is heard. Choose a device.")
            : _o.AnyMuted || _o.AnySolo ? (InfoBarSeverity.Warning, "Some channels are muted", "A mute or a solo under Channel routing is on. It ends when the app closes.")
            : _o.RouteCount == 0 ? (InfoBarSeverity.Warning, $"Nothing is heard on {_o.Title}", "No channel has a route to the device. Choose “Usual routes” under Channel routing.")
            : _o.TakesSources && Players.Length == 0 ? (InfoBarSeverity.Informational, $"Nothing plays on {_o.Title}", "Choose what plays here.")
            : !_o.IsMain && Controls.Rendering.SoundDevices.SharedWith(_o) is { } other ? (InfoBarSeverity.Warning, $"{other.Title} plays on the same channels", _o.IsPreview ? "Others hear what you listen to. Choose another device, or route Preview to channels of its own." : "Who hears one hears the other too. Choose another device, or other channels under Channel routing.")
            : (InfoBarSeverity.Success, "", "");
        (Status.Severity, Status.Title, Status.Message, Status.IsOpen) = (severity, title, message, title.Length > 0);
    }

    /// <summary>A device came or went while the page is open.</summary>
    void OnOutputChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(AudioOutput.Devices) or nameof(AudioOutput.Device))) return;
        _filling = true;
        DeviceBox.ItemsSource = _o.Devices;
        DeviceBox.SelectedItem = _o.Device;
        _filling = false;
        Refresh();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e) => _o.PropertyChanged -= OnOutputChanged;
}
