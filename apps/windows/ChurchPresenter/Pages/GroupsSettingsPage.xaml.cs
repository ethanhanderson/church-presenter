using System.Collections.ObjectModel;
using ChurchPresenter.Controls;
using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using Windows.UI;

namespace ChurchPresenter.Pages;

/// <summary>Settings › Groups and labels. Each change is one step that Ctrl+Z takes back.</summary>
public sealed partial class GroupsSettingsPage : Page
{
    // The list shows a copy, so a drag reorders the copy and the library's own order changes only through a step.
    readonly ObservableCollection<SlideMark> _rows = [];
    bool ShowsLabels => ReferenceEquals(Kinds.SelectedItem, LabelsTab);

    public static IReadOnlyList<ColorChoice> Palette { get; } = GroupPalette.All.Select(p => new ColorChoice(p.Name, p.Color)).ToList();
    public static string ColorName(string name) => $"Color of {name}";
    public static string NameName(string name) => $"Name of {name}";
    public static string KeyName(string name) => $"Key of {name}";
    public static string MoreName(string name) => $"More options for {name}";

    public GroupsSettingsPage()
    {
        InitializeComponent();
        MarkList.ItemsSource = _rows;
        Loaded += (_, _) => { Library.Changed += Fill; Fill(); };
        Unloaded += (_, _) => Library.Changed -= Fill;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e) => SettingsNav.Show(Crumbs, Frame, SettingsNav.Root, SettingsNav.Groups);

    void OnKind(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) => Fill();

    void Fill()
    {
        if (AddText is null) return; // The bar picks its first item while the page is being made.
        Hint.Text = ShowsLabels ? "A label is a short note to the operator on one slide. The audience does not see it." : "A new name or color reaches every slide of the group, in the whole library.";
        AddText.Text = ShowsLabels ? "Add label" : "Add group";
        AutomationProperties.SetName(MarkList, ShowsLabels ? "Labels" : "Groups");
        var all = ShowsLabels ? LabelCatalog.All.ToList<SlideMark>() : GroupCatalog.All.ToList<SlideMark>();
        // A row shows its own item's changes, so the list is made again only when its items or their order changed.
        if (_rows.SequenceEqual(all)) return;
        _rows.Clear();
        foreach (var m in all) _rows.Add(m);
    }

    // ---- Changes ----

    void OnColor(object? sender, Color was)
    {
        if (sender is not ColorWell { Tag: SlideMark m } well || well.Color == m.Color) return;
        var now = well.Color;
        ContentLists.Edit($"Change color of {m.Name}", m, () => m.Color = now, () => m.Color = was);
    }

    void OnNameLostFocus(object sender, RoutedEventArgs e) => Rename((TextBox)sender);

    void OnNameKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (sender is not TextBox { Tag: SlideMark m } box || e.Key is not (VirtualKey.Enter or VirtualKey.Escape)) return;
        e.Handled = true;
        if (e.Key == VirtualKey.Escape) box.Text = m.Name; else Rename(box);
        box.SelectAll();
    }

    static void Rename(TextBox box)
    {
        if (box.Tag is not SlideMark m) return;
        var (was, now) = (m.Name, box.Text.Trim());
        if (now.Length > 0 && now != was) ContentLists.Edit($"Rename {was}", m, () => ContentLists.Rename(m, now), () => ContentLists.Rename(m, was));
        box.Text = m.Name; // A name in use got a number, and an empty one is no name.
    }

    /// <summary>Adds an item and puts the caret in its name.</summary>
    void OnAdd(object sender, RoutedEventArgs e)
    {
        string kind = ShowsLabels ? "label" : "group", name = Library.FreeName($"New {kind}", _rows.Select(r => r.Name));
        var color = GroupPalette.Next(_rows.Select(r => r.Color));
        SlideMark m = ShowsLabels ? new SlideTag { Name = name, Color = color } : new SlideGroup { Name = name, Color = color };
        ContentLists.Add($"Add {kind}", m);
        MarkList.UpdateLayout();
        if (MarkList.ContainerFromItem(m) is not { } row || NameBox(row) is not { } box) return;
        box.StartBringIntoView();
        box.Focus(FocusState.Programmatic);
        box.SelectAll();
    }

    static TextBox? NameBox(DependencyObject at)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
        {
            var child = VisualTreeHelper.GetChild(at, i);
            if (child as TextBox is { } box || (box = NameBox(child)!) is not null) return box;
        }
        return null;
    }

    void OnReordered(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        var moved = args.DropResult == DataPackageOperation.Move ? args.Items.FirstOrDefault() as SlideMark : null;
        if (moved is not null) ContentLists.Move($"Move {moved.Name}", moved, _rows.IndexOf(moved));
        Fill();
        // A drag leaves the focus where it was. In a text box, Ctrl+Z would then not take the move back.
        if (moved is not null && MarkList.ContainerFromItem(moved) is ListViewItem row) row.Focus(FocusState.Programmatic);
    }

    void OnMore(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: SlideMark m } b) return;
        int at = _rows.IndexOf(m);
        var menu = new MenuFlyout();
        menu.Items.Add(BinMenu.Command("Move up", "\uE74A", at > 0, () => ContentLists.Move($"Move {m.Name}", m, at - 1)));
        menu.Items.Add(BinMenu.Command("Move down", "\uE74B", at < _rows.Count - 1, () => ContentLists.Move($"Move {m.Name}", m, at + 1)));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(BinMenu.Command("Delete", "\uE74D", true, () => Ask.Delete(b, m, () => ContentLists.Delete(m))));
        UndoMenu.Fill(menu, "library");
        menu.ShowAt(b);
    }

    async void OnKey(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: SlideGroup g } b) return;
        await KeyDialog.ShowAsync(XamlRoot, g);
        b.Focus(FocusState.Programmatic);
    }

    // ---- Undo ----

    /// <summary>Takes back the newest step of this page. Anything newer that Ctrl+Z covers everywhere, such as a delete, goes first.</summary>
    void OnUndoKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        var steps = UndoStack.Edit;
        if (InTextBox || steps.UndoAbout is not SlideMark || LiveState.Current.UndoTime > steps.UndoTime) return;
        args.Handled = true;
        var name = steps.UndoName;
        steps.Undo();
        LiveState.Current.Announce($"Undid: {name}");
    }

    void OnRedoKey(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        var steps = UndoStack.Edit;
        if (InTextBox || steps.RedoAbout is not SlideMark) return;
        args.Handled = true;
        var name = steps.RedoName;
        steps.Redo();
        LiveState.Current.Announce($"Did again: {name}");
    }

    bool InTextBox => FocusManager.GetFocusedElement(XamlRoot) is TextBox;
}
