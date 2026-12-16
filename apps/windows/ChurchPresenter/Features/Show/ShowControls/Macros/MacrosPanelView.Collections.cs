using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

using Windows.System;

namespace ChurchPresenter.Features.Show.ShowControls.Macros;

// The collection selector flyout (C825): pick, create, rename, duplicate, delete, and the MIDI hardware switch.
public sealed partial class MacrosPanelView
{
    private void CollectionList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (_panel is null || e.ClickedItem is not MacroPanelCollectionViewModel { IsRenaming: false } entry)
            return;

        _panel.CollectionId = entry.Collection.Id;
        CollectionFlyout.Hide();
    }

    // A new collection is shown at once and starts its inline rename, like a new macro.
    private void NewCollection_Click(object sender, RoutedEventArgs e) => _ = NewCollectionAsync();

    private async Task NewCollectionAsync()
    {
        if (_panel is not { } panel)
            return;

        try
        {
            await panel.CreateCollectionAsync("Collection");
            if (panel.CurrentCollection is { Collection.IsBuiltIn: false } created)
                created.IsRenaming = true;
        }
        catch (Exception ex)
        {
            panel.ShowStatus($"Could not create the collection: {ex.Message}");
        }
    }

    // All Macros has no menu: an empty MenuFlyout does not open.
    private void CollectionMenu_Opening(object sender, object e)
    {
        var menu = (MenuFlyout)sender;
        menu.Items.Clear();
        if ((menu.Target as SelectorItem)?.Content is MacroPanelCollectionViewModel { Collection.IsBuiltIn: false } entry)
            MoveItems(BuildCollectionMenu(entry), menu);
    }

    private MenuFlyout BuildCollectionMenu(MacroPanelCollectionViewModel entry)
    {
        var menu = new MenuFlyout();
        AutomationProperties.SetAutomationId(menu, "MacrosPanelCollectionMenu");
        menu.Items.Add(Item("Rename", "MacrosPanelCollectionRename", "", () => entry.IsRenaming = true));
        menu.Items.Add(Item("Duplicate", "MacrosPanelCollectionDuplicate", "", () => _ = _panel!.DuplicateCollectionAsync(entry)));
        menu.Items.Add(Item("Delete", "MacrosPanelCollectionDelete", "", () => _ = DeleteCollectionWithConfirmAsync(entry)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Toggle("Hardware Enabled (MIDI)", "MacrosPanelCollectionHardware", entry.Collection.HardwareEnabled, on => _ = _panel!.SetHardwareEnabledAsync(entry, on)));
        return menu;
    }

    // The flyout closes first: a ContentDialog cannot show over an open flyout's popup.
    private async Task DeleteCollectionWithConfirmAsync(MacroPanelCollectionViewModel entry)
    {
        CollectionFlyout.Hide();
        string message = $"\"{entry.Collection.Name}\" will be deleted. Its macros stay in All Macros.";
        if (_panel is { } panel && await ConfirmAsync("Delete collection?", message, "Delete"))
            await panel.DeleteCollectionAsync(entry);
    }

    private void CollectionRenameBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (sender is not TextBox { DataContext: MacroPanelCollectionViewModel entry } box)
            return;

        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            _ = _panel?.RenameCollectionAsync(entry, box.Text);
        }
        else if (e.Key == VirtualKey.Escape)
        {
            // Escape would also close the flyout; it only cancels the rename here.
            e.Handled = true;
            entry.IsRenaming = false;
        }
    }

    private void CollectionRenameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: MacroPanelCollectionViewModel { IsRenaming: true } entry } box)
            _ = _panel?.RenameCollectionAsync(entry, box.Text);
    }
}
