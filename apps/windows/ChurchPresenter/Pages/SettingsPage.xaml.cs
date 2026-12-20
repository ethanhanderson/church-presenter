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
        // The live state, as the output groups summarize it, so the card says what the screens are doing before it opens.
        var live = LiveState.Current;
        ScreensCard.Description = $"Audience: {live.GroupSummary(ScreenGroup.Audience)} · Stage: {live.GroupSummary(ScreenGroup.Stage)}";
    }

    void OnScenarioChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ScenarioBox.SelectedItem is string s && s != LiveState.Current.Scenario) LiveState.Current.Load(s);
    }

    void OnAudioClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(AudioSettingsPage));
    void OnScreensClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(ScreensSettingsPage));
    void OnLayerSetsClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(LayerSetsSettingsPage));
    void OnStageLayoutsClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(StageLayoutsSettingsPage));
    void OnMacrosClick(object sender, RoutedEventArgs e) => SettingsNav.Open(Frame, typeof(MacrosSettingsPage));

    void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        App.Theme = ThemeBox.SelectedIndex switch { 0 => ElementTheme.Dark, 1 => ElementTheme.Light, _ => ElementTheme.Default };
        if (App.Window?.Content is FrameworkElement root) root.RequestedTheme = App.Theme;
    }
}
