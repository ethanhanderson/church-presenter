using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

using Windows.System;

namespace ChurchPresenter.Features.Show.ShowControls.Macros;

// The macro context menu, the keyboard commands, and the color and icon pickers (C825). The menu is built when it opens from
// MacrosPanelViewModel.MenuFor, so it always shows the stored state (collections, chips, Trigger on Startup).
public sealed partial class MacrosPanelView
{
    // The accelerators live on the list, not on the menu items, so they work without the menu. They do nothing while a text box has focus,
    // so Delete and Ctrl+X in the rename box edit the text and never delete or cut the macro.
    private void AddAccelerators(UIElement list)
    {
        AddAccelerator(list, VirtualKey.X, VirtualKeyModifiers.Control, row => _ = _panel!.CopyAsync(row, cut: true));
        AddAccelerator(list, VirtualKey.C, VirtualKeyModifiers.Control, row => _ = _panel!.CopyAsync(row, cut: false));
        AddAccelerator(list, VirtualKey.V, VirtualKeyModifiers.Control, unused => _ = _panel!.PasteAsync(), needsRow: false);
        AddAccelerator(list, VirtualKey.D, VirtualKeyModifiers.Control, row => _ = _panel!.DuplicateAsync(row));
        AddAccelerator(list, VirtualKey.Delete, VirtualKeyModifiers.None, row => _ = DeleteWithConfirmAsync(row));
        AddAccelerator(list, VirtualKey.F2, VirtualKeyModifiers.None, row => _panel!.BeginRename(row));
        list.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
    }

    private void AddAccelerator(UIElement list, VirtualKey key, VirtualKeyModifiers modifiers, Action<MacroPanelRowViewModel> run, bool needsRow = true)
    {
        // ScopeOwner keeps the keys to this list; without it Delete or Ctrl+C anywhere on the Show page would act on a macro.
        var accelerator = new KeyboardAccelerator { Key = key, Modifiers = modifiers, ScopeOwner = list };
        accelerator.Invoked += (_, args) =>
        {
            if (_panel is null || FocusManager.GetFocusedElement(XamlRoot) is TextBox)
                return;

            MacroPanelRowViewModel? row = _panel.SelectedRow;
            if (needsRow && row is null)
                return;

            args.Handled = true;
            run(row!);
        };
        list.KeyboardAccelerators.Add(accelerator);
    }

    // The shared macro menu opens on an item container (its Target); its items are built here from the stored state, so they always
    // show the current collections, chips, and Trigger on Startup.
    private void MacroMenu_Opening(object sender, object e)
    {
        var menu = (MenuFlyout)sender;
        menu.Items.Clear();
        if (_panel is null || (menu.Target as SelectorItem)?.Content is not MacroPanelRowViewModel row)
            return;

        _panel.SelectedRow = row;
        MoveItems(BuildMenu(row, _panel.MenuFor(row)), menu);
    }

    // The builders return a whole menu; Opening moves its items into the shared ContextFlyout.
    private static void MoveItems(MenuFlyout from, MenuFlyout to)
    {
        List<MenuFlyoutItemBase> items = [.. from.Items];
        from.Items.Clear();
        foreach (MenuFlyoutItemBase item in items)
            to.Items.Add(item);
    }

    private MenuFlyout BuildMenu(MacroPanelRowViewModel row, MacroPanelMenu model)
    {
        var menu = new MenuFlyout();
        AutomationProperties.SetAutomationId(menu, "MacrosPanelMenu");
        menu.Items.Add(Collections("Add To", "MacrosPanelMenuAddTo", "\uE8F4", model.AddTo, id => Edit(row, macro => MacroPanelEdits.ToggleCollection(macro, id))));
        menu.Items.Add(Collections("Move To", "MacrosPanelMenuMoveTo", "\uE8DE", model.MoveTo, id => Edit(row, macro => MacroPanelEdits.MoveToCollection(macro, id))));
        menu.Items.Add(Item("Rename", "MacrosPanelMenuRename", "", () => _panel!.BeginRename(row), "F2"));
        menu.Items.Add(Item("Change Color…", "MacrosPanelMenuColor", "", () => ShowColorPicker(row)));
        menu.Items.Add(Item("Change Icon…", "MacrosPanelMenuIcon", "", () => ShowIconPicker(row)));
        menu.Items.Add(Item("Import Icon…", "MacrosPanelMenuImportIcon", "\uE8B5", () => _ = ImportIconAsync(row)));
        // A plain item that shows its state on the right. A check item at this level would add a check column beside the icon column,
        // which indents every item twice; so every top-level item has an icon and none is a check item.
        bool startup = model.RunOnStartup;
        menu.Items.Add(Item("Trigger on Startup", "MacrosPanelMenuStartup", "\uE7E8", () => Edit(row, macro => MacroPanelEdits.SetRunOnStartup(macro, !startup)), startup ? "On" : "Off"));
        menu.Items.Add(new MenuFlyoutSeparator());
        AddActionItems(menu, row, model);
        menu.Items.Add(new MenuFlyoutSeparator());
        AddClipboardItems(menu, row, model.CanPaste);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item("Open in Macro Editor", MacroEditorAutomationIds.OpenButton, "\uE8A7", () => OpenEditorRequested?.Invoke(this, row.Id)));
        return menu;
    }

    private void AddActionItems(MenuFlyout menu, MacroPanelRowViewModel row, MacroPanelMenu model)
    {
        var add = new MenuFlyoutSubItem { Text = "Add Action", Icon = new FontIcon { Glyph = "" } };
        AutomationProperties.SetAutomationId(add, "MacrosPanelMenuAddAction");
        foreach (MacroPanelActionGroup group in model.AddAction)
            add.Items.Add(ActionGroup(row, group));

        add.Items.Add(new MenuFlyoutSeparator());
        add.Items.Add(Item("Action Palette…", "MacrosPanelMenuActionPalette", "", OpenPalette));
        menu.Items.Add(add);
        AddMediaItems(menu, row);
        AddEditItems(menu, row, model.EditAction);
        AddChipItems(menu, "Remove Action", "MacrosPanelMenuRemoveAction", model.RemoveAction, chip => Edit(row, macro => MacroPanelEdits.RemoveAction(macro, chip.ActionId)));
    }

    private void Edit(MacroPanelRowViewModel row, Func<MacroDefinition, MacroDefinition> edit) => _ = _panel!.EditAsync(row, edit);

    // Edit Action: one submenu per action, with its fields edited in place (C825). Each submenu holds no icons, so check and radio items
    // use the one check column and nothing indents twice. A text field, or a list too long for a menu, opens the popover at the action.
    private void AddEditItems(MenuFlyout menu, MacroPanelRowViewModel row, IReadOnlyList<MacroPanelActionMenu> actions)
    {
        if (actions.Count == 0)
            return;

        var sub = new MenuFlyoutSubItem { Text = "Edit Action", Icon = new FontIcon { Glyph = "\uE70F" } };
        AutomationProperties.SetAutomationId(sub, "MacrosPanelMenuEditAction");
        foreach (MacroPanelActionMenu action in actions)
            sub.Items.Add(ActionSubmenu(row, action));

        menu.Items.Add(sub);
    }

    private MenuFlyoutSubItem ActionSubmenu(MacroPanelRowViewModel row, MacroPanelActionMenu action)
    {
        MacroPanelChip chip = action.Chip;
        string id = "MacrosPanelMenuEditAction_" + chip.ActionId;
        var sub = new MenuFlyoutSubItem { Text = Fit(chip.Title, 48), Icon = new FontIcon { Glyph = chip.Glyph } };
        AutomationProperties.SetAutomationId(sub, id);
        AutomationProperties.SetName(sub, chip.Title);
        foreach (MacroPanelFieldItem field in action.Fields)
            sub.Items.Add(FieldItem(row, chip, field, id + "_" + field.Key));

        if (action.Fields.Count > 0)
            sub.Items.Add(new MenuFlyoutSeparator());

        sub.Items.Add(Plain(chip.IsEnabled ? "Turn Off" : "Turn On", id + "_Enabled", () => Edit(row, macro => MacroPanelEdits.SetActionEnabled(macro, chip.ActionId, !chip.IsEnabled))));
        if (!chip.EditsInPopover)
            sub.Items.Add(Plain("Open in Macro Editor", id + "_Editor", () => OpenEditorRequested?.Invoke(this, row.Id)));

        sub.Items.Add(Plain("Remove", id + "_Remove", () => Edit(row, macro => MacroPanelEdits.RemoveAction(macro, chip.ActionId))));
        return sub;
    }

    private MenuFlyoutItemBase FieldItem(MacroPanelRowViewModel row, MacroPanelChip chip, MacroPanelFieldItem field, string id) => field.Style switch
    {
        MacroPanelFieldStyle.Toggle => Toggle(field.Label, id, MacroFieldText.ParseFlag(field.Value), on => Edit(row, macro => MacroPanelEdits.SetField(macro, chip.ActionId, field.Key, MacroFieldText.Flag(on)))),
        MacroPanelFieldStyle.Pick => PickItem(row, chip, field, id),
        _ => PopoverItem(row, chip, field, id),
    };

    private MenuFlyoutSubItem PickItem(MacroPanelRowViewModel row, MacroPanelChip chip, MacroPanelFieldItem field, string id)
    {
        var sub = new MenuFlyoutSubItem { Text = field.Label };
        AutomationProperties.SetAutomationId(sub, id);
        foreach (MacroReferenceOption choice in field.Choices)
        {
            var item = new RadioMenuFlyoutItem { Text = choice.Name, GroupName = id, IsChecked = string.Equals(choice.Id, field.Value, StringComparison.OrdinalIgnoreCase) };
            AutomationProperties.SetAutomationId(item, id + "_" + choice.Id);
            item.Click += (_, _) => Edit(row, macro => MacroPanelEdits.SetField(macro, chip.ActionId, field.Key, choice.Id));
            sub.Items.Add(item);
        }

        return sub;
    }

    // The current value shows on the right, cut to fit, so the operator sees it before opening the popover.
    private MenuFlyoutItem PopoverItem(MacroPanelRowViewModel row, MacroPanelChip chip, MacroPanelFieldItem field, string id)
    {
        MenuFlyoutItem item = Plain(field.Label + "…", id, () => OpenChipFromMenu(row, chip));
        item.KeyboardAcceleratorTextOverride = Fit(field.Display, 24);
        return item;
    }

    // A menu grows to its widest item, so long texts (a stage message, a file path) are cut to keep the submenu narrow.
    private static string Fit(string text, int max) => text.Length > max ? text[..(max - 1)] + "…" : text;

    private static MenuFlyoutItem Plain(string text, string automationId, Action run)
    {
        var item = new MenuFlyoutItem { Text = text };
        AutomationProperties.SetAutomationId(item, automationId);
        item.Click += (_, _) => run();
        return item;
    }

    private MenuFlyoutSubItem ActionGroup(MacroPanelRowViewModel row, MacroPanelActionGroup group)
    {
        var sub = new MenuFlyoutSubItem { Text = group.Title };
        foreach (MacroPaletteEntry entry in group.Entries.Where(entry => !entry.IsHeader))
            sub.Items.Add(Item(entry.Name, "MacrosPanelMenuAdd_" + entry.Kind, PaletteGlyph(entry.Glyph), () => _ = _panel!.AddActionAsync(row, entry.Kind)));

        return sub;
    }

    // Edit Action and Remove Action show only when the macro has such chips (an empty submenu is hidden, C825).
    private static void AddChipItems(MenuFlyout menu, string text, string automationId, IReadOnlyList<MacroPanelChip> chips, Action<MacroPanelChip> run)
    {
        if (chips.Count == 0)
            return;

        var sub = new MenuFlyoutSubItem { Text = text, Icon = new FontIcon { Glyph = "\uE738" } };
        AutomationProperties.SetAutomationId(sub, automationId);
        foreach (MacroPanelChip chip in chips)
            sub.Items.Add(Item(chip.Title, automationId + "_" + chip.ActionId, chip.Glyph, () => run(chip)));

        menu.Items.Add(sub);
    }

    private void AddClipboardItems(MenuFlyout menu, MacroPanelRowViewModel row, bool canPaste)
    {
        menu.Items.Add(Item("Cut", "MacrosPanelMenuCut", "", () => _ = _panel!.CopyAsync(row, cut: true), "Ctrl+X"));
        menu.Items.Add(Item("Copy", "MacrosPanelMenuCopy", "", () => _ = _panel!.CopyAsync(row, cut: false), "Ctrl+C"));
        MenuFlyoutItem paste = Item("Paste", "MacrosPanelMenuPaste", "", () => _ = _panel!.PasteAsync(), "Ctrl+V");
        paste.IsEnabled = canPaste;
        menu.Items.Add(paste);
        menu.Items.Add(Item("Duplicate", "MacrosPanelMenuDuplicate", "\uF413", () => _ = _panel!.DuplicateAsync(row), "Ctrl+D"));
        menu.Items.Add(Item("Delete", "MacrosPanelMenuDelete", "", () => _ = DeleteWithConfirmAsync(row), "Delete"));
    }

    private void OpenChipFromMenu(MacroPanelRowViewModel row, MacroPanelChip chip)
    {
        MacroPanelChipViewModel? target = row.Chips.FirstOrDefault(c => string.Equals(c.Chip.ActionId, chip.ActionId, StringComparison.OrdinalIgnoreCase));
        if (target is not null)
            _ = _panel!.OpenActionAsync(target);
    }

    private async Task DeleteWithConfirmAsync(MacroPanelRowViewModel row)
    {
        if (_panel is { } panel && await ConfirmAsync("Delete macro?", $"\"{row.Row.Name}\" will be deleted. Slide actions, MIDI bindings, or other macros that run it will stop working.", "Delete"))
            await panel.DeleteAsync(row);
    }

    private static MenuFlyoutSubItem Collections(string text, string automationId, string glyph, IReadOnlyList<MacroPanelCollectionChoice> choices, Action<string> pick)
    {
        var sub = new MenuFlyoutSubItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
        AutomationProperties.SetAutomationId(sub, automationId);
        foreach (MacroPanelCollectionChoice choice in choices)
            sub.Items.Add(Toggle(choice.Name, automationId + "_" + choice.Id, choice.IsChecked, _ => pick(choice.Id)));

        sub.IsEnabled = choices.Count > 0;
        return sub;
    }

    private static MenuFlyoutItem Item(string text, string automationId, string glyph, Action run, string? shortcut = null)
    {
        var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
        if (shortcut is not null)
            item.KeyboardAcceleratorTextOverride = shortcut;

        AutomationProperties.SetAutomationId(item, automationId);
        item.Click += (_, _) => run();
        return item;
    }

    private static ToggleMenuFlyoutItem Toggle(string text, string automationId, bool isChecked, Action<bool> run)
    {
        var item = new ToggleMenuFlyoutItem { Text = text, IsChecked = isChecked };
        AutomationProperties.SetAutomationId(item, automationId);
        item.Click += (_, _) => run(item.IsChecked);
        return item;
    }

    // Change Color and Change Icon open a small picker beside the row; a pick saves at once through the panel. The Automatic button sits on
    // its own row above the grids: the generated color, or the icon that follows the macro's actions.
    private void ShowColorPicker(MacroPanelRowViewModel row)
    {
        if (_panel is null)
            return;

        string autoColor = _panel.AutoColorFor(row);
        ToggleButton auto = MacroIconTiles.AutoButton("MacrosPanelAutoColorButton");
        MacroIconTiles.ShowAutoColor(auto, autoColor, 22, string.Equals(row.Row.Color, autoColor, StringComparison.OrdinalIgnoreCase));
        GridView grid = PickerGrid("MacrosPanelColorPicker", "Macro color");
        foreach (FrameworkElement tile in MacroIconTiles.ColorTiles(_panel.Swatches, 32, 24))
            grid.Items.Add(tile);

        var content = new StackPanel { Spacing = 8, Children = { auto, MacroIconTiles.Divider(), grid } };
        ShowPicker(row, content, auto, autoColor, [grid], key => macro => MacroPanelEdits.SetColor(macro, key));
    }

    private void ShowIconPicker(MacroPanelRowViewModel row)
    {
        if (_panel is null)
            return;

        ToggleButton auto = MacroIconTiles.AutoButton("MacrosPanelAutoIconButton");
        MacroIconTiles.ShowAutoIcon(auto, _panel.AutoIconFor(row), 18, _panel.IsAutoIconFor(row));
        GridView fluent = PickerGrid("MacrosPanelIconPicker", "Icons");
        foreach (FrameworkElement tile in MacroIconTiles.IconTiles(_panel.Icons, 32, 18, MacroIconSet.Text, MacroIconSet.Fluent))
            fluent.Items.Add(tile);

        GridView nucleo = PickerGrid("MacrosPanelNucleoIconPicker", "More icons");
        foreach (FrameworkElement tile in MacroIconTiles.IconTiles(_panel.Icons, 32, 18, MacroIconSet.Nucleo))
            nucleo.Items.Add(tile);

        // The two icon families are two grids with a divider between them and no titles: the source of an icon does not matter to the operator.
        var icons = new StackPanel { Spacing = 8, Children = { fluent, MacroIconTiles.Divider(), nucleo } };
        var content = new StackPanel { Spacing = 8, Children = { auto, MacroIconTiles.Divider(), new ScrollViewer { MaxHeight = 380, Content = icons } } };
        ShowPicker(row, content, auto, MacroAutoStyle.AutoIconKey, [fluent, nucleo], key => macro => MacroPanelEdits.SetIcon(macro, key));
    }

    // A tile Tag holds the key a pick stores (a color or an icon key); the Automatic button stores autoKey.
    private void ShowPicker(MacroPanelRowViewModel row, FrameworkElement content, ToggleButton auto, string autoKey, IEnumerable<GridView> grids, Func<string?, Func<MacroDefinition, MacroDefinition>> editFor)
    {
        var flyout = new Flyout { Content = new Border { Width = 248, Child = content }, Placement = FlyoutPlacementMode.Left };
        void Pick(string? key)
        {
            flyout.Hide();
            _ = _panel!.EditAsync(row, editFor(key));
        }

        auto.Click += (_, _) => Pick(autoKey);
        foreach (GridView grid in grids)
            grid.ItemClick += (_, args) => Pick((args.ClickedItem as FrameworkElement)?.Tag as string);

        flyout.ShowAt(ContainerOf(row) ?? this);
    }

    private static GridView PickerGrid(string automationId, string name)
    {
        var grid = new GridView { SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = true };
        AutomationProperties.SetAutomationId(grid, automationId);
        AutomationProperties.SetName(grid, name);
        MacroIconTiles.ScrollWithParent(grid);
        return grid;
    }
}
