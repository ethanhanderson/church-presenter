using ChurchPresenter.Controls;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;

namespace ChurchPresenter.Pages;

/// <summary>
/// Settings › Audio › an input. The parameter is an <see cref="AudioInput"/>. This page plays nothing: a click on its button turns the
/// device on to show the level, and nobody hears it.
/// </summary>
public sealed partial class AudioInputPage : Page
{
    readonly DispatcherTimer _meter = new() { Interval = TimeSpan.FromMilliseconds(50) }, _settled;
    AudioInput _input = null!;
    IReadOnlyList<SoundInputDevice> _devices = [];
    bool _filling;
    /// <summary>The volume before the slider moved, or null while it stands still.</summary>
    double? _was;

    public AudioInputPage()
    {
        InitializeComponent();
        _meter.Tick += (_, _) => Meter.Value = Math.Round(InputSounds.LevelOf(_input));
        _settled = Ui.Pause(400, KeepVolume);
        DelayBox.Maximum = AudioInput.MaxDelay;
        Loaded += (_, _) => { Library.Changed += Fill; InputSounds.Changed += ShowLevel; LiveState.Current.OutputChanged += ShowLevel; Fill(); };
        Unloaded += (_, _) =>
        {
            Library.Changed -= Fill;
            InputSounds.Changed -= ShowLevel;
            LiveState.Current.OutputChanged -= ShowLevel;
            _meter.Stop();
            _settled.Stop();
            KeepVolume();
            InputSounds.Watch(null);
        };
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        _input = (AudioInput)e.Parameter;
        SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Audio, SettingsNav.Input(_input));
        try { _devices = await SoundInputDevices.ListAsync(); }
        catch (Exception x) when (x is System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { return; }
        DispatcherQueue.TryEnqueue(Fill);
    }

    void Fill()
    {
        // An undo or an agent can take the input away while its page is open.
        if (!AudioInputs.All.Contains(_input)) { DispatcherQueue.TryEnqueue(() => { if (IsLoaded && !AudioInputs.All.Contains(_input)) SettingsNav.Open(Frame, SettingsNav.Audio); }); return; }
        _filling = true;
        if (NameBox.FocusState == FocusState.Unfocused) NameBox.Text = _input.Name;
        SettingsNav.Name(Crumbs, _input.Name);
        var here = SoundInputDevices.Match(_devices, _input);
        var choices = _devices.Append(new("", "Test sound", 1)).ToList();
        // A device that is not connected stays the choice.
        if (_input.Source == SoundSource.Device && here is null && _input.DeviceName.Length > 0) choices.Insert(0, here = new(_input.Device, $"{_input.DeviceName} (not connected)", _input.Channel + 1));
        DeviceBox.ItemsSource = choices;
        DeviceBox.SelectedItem = _input.Source == SoundSource.TestSound ? choices[^1] : here;
        var channels = ChannelsOf(_input.Source == SoundSource.TestSound ? 1 : here?.Channels ?? 2);
        ChannelBox.ItemsSource = channels.Select(c => c.Mono ? $"Channel {c.First}" : $"Channels {c.First} and {c.First + 1}").ToArray();
        ChannelBox.SelectedIndex = Math.Max(0, channels.IndexOf((_input.Channel, _input.Mono)));
        ChannelCard.Visibility = Ui.Vis(channels.Count > 1);
        if (_was is null) VolumeBox.Value = Math.Round(_input.Volume * 100);
        DelayBox.Value = _input.DelayMs;
        PairBox.ItemsSource = AudioSetup.Current.PairNames;
        PairBox.SelectedIndex = Math.Min(_input.Pair, AudioSetup.Current.PairCount - 1) + 1;
        if (PlaysPanel.Children.Count > 1) PlaysPanel.Children.RemoveAt(0);
        if (AudioSetup.Current.NeedsChoice(_input.Outputs)) PlaysPanel.Children.Insert(0, PlaysOnButton.Make(_input.Name, () => _input.Outputs, keys => ChangeOutputs(_input, keys)));
        var deaf = AudioSetup.Current.Deaf(_input.Outputs, _input.Pair);
        PlaysCard.Description = deaf.Count > 0 ? $"{AudioSetup.Current.NamesOf(deaf.Select(o => o.Key).ToArray())} has no route for these channels, so nobody hears it there." : "The routes of the output send these channels to its device.";
        _filling = false;
        ShowLevel();
    }

    /// <summary>The choices for a device: its pairs first, then each channel by itself.</summary>
    static List<(int First, bool Mono)> ChannelsOf(int count) =>
        [.. Enumerable.Range(0, count / 2).Select(p => (p * 2 + 1, false)), .. Enumerable.Range(1, count).Select(c => (c, true))];

    void ShowLevel()
    {
        bool heard = LiveState.Current.IsHeard(_input), shows = ShowButton.IsChecked == true;
        if (shows) InputSounds.Watch(_input);
        ShowButton.Content = shows ? "Stop" : "Show the level";
        // An input that the room hears shows its level without a click, because its device is on anyway.
        if (shows || heard) _meter.Start(); else { _meter.Stop(); Meter.Value = 0; }
        LevelCard.Description = heard ? "The room hears this input now." : "Turns the device on. Nobody hears it from this page. Windows can ask if ChurchPresenter may use it.";
        ShowButton.IsEnabled = shows || !heard;
        var why = InputSounds.Trouble(_input);
        (TroubleBar.Message, TroubleBar.IsOpen) = (why.Length > 0 ? $"{char.ToUpper(why[0], System.Globalization.CultureInfo.CurrentCulture)}{why[1..]}." : "", why.Length > 0);
        PrivacyButton.Visibility = Ui.Vis(why == MicrophoneFeed.Refused);
        var kept = ContentLists.Kept(_input);
        DeleteButton.IsEnabled = kept.Length == 0;
        DeleteCard.Description = kept.Length > 0 ? "It is on now." : "Ctrl+Z brings it back.";
    }

    async void OnPrivacy(object sender, RoutedEventArgs e) => await Launcher.LaunchUriAsync(new("ms-settings:privacy-microphone"));

    void OnShow(object sender, RoutedEventArgs e)
    {
        if (ShowButton.IsChecked != true) InputSounds.Watch(null);
        ShowLevel();
    }

    void OnNameKey(object sender, KeyRoutedEventArgs e) { if (e.Key == VirtualKey.Enter) Rename(); }
    void OnRename(object sender, RoutedEventArgs e) => Rename();

    void Rename()
    {
        var (was, now) = (_input.Name, NameBox.Text.Trim());
        if (now.Length > 0 && now != was && AudioInputs.All.Contains(_input)) ContentLists.Edit($"Rename {was}", _input, () => ContentLists.Rename(_input, now), () => ContentLists.Rename(_input, was));
        NameBox.Text = _input.Name;
    }

    void OnDevice(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || DeviceBox.SelectedItem is not SoundInputDevice to || to.Id == _input.Device && to.Id.Length > 0) return;
        var was = _input.From;
        void Put((SoundSource Source, string Device, string Name, int Channel, bool Mono) v) => (_input.Source, _input.Device, _input.DeviceName, _input.Channel, _input.Mono) = v;
        ContentLists.Edit("Change device", _input, () => Put(to.Id.Length > 0 ? (SoundSource.Device, to.Id, to.Name, 1, to.Channels == 1) : (SoundSource.TestSound, "", "", 1, true)), () => Put(was));
    }

    void OnChannel(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || ChannelBox.SelectedIndex < 0) return;
        var (was, now) = ((_input.Channel, _input.Mono), ChannelsOf(((SoundInputDevice)DeviceBox.SelectedItem).Channels)[ChannelBox.SelectedIndex]);
        if (now != was) ContentLists.Edit("Change channels", _input, () => (_input.Channel, _input.Mono) = now, () => (_input.Channel, _input.Mono) = was);
    }

    /// <summary>The room hears each move at once. The step for Undo comes when the slider stands still.</summary>
    void OnVolume(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_filling) return;
        _was ??= _input.Volume;
        _input.Volume = e.NewValue / 100;
        InputSounds.Sync();
        _settled.Stop();
        _settled.Start();
    }

    void KeepVolume()
    {
        if (_was is not { } was) return;
        _was = null;
        double now = _input.Volume;
        if (now != was && AudioInputs.All.Contains(_input)) ContentLists.Edit("Change volume", _input, () => _input.Volume = now, () => _input.Volume = was);
    }

    void OnDelay(NumberBox sender, NumberBoxValueChangedEventArgs e)
    {
        if (_filling) return;
        var (was, now) = (_input.DelayMs, double.IsNaN(sender.Value) ? 0 : (int)Math.Round(sender.Value));
        if (now != was) ContentLists.Edit("Change delay", _input, () => _input.DelayMs = now, () => _input.DelayMs = was);
        else if (sender.Value != now) sender.Value = now;
    }

    void OnPair(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || PairBox.SelectedIndex < 0) return;
        var (was, now) = (_input.Pair, PairBox.SelectedIndex - 1);
        if (now != was) ContentLists.Edit("Change channels", _input, () => _input.Pair = now, () => _input.Pair = was);
    }

    /// <summary>One step for Undo.</summary>
    internal static void ChangeOutputs(AudioInput input, IReadOnlyList<string> keys)
    {
        var was = input.Outputs;
        ContentLists.Edit("Change output", input, () => input.Outputs = keys, () => input.Outputs = was);
    }

    void OnListen(object sender, RoutedEventArgs e) => ListenPanel.Open((FrameworkElement)sender, _input);

    void OnDelete(object sender, RoutedEventArgs e)
    {
        var used = AudioInputs.With(_input);
        void Go() => ContentLists.Delete(_input);
        if (used.Count == 0) Go();
        else Ask.Confirm(DeleteButton, $"{string.Join(", ", used.Select(v => v.Name))} {(used.Count == 1 ? "has" : "have")} “{_input.Name}” as sound. If you delete it, they show without sound.", "Delete", Go);
    }
}
