using System.Runtime.InteropServices;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace ChurchPresenter.Views;

/// <summary>
/// Settings › Control: the remote API (on, network access, port, token, status) and MIDI input (devices, bindings with Learn, index maps)
/// (C822). The page holds no rule: <see cref="ControlSettingsViewModel"/> saves through the control settings store only.
/// Ensures: no async void handler lets an exception out; a failure shows in the page's error bar.
/// </summary>
public sealed partial class SettingsControlPage : Page
{
    public ControlSettingsViewModel ViewModel { get; }

    public SettingsControlPage()
        : this(App.Services)
    {
    }

    private SettingsControlPage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ViewModel = services.GetRequiredService<ControlSettingsViewModel>();
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>An AutomationId for one field of a row, for example <c>SettingsControlBinding0Kind</c>.</summary>
    public static string Id(string rowId, string field) => rowId + field;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            SettingsPageLayout.BindSettingsColumnWidth(this, SettingsColumnRoot);
            await ViewModel.AttachAsync();
        }
        catch (Exception ex)
        {
            ShowError("The Control settings did not open", ex);
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => ViewModel.Detach();

    private void PortBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter || sender is not TextBox box)
            return;

        // Enter applies the port like leaving the box does.
        ViewModel.PortText = box.Text;
        e.Handled = true;
    }

    private async void CopyToken_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (await ViewModel.EnsureTokenAsync() is not { } token)
                return;

            var data = new DataPackage();
            data.SetText(token);

            // The token is a secret: keep it out of clipboard history and off other devices.
            Clipboard.SetContentWithOptions(data, new ClipboardContentOptions { IsAllowedInHistory = false, IsRoamable = false });
        }
        catch (COMException ex)
        {
            ShowError("The token was not copied. Another app may be using the clipboard. Try again", ex);
        }
        catch (Exception ex)
        {
            ShowError("The token was not copied", ex);
        }
    }

    private async void RegenerateToken_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new ContentDialog
            {
                Title = "Regenerate the access token?",
                Content = new TextBlock
                {
                    Text = "The old token stops working at once. Every app or control surface that uses it must get the new token.",
                    TextWrapping = TextWrapping.WrapWholeWords,
                },
                PrimaryButtonText = "Regenerate",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot,
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
                await ViewModel.RegenerateTokenAsync();
        }
        catch (Exception ex)
        {
            ShowError("The token was not replaced", ex);
        }
    }

    // The exception type only: a message can quote file text, and the file holds the token.
    private void ShowError(string what, Exception ex) => ViewModel.ErrorMessage = what + " (" + ex.GetType().Name + ").";
}
