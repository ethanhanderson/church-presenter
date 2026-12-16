using ChurchPresenter.Cloud.Model;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Cloud.SetLists;

/// <summary>
/// The sidebar menu item that opens <see cref="SetListPullDialog"/>. The sidebar only calls <see cref="AddTo"/>, so the product
/// name stays in this folder (I8).
/// </summary>
internal static class SetListPullMenuItem
{
    /// <summary>Adds a separator and the import item to the end of a menu, only when <see cref="IsConnected"/> is true.</summary>
    /// <remarks>
    /// Requires: called while the menu is built for the open that is about to happen (the sidebar refills its create menu on every
    /// open, and builds context menus fresh), so the check is current.
    /// Ensures: people without a Sunday Manager account never see the item; connecting happens in setup or Settings → Integrations;
    /// opening the dialog never dispatches a live command (I1).
    /// </remarks>
    public static void AddTo(MenuFlyout menu)
    {
        ArgumentNullException.ThrowIfNull(menu);
        if (!IsConnected())
            return;

        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Create());
    }

    /// <summary>True when the set-list services are registered and the Sunday Manager account is anything but signed out.</summary>
    /// <remarks>
    /// An offline or expired session still counts: the user connected before, and the import dialog lets them sign in again.
    /// Signed out means never connected, or disconnected on purpose.
    /// </remarks>
    internal static bool IsConnected() =>
        App.Services.GetService<SetListPullViewModel>() is not null
        && App.Services.GetService<SundayManagerAuth>()?.Client.State is { } state
        && state is not CloudAccountState.SignedOut;

    private static MenuFlyoutItem Create()
    {
        var item = new MenuFlyoutItem { Text = "Import from Sunday Manager…", Icon = new FontIcon { Glyph = "" } };
        item.Click += async (sender, _) => await ShowAsync(((FrameworkElement)sender).XamlRoot);
        AutomationProperties.SetAutomationId(item, "SetListPullMenuItem");
        AutomationProperties.SetName(item, item.Text);
        return item;
    }

    private static async Task ShowAsync(XamlRoot? root)
    {
        // A new view model for each open, so the dialog starts clean.
        var vm = App.Services.GetService<SetListPullViewModel>();
        if (vm is null || root is null)
            return;

        var dialog = new SetListPullDialog(vm) { XamlRoot = root };
        await dialog.ShowAsync();
    }
}
