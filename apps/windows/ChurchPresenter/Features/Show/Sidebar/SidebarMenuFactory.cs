using ChurchPresenter.Backend.Content;
using ChurchPresenter.Models.Show.Sidebar;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Features.Show.Sidebar;

/// <summary>
/// Builds the sidebar menus (LIB-056, LIB-059, LIB-063, LIB-070). Menus hold no logic: every item calls a view-model
/// command. Items that cannot run are disabled, not removed (LIB-070). The row menu content comes from
/// <see cref="SidebarRowMenuModel"/>, which is unit tested.
/// </summary>
internal static partial class SidebarMenuFactory
{
    /// <summary>Shows a menu at the pointer for a context request, or at the element for a keyboard request.</summary>
    public static void Show(MenuFlyout menu, FrameworkElement target, ContextRequestedEventArgs args)
    {
        args.Handled = true;
        var options = args.TryGetPosition(target, out var point) ? new FlyoutShowOptions { Position = point } : new FlyoutShowOptions();
        menu.ShowAt(target, options);
    }

    /// <summary>The outline create menu (LIB-056). <paramref name="context"/> is the selected or clicked node, if any.</summary>
    public static MenuFlyout CreateOutlineCreateMenu(SourceOutlineViewModel vm, OutlineNodeViewModel? context)
    {
        var menu = new MenuFlyout();
        FillOutlineCreateMenu(menu, vm, context);
        return menu;
    }

    /// <summary>Adds the outline create menu items (LIB-056) to an existing flyout, such as the one on the header add button.</summary>
    public static void FillOutlineCreateMenu(MenuFlyout menu, SourceOutlineViewModel vm, OutlineNodeViewModel? context)
    {
        menu.Items.Add(Item("New Library", () => vm.NewLibraryCommand.Execute(null)));
        menu.Items.Add(Item("New Presentation", () => vm.NewPresentationCommand.Execute(null), accelerator: "Ctrl+N"));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item("New Playlist", () => vm.NewPlaylistCommand.Execute(context)));
        menu.Items.Add(TemplateSubmenu(vm));
        menu.Items.Add(Item("New Playlist Folder", () => vm.NewFolderCommand.Execute(context)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item("Import Library Folder…", () => vm.ImportLibraryFolderCommand.Execute(null)));
        menu.Items.Add(Item("Import Library Package…", () => vm.ImportLibraryPackageCommand.Execute(null)));
        menu.Items.Add(Item("Import Playlist Package…", () => vm.ImportPlaylistPackageCommand.Execute(null)));
        Features.Cloud.SetLists.SetListPullMenuItem.AddTo(menu);
    }

    /// <summary>The context menu for one outline node (LIB-059). Returns null for a section label.</summary>
    public static MenuFlyout? CreateOutlineNodeMenu(SourceOutlineViewModel vm, OutlineNodeViewModel node)
    {
        var menu = new MenuFlyout();
        switch (node.Kind)
        {
            case OutlineNodeKind.Library:
                menu.Items.Add(Item("Rename", () => vm.BeginRename(node), accelerator: "F2"));
                menu.Items.Add(Item("Export Library…", () => vm.ExportNodeCommand.Execute(node)));
                menu.Items.Add(Item("Import Presentation…", () => vm.ImportPresentationCommand.Execute(node)));
                menu.Items.Add(new MenuFlyoutSeparator());
                menu.Items.Add(Item("Delete", () => vm.DeleteNodeCommand.Execute(node), accelerator: "Del"));
                break;
            case OutlineNodeKind.Folder:
                menu.Items.Add(Item("New Playlist", () => vm.NewPlaylistCommand.Execute(node)));
                menu.Items.Add(Item("New Playlist Folder", () => vm.NewFolderCommand.Execute(node)));
                menu.Items.Add(new MenuFlyoutSeparator());
                menu.Items.Add(Item("Rename", () => vm.BeginRename(node), accelerator: "F2"));
                menu.Items.Add(Item("Duplicate", () => vm.DuplicateNodeCommand.Execute(node), accelerator: "Ctrl+D"));
                menu.Items.Add(new MenuFlyoutSeparator());
                menu.Items.Add(Item("Delete", () => vm.DeleteNodeCommand.Execute(node), accelerator: "Del"));
                break;
            case OutlineNodeKind.Playlist:
                menu.Items.Add(Item("Rename", () => vm.BeginRename(node), accelerator: "F2"));
                menu.Items.Add(Item("Save As Playlist Template…", () => vm.SaveAsTemplateCommand.Execute(node)));
                menu.Items.Add(Item("Export…", () => vm.ExportNodeCommand.Execute(node)));
                menu.Items.Add(new MenuFlyoutSeparator());
                menu.Items.Add(Item("Duplicate", () => vm.DuplicateNodeCommand.Execute(node), accelerator: "Ctrl+D"));
                menu.Items.Add(Item("Delete", () => vm.DeleteNodeCommand.Execute(node), accelerator: "Del"));
                break;
            default:
                return null;
        }

        return menu;
    }

    /// <summary>The items pane create menu. It depends on the source kind (LIB-063). Returns null without a library or playlist source.</summary>
    public static MenuFlyout? CreateItemsCreateMenu(SourceItemsViewModel vm)
    {
        var menu = new MenuFlyout();
        if (vm.IsLibrarySource)
        {
            menu.Items.Add(Item("New Presentation", () => vm.NewPresentationCommand.Execute(null), accelerator: "Ctrl+N"));
            menu.Items.Add(Item("Import Presentation…", () => vm.ImportPresentationCommand.Execute(null)));
            return menu;
        }

        if (!vm.IsPlaylistSource)
            return null;

        menu.Items.Add(Item("New Header", () => vm.NewHeaderCommand.Execute(null)));
        menu.Items.Add(Item("New Placeholder", () => vm.NewPlaceholderCommand.Execute(null)));
        menu.Items.Add(Item("New Cue", () => vm.NewCueCommand.Execute(null)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item("New Media Item…", () => vm.NewMediaCommand.Execute(null)));
        menu.Items.Add(Item("New Video Stream Item…", () => vm.NewVideoStreamCommand.Execute(null)));
        menu.Items.Add(Item("New Audio Stream Item…", () => vm.NewAudioStreamCommand.Execute(null)));
        return menu;
    }

    /// <summary>
    /// The row context menu (LIB-070). With several rows it holds only the commands valid for every row, in the
    /// order of the first row. Returns null when no command is valid.
    /// </summary>
    public static MenuFlyout? CreateRowMenu(SourceItemsViewModel vm, SidebarSourceKind source, IReadOnlyList<SourceItemRowViewModel> rows)
    {
        var commands = SidebarRowMenuModel.CommonCommands(source == SidebarSourceKind.Library, rows.Select(r => r.Kind).ToList());
        if (commands.Count == 0)
            return null;

        var menu = new MenuFlyout();
        var single = rows.Count == 1;
        var lastGroup = -1;
        foreach (var command in commands)
        {
            var group = GroupOf(command);
            if (lastGroup >= 0 && group != lastGroup)
                menu.Items.Add(new MenuFlyoutSeparator());

            lastGroup = group;
            menu.Items.Add(BuildRowItem(vm, command, rows, single));
        }

        AddRelinkForMissingPresentation(menu, vm, source, rows);
        AddPlayOnLayerForMedia(menu, vm);
        return menu;
    }

    // A single playlist media row offers Play on layer (C743). It is not in the LIB-070 table, so it is conditional. The entries and the check
    // come from the same builder as the Media drawer.
    private static void AddPlayOnLayerForMedia(MenuFlyout menu, SourceItemsViewModel vm)
    {
        if (!vm.CanPlayOnLayer)
            return;

        var sub = new MenuFlyoutSubItem { Text = PlayOnLayerMenu.Title };
        PlayOnLayerMenu.Fill(sub, vm.GetMediaDestinationChoices(), "SidebarPlayOnLayer", layerId => vm.PlayOnLayerCommand.Execute(layerId));
        AutomationProperties.SetName(sub, PlayOnLayerMenu.Title);
        AutomationProperties.SetAutomationId(sub, "SidebarPlayOnLayerMenu");
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(sub);
    }

    // A playlist occurrence whose presentation cannot be found offers Relink (LIB-062a). Not in the LIB-070 table, so it is conditional.
    private static void AddRelinkForMissingPresentation(MenuFlyout menu, SourceItemsViewModel vm, SidebarSourceKind source, IReadOnlyList<SourceItemRowViewModel> rows)
    {
        if (source != SidebarSourceKind.Playlist || rows is not [{ Kind: PlaylistItemKind.PresentationReference, IsMissing: true }])
            return;

        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item("Relink…", () => vm.RelinkCommand.Execute(null), vm.CanRelink));
    }
    private static int GroupOf(SidebarRowCommand command) => command switch
    {
        SidebarRowCommand.ToggleHidden => 0,
        SidebarRowCommand.AddTo or SidebarRowCommand.MoveTo => 1,
        SidebarRowCommand.Arrangement or SidebarRowCommand.Destination => 2,
        SidebarRowCommand.Edit or SidebarRowCommand.Resize or SidebarRowCommand.Reflow or SidebarRowCommand.Info => 3,
        SidebarRowCommand.AddAction or SidebarRowCommand.RemoveAction or SidebarRowCommand.ChangeColor
            or SidebarRowCommand.EditUrl or SidebarRowCommand.LinkPresentation => 4,
        SidebarRowCommand.Copy or SidebarRowCommand.Paste or SidebarRowCommand.Duplicate or SidebarRowCommand.Rename
            or SidebarRowCommand.Delete => 5,
        _ => 6,
    };

    private static MenuFlyoutItemBase BuildRowItem(SourceItemsViewModel vm, SidebarRowCommand command, IReadOnlyList<SourceItemRowViewModel> rows, bool single)
    {
        var enabled = single || !SidebarRowMenuModel.IsSingleRowOnly(command);
        return command switch
        {
            SidebarRowCommand.ToggleHidden => Item(rows.All(r => r.IsHidden) ? "Show Item" : "Hide Item", () => vm.ToggleHiddenCommand.Execute(null)),
            SidebarRowCommand.AddTo => AddToSubmenu(vm),
            SidebarRowCommand.MoveTo => TargetSubmenu("Move to", vm.LibraryTargets.Where(l => l.Id != vm.Source?.Id), vm.MoveToLibraryCommand),
            SidebarRowCommand.Arrangement => ChoiceSubmenu("Arrangement", enabled ? vm.GetArrangementChoices() : Array.Empty<SidebarChoice>(), vm.SetArrangementCommand, "No arrangements"),
            SidebarRowCommand.Destination => ChoiceSubmenu("Destination", vm.GetDestinationChoices(), vm.SetDestinationCommand, null),
            SidebarRowCommand.Edit => Item("Edit", () => vm.EditPresentationCommand.Execute(null), enabled),
            SidebarRowCommand.Resize => ChoiceSubmenu("Resize", vm.GetResizeChoices(), vm.ResizePresentationCommand, null, radio: false),
            SidebarRowCommand.Reflow => Item("Reflow", () => vm.ReflowPresentationCommand.Execute(null), enabled),
            SidebarRowCommand.Info => Item("Presentation info…", () => vm.ShowPresentationInfoCommand.Execute(null), enabled),
            SidebarRowCommand.Copy => Item("Copy", () => vm.CopySelectedCommand.Execute(null), accelerator: "Ctrl+C"),
            SidebarRowCommand.Paste => Item("Paste", () => vm.PasteAfterSelectionCommand.Execute(null), vm.CanPaste, "Ctrl+V"),
            SidebarRowCommand.Duplicate => Item("Duplicate", () => vm.DuplicateSelectedCommand.Execute(null), accelerator: "Ctrl+D"),
            SidebarRowCommand.Rename => Item("Rename", () => vm.BeginRenameCommand.Execute(null), enabled, "F2"),
            SidebarRowCommand.Delete => Item("Delete", () => vm.DeleteSelectedCommand.Execute(null), accelerator: "Del"),
            SidebarRowCommand.OpenLocation => Item("Open File Location", () => vm.OpenFileLocationCommand.Execute(null), enabled),
            SidebarRowCommand.ExportBundle => Item("Export as Bundle…", () => vm.ExportBundleCommand.Execute(null), enabled),
            SidebarRowCommand.ExportImages => Item("Export as Images…", () => vm.ExportImagesCommand.Execute(null), enabled),
            SidebarRowCommand.ShowInLibrary => Item("Show in Library", () => vm.ShowInLibraryCommand.Execute(null), enabled && rows[0].OwningLibraryId != null),
            SidebarRowCommand.Relink => Item("Relink Media…", () => vm.RelinkCommand.Execute(null), enabled && vm.CanRelink),
            SidebarRowCommand.EditUrl => Item("Edit URL…", () => vm.EditStreamUrlCommand.Execute(null), enabled),
            SidebarRowCommand.ChangeColor => ColorSubmenu(vm, enabled),
            SidebarRowCommand.AddAction => AddActionSubmenu(vm, enabled),
            SidebarRowCommand.RemoveAction => TargetSubmenu("Remove Action", enabled ? vm.SelectedRowActions : Array.Empty<SidebarTarget>(), vm.RemoveActionCommand),
            _ => Item("Link Presentation…", () => vm.LinkPresentationCommand.Execute(null), enabled),
        };
    }

    private static MenuFlyoutSubItem TemplateSubmenu(SourceOutlineViewModel vm) =>
        TargetSubmenu("New Playlist from Template", vm.Templates, vm.NewPlaylistFromTemplateCommand);

    private static MenuFlyoutSubItem AddToSubmenu(SourceItemsViewModel vm)
    {
        var sub = new MenuFlyoutSubItem { Text = "Add to" };
        foreach (var group in vm.PlaylistTargetGroups)
        {
            if (group.Title == null)
            {
                foreach (var target in group.Targets)
                    sub.Items.Add(Item(target.Name, () => vm.AddToPlaylistCommand.Execute(target)));

                continue;
            }

            var folder = new MenuFlyoutSubItem { Text = group.Title };
            foreach (var target in group.Targets)
                folder.Items.Add(Item(target.Name, () => vm.AddToPlaylistCommand.Execute(target)));

            sub.Items.Add(folder);
        }

        sub.IsEnabled = sub.Items.Count > 0;
        AutomationProperties.SetName(sub, "Add to");
        return sub;
    }

    private static MenuFlyoutSubItem AddActionSubmenu(SourceItemsViewModel vm, bool enabled)
    {
        var sub = new MenuFlyoutSubItem { Text = "Add Action", IsEnabled = enabled };
        foreach (var group in vm.ActionGroups)
        {
            var inner = new MenuFlyoutSubItem { Text = group.Title };
            foreach (var choice in group.Choices)
                inner.Items.Add(Item(choice.Label, () => vm.AddActionCommand.Execute(choice)));

            sub.Items.Add(inner);
        }

        AutomationProperties.SetName(sub, "Add Action");
        return sub;
    }

    private static MenuFlyoutSubItem ColorSubmenu(SourceItemsViewModel vm, bool enabled)
    {
        var sub = new MenuFlyoutSubItem { Text = "Change Color", IsEnabled = enabled };
        foreach (var (name, hex) in SourceItemsViewModel.HeaderPalette)
        {
            var item = Item(name, () => vm.ChangeHeaderColorCommand.Execute(hex));
            item.Icon = new FontIcon { Glyph = "■", Foreground = new SolidColorBrush(ParseHex(hex)) };
            sub.Items.Add(item);
        }

        sub.Items.Add(new MenuFlyoutSeparator());
        sub.Items.Add(Item("Custom…", () => vm.ChangeHeaderColorCommand.Execute("custom")));
        sub.Items.Add(Item("Clear Color", () => vm.ChangeHeaderColorCommand.Execute("clear")));
        AutomationProperties.SetName(sub, "Change Color");
        return sub;
    }

    private static Windows.UI.Color ParseHex(string hex) => Windows.UI.Color.FromArgb(
        255,
        System.Convert.ToByte(hex.Substring(1, 2), 16),
        System.Convert.ToByte(hex.Substring(3, 2), 16),
        System.Convert.ToByte(hex.Substring(5, 2), 16));

    private static MenuFlyoutSubItem ChoiceSubmenu(
        string text,
        IReadOnlyList<SidebarChoice> choices,
        System.Windows.Input.ICommand command,
        string? emptyText,
        bool radio = true)
    {
        var sub = new MenuFlyoutSubItem { Text = text };
        foreach (var choice in choices)
        {
            if (radio)
            {
                var item = new RadioMenuFlyoutItem { Text = choice.Label, GroupName = text, IsChecked = choice.IsChecked };
                item.Click += (_, _) => command.Execute(choice);
                AutomationProperties.SetName(item, choice.Label);
                AutomationProperties.SetAutomationId(item, $"SidebarMenu.{text}.{choice.Id}");
                sub.Items.Add(item);
            }
            else
            {
                sub.Items.Add(Item(choice.Label, () => command.Execute(choice)));
            }
        }

        if (sub.Items.Count == 0 && emptyText != null)
            sub.Items.Add(new MenuFlyoutItem { Text = emptyText, IsEnabled = false });

        sub.IsEnabled = sub.Items.Count > 0;
        AutomationProperties.SetName(sub, text);
        return sub;
    }

    private static MenuFlyoutItem Item(string text, Action run, bool enabled = true, string? accelerator = null)
    {
        var item = new MenuFlyoutItem { Text = text, IsEnabled = enabled };
        item.Click += (_, _) => run();
        if (accelerator is not null)
            item.KeyboardAcceleratorTextOverride = accelerator;

        AutomationProperties.SetName(item, text);
        return item;
    }

    private static MenuFlyoutSubItem TargetSubmenu(string text, IEnumerable<SidebarTarget> targets, System.Windows.Input.ICommand command)
    {
        var sub = new MenuFlyoutSubItem { Text = text };
        foreach (var target in targets)
            sub.Items.Add(Item(target.Name, () => command.Execute(target)));

        sub.IsEnabled = sub.Items.Count > 0;
        AutomationProperties.SetName(sub, text);
        return sub;
    }
}
