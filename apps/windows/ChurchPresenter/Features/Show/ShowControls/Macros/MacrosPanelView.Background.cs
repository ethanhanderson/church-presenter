using ChurchPresenter.Services.Automation;

using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Show.ShowControls.Macros;

// The background menu (C825): Root's ContextFlyout, for a right-click anywhere on the panel away from a macro, a collection, or a text box.
// It holds the panel-wide commands, so they are one right-click away without a macro under the pointer.
public sealed partial class MacrosPanelView
{
    // Root's ContextFlyout: a right-click anywhere that no item container or text box (which has its own menu) took first.
    private void BackgroundMenu_Opening(object sender, object e)
    {
        var menu = (MenuFlyout)sender;
        menu.Items.Clear();
        if (_panel is not null)
            MoveItems(BuildBackgroundMenu(_panel.BackgroundMenu()), menu);
    }

    // Every top-level item has an icon and none is a check item, so the menu has one icon column (see BuildMenu); the radio items
    // live in submenus that hold no icons.
    private MenuFlyout BuildBackgroundMenu(MacroPanelBackgroundMenu model)
    {
        var menu = new MenuFlyout();
        AutomationProperties.SetAutomationId(menu, "MacrosPanelBackgroundMenu");
        menu.Items.Add(Item("New Macro", "MacrosPanelBackgroundNewMacro", "", () => _panel!.CreateCommand.Execute(null)));
        MenuFlyoutItem paste = Item("Paste", "MacrosPanelBackgroundPaste", "", () => _ = _panel!.PasteAsync(), "Ctrl+V");
        paste.IsEnabled = model.CanPaste;
        menu.Items.Add(paste);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(ShowCollectionItems(model.Collections));
        menu.Items.Add(Item("New Collection…", "MacrosPanelBackgroundNewCollection", "", () => _ = NewCollectionFromMenuAsync()));
        menu.Items.Add(ViewItems(model.IsGrid));
        if (model.HasFilter)
            menu.Items.Add(Item("Clear Filter", "MacrosPanelBackgroundClearFilter", "", () => _panel!.Filter = string.Empty));

        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item("Open Macro Editor", "MacrosPanelBackgroundOpenEditor", "", () => OpenEditorRequested?.Invoke(this, null)));
        return menu;
    }

    private MenuFlyoutSubItem ShowCollectionItems(IReadOnlyList<MacroPanelCollectionChoice> collections)
    {
        const string id = "MacrosPanelBackgroundShow";
        var sub = new MenuFlyoutSubItem { Text = "Show Collection", Icon = new FontIcon { Glyph = "" } };
        AutomationProperties.SetAutomationId(sub, id);
        foreach (MacroPanelCollectionChoice choice in collections)
            sub.Items.Add(Radio(choice.Name, id, id + "_" + choice.Id, choice.IsChecked, () => _panel!.CollectionId = choice.Id));

        return sub;
    }

    private MenuFlyoutSubItem ViewItems(bool isGrid)
    {
        const string id = "MacrosPanelBackgroundView";
        var sub = new MenuFlyoutSubItem { Text = "View", Icon = new FontIcon { Glyph = "" } };
        AutomationProperties.SetAutomationId(sub, id);
        sub.Items.Add(Radio("Grid", id, id + "_Grid", isGrid, () => _panel!.IsGridView = true));
        sub.Items.Add(Radio("List", id, id + "_List", !isGrid, () => _panel!.IsGridView = false));
        return sub;
    }

    private static RadioMenuFlyoutItem Radio(string text, string group, string automationId, bool isChecked, Action run)
    {
        var item = new RadioMenuFlyoutItem { Text = text, GroupName = group, IsChecked = isChecked };
        AutomationProperties.SetAutomationId(item, automationId);
        item.Click += (_, _) => run();
        return item;
    }

    // The new collection starts its inline rename, which lives in the collection flyout; so the flyout opens to show it.
    private async Task NewCollectionFromMenuAsync()
    {
        await NewCollectionAsync();
        if (_panel?.CurrentCollection is { IsRenaming: true })
            CollectionFlyout.ShowAt(CollectionButton);
    }
}
