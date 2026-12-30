using System.Globalization;
using System.Net.NetworkInformation;
using ChurchPresenter.Commands;
using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Pages;

/// <summary>Settings › Remote control: who can reach the app over the network, and the devices that have a key. See <see cref="Remote"/>.</summary>
public sealed partial class RemoteSettingsPage : Page
{
    readonly DispatcherTimer _soon, _clock;
    bool _filling;

    public RemoteSettingsPage()
    {
        InitializeComponent();
        _soon = Ui.Pause(30, Fill);
        // "Connected now" comes and goes with no event.
        _clock = new() { Interval = TimeSpan.FromSeconds(5) };
        _clock.Tick += (_, _) => FillDevices();
        void OnNetwork(object? s, EventArgs e) => DispatcherQueue.TryEnqueue(Soon);
        Loaded += (_, _) => { Remote.Changed += Soon; NetworkChange.NetworkAddressChanged += OnNetwork; _clock.Start(); Fill(); };
        Unloaded += (_, _) => { Remote.Changed -= Soon; NetworkChange.NetworkAddressChanged -= OnNetwork; _soon.Stop(); _clock.Stop(); };
    }

    protected override void OnNavigatedTo(NavigationEventArgs e) => SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Remote);

    void Soon() { _soon.Stop(); _soon.Start(); }

    void Fill()
    {
        _soon.Stop();
        _filling = true;
        (OnSwitch.IsOn, ReachBox.SelectedIndex, PortBox.Value) = (Remote.IsOn, Remote.IsOnNetwork ? 1 : 0, Remote.Port);
        _filling = false;
        (ProblemBar.Message, ProblemBar.IsOpen, ProblemBar.Visibility) = (Remote.Problem, Remote.Problem.Length > 0, Ui.Has(Remote.Problem));
        // A closed InfoBar keeps its place in a panel with a gap.
        (NetworkBar.IsOpen, NetworkBar.Visibility) = (Remote.IsOnNetwork, Ui.Vis(Remote.IsOnNetwork));
        AddressCard.Visibility = Ui.Vis(Remote.IsOn && Remote.Problem.Length == 0);
        AddressCard.Description = Remote.IsOnNetwork ? "Open it in the browser of a phone. A program finds the commands under /api." : "Programs on this computer find the commands under /api.";
        AddressText.Text = string.Join("\n", RemoteDialog.Addresses());
        ConnectButton.IsEnabled = Remote.IsOn && Remote.Problem.Length == 0;
        FillDevices();
    }

    void OnToggled(object sender, RoutedEventArgs e) { if (!_filling) Remote.Turn(OnSwitch.IsOn); }
    void OnReach(object sender, SelectionChangedEventArgs e) { if (!_filling && ReachBox.SelectedIndex >= 0) Remote.Reach(ReachBox.SelectedIndex == 1); }

    void OnPort(NumberBox sender, NumberBoxValueChangedEventArgs e)
    {
        if (_filling) return;
        if (double.IsNaN(e.NewValue)) { Soon(); return; }
        Remote.UsePort((int)e.NewValue);
    }

    // ---- Devices ----
    void FillDevices()
    {
        var all = Remote.Devices;
        NoDevices.Visibility = Ui.Vis(all.Count == 0);
        NoDevices.Text = Remote.IsOn ? "No device yet. A phone shows the slides and has buttons for the next slide, macros, and clearing." : "Turn on the remote control to connect a device.";
        // The cards stay while only their text changes, so an open list stays open.
        if (!DeviceCards.Children.OfType<SettingsCard>().Select(c => (string)c.Tag).SequenceEqual(all.Select(d => d.KeyHash)))
        {
            DeviceCards.Children.Clear();
            foreach (var d in all) DeviceCards.Children.Add(CardOf(d));
        }
        for (int i = 0; i < all.Count; i++) ((SettingsCard)DeviceCards.Children[i]).Description = $"Added {all[i].Added.ToString("MMM d, yyyy", CultureInfo.CurrentCulture)}. {Seen(all[i])}";
    }

    static string Seen(RemoteDevice d) => Remote.LastSeen(d) is not { } at ? "Not seen since the app started." : DateTime.Now - at < TimeSpan.FromSeconds(40) ? "Connected now." : $"Last seen at {at.ToString("t", CultureInfo.CurrentCulture)}.";

    SettingsCard CardOf(RemoteDevice device)
    {
        var may = new ComboBox { MinWidth = 220, ItemsSource = RemoteDialog.Roles, SelectedIndex = (int)device.May, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(may, $"What {device.Name} may do");
        AutomationProperties.SetAutomationId(may, "RemoteMay");
        may.SelectionChanged += (_, _) => { if (may.SelectedIndex >= 0) Remote.Allow(device, (RemoteRole)may.SelectedIndex); };
        var remove = new Button { Style = (Style)Application.Current.Resources["IconButtonStyle"], Content = new FontIcon { Glyph = "\uE74D", FontSize = 14 }, VerticalAlignment = VerticalAlignment.Center };
        ToolTipService.SetToolTip(remove, "Remove device");
        AutomationProperties.SetName(remove, $"Remove {device.Name}");
        AutomationProperties.SetAutomationId(remove, "RemoveRemoteDevice");
        remove.Click += (_, _) => Ask.Confirm(remove, $"Remove “{device.Name}”? It cannot use the app again until you connect it again.", "Remove", () => Remote.Remove(device));
        var card = new SettingsCard { Header = device.Name, Tag = device.KeyHash, HeaderIcon = new FontIcon { Glyph = "\uE8EA" }, Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { may, remove } } };
        AutomationProperties.SetAutomationId(card, "RemoteDeviceCard");
        return card;
    }

    async void OnPhone(object sender, RoutedEventArgs e) => await RemoteDialog.ShowAsync(XamlRoot, phone: true);
    async void OnProgram(object sender, RoutedEventArgs e) => await RemoteDialog.ShowAsync(XamlRoot, phone: false);
}
