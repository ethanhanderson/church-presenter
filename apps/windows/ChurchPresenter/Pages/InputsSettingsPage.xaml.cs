using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Pages;

/// <summary>Settings › Video inputs. Each input opens its own page. To list the cameras turns none of them on.</summary>
public sealed partial class InputsSettingsPage : Page
{
    public InputsSettingsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => { MediaBin.Changed += Fill; Fill(); };
        Unloaded += (_, _) => MediaBin.Changed -= Fill;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e) => SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Inputs);

    void Fill()
    {
        NoInputs.Visibility = Ui.Vis(VideoInputs.All.Count == 0);
        InputCards.Children.Clear();
        foreach (var input in VideoInputs.All)
        {
            var card = new NavCard();
            (card.Header, card.Description, card.HeaderIcon) = (input.Name, input.Line, new FontIcon { Glyph = "\uE722" });
            AutomationProperties.SetName(card, input.Name);
            AutomationProperties.SetAutomationId(card, "InputCard");
            card.Opened += (_, _) => SettingsNav.Open(Frame, typeof(InputPage), input);
            InputCards.Children.Add(card);
        }
    }

    /// <summary>The menu opens at once. The cameras come a moment later, because Windows looks for them.</summary>
    async void OnAddOpening(object? sender, object e)
    {
        AddMenu.Items.Clear();
        var looks = new MenuFlyoutItem { Text = "Looking for cameras…", IsEnabled = false };
        AddMenu.Items.Add(looks);
        AddMenu.Items.Add(new MenuFlyoutSeparator());
        AddMenu.Items.Add(BinMenu.Command("Test picture", "\uE7F4", true, () => Add(new() { Name = VideoInputs.FreeName("Test picture"), Source = VideoSource.TestPicture })));
        IReadOnlyList<VideoDevice> all;
        try { all = await VideoDevices.ListAsync(); }
        catch (Exception x) when (x is System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { looks.Text = "Windows did not list the cameras"; return; }
        // The user can have closed the menu and opened it again.
        if (!AddMenu.Items.Contains(looks)) return;
        if (all.Count == 0) { looks.Text = "No camera is connected"; return; }
        AddMenu.Items.Remove(looks);
        for (int i = 0; i < all.Count; i++) { var device = all[i]; AddMenu.Items.Insert(i, BinMenu.Command(device.Name, "\uE722", true, () => Add(VideoInputs.From(device)))); }
    }

    void Add(VideoInput input)
    {
        ContentLists.Add("Add video input", input);
        SettingsNav.Open(Frame, typeof(InputPage), input);
    }
}
