using CommunityToolkit.WinUI.Controls;
using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Pages;

/// <summary>Settings › Audio. Each output opens its own page; channel count and source channels are set here.</summary>
public sealed partial class AudioSettingsPage : Page
{
    public AudioSetup Setup => AudioSetup.Current;

    public AudioSettingsPage()
    {
        InitializeComponent();
        CountBox.ItemsSource = AudioSetup.ChannelCounts;
        CountBox.SelectedItem = Setup.ChannelCount;
        Setup.PropertyChanged += OnSetupChanged;
        Unloaded += (_, _) => Setup.PropertyChanged -= OnSetupChanged;
        // Every change of content says it here, also an undo and an agent.
        Loaded += (_, _) => { Library.Changed += BuildInputs; BuildInputs(); };
        Unloaded += (_, _) => Library.Changed -= BuildInputs;
        BuildSources();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e) => SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Audio);

    public static Visibility Not(bool v) => v ? Visibility.Collapsed : Visibility.Visible;
    public static string MuteName(string title) => $"Mute {title}";
    public static string VolumeName(string title) => $"{title} volume";
    public static string ChannelHeader(int n) => $"Channel {n}";

    void OnOutputClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is AudioOutput o) SettingsNav.Open(Frame, typeof(AudioOutputPage), o);
    }

    void OnCountChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CountBox.SelectedItem is int n) Setup.ChannelCount = n;
    }

    /// <summary>The name applies as it is typed, so the source lists and the routing rows always match the box.</summary>
    void OnChannelTyping(object sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox { Tag: AudioChannel ch } box || ch.Name == box.Text.Trim()) return;
        ch.Name = box.Text;
        BuildSources();
    }

    /// <summary>An empty name falls back to "Channel n"; the box shows that once the operator leaves it.</summary>
    void OnChannelRenamed(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox { Tag: AudioChannel ch } box && box.Text != ch.Name) box.Text = ch.Name;
    }

    void OnSetupChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AudioSetup.PairNames)) BuildSources();
    }

    // ---- Inputs ----

    void BuildInputs()
    {
        InputsPanel.Children.Clear();
        foreach (var input in AudioInputs.All)
        {
            var card = new NavCard { Header = input.Name, Description = input.Summary, HeaderIcon = new FontIcon { Glyph = "\uE720" } };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(card, input.Name);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(card, "AudioInputCard");
            card.Opened += (_, _) => SettingsNav.Open(Frame, typeof(AudioInputPage), input);
            InputsPanel.Children.Add(card);
        }
    }

    /// <summary>The menu opens at once. The devices come a moment later, because Windows looks for them. That turns none of them on.</summary>
    async void OnAddOpening(object? sender, object e)
    {
        AddMenu.Items.Clear();
        var looks = new MenuFlyoutItem { Text = "Looking for devices…", IsEnabled = false };
        AddMenu.Items.Add(looks);
        AddMenu.Items.Add(new MenuFlyoutSeparator());
        AddMenu.Items.Add(BinMenu.Command("Test sound", "\uE767", true, () => Add(new() { Name = Library.FreeName("Test sound", AudioInputs.All.Select(i => i.Name)), Source = SoundSource.TestSound })));
        IReadOnlyList<SoundInputDevice> all;
        try { all = await SoundInputDevices.ListAsync(); }
        catch (Exception x) when (x is System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { DispatcherQueue.TryEnqueue(() => looks.Text = "Windows did not list the devices"); return; }
        DispatcherQueue.TryEnqueue(() =>
        {
            // The user can have closed the menu and opened it again.
            if (!AddMenu.Items.Contains(looks)) return;
            if (all.Count == 0) { looks.Text = "No microphone or line in is connected"; return; }
            AddMenu.Items.Remove(looks);
            for (int i = 0; i < all.Count; i++) { var device = all[i]; AddMenu.Items.Insert(i, BinMenu.Command(device.Name, "\uE720", true, () => Add(AudioInputs.From(device)))); }
        });
    }

    void Add(AudioInput input)
    {
        ContentLists.Add("Add audio input", input);
        SettingsNav.Open(Frame, typeof(AudioInputPage), input);
    }

    // ---- Sources ----

    /// <summary>One card per source with its channel pair. Rebuilt when the pairs change, because their names change with them.</summary>
    void BuildSources()
    {
        SourcesPanel.Children.Clear();
        var names = Setup.PairNames;
        foreach (var s in Setup.Sources(LiveState.Current.Layers))
        {
            var box = new ComboBox { ItemsSource = names, SelectedIndex = s.Pair + 1, MinWidth = 240, Tag = s };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, $"{s.Name} plays on");
            box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) s.Pair = box.SelectedIndex - 1; };
            SourcesPanel.Children.Add(new SettingsCard
            {
                Header = s.Name,
                HeaderIcon = new FontIcon { Glyph = s.Glyph },
                Content = box,
            });
        }
    }
}
