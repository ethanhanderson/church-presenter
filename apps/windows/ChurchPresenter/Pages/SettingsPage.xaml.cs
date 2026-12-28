using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Pages;

public sealed partial class SettingsPage : Page
{
    public SettingsPage()
    {
        InitializeComponent();
        ScenarioBox.ItemsSource = LiveState.Scenarios;
        ScenarioBox.SelectedItem = LiveState.Current.Scenario;
        // Show the theme in use, so opening Settings again does not reset a Light or System choice to Dark.
        ThemeBox.SelectedIndex = App.Theme switch { ElementTheme.Dark => 0, ElementTheme.Light => 1, _ => 2 };
        // Attach after the index is set: a handler in XAML runs during InitializeComponent and writes the default theme first.
        ThemeBox.SelectionChanged += OnThemeChanged;
        ShowLibrary();
        (AgentEditSwitch.IsOn, AgentLiveSwitch.IsOn) = (AgentAccess.CanEdit, AgentAccess.CanGoLive);
        // An agent that may not read the library cannot run the show either.
        AgentLiveCard.IsEnabled = AgentAccess.CanEdit;
        AgentEditSwitch.Toggled += (_, _) => AgentLiveCard.IsEnabled = AgentAccess.CanEdit = AgentEditSwitch.IsOn;
        AgentLiveSwitch.Toggled += (_, _) => AgentAccess.CanGoLive = AgentLiveSwitch.IsOn;
        if (AgentServer.Problem.Length > 0) AgentEditCard.Description = AgentServer.Problem;
        // The live state, as the output groups summarize it, so the card says what the screens are doing before it opens.
        var live = LiveState.Current;
        ScreensCard.Description = $"Audience: {live.GroupSummary(ScreenGroup.Audience)} · Stage: {live.GroupSummary(ScreenGroup.Stage)}";
    }

    void OnScenarioChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ScenarioBox.SelectedItem is not string s || s == LiveState.Current.Scenario) return;
        LiveState.Current.Load(s);
        // A library that cannot save stays open, so the box goes back to what is shown.
        ScenarioBox.SelectedItem = LiveState.Current.Scenario;
        ShowLibrary();
    }

    void ShowLibrary()
    {
        int missing = MediaBin.Items.Count(i => i.IsMissing);
        LibraryCard.Description = AppLibrary.Store is null ? $"Not open. {AppLibrary.Problem}"
            : !AppLibrary.IsOpen ? "Covered by a sample now"
            : $"{Library.All.Count} presentations, {MediaBin.Items.Count} media items{(missing > 0 ? $", {missing} missing" : "")}. Backups, deleted items and file checks.";
    }

    void OnMediaClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(MediaSettingsPage));
    void OnInputsClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(InputsSettingsPage));
    void OnLibraryClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(LibrarySettingsPage));
    void OnAudioClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(AudioSettingsPage));
    void OnScreensClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(ScreensSettingsPage));
    void OnLayerSetsClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(LayerSetsSettingsPage));
    void OnCapturesClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(CapturesSettingsPage));
    void OnStageLayoutsClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(StageLayoutsSettingsPage));
    void OnGroupsClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(GroupsSettingsPage));
    void OnShortcutsClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(ShortcutsSettingsPage));
    void OnMacrosClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(MacrosSettingsPage));

    void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        App.Theme = ThemeBox.SelectedIndex switch { 0 => ElementTheme.Dark, 1 => ElementTheme.Light, _ => ElementTheme.Default };
    }
}
