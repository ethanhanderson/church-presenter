using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace ChurchPresenter.Pages;

/// <summary>The service item menu. The outline's right-click and the "More options" button over an item's slides share it.</summary>
public sealed partial class ShowPage
{
    /// <summary>
    /// Right-click or the menu key on a row of the outline. The row that was clicked is the target; the selection stays,
    /// because a new selection scrolls the run list.
    /// </summary>
    void OnServiceContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        var d = e.OriginalSource as DependencyObject;
        while (d is not null and not ListViewItem and not ListViewHeaderItem) d = VisualTreeHelper.GetParent(d);
        if (d is ListViewHeaderItem { Content: { } group } header && (group as Microsoft.UI.Xaml.Data.ICollectionViewGroup)?.Group is var held && (held ?? group) is ServiceSection opened)
        {
            e.Handled = true;
            var commands = new MenuFlyout();
            FillHeaderMenu(commands.Items, opened);
            if (e.TryGetPosition(header, out var point)) commands.ShowAt(header, new FlyoutShowOptions { Position = point });
            else commands.ShowAt(header);
            return;
        }
        if (d is not ListViewItem row || ServiceList.ItemFromContainer(row) is not ServiceItem item) return;
        e.Handled = true;
        var menu = new MenuFlyout();
        if (Chosen(item) is { Count: > 1 } items) FillItemsMenu(menu.Items, items);
        else FillItemMenu(menu, item, row);
        if (e.TryGetPosition(row, out var at)) menu.ShowAt(row, new FlyoutShowOptions { Position = at });
        else menu.ShowAt(row);
    }

    /// <summary>The commands for several selected items.</summary>
    void FillItemsMenu(IList<MenuFlyoutItemBase> menu, List<ServiceItem> items)
    {
        var sections = AddSub(menu, $"Move {items.Count} items to", "\uE8DE");
        foreach (var section in _live.Service)
            sections.Add(MenuCommand(section.Name, null, !items.All(section.Contains), () => _live.MoveItems(items, section, section.Count(i => !items.Contains(i)))));
        menu.Add(MenuCommand("Export…", "\uEDE1", true, () => ExportDialog.ShowAsync(XamlRoot, items.Select(i => i.Id).Distinct().Select(id => ((Commands.Kind)Commands.Kinds.Presentation, id.ToString())).ToArray()).Watch()));
        menu.Add(new MenuFlyoutSeparator());
        int go = _live.Removable(items).Count;
        // The text gives the reason, because a disabled menu item shows no tooltip.
        var remove = MenuCommand(go == items.Count ? $"Remove {go} items from service" : $"Remove {go} of {items.Count} items (the rest must stay now)", "\uE74D", go > 0, () => RemoveRows(items));
        remove.KeyboardAcceleratorTextOverride = "Delete";
        menu.Add(remove);
    }

    void OnHeaderMenu(SectionHeader header, FrameworkElement at)
    {
        if (header.Tag is not ServiceSection section) return;
        var menu = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight };
        FillHeaderMenu(menu.Items, section);
        menu.ShowAt(at);
    }

    /// <summary>The commands of a header. A header is no tab stop, so the menu of each item under it has them too.</summary>
    void FillHeaderMenu(IList<MenuFlyoutItemBase> items, ServiceSection section)
    {
        int at = _live.Service.IndexOf(section);
        items.Add(MenuCommand("Add here…", "\uE710", true, () => { _addUnder = section; AddFlyout.ShowAt(AddButton); }));
        items.Add(MenuCommand("Name and color…", "\uE790", true, () => HeaderDialog.EditAsync(XamlRoot, section).Watch()));
        items.Add(new MenuFlyoutSeparator());
        items.Add(MenuCommand("Move up", "\uE74A", at > 0, () => _live.MoveSection(section, -1)));
        items.Add(MenuCommand("Move down", "\uE74B", at < _live.Service.Count - 1, () => _live.MoveSection(section, 1)));
        items.Add(new MenuFlyoutSeparator());
        // The items stay in the service, and the text says so before the click.
        items.Add(MenuCommand(section.Count > 0 ? "Remove header (keep its items)" : "Remove header", "\uE74D", _live.Service.Count > 1, () => _live.RemoveSection(section)));
    }

    /// <summary>The buttons of the header have the same commands as the parts of the item menu.</summary>
    void OnItemHeaderMenu(ItemHeader header, HeaderMenu kind, MenuFlyout menu, FrameworkElement at)
    {
        if (header.Item is not { } item) return;
        switch (kind)
        {
            case HeaderMenu.Layer: AddPlaces(menu.Items, item, at); break;
            case HeaderMenu.TextSize: AddTextSizes(menu.Items, item); break;
            case HeaderMenu.Version: AddVersions(menu.Items, item); break;
            case HeaderMenu.Arrangement: AddArrangements(menu.Items, item); break;
            default: FillItemMenu(menu, item, at); break;
        }
    }

    /// <param name="at">The row or button that the theme and transition pickers open beside.</param>
    void FillItemMenu(MenuFlyout menu, ServiceItem item, FrameworkElement at)
    {
        var items = menu.Items;
        items.Clear();
        bool words = item.HasWords, cue = item.Kind == ItemKind.Cue;
        void Replace() { (_addAfter, _replaces) = (item, true); AddFlyout.ShowAt(AddButton); }
        if (item.IsToDo) items.Add(MenuCommand("Replace with…", "\uE8AB", true, Replace));
        else items.Add(MenuCommand("Show", "\uE768", !item.IsMissing && item.Slides.Count > 0, () => _live.TakeItem(item)));
        if (cue && !item.IsToDo) items.Add(MenuCommand("Edit cue…", "\uE70F", true, () => CueDialog.EditAsync(XamlRoot, item).Watch()));
        if (words)
        {
            items.Add(MenuCommand("Edit", "\uE70F", true, () => EditPage.Open(item, Edit.PresentationView.Slides)));
            items.Add(MenuCommand("Edit in Reflow", "\uE8D2", true, () => EditPage.Open(item, Edit.PresentationView.Reflow)));
            items.Add(new MenuFlyoutSeparator());
            if (SongVersions.LabelOf(item).Length > 0) AddVersions(AddSub(items, "Version", "\uE902"), item);
            if (item.IsSong) AddArrangements(AddSub(items, "Arrangement", "\uE8FD"), item);
            items.Add(MenuCommand(item.Theme.Length > 0 ? $"Theme: {ThemeCatalog.TextOf(item.Theme)}…" : "Theme…", "\uE790", true, () => ThemePicker.Open(at, item)));
            AddTextSizes(AddSub(items, "Text size", "\uE8E9"), item);
            var sizes = AddSub(items, "Slide size", "\uE799");
            if (Array.TrueForAll(SlideSize.Known, k => k.Size != item.Size)) AddChoice(sizes, item.Size.Name, "slidesize", true, () => { });
            foreach (var (name, size) in SlideSize.Known) AddChoice(sizes, name, "slidesize", item.Size == size, () => { SlideSize.Change(item, size); _live.Announce($"{item.Title}: {name}"); });
            AddPlaces(AddSub(items, "Layer", "\uE81E"), item, at);
            AddShaders(AddSub(items, "Background shader", "\uE706"), item);
        }
        if (!cue) items.Add(MenuCommand(item.Transition is { } own ? $"Transition: {own.Text}…" : "Transition…", Edit.Glyphs.Transition, true, () => TransitionPicker.Open(at, TransitionPlace.Of(item))));
        if (words) items.Add(MenuCommand(item.Seconds > 0 ? $"Timing: {item.Seconds} s{(item.Loops ? ", again and again" : "")}…" : "Timing…", "\uE916", true, () => TimingPicker.Open(at, item)));
        items.Add(new MenuFlyoutSeparator());
        items.Add(MenuCommand("Add after this…", "\uE710", true, () => { _addAfter = item; AddFlyout.ShowAt(AddButton); }));
        if (!item.IsToDo) items.Add(MenuCommand("Replace with…", "\uE8AB", true, Replace));
        items.Add(MoveCommand("Move up", "\uE74A", item, -1));
        items.Add(MoveCommand("Move down", "\uE74B", item, 1));
        var sections = AddSub(items, "Move to", "\uE8DE");
        foreach (var section in _live.Service)
            sections.Add(MenuCommand(section.Name, null, !section.Contains(item), () => _live.MoveItem(item, section, section.Count)));
        if (_live.SectionOf(item) is { } its) FillHeaderMenu(AddSub(items, $"Header: {its.Name}", "\uE8FD"), its);
        items.Add(MenuCommand("Duplicate", "\uE8C8", true, () => _live.DuplicateItem(item)));
        items.Add(MenuCommand("Rename…", "\uE8AC", true, () => RenameItem(item)));
        items.Add(MenuCommand("Export…", "\uEDE1", true, () => ExportDialog.ShowAsync(XamlRoot, (Commands.Kinds.Presentation, item.Id.ToString())).Watch()));
        items.Add(new MenuFlyoutSeparator());
        // The text gives the reason, because a disabled menu item shows no tooltip.
        var why = _live.IsOnAir(item) ? " (on screen now)" : _live.CanRemoveItem(item) ? "" : " (the only item with words)";
        var remove = MenuCommand($"Remove from service{why}", "\uE74D", _live.CanRemoveItem(item), () => RemoveRows([item]));
        remove.KeyboardAcceleratorTextOverride = "Delete";
        items.Add(remove);
    }

    static IList<MenuFlyoutItemBase> AddSub(IList<MenuFlyoutItemBase> items, string text, string glyph)
    {
        var sub = new MenuFlyoutSubItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
        items.Add(sub);
        return sub.Items;
    }

    static void AddChoice(IList<MenuFlyoutItemBase> items, string text, string group, bool on, Action pick)
    {
        var choice = new RadioMenuFlyoutItem { Text = text, GroupName = group, IsChecked = on };
        choice.Click += (_, _) => pick();
        items.Add(choice);
    }

    MenuFlyoutItem MoveCommand(string text, string glyph, ServiceItem item, int by)
    {
        var place = _live.PlaceBeside(item, by);
        return MenuCommand(text, glyph, place is not null, () => { if (place is { } p) _live.MoveItem(item, p.Section, p.Index); });
    }

    /// <summary>The versions of the song. Another one takes the place of this item in the service; the library does not change.</summary>
    void AddVersions(IList<MenuFlyoutItemBase> items, ServiceItem item)
    {
        foreach (var version in SongVersions.Of(item))
            AddChoice(items, SongVersions.Label(version), "version", version.Id == item.Id, () =>
            {
                if (_live.ChangeVersion(item, version) is not { } now) return;
                _live.Announce($"{SongVersions.NameOf(version)} is in the service now");
                DispatcherQueue.Post(() => ServiceList.SelectedItem = now); // This scrolls to it too.
            });
    }

    void AddArrangements(IList<MenuFlyoutItemBase> items, ServiceItem item)
    {
        SongEdit.EnsureArrangements(item);
        foreach (var name in item.Arrangements.Select(a => a.Name))
            AddChoice(items, name, "arrangement", name == item.Arrangement, () =>
            {
                string before = item.Arrangement;
                if (before == name) return;
                void Use(string arrangement) { item.Arrangement = arrangement; Edit.EditSession.SlidesEdited(item); }
                UndoStack.Edit.Do("Use arrangement", () => Use(name), () => Use(before));
            });
        items.Add(new MenuFlyoutSeparator());
        items.Add(MenuCommand("Edit arrangements…", "\uE70F", true, () => EditPage.Open(item, Edit.PresentationView.Reflow)));
    }

    void AddPlaces(IList<MenuFlyoutItemBase> items, ServiceItem item, FrameworkElement at) =>
        PlaceMenu.Fill(items, item, at, layer => _live.Announce($"{item.Title}: {(layer.Kind == LayerKind.Stage ? "stage screens only" : $"layer {layer.Name}")}"));

    static readonly (string Name, double Scale)[] TextSizes = [("Smaller", 0.8), ("Default", 1), ("Larger", 1.25)];

    void AddTextSizes(IList<MenuFlyoutItemBase> items, ServiceItem item)
    {
        foreach (var (name, scale) in TextSizes)
            AddChoice(items, name, "textsize", Math.Abs(item.TextScale - scale) < 0.01, () =>
            {
                double before = item.TextScale;
                void Set(double to) { item.TextScale = to; _live.NotifyOutput(); }
                UndoStack.Edit.Do("Text size", () => Set(scale), () => Set(before));
                _live.Announce($"{item.Title}: {name.ToLowerInvariant()} text");
            });
    }

    /// <summary>
    /// ProPresenter needs a video file for every moving background; here an item can use a GPU shader, drawn live at the
    /// screen's own resolution.
    /// </summary>
    void AddShaders(IList<MenuFlyoutItemBase> items, ServiceItem item)
    {
        var current = item.Slides.FirstOrDefault()?.Shader ?? "";
        foreach (var name in new[] { "" }.Concat(ShaderCatalog.Backgrounds.Select(x => x.Name)))
            AddChoice(items, name.Length == 0 ? "None" : name, "shader", name == current, () => SetItemShader(item, name));
    }

    void SetItemShader(ServiceItem item, string shader)
    {
        var before = item.Slides.Select(s => (Slide: s, s.Shader)).ToList();
        UndoStack.Edit.Do("Background shader", () => { foreach (var (slide, _) in before) slide.Shader = shader; _live.NotifyOutput(); },
            () => { foreach (var (slide, old) in before) slide.Shader = old; _live.NotifyOutput(); });
        _live.Announce(shader.Length == 0 ? $"{item.Title}: no shader" : $"{item.Title}: {shader} shader");
    }

    async void RenameItem(ServiceItem item)
    {
        var name = new TextBox { Header = "Name", Text = item.Title };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(name, "ItemName");
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Rename item",
            Content = name,
            PrimaryButtonText = "Rename",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            // A dialog sits in the popup layer, so it does not inherit the theme that Settings puts on the window content.
            RequestedTheme = ActualTheme,
        };
        name.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = name.Text.Trim().Length > 0;
        name.Loaded += (_, _) => name.SelectAll();
        if (await dialog.AskAsync() == ContentDialogResult.Primary) _live.RenameItem(item, name.Text.Trim());
    }
}
