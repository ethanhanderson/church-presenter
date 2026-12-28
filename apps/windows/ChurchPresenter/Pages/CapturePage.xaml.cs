using ChurchPresenter.Controls;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Pages.Macros;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Windows.Storage.Pickers;
using Windows.System;

namespace ChurchPresenter.Pages;

/// <summary>Settings › Recording and streaming › one of them. The parameter is a <see cref="CapturePreset"/>. Each change is a step that Undo takes back, but for the key.</summary>
public sealed partial class CapturePage : Page
{
    CapturePreset _c = null!;
    bool _filling;
    static LiveState Live => LiveState.Current;

    public CapturePage()
    {
        InitializeComponent();
        (MbitBox.Minimum, MbitBox.Maximum) = (CapturePreset.LeastMbit, CapturePreset.MostMbit);
        SizeBox.ItemsSource = CapturePreset.Heights.Select(CapturePreset.SizeName).ToArray();
        RateBox.ItemsSource = CapturePreset.Rates;
        KbitBox.ItemsSource = CapturePreset.SoundRates;
        Loaded += (_, _) => { Library.Changed += Fill; Live.CapturesChanged += ShowRun; Fill(); };
        Unloaded += (_, _) => { Library.Changed -= Fill; Live.CapturesChanged -= ShowRun; };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        _c = (CapturePreset)e.Parameter;
        SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Captures, SettingsNav.Capture(_c));
    }

    void Fill()
    {
        // An undo or an agent can take it away while its page is open.
        if (!Captures.All.Contains(_c)) { DispatcherQueue.TryEnqueue(() => { if (IsLoaded && !Captures.All.Contains(_c)) SettingsNav.Open(Frame, SettingsNav.Captures); }); return; }
        _filling = true;
        if (NameBox.FocusState == FocusState.Unfocused) NameBox.Text = _c.Name;
        if (ServerBox.FocusState == FocusState.Unfocused) ServerBox.Text = _c.Server;
        SettingsNav.Name(Crumbs, _c.Name);
        FolderCard.Visibility = CodecCard.Visibility = Ui.Vis(!_c.IsStream);
        ServerCard.Visibility = KeyCard.Visibility = Ui.Vis(_c.IsStream);
        FolderCard.Description = _c.Place;
        ShowKey();
        var screens = Live.Screens.Select(s => new Choice(s.Key, s.Name)).ToList();
        ScreenBox.ItemsSource = screens;
        var screen = _c.Screen.Length > 0 ? Live.FindScreen(_c.Screen) : Live.ScreensIn(ScreenGroup.Audience).FirstOrDefault();
        ScreenBox.SelectedItem = screens.Find(s => (string)s.Value == screen?.Key);
        SizeBox.SelectedIndex = Array.IndexOf(CapturePreset.Heights, _c.Height);
        RateBox.SelectedItem = _c.Rate;
        KbitBox.SelectedItem = _c.SoundKbit;
        MbitBox.Value = _c.VideoMbit;
        MbitCard.Description = _c.IsStream ? $"{_c.Hour}. The upload of your internet connection must be clearly faster." : $"{_c.Hour}.";
        CodecBox.SelectedIndex = (int)_c.Codec;
        AppBox.IsOn = _c.AppSound;
        var inputs = AudioInputs.All.Select(i => i.Name).Prepend("None").ToList();
        // An input that was deleted stays the choice, and comes back with it.
        if (_c.Input.Length > 0 && AudioInputs.Find(_c.Input) is null) inputs.Add($"{_c.Input} (deleted)");
        InputBox.ItemsSource = inputs;
        InputBox.SelectedIndex = _c.Input.Length == 0 ? 0 : AudioInputs.Find(_c.Input) is { } input ? AudioInputs.All.IndexOf(input) + 1 : inputs.Count - 1;
        _filling = false;
        ShowRun();
    }

    void ShowKey()
    {
        bool has = _c.IsStream && StreamKeys.Has(_c);
        KeyBox.PlaceholderText = has ? "A key is saved" : "Paste the key";
        KeyRemove.Visibility = Ui.Vis(has);
        KeyCard.Description = "Windows keeps it for you on this computer. It is not in the library or its backups.";
    }

    void ShowRun()
    {
        var run = Live.RunOf(_c);
        bool runs = run is { IsRunning: true };
        var missing = _c.Missing();
        RunIcon.Glyph = _c.Glyph;
        RunCard.Header = run is { IsRunning: true } ? run.Line : "It does not run";
        RunCard.Description = runs ? "Changes on this page count from the next start." : missing.Length > 0 ? $"It {missing}." : _c.IsStream ? "People can see the stream as soon as it starts." : "";
        RunButton.Content = runs ? "Stop" : "Start";
        RunButton.IsEnabled = runs ? run!.State != CaptureState.Stopping : missing.Length == 0;
        TroubleBar.IsOpen = run is { Trouble.Length: > 0 };
        if (run is { Trouble.Length: > 0 }) (TroubleBar.Title, TroubleBar.Message, TroubleBar.Severity) = (runs ? "There is a problem" : "It stopped", $"{Ui.Sentence(run.Trouble)}.", runs ? InfoBarSeverity.Warning : InfoBarSeverity.Error);
        var kept = ContentLists.Kept(_c);
        DeleteButton.IsEnabled = kept.Length == 0;
        DeleteCard.Description = kept.Length > 0 ? "It runs now." : _c.IsStream ? "Ctrl+Z brings it back. Its key stays with Windows until you remove it above." : "Ctrl+Z brings it back. The files stay.";
    }

    void OnRun(object sender, RoutedEventArgs e) { if (Live.IsCapturing(_c)) Live.StopCapture(_c); else Live.StartCapture(_c); }

    void Change<T>(string name, T was, T now, Action<T> put)
    {
        if (_filling || EqualityComparer<T>.Default.Equals(was, now) || !Captures.All.Contains(_c)) return;
        ContentLists.Edit(name, _c, () => put(now), () => put(was));
    }

    void OnNameKey(object sender, KeyRoutedEventArgs e) { if (e.Key == VirtualKey.Enter) Rename(); }
    void OnRename(object sender, RoutedEventArgs e) => Rename();
    void Rename()
    {
        var (was, now) = (_c.Name, NameBox.Text.Trim());
        if (now.Length > 0 && now != was && Captures.All.Contains(_c)) ContentLists.Edit($"Rename {was}", _c, () => ContentLists.Rename(_c, now), () => ContentLists.Rename(_c, was));
        NameBox.Text = _c.Name;
    }

    async void OnFolder(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker(XamlRoot.ContentIslandEnvironment.AppWindowId) { SuggestedStartLocation = PickerLocationId.VideosLibrary, CommitButtonText = "Use this folder" };
        if (await picker.PickSingleFolderAsync() is { } folder) Change("Change folder", _c.SaveIn, folder.Path, v => _c.SaveIn = v);
    }

    void OnOpenFolder(object sender, RoutedEventArgs e) => Ask.Try("Open the folder", () => { Directory.CreateDirectory(_c.Place); Ask.ShowInExplorer(_c.Place); });

    void OnServerKey(object sender, KeyRoutedEventArgs e) { if (e.Key == VirtualKey.Enter) OnServer(sender, e); }
    void OnServer(object sender, RoutedEventArgs e) => Change("Change server", _c.Server, ServerBox.Text.Trim(), v => _c.Server = v);

    void OnKeyKey(object sender, KeyRoutedEventArgs e) { if (e.Key == VirtualKey.Enter) OnKey(sender, e); }
    void OnKey(object sender, RoutedEventArgs e)
    {
        if (KeyBox.Password.Trim().Length == 0) return;
        StreamKeys.Set(_c, KeyBox.Password);
        KeyBox.Password = "";
        ShowKey();
        ShowRun();
    }

    void OnKeyRemove(object sender, RoutedEventArgs e) => Ask.Confirm(KeyRemove, "You need the key from the video service to stream again.", "Remove", () => { StreamKeys.Set(_c, ""); ShowKey(); ShowRun(); });

    void OnScreen(object sender, SelectionChangedEventArgs e) { if (ScreenBox.SelectedItem is Choice s && (_c.Screen.Length > 0 || (string)s.Value != Live.ScreensIn(ScreenGroup.Audience).FirstOrDefault()?.Key)) Change("Change screen", _c.Screen, (string)s.Value, v => _c.Screen = v); }
    void OnSize(object sender, SelectionChangedEventArgs e) { if (SizeBox.SelectedIndex >= 0) Change("Change size", _c.Height, CapturePreset.Heights[SizeBox.SelectedIndex], v => _c.Height = v); }
    void OnRate(object sender, SelectionChangedEventArgs e) { if (RateBox.SelectedItem is int n) Change("Change pictures in a second", _c.Rate, n, v => _c.Rate = v); }
    void OnMbit(NumberBox sender, NumberBoxValueChangedEventArgs e) { if (double.IsNaN(sender.Value)) sender.Value = _c.VideoMbit; else Change("Change quality", _c.VideoMbit, Math.Round(sender.Value, 1), v => _c.VideoMbit = v); }
    void OnCodec(object sender, SelectionChangedEventArgs e) { if (CodecBox.SelectedIndex >= 0) Change("Change format", _c.Codec, (CaptureCodec)CodecBox.SelectedIndex, v => _c.Codec = v); }
    void OnApp(object sender, RoutedEventArgs e) => Change("Change sound", _c.AppSound, AppBox.IsOn, v => _c.AppSound = v);
    void OnKbit(object sender, SelectionChangedEventArgs e) { if (KbitBox.SelectedItem is int n) Change("Change sound quality", _c.SoundKbit, n, v => _c.SoundKbit = v); }
    void OnInput(object sender, SelectionChangedEventArgs e)
    {
        int at = InputBox.SelectedIndex;
        if (at >= 0 && at <= AudioInputs.All.Count) Change("Change audio input", _c.Input, at == 0 ? "" : AudioInputs.All[at - 1].Name, v => _c.Input = v);
    }

    void OnDelete(object sender, RoutedEventArgs e) => Ask.Delete(DeleteButton, _c, () => ContentLists.Delete(_c));
}
