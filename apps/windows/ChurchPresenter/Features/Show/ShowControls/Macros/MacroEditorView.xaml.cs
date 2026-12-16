using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.ViewModels;

using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.Storage.Pickers;

using Windows.ApplicationModel.DataTransfer;
using Windows.UI.Text;

namespace ChurchPresenter.Features.Show.ShowControls.Macros;

/// <summary>
/// The macro editor view (C808): macro list, action list, and the Action, Options, and Triggers panels. It binds <see cref="MacroLibraryViewModel"/>
/// and its open <see cref="MacroEditorViewModel"/>; it changes macros only through those view models (I172) and live state never (I118).
/// Ensures: no event handler throws into the dispatcher; a failure shows in <see cref="MacroLibraryViewModel.StatusMessage"/>.
/// </summary>
public sealed partial class MacroEditorView : UserControl
{
    private const string DragFormat = "ChurchPresenter.MacroActionId";

    // The action row indent step (MacroActionRowViewModel.Indent) and the row content inset: the pointer X over the list gives the drop depth.
    private const double IndentStep = 20;
    private const double RowInset = 12;

    private MacroLibraryViewModel? _library;

    public MacroEditorView()
    {
        InitializeComponent();
        FillPickers();
        foreach (GridView grid in new[] { ColorSwatches, IconChoices, NucleoChoices })
            MacroIconTiles.ScrollWithParent(grid);
    }

    /// <summary>The bound library view model, or null before one is set.</summary>
    public MacroLibraryViewModel? Library
    {
        get => _library;
        set
        {
            if (_library is not null)
                _library.PropertyChanged -= Library_PropertyChanged;

            _library = value;
            if (_library is not null)
                _library.PropertyChanged += Library_PropertyChanged;

            WatchEditor();
            Bindings.Update();
        }
    }

    /// <summary>The open editor view model, or null.</summary>
    public MacroEditorViewModel? ViewModel => _library?.Editor;

    public static Visibility Visible(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility Collapsed(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility HasText(string? value) => Visible(!string.IsNullOrEmpty(value));

    public static bool IsSet(string? value) => !string.IsNullOrEmpty(value);

    public static Thickness IndentMargin(double indent) => new(indent, 0, 0, 0);

    public static double DimWhen(bool disabled) => disabled ? 0.45 : 1.0;

    public static FontWeight HeaderWeight(bool header) => header ? FontWeights.SemiBold : FontWeights.Normal;

    /// <summary>The header tile color: the macro color, or the panel's default tile color when it has none or the text is bad.</summary>
    public static Brush TileColor(string? hex) => Swatch(Swatch(hex) is SolidColorBrush { Color.A: 0 } ? MacroPanelChoices.DefaultColor : hex);

    /// <summary>The header tile text: the icon glyph or digit, a picture glyph for an imported image, nothing for a Nucleo icon (drawn beside it), or "M" for the default icon.</summary>
    public static string IconText(string? key) =>
        key?.StartsWith(MacroPanelChoices.ImageIconPrefix, StringComparison.Ordinal) == true ? "\uE8B9"
        : MacroPanelChoices.NucleoStem(key) is not null ? string.Empty
        : MacroPanelChoices.GlyphOf(key);

    /// <summary>The font of <see cref="IconText"/>.</summary>
    public static FontFamily IconFontOf(string? key) => MacrosPanelView.IconFont(IconText(key));

    /// <summary>The <see cref="Controls.Editor.NucleoOutlineIcon.Kind"/> of a header icon key (a placeholder when it is not a Nucleo key).</summary>
    public static string NucleoKindOf(string? key) => MacrosPanelView.NucleoKind(MacroPanelChoices.NucleoStem(key));

    /// <summary>Visible when the header icon is a Nucleo icon.</summary>
    public static Visibility NucleoVisibilityOf(string? key) => MacrosPanelView.NucleoVisibility(MacroPanelChoices.NucleoStem(key));

    private const double PickerTileSize = 28;
    private const double PickerIconSize = 16;
    private const double PickerSwatchSize = 22;

    // The Options tab opens the color and icon pickers in flyouts from two cards that show the current values. The pickers use the same tables
    // and tiles as the Macros panel (MacroPanelChoices, MacroIconTiles). The Automatic buttons sit on their own rows above the grids: they
    // show what the generators pick now, and they are checked while the macro uses that pick.
    private void FillPickers()
    {
        foreach (FrameworkElement tile in MacroIconTiles.ColorTiles(MacroPanelChoices.Swatches, PickerTileSize, PickerSwatchSize))
            ColorSwatches.Items.Add(tile);

        foreach (FrameworkElement tile in MacroIconTiles.IconTiles(MacroPanelChoices.Icons, PickerTileSize, PickerIconSize, MacroIconSet.Text, MacroIconSet.Fluent))
            IconChoices.Items.Add(tile);

        foreach (FrameworkElement tile in MacroIconTiles.IconTiles(MacroPanelChoices.Icons, PickerTileSize, PickerIconSize, MacroIconSet.Nucleo))
            NucleoChoices.Items.Add(tile);

        MacroIconTiles.ShowAutoColor(AutoColorButton, MacroPanelChoices.DefaultColor, PickerSwatchSize, isChecked: false);
        MacroIconTiles.ShowAutoIcon(AutoIconButton, MacroPanelChoices.DefaultIcon, PickerIconSize, isChecked: false);
    }

    private MacroEditorViewModel? _watchedEditor;

    private void Library_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MacroLibraryViewModel.Editor) or null)
            WatchEditor();
    }

    private void WatchEditor()
    {
        if (_watchedEditor is not null)
            _watchedEditor.PropertyChanged -= Editor_PropertyChanged;

        _watchedEditor = ViewModel;
        if (_watchedEditor is not null)
            _watchedEditor.PropertyChanged += Editor_PropertyChanged;

        RefreshPickers();
    }

    private void Editor_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MacroEditorViewModel.AutoIcon) or nameof(MacroEditorViewModel.AutoColor)
            or nameof(MacroEditorViewModel.Icon) or nameof(MacroEditorViewModel.Color) or null)
            RefreshPickers();
    }

    // The Automatic buttons show the generators' current picks; while one is checked, its grids select nothing, so one choice shows at a time.
    private void RefreshPickers()
    {
        if (ViewModel is not { } editor)
            return;

        bool autoColor = string.Equals(editor.Color, editor.AutoColor, StringComparison.OrdinalIgnoreCase);
        MacroIconTiles.ShowAutoColor(AutoColorButton, editor.AutoColor, PickerSwatchSize, autoColor);
        MacroIconTiles.ShowAutoIcon(AutoIconButton, editor.AutoIcon, PickerIconSize, editor.IsAutoIcon);
        ColorValueText.Text = ColorName(editor.Color, autoColor);
        IconValueText.Text = editor.IsAutoIcon ? Automatic : IconName(editor.HeaderIcon);
        Select(ColorSwatches, autoColor ? null : editor.Color);
        string? iconKey = editor.IsAutoIcon ? null : editor.Icon;
        Select(IconChoices, iconKey);
        Select(NucleoChoices, iconKey);
    }

    private const string Automatic = "Automatic";

    /// <summary>The Collections card description: a hint to make one when there are none, else what collections are for.</summary>
    public static string CollectionsText(bool none) =>
        none ? "No collections yet. Name one below to group macros." : "Groups that list this macro in the Macros panel.";

    // The Color and Icon cards are SettingsCards (a ButtonBase with no Flyout property), so each opens its attached flyout on click.
    private void ColorCard_Click(object sender, RoutedEventArgs e) => FlyoutBase.ShowAttachedFlyout(ColorCard);

    private void IconCard_Click(object sender, RoutedEventArgs e) => FlyoutBase.ShowAttachedFlyout(IconCard);

    /// <summary>The value of the Color row: Automatic, Default for no stored color (the tile shows the default color), else the hex text.</summary>
    private static string ColorName(string color, bool automatic) =>
        automatic ? Automatic : string.IsNullOrEmpty(color) ? "Default" : color.ToUpperInvariant();

    /// <summary>The name of an icon key for the Icon row: the picker name of an offered or retired key, else "Image" or "Custom".</summary>
    private static string IconName(string key)
    {
        MacroIconChoice? choice = MacroPanelChoices.Icons.Concat(MacroPanelChoices.RetiredIcons)
            .FirstOrDefault(icon => string.Equals(icon.Key, key, StringComparison.OrdinalIgnoreCase));
        if (choice is not null)
            return choice.Name;

        return key.StartsWith(MacroPanelChoices.ImageIconPrefix, StringComparison.Ordinal) ? "Image" : "Custom";
    }

    private static void Select(GridView grid, string? key) =>
        grid.SelectedItem = grid.Items.OfType<FrameworkElement>().FirstOrDefault(tile => string.Equals(tile.Tag as string, key, StringComparison.OrdinalIgnoreCase));

    private void ColorSwatch_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (ViewModel is { } editor && (e.ClickedItem as FrameworkElement)?.Tag is string key)
            editor.Color = key;

        ColorFlyout.Hide();
    }

    // A click on a checked toggle unchecks it; the refresh puts the check back when the value does not change.
    private void AutoColorButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { } editor)
            editor.Color = editor.AutoColor;

        RefreshPickers();
        ColorFlyout.Hide();
    }

    private void AutoIconButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { } editor)
            editor.Icon = MacroAutoStyle.AutoIconKey;

        RefreshPickers();
        IconFlyout.Hide();
    }

    private void IconChoice_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (ViewModel is { } editor && (e.ClickedItem as FrameworkElement)?.Tag is string key)
            editor.Icon = key;

        IconFlyout.Hide();
    }

    /// <summary>The swatch brush of a <c>#RRGGBB</c> color; transparent for empty or bad text.</summary>
    public static Brush Swatch(string? hex)
    {
        if (hex is not { Length: 7 } || hex[0] != '#' || !uint.TryParse(hex.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out uint rgb))
            return new SolidColorBrush(Colors.Transparent);

        return new SolidColorBrush(ColorHelper.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
    }

    // The empty action list's Add action button opens the same palette menu as the toolbar, placed under itself.
    private void EmptyAddAction_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement button)
            PaletteMenu.ShowAt(button);
    }

    private void PaletteMenu_Opening(object sender, object e)
    {
        if (sender is not MenuFlyout menu || ViewModel is not { } editor)
            return;

        menu.Items.Clear();
        foreach (MacroPaletteGroup group in editor.PaletteGroups)
        {
            var sub = new MenuFlyoutSubItem { Text = group.Category };
            foreach (MacroActionDescriptor descriptor in group.Items)
            {
                MenuFlyoutItem item = MenuItem(descriptor.DisplayName, editor.AddActionHereCommand, descriptor.Kind);
                item.Icon = new FontIcon { Glyph = MacroEditorRowText.Glyph(descriptor.Glyph) };
                sub.Items.Add(item);
            }

            menu.Items.Add(sub);
        }
    }

    private void TriggerMenu_Opening(object sender, object e)
    {
        if (sender is not MenuFlyout menu || ViewModel is not { } editor)
            return;

        menu.Items.Clear();
        foreach (MacroChoice kind in editor.TriggerKinds)
            menu.Items.Add(MenuItem(kind.Label, editor.AddTriggerCommand, kind.Key));
    }

    // A group row of a condition tree: the menu adds a leaf of the chosen kind to that group.
    private void ConditionRowMenu_Opening(object sender, object e)
    {
        if (sender is not MenuFlyout { Target.DataContext: MacroConditionRowViewModel row } menu)
            return;

        menu.Items.Clear();
        foreach (MacroChoice kind in row.KindChoices)
            menu.Items.Add(MenuItem(kind.Label, row.AddLeafCommand, kind.Key));
    }

    // The More menu of the selected action. Move to is the keyboard way to move an action between branches:
    // one item per place from MacroEditorLayout.MoveTargets, built each time the menu opens.
    private void ActionMenu_Opening(object sender, object e)
    {
        if (ViewModel is not { } editor)
            return;

        MenuFlyoutSubItem menu = MoveToMenu;
        menu.Items.Clear();
        foreach (MacroMoveTarget target in editor.MoveTargets())
        {
            var item = new MenuFlyoutItem { Text = target.Label, Command = editor.MoveSelectedToCommand, CommandParameter = target };
            AutomationProperties.SetAutomationId(item, MacroEditorRowText.AutomationId("MacroEditorMoveTo", target.Key));
            menu.Items.Add(item);
        }

        if (menu.Items.Count == 0)
            menu.Items.Add(new MenuFlyoutItem { Text = "Select an action first", IsEnabled = false });
    }

    private async void ExportOpen_Click(object sender, RoutedEventArgs e) => await ExportAsync(MacroExportScope.OpenMacro);

    private async void ExportListed_Click(object sender, RoutedEventArgs e) => await ExportAsync(MacroExportScope.ListedMacros);

    // Export writes only to the file the operator picks; the library writes the stored macros into it (I172).
    private async Task ExportAsync(MacroExportScope scope)
    {
        if (Library is not { } library)
            return;

        if (!library.CanExport(scope))
            return;

        try
        {
            var picker = new FileSavePicker(App.MainWindow.AppWindow.Id) { SuggestedFileName = library.SuggestedExportName(scope) };
            picker.FileTypeChoices.Add(MacroEditorTransfer.FileTypeLabel, new List<string> { MacroEditorTransfer.Extension });
            if (await picker.PickSaveFileAsync() is not { Path: { Length: > 0 } path })
                return;

            await WriteExportAsync(library, scope, path);
        }
        catch (Exception ex)
        {
            library.ReportFailure("export the macros", ex);
        }
    }

    // The file is written only after the library export succeeds, and the notice shows only after the file is written. A failed export or
    // write removes the empty file the picker may have created; an existing file with content is never removed.
    private static async Task WriteExportAsync(MacroLibraryViewModel library, MacroExportScope scope, string path)
    {
        try
        {
            using var buffer = new MemoryStream();
            if (await library.ExportToAsync(scope, buffer))
            {
                await File.WriteAllBytesAsync(path, buffer.ToArray());
                library.ReportExported(scope);
                return;
            }
        }
        catch (Exception ex)
        {
            library.ReportFailure("export the macros", ex);
        }

        DeleteIfEmpty(path);
    }

    private static void DeleteIfEmpty(string path)
    {
        try
        {
            if (new FileInfo(path) is { Exists: true, Length: 0 })
                File.Delete(path);
        }
        catch (IOException)
        {
            // The empty file stays; the status already says the export failed.
        }
        catch (UnauthorizedAccessException)
        {
            // As above.
        }
    }

    // Import reads the picked file; the library checks it and saves it in one write, or saves nothing (I172).
    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        if (Library is not { } library)
            return;

        try
        {
            var picker = new FileOpenPicker(App.MainWindow.AppWindow.Id) { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
            picker.FileTypeFilter.Add(MacroEditorTransfer.Extension);
            if (await picker.PickSingleFileAsync() is not { Path: { Length: > 0 } path })
                return;

            await using FileStream stream = File.OpenRead(path);
            await library.ImportFromAsync(stream);
        }
        catch (Exception ex)
        {
            library.ReportFailure("import the macros", ex);
        }
    }

    private static MenuFlyoutItem MenuItem(string text, System.Windows.Input.ICommand command, string parameter)
    {
        var item = new MenuFlyoutItem { Text = text, Command = command, CommandParameter = parameter };
        AutomationProperties.SetAutomationId(item, MacroEditorRowText.AutomationId("MacroEditorMenu", parameter));
        return item;
    }

    private void PanelSelector_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        string tag = sender.SelectedItem?.Tag as string ?? "action";
        ActionPanel.Visibility = Visible(tag == "action");
        MacroPanel.Visibility = Visible(tag == "macro");
        TriggerPanel.Visibility = Visible(tag == "triggers");
    }

    // An async void handler must never throw into the dispatcher: a failure shows in the library status.
    private async void AddCollection_Click(object sender, RoutedEventArgs e)
    {
        if (Library is not { } library || string.IsNullOrWhiteSpace(NewCollectionBox.Text))
            return;

        try
        {
            string name = NewCollectionBox.Text;
            NewCollectionBox.Text = string.Empty;
            await library.CreateCollectionAsync(name);
        }
        catch (Exception ex)
        {
            library.ReportFailure("add the collection", ex);
        }
    }

    // List rows name themselves for UI Automation: the container gets the row id and the spoken name (title, summary, state, issue).
    // A macro row gets only its id: its name is bound OneWay in the item template, so a rename updates it (a container name set here would go stale).
    private void List_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        (string? id, string? name) = args.Item switch
        {
            MacroActionRowViewModel row => (row.AutomationId, row.AutomationName),
            MacroTriggerRowViewModel trigger => (trigger.AutomationId, trigger.AutomationName),
            MacroListItemViewModel macro => (macro.AutomationId, null),
            _ => (null, null),
        };
        if (id is null)
            return;

        AutomationProperties.SetAutomationId(args.ItemContainer, id);
        if (name is null)
            args.ItemContainer.ClearValue(AutomationProperties.NameProperty);
        else
            AutomationProperties.SetName(args.ItemContainer, name);
    }

    // Drag reorder: the dragged action id travels in the package; the drop index comes from the row under the pointer.
    private void ActionList_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        if (e.Items.FirstOrDefault() is not MacroActionRowViewModel { IsHeader: false } row)
        {
            e.Cancel = true;
            return;
        }

        e.Data.SetData(DragFormat, row.Action.Id);
        e.Data.RequestedOperation = DataPackageOperation.Move;
    }

    private void ActionList_DragOver(object sender, DragEventArgs e) =>
        e.AcceptedOperation = e.DataView.Contains(DragFormat) ? DataPackageOperation.Move : DataPackageOperation.None;

    // A drop lands in the gap under the pointer; the pointer X picks the depth, so a drop can reach a branch end or the place after an If.
    private async void ActionList_Drop(object sender, DragEventArgs e)
    {
        if (ViewModel is not { } editor)
            return;

        try
        {
            // The gap is read before any await: after it the containers can be recycled.
            Windows.Foundation.Point point = e.GetPosition(ActionList);
            int gap = DropIndex(point.Y);
            int depth = Math.Max(0, (int)Math.Floor((point.X - RowInset) / IndentStep));
            if (e.DataView.Contains(DragFormat) && await e.DataView.GetDataAsync(DragFormat) is string actionId)
                editor.DropAction(actionId, gap, depth);
        }
        catch (Exception ex)
        {
            Library?.ReportFailure("drop the action", ex);
        }
    }

    private int DropIndex(double y)
    {
        int count = ActionList.Items.Count;
        for (int index = 0; index < count; index++)
        {
            // A virtualized row has no container; a recycled or unloaded one has no place in the list.
            if (ActionList.ContainerFromIndex(index) is not ListViewItem { IsLoaded: true, ActualHeight: > 0 } item)
                continue;

            double top = item.TransformToVisual(ActionList).TransformPoint(default).Y;
            if (y < top + (item.ActualHeight / 2))
                return index;
        }

        return count;
    }
}
