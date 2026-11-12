using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

using Windows.System;

namespace ChurchPresenter.Features.Show.Sidebar;

// Filter box in the NavigationView AutoSuggestBox slot (LIB-072). It has no suggestion list; it only filters the items pane.
public sealed partial class ShowSidebarView
{
    private void ItemsFilterBox_TextChanged(Microsoft.UI.Xaml.Controls.AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        // Typing and UI Automation both change the text. A change the view made itself arrives with the same text and is skipped.
        if (ViewModel is { } vm && vm.Items.FilterText != sender.Text)
            vm.Items.FilterText = sender.Text;
    }

    // Escape clears the filter. Focus stays in the box, and the key is handled so it neither clears the row selection nor reaches
    // the deck. Other keys stay in the box, so they never reach row commands.
    private void ItemsFilterBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Escape)
            return;

        e.Handled = true;
        if (ViewModel is { } vm)
            vm.Items.FilterText = string.Empty;

        ItemsFilterBox.Text = string.Empty;
    }
}
