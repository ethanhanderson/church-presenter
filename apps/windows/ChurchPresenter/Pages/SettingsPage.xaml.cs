using System.Globalization;
using System.Reflection;
using ChurchPresenter.Commands;
using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.ApplicationModel.DataTransfer;

namespace ChurchPresenter.Pages;

/// <summary>The start of Settings. The parameter is the <see cref="SettingsNav.Place.Part"/> to show, or nothing.</summary>
public sealed partial class SettingsPage : Page
{
    static LiveState Live => LiveState.Current;

    public SettingsPage()
    {
        InitializeComponent();
        ScenarioBox.ItemsSource = LiveState.Scenarios;
        ScenarioBox.SelectedItem = Live.Scenario;
        // Show the theme in use, so opening Settings again does not reset a Light or System choice to Dark.
        ThemeBox.SelectedIndex = App.Theme switch { ElementTheme.Dark => 0, ElementTheme.Light => 1, _ => 2 };
        // Attach after the index is set: a handler in XAML runs during InitializeComponent and writes the default theme first.
        ThemeBox.SelectionChanged += OnThemeChanged;
        (AgentEditSwitch.IsOn, AgentLiveSwitch.IsOn) = (AgentAccess.CanEdit, AgentAccess.CanGoLive);
        AgentEditSwitch.Toggled += (_, _) => { AgentAccess.CanEdit = AgentEditSwitch.IsOn; ShowAgents(); };
        AgentLiveSwitch.Toggled += (_, _) => { AgentAccess.CanGoLive = AgentLiveSwitch.IsOn; ShowAgents(); };
        ShowAgents();
        ShowAbout();
        Loaded += (_, _) =>
        {
            SetupChecks.Changed += ShowProblems;
            Live.OutputChanged += ShowState;
            Live.CapturesChanged += ShowState;
            AppLibrary.StatusChanged += OnStatusChanged;
            ShowProblems();
            _ = SetupChecks.LookAsync();
        };
        Unloaded += (_, _) =>
        {
            SetupChecks.Changed -= ShowProblems;
            Live.OutputChanged -= ShowState;
            Live.CapturesChanged -= ShowState;
            AppLibrary.StatusChanged -= OnStatusChanged;
        };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        FrameworkElement? part = e.Parameter switch { "clear" => ClearGroupsExpander, "theme" => ThemeCard, "newtheme" => NewThemeCard, "agents" => AgentsExpander, "about" => AboutExpander, _ => null };
        if (part is null) return;
        if (part is CommunityToolkit.WinUI.Controls.SettingsExpander x) x.IsExpanded = true;
        // The place is known only after the page has its layout.
        void Bring(object sender, RoutedEventArgs a) { Loaded -= Bring; DispatcherQueue.TryEnqueue(() => part.StartBringIntoView(new() { VerticalAlignmentRatio = 0.2 })); }
        Loaded += Bring;
    }

    // ---- What is set now ----
    void OnStatusChanged() => DispatcherQueue.TryEnqueue(() => { if (IsLoaded) ShowState(); });

    /// <summary>A card for each problem, which opens the page that can put it right. The card of that page gets a badge.</summary>
    void ShowProblems()
    {
        Attention.Visibility = Ui.Vis(SetupChecks.Found.Count > 0);
        ProblemCards.Children.Clear();
        foreach (var p in SetupChecks.Found)
        {
            var card = new NavCard { Header = p.Text, Description = p.Detail, HeaderIcon = new FontIcon { Glyph = "\uE7BA" } };
            AutomationProperties.SetAutomationId(card, "Problem");
            card.Opened += (_, _) => SettingsNav.Open(Frame, p);
            ProblemCards.Children.Add(card);
        }
        ShowState();
    }

    void ShowState()
    {
        void Show(NavCard card, string state, SetupArea? area = null) => card.ShowState(state, SetupChecks.Found.Any(p => p.Area == area));
        Show(ScreensCard, $"Audience {Power(ScreenGroup.Audience)} · Stage {Power(ScreenGroup.Stage)}", SetupArea.Screens);
        Show(LooksCard, Live.LiveLookName);
        Show(StageLayoutsCard, string.Join(", ", Live.ScreensIn(ScreenGroup.Stage).Select(s => s.Look).Distinct()));
        var runs = Live.CaptureRuns.Where(r => r.IsRunning).Select(r => r.Preset.Name).ToList();
        Show(CapturesCard, runs.Count > 0 ? $"{string.Join(", ", runs)} now" : "Off", SetupArea.Captures);
        Show(AudioCard, AudioSetup.Current.Outputs.First(o => o.Key == "main").Summary, SetupArea.Audio);
        int own = Live.Macros.Count(m => m.Triggers.Any(t => t.IsEnabled));
        Show(MacrosCard, own == 0 ? "" : own == 1 ? "1 starts by itself" : $"{own} start by themselves", SetupArea.Macros);
        int changed = Shortcuts.Commands.Count(Shortcuts.IsChanged);
        Show(ShortcutsCard, changed == 0 ? "" : $"{changed} customized", SetupArea.Shortcuts);
        var midi = Midi.Inputs.Concat(Midi.Outputs).Distinct().ToList();
        Show(MidiCard, midi.Count == 0 ? "Off" : Shortcuts.Some(midi), SetupArea.Midi);
        Show(RemoteCard, !Remote.IsOn ? "Off" : Remote.IsOnNetwork ? "On for this network" : "On for this computer", SetupArea.Remote);
        Show(LibraryCard, AppLibrary.Store is not { } store ? "Not open" : !AppLibrary.IsOpen ? "Covered by a sample now" : string.Join(" · ", new[] { AppLibrary.Workspace?.Name ?? "", store.Backups() is [var last, ..] ? $"Backed up {Day(last.Time)}" : "No backup yet" }.Where(t => t.Length > 0)), SetupArea.Library);
        ShowNewTheme();
        Show(InputsCard, string.Join(", ", VideoInputs.All.Select(i => i.Name)), SetupArea.Inputs);
    }

    static string Power(ScreenGroup g) => Live.IsGroupOn(g) ? Live.PowerOf(g) switch { GroupPower.All => "on", GroupPower.Some => "partly on", _ => "off" } : "off";

    static string Day(DateTime at) => (DateTime.Today - at.Date).Days switch { 0 => "today", 1 => "yesterday", _ => at.ToString("MMM d", CultureInfo.CurrentCulture) };

    // ---- Theme of new presentations ----
    bool _filling;

    void ShowNewTheme()
    {
        _filling = true;
        var names = ThemeCatalog.All.Select(t => t.Name).Prepend("No theme").ToList();
        if (NewThemeBox.ItemsSource is not List<string> old || !old.SequenceEqual(names)) NewThemeBox.ItemsSource = names;
        NewThemeBox.SelectedIndex = ThemeCatalog.ForNew is { } now ? ThemeCatalog.All.IndexOf(now) + 1 : 0;
        _filling = false;
    }

    void OnNewThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_filling && NewThemeBox.SelectedIndex is >= 0 and var at && at <= ThemeCatalog.All.Count) ThemeCatalog.SetForNew(at == 0 ? null : ThemeCatalog.All[at - 1]);
    }

    async void OnSetup(object sender, RoutedEventArgs e)
    {
        await SetupDialog.ShowAsync(XamlRoot);
        ThemeBox.SelectedIndex = App.Theme switch { ElementTheme.Dark => 0, ElementTheme.Light => 1, _ => 2 };
        ShowState();
    }

    // ---- App ----
    void OnThemeChanged(object sender, SelectionChangedEventArgs e) => App.Theme = ThemeBox.SelectedIndex switch { 0 => ElementTheme.Dark, 1 => ElementTheme.Light, _ => ElementTheme.Default };

    void ShowAgents()
    {
        // An agent that may not read the library cannot run the show either.
        AgentLiveCard.IsEnabled = AgentAccess.CanEdit;
        AgentsState.Text = AgentServer.Problem.Length > 0 ? "Not available" : !AgentAccess.CanEdit ? "Off" : AgentAccess.CanGoLive ? "Can edit and go live" : "Can edit";
        if (AgentServer.Problem.Length > 0) AgentsExpander.Description = AgentServer.Problem;
    }

    void OnScenarioChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ScenarioBox.SelectedItem is not string s || s == Live.Scenario) return;
        if (Live.IsAnythingOn && Live.Scenario == LiveState.Scenarios[0])
        {
            ScenarioBox.SelectedItem = Live.Scenario;
            Ask.Confirm(ScenarioBox, "The samples replace what is on the screens now.", "Show samples", () => { Live.ClearAll(); ScenarioBox.SelectedItem = s; });
            return;
        }
        Live.Load(s);
        // A library that cannot save stays open, so the box goes back to what is shown.
        ScenarioBox.SelectedItem = Live.Scenario;
        ShowState();
        _ = SetupChecks.LookAsync();
    }

    // ---- About ----
    void ShowAbout()
    {
        // The build adds the commit after a plus sign.
        var parts = (Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "").Split('+');
        VersionText.Text = $"Version {parts[0]}";
        var os = Environment.OSVersion.Version;
        VersionCard.Description = string.Join("\n", new[]
        {
            $"ChurchPresenter {parts[0]}{(parts.Length > 1 ? $" ({parts[1][..Math.Min(7, parts[1].Length)]})" : "")}",
            $"Windows {(os.Build >= 22000 ? 11 : 10)}, build {os.Build}",
            System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
        });
        var log = new FileInfo(App.LogFile);
        LogButton.IsEnabled = log.Exists;
        LogCard.Description = log.Exists ? $"The last error was {Day(log.LastWriteTime)} at {log.LastWriteTime.ToString("t", CultureInfo.CurrentCulture)}." : "No errors.";
    }

    void OnCopyVersions(object sender, RoutedEventArgs e)
    {
        var data = new DataPackage();
        data.SetText((string)VersionCard.Description);
        try { Clipboard.SetContent(data); CopyButton.Content = "Copied"; } catch (System.Runtime.InteropServices.COMException) { /* Another app has the clipboard open. */ }
    }

    void OnShowLog(object sender, RoutedEventArgs e) => Ask.ShowInExplorer(App.LogFile);

    // ---- Pages ----
    void OnMediaClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(MediaSettingsPage));
    void OnInputsClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(InputsSettingsPage));
    void OnLibraryClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(LibrarySettingsPage));
    void OnAudioClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(AudioSettingsPage));
    void OnScreensClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(ScreensSettingsPage));
    void OnLooksClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(LooksSettingsPage));
    void OnCapturesClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(CapturesSettingsPage));
    void OnStageLayoutsClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(StageLayoutsSettingsPage));
    void OnGroupsClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(GroupsSettingsPage));
    void OnMidiClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(MidiSettingsPage));
    void OnRemoteClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(RemoteSettingsPage));
    void OnShortcutsClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(ShortcutsSettingsPage));
    void OnMacrosClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(MacrosSettingsPage));
}
