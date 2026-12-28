using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Pages;

/// <summary>Settings › Recording and streaming.</summary>
public sealed partial class CapturesSettingsPage : Page
{
    public CapturesSettingsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => { Library.Changed += Fill; Fill(); };
        Unloaded += (_, _) => Library.Changed -= Fill;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e) => SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Captures);

    void Fill()
    {
        Cards.Children.Clear();
        foreach (var c in Captures.All)
        {
            var missing = c.Missing();
            var card = new NavCard { Header = c.Name, Description = missing.Length > 0 ? $"It {missing}" : c.Summary, HeaderIcon = new FontIcon { Glyph = c.Glyph } };
            AutomationProperties.SetName(card, c.Name);
            AutomationProperties.SetAutomationId(card, "CaptureCard");
            card.Opened += (_, _) => SettingsNav.Open(Frame, typeof(CapturePage), c);
            Cards.Children.Add(card);
        }
        NoneText.Visibility = Ui.Vis(Captures.All.Count == 0);
    }

    // A file can take more bits than a stream, because no network limits it.
    void OnAddFile(object sender, RoutedEventArgs e) => Add(new() { Name = "Recording", To = CaptureTo.File, VideoMbit = 10, SoundKbit = 192 });
    void OnAddStream(object sender, RoutedEventArgs e) => Add(new() { Name = "Stream", To = CaptureTo.Stream });

    void Add(CapturePreset preset)
    {
        preset.Name = Library.FreeName(preset.Name, Captures.All.Select(c => c.Name));
        ContentLists.Add(preset.IsStream ? "Add stream" : "Add recording", preset);
        SettingsNav.Open(Frame, typeof(CapturePage), preset);
    }
}
