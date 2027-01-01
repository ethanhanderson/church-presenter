using ChurchPresenter.Controls;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;

namespace ChurchPresenter.Pages;

/// <summary>Settings › Video inputs › an input. The parameter is a <see cref="VideoInput"/>. The camera is on here only after a click on the button.</summary>
public sealed partial class InputPage : Page
{
    readonly PlanBuilder _still = new(XamlFonts.Measure, _ => 0), _moving = new(XamlFonts.Measure, _ => 0, null, VideoDeck.Clip);
    VideoInput _input = null!;
    IReadOnlyList<VideoDevice> _devices = [];
    bool _filling;

    public InputPage()
    {
        InitializeComponent();
        ScaleBox.ItemsSource = BinMenu.Scales.Select(s => s.Text).ToArray();
        BehaviorBox.ItemsSource = BinMenu.Behaviors;
        DelayBox.Maximum = VideoInput.MaxDelay;
        Loaded += (_, _) => { MediaBin.Changed += Fill; VideoDeck.InputChanged += ShowPicture; Fill(); };
        Unloaded += (_, _) => { MediaBin.Changed -= Fill; VideoDeck.InputChanged -= ShowPicture; VideoDeck.Watch(""); };
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        _input = (VideoInput)e.Parameter;
        SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Inputs, SettingsNav.Input(_input));
        try { _devices = await VideoDevices.ListAsync(); }
        catch (Exception x) when (x is System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { return; }
        DispatcherQueue.Post(Fill);
    }

    void Fill()
    {
        // An undo or an agent can take the input away while its page is open.
        if (!VideoInputs.All.Contains(_input)) { DispatcherQueue.Post(() => { if (IsLoaded && !VideoInputs.All.Contains(_input)) SettingsNav.Open(Frame, SettingsNav.Inputs); }); return; }
        _filling = true;
        if (NameBox.FocusState == FocusState.Unfocused) NameBox.Text = _input.Name;
        SettingsNav.Name(Crumbs, _input.Name);
        var here = VideoDevices.Match(_devices, _input);
        var choices = _devices.Select(d => (object)d).Append(new VideoDevice("", "Test picture")).ToList();
        // A camera that is not connected stays the choice.
        if (_input.Source == VideoSource.Device && here is null && _input.DeviceName.Length > 0) choices.Insert(0, here = new VideoDevice(_input.Device, $"{_input.DeviceName} (not connected)"));
        DeviceBox.ItemsSource = choices;
        DeviceBox.SelectedItem = _input.Source == VideoSource.TestPicture ? choices[^1] : here;
        ScaleBox.SelectedIndex = Math.Max(0, Array.FindIndex(BinMenu.Scales, s => s.Name == _input.Scale));
        BehaviorBox.SelectedIndex = _input.Foreground ? 1 : 0;
        DelayBox.Value = _input.DelayMs;
        // A sound that is deleted stays the choice, because Recently deleted can bring it back.
        var sounds = AudioInputs.All.Select(a => a.Name).ToList();
        if (_input.Sound.Length > 0 && AudioInputs.Find(_input.Sound) is null) sounds.Add($"{_input.Sound} (not in the library)");
        SoundBox.ItemsSource = sounds.Prepend("No sound").ToArray();
        SoundBox.SelectedIndex = _input.Sound.Length == 0 ? 0 : AudioInputs.Find(_input.Sound) is { } sound ? AudioInputs.All.IndexOf(sound) + 1 : sounds.Count;
        bool live = MediaBin.Items.FirstOrDefault(i => i.Content == _input)?.IsLive == true;
        DeleteButton.IsEnabled = MediaBin.CanChange && !live;
        DeleteCard.Description = live ? "It is on the screens now." : "Ctrl+Z brings it back.";
        _filling = false;
        ShowPicture();
    }

    void ShowPicture()
    {
        bool on = ShowButton.IsChecked == true;
        ShowButton.Content = on ? "Stop the preview" : "Show the picture";
        if (on) VideoDeck.Watch(_input.Name);
        if (MediaBin.Items.FirstOrDefault(i => i.Content == _input) is { } item) Preview.Show(ItemPicture.Whole((on ? _moving : _still).Preview(item, item.Filters)));
        var trouble = on ? VideoDeck.Trouble(_input.Name) : "";
        (TroubleBar.Title, TroubleBar.Message, TroubleBar.IsOpen) = ("No picture", trouble.Length > 0 ? $"{char.ToUpper(trouble[0], System.Globalization.CultureInfo.CurrentCulture)}{trouble[1..]}." : "", trouble.Length > 0);
        TroubleBar.Visibility = Ui.Vis(TroubleBar.IsOpen);
        CameraSettings.Visibility = Ui.Vis(trouble == InputFeed.Refused);
    }

    async void OnCameraSettings(object sender, RoutedEventArgs e) => await Launcher.LaunchUriAsync(new("ms-settings:privacy-webcam"));

    void OnShow(object sender, RoutedEventArgs e)
    {
        if (ShowButton.IsChecked != true) VideoDeck.Watch("");
        ShowPicture();
    }

    void OnNameKey(object sender, KeyRoutedEventArgs e) { if (e.Key == VirtualKey.Enter) Rename(); }
    void OnRename(object sender, RoutedEventArgs e) => Rename();

    void Rename()
    {
        var (was, now) = (_input.Name, NameBox.Text.Trim());
        if (now.Length > 0 && now != was && VideoInputs.All.Contains(_input)) ContentLists.Edit($"Rename {was}", _input, () => ContentLists.Rename(_input, now), () => ContentLists.Rename(_input, was));
        NameBox.Text = _input.Name;
    }

    void OnDevice(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || DeviceBox.SelectedItem is not VideoDevice to || to.Id == _input.Device && to.Id.Length > 0) return;
        var was = _input.From;
        void Put((VideoSource Source, string Device, string Name) v) => (_input.Source, _input.Device, _input.DeviceName) = v;
        ContentLists.Edit("Change camera", _input, () => Put(to.Id.Length > 0 ? (VideoSource.Device, to.Id, to.Name) : (VideoSource.TestPicture, "", "")), () => Put(was));
    }

    void OnScale(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || ScaleBox.SelectedIndex < 0) return;
        var (was, now) = (_input.Scale, BinMenu.Scales[ScaleBox.SelectedIndex].Name);
        if (now != was) ContentLists.Edit("Change size", _input, () => _input.Scale = now, () => _input.Scale = was);
    }

    void OnDelay(NumberBox sender, NumberBoxValueChangedEventArgs e)
    {
        if (_filling) return;
        var (was, now) = (_input.DelayMs, double.IsNaN(sender.Value) ? 0 : (int)Math.Round(sender.Value));
        if (now != was) ContentLists.Edit("Change delay", _input, () => _input.DelayMs = now, () => _input.DelayMs = was);
        else if (sender.Value != now) sender.Value = now;
    }

    void OnSound(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || SoundBox.SelectedIndex < 0 || SoundBox.SelectedIndex > AudioInputs.All.Count) return;
        var (was, now) = (_input.Sound, SoundBox.SelectedIndex == 0 ? "" : AudioInputs.All[SoundBox.SelectedIndex - 1].Name);
        if (now != was) ContentLists.Edit("Change sound", _input, () => _input.Sound = now, () => _input.Sound = was);
    }

    void OnBehavior(object sender, SelectionChangedEventArgs e)
    {
        bool now = BehaviorBox.SelectedIndex == 1;
        if (!_filling && now != _input.Foreground) ContentLists.Edit("Change behavior", _input, () => _input.Foreground = now, () => _input.Foreground = !now);
    }

    void OnDelete(object sender, RoutedEventArgs e)
    {
        if (MediaBin.Items.FirstOrDefault(i => i.Content == _input) is { } item) BinMenu.Delete(DeleteButton, item);
    }
}
