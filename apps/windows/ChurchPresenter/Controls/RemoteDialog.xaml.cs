using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace ChurchPresenter.Controls;

/// <summary>
/// Connects a device. A phone asks by itself, and the operator allows it; phones can ask only while this is open. A program gets a key to paste.
/// </summary>
public sealed partial class RemoteDialog : ContentDialog
{
    /// <summary>The roles in words, in the order of <see cref="RemoteRole"/>.</summary>
    internal static readonly string[] Roles = { "Look only", "Control the show", "Control the show and edit" };

    readonly bool _phone;
    PairRequest? _asked;

    RemoteDialog(XamlRoot root, bool phone)
    {
        InitializeComponent();
        XamlRoot = root;
        // A dialog sits in the popup layer, so it does not inherit the theme that Settings puts on the window content.
        RequestedTheme = (root.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default;
        _phone = phone;
        (Title, PrimaryButtonText) = phone ? ("Connect a phone or tablet", "Allow") : ("Connect a controller or a program", "Make a key");
        // Enter must not let a phone in by accident.
        DefaultButton = phone ? ContentDialogButton.None : ContentDialogButton.Primary;
        MayBox.ItemsSource = Roles;
        MayBox.SelectedIndex = (int)RemoteRole.Show;
        AddressText.Text = string.Join("\n", Addresses());
        NearText.Text = Remote.IsOnNetwork ? "The phone must be in the same network as this computer. If the page does not open, look at the Windows firewall." : "Only this computer can reach the app now. For a phone, close this and choose “Devices on this network” first.";
        IsPrimaryButtonEnabled = false;
        KeyPart.Visibility = Visibility.Collapsed;
        ShowAsking();
        if (!phone) return;
        Opened += (_, _) => { Remote.AskingChanged += ShowAsking; Remote.Wait(true); };
        Closed += (_, _) => { Remote.AskingChanged -= ShowAsking; Remote.Wait(false); };
    }

    public static async Task ShowAsync(XamlRoot root, bool phone) => await new RemoteDialog(root, phone).AskAsync();

    /// <summary>What a person types in a browser to come here.</summary>
    internal static List<string> Addresses()
    {
        var hosts = Remote.IsOnNetwork ? RemoteServer.Addresses() : [];
        return (hosts.Count == 0 ? new List<string> { "127.0.0.1" } : hosts).Select(h => $"http://{h}:{Remote.Port}").ToList();
    }

    void ShowAsking()
    {
        _asked = _phone ? Remote.Asking : null;
        OpenPart.Visibility = WaitPart.Visibility = Ui.Vis(_phone && _asked is null);
        AskPart.Visibility = Ui.Vis(_asked is not null);
        MayBox.Visibility = Ui.Vis(!_phone || _asked is not null);
        NameBox.Visibility = Ui.Vis(!_phone);
        if (!_phone) return;
        IsPrimaryButtonEnabled = _asked is not null;
        (PrimaryButtonText, SecondaryButtonText) = _asked is null ? ("", "") : ("Allow", "Refuse");
        if (_asked is null) return;
        AskText.Text = $"“{_asked.Name}” wants to connect";
        CodeText.Text = _asked.Code;
    }

    void OnName(object sender, TextChangedEventArgs e) => IsPrimaryButtonEnabled = NameBox.Text.Trim().Length > 0;

    void OnPrimary(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        var may = (RemoteRole)Math.Max(MayBox.SelectedIndex, 0);
        if (_phone)
        {
            if (_asked is not null) Remote.Answer(_asked, may);
            return;
        }
        args.Cancel = true;
        KeyBox.Text = Remote.Add(NameBox.Text, may);
        UseText.Text = $"The program sends it in the header “Authorization: Bearer …”, for example with POST {Addresses()[0]}/api/next.";
        NameBox.Visibility = MayBox.Visibility = Visibility.Collapsed;
        KeyPart.Visibility = Visibility.Visible;
        (PrimaryButtonText, CloseButtonText, DefaultButton) = ("", "Done", ContentDialogButton.Close);
        CopyButton.Focus(FocusState.Programmatic);
    }

    void OnRefuse(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        args.Cancel = true;
        if (_asked is not null) Remote.Answer(_asked, null);
    }

    void OnCopy(object sender, RoutedEventArgs e)
    {
        var data = new DataPackage();
        data.SetText(KeyBox.Text);
        // A key does not belong in the clipboard history or on other computers of the user.
        Clipboard.SetContentWithOptions(data, new ClipboardContentOptions { IsAllowedInHistory = false, IsRoamable = false });
        CopyButton.Content = "Copied";
    }
}
