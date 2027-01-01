using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

namespace ChurchPresenter.Pages;

/// <summary>The commands of the media pane that change the library: import, folders and the item menu.</summary>
public sealed partial class ShowPage
{
    // ---- Import ----

    async void OnImport(object sender, RoutedEventArgs e)
    {
        // The pane opens under the pointer, with this button where the Media button was. The second click of a double click is not for it.
        if (Environment.TickCount64 - _paneOpened < 500) return;
        try { await Import(await Ask.MediaFilesAsync(this, many: true, (BinFolders.SelectedItem as BinFolder)?.IsAudio is true ? true : null)); }
        catch (Exception x) when (AppLibrary.IsDiskError(x)) { _live.Announce($"Import did not work: {x.Message}"); }
    }

    /// <summary>Imports into the open folder; a file of the other kind goes to the other bin, in no folder. Then it shows the first new item.</summary>
    async Task Import(IReadOnlyList<string> files, BinFolder? into = null)
    {
        // A package is not a file for the bins. It has a page that shows what is in it first.
        if (files.FirstOrDefault(f => Path.GetExtension(f).Equals(Commands.Package.Extension, StringComparison.OrdinalIgnoreCase)) is { } package) { MainWindow.Current?.OpenSettings(typeof(ImportPage), package); return; }
        if (files.Any(PowerPointFile.IsOne))
        {
            foreach (var slides in files.Where(PowerPointFile.IsOne)) if (await Edit.NewFromPowerPoint.ShowAsync(XamlRoot, slides) is { } item) ShowAdded(item, null);
            files = files.Where(f => !PowerPointFile.IsOne(f)).ToList();
        }
        if (files.Where(ProPresenterFile.IsOne).ToList() is { Count: > 0 } songs)
        {
            await Edit.NewFromProPresenter.ShowAsync(XamlRoot, songs);
            files = files.Where(f => !ProPresenterFile.IsOne(f)).ToList();
        }
        if (files.Count == 0) return;
        into ??= BinFolders.SelectedItem as BinFolder;
        var folder = into?.Folder;
        var added = await MediaImport.RunAsync(files, folder?.Kind == FolderKind.Media ? folder.Id : null, folder?.Kind == FolderKind.Audio ? folder.Id : null);
        if (added.Count == 0) return;
        // The stills of the new files are not there yet, so only a file with no size and no length counts.
        int bad = added.Count(i => i.IsUnreadable);
        _live.Announce((added.Count == 1 ? $"Imported {added[0].Name}" : $"Imported {added.Count} files") + (bad == 0 ? "" : bad == added.Count ? ", but Windows cannot read what is in it" : $", but Windows cannot read {bad} of them"));
        if (BinFolders.SelectedItem is BinFolder open && !added.Any(open.Holds))
            BinFolders.SelectedItem = _mediaFolders.Concat(_audioFolders).FirstOrDefault(f => f.Folder is not null == added[0].FolderId is not null && f.Holds(added[0]));
    }

    void ShowImport()
    {
        bool on = MediaImport.IsRunning;
        var failed = MediaImport.Failed;
        ImportButton.IsEnabled = MediaBin.CanChange && !on;
        ImportBar.IsOpen = on || failed.Count > 0;
        ImportBar.IsClosable = !on;
        ImportBar.Severity = on ? InfoBarSeverity.Informational : InfoBarSeverity.Warning;
        ImportBar.Title = MediaImport.IsCancelling ? "Stopping the import" : on ? "Importing" : failed.Count == 1 ? "1 file was not imported" : $"{failed.Count} files were not imported";
        ImportText.Text = on ? MediaImport.Count == 0 ? "Looking for files" : $"{MediaImport.Number} of {MediaImport.Count} · {MediaImport.File}" : string.Join("\n", failed.Take(6)) + (failed.Count > 6 ? $"\nand {failed.Count - 6} more" : "");
        ImportProgress.Visibility = ImportCancel.Visibility = Ui.Vis(on);
        ImportProgress.IsIndeterminate = MediaImport.Count == 0;
        ImportProgress.Value = MediaImport.Progress;
        ImportCancel.IsEnabled = !MediaImport.IsCancelling;
    }

    void OnImportCancel(object sender, RoutedEventArgs e) => MediaImport.Cancel();
    void OnImportBarClosed(InfoBar sender, object e) => MediaImport.Dismiss();

    /// <summary>The folder row under the pointer, or null.</summary>
    BinFolder? FolderAt(object source)
    {
        var d = source as DependencyObject;
        while (d is not null and not ListViewItem) d = VisualTreeHelper.GetParent(d);
        return d is ListViewItem row ? BinFolders.ItemFromContainer(row) as BinFolder : null;
    }

    /// <summary>The folder under the pointer of a drag. A drag event names the drop area as its source, not the row.</summary>
    BinFolder? FolderUnder(DragEventArgs e) =>
        VisualTreeHelper.FindElementsInHostCoordinates(e.GetPosition(null), BinFolders).OfType<ListViewItem>().Select(BinFolders.ItemFromContainer).OfType<BinFolder>().FirstOrDefault();

    void OnMediaDragOver(object sender, DragEventArgs e)
    {
        if (_binDrag.Count > 0) { OverFolder(e); return; }
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        bool ok = MediaBin.CanChange && !MediaImport.IsRunning;
        e.AcceptedOperation = ok ? DataPackageOperation.Copy : DataPackageOperation.None;
        e.Handled = true;
        var f = FolderUnder(e) ?? BinFolders.SelectedItem as BinFolder;
        var name = f?.Folder?.Name ?? (f?.IsAudio == true ? "Audio" : "Media");
        DropHintText.Text = $"Import into {name}";
        DropHint.Visibility = Ui.Vis(ok);
        if (ok) e.DragUIOverride.Caption = $"Import into {name}";
    }

    /// <summary>The bin items that the pointer drags now: the one under it, or the selection that it is part of.</summary>
    IReadOnlyList<BinItem> _binDrag = [];

    void OnBinDragStarting(UIElement sender, DragStartingEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: BinItem item } || !MediaBin.CanChange) { e.Cancel = true; return; }
        _binDrag = item.IsSelected ? MediaBin.Items.Where(i => i.IsSelected && i.IsAudio == item.IsAudio).ToList() : [item];
        e.AllowedOperations = DataPackageOperation.Move;
        // The system starts no drag without data. Another app that takes the drop gets the names.
        e.Data.SetText(string.Join("\r\n", _binDrag.Select(i => i.Name)));
    }

    void OnBinDragDone(UIElement sender, DropCompletedEventArgs e) => _binDrag = [];

    /// <summary>True for a folder of the same bin that not all dragged items are in. The bin itself takes items out of their folder.</summary>
    bool CanDropOn(BinFolder? row, out Guid? folder)
    {
        var to = folder = row?.Folder?.Id;
        return row is not null && row.IsAudio == _binDrag[0].IsAudio && _binDrag.Any(i => i.FolderId != to);
    }

    void OverFolder(DragEventArgs e)
    {
        e.Handled = true;
        var row = FolderUnder(e);
        bool ok = CanDropOn(row, out _);
        e.AcceptedOperation = ok ? DataPackageOperation.Move : DataPackageOperation.None;
        if (ok) e.DragUIOverride.Caption = row!.Folder is { } f ? $"Move to {f.Name}" : "Take out of the folder";
    }

    void OnMediaDragLeave(object sender, DragEventArgs e) => DropHint.Visibility = Visibility.Collapsed;

    async void OnMediaDrop(object sender, DragEventArgs e)
    {
        DropHint.Visibility = Visibility.Collapsed;
        if (_binDrag is { Count: > 0 } items)
        {
            e.Handled = true;
            if (CanDropOn(FolderUnder(e), out var to)) Ask.Try("Move", () => MediaBin.Move(items, to));
            return;
        }
        if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
        e.Handled = true;
        var into = FolderUnder(e);
        var wait = e.GetDeferral();
        try
        {
            List<string> paths;
            try { paths = [.. (await e.DataView.GetStorageItemsAsync()).Select(i => i.Path).Where(p => p.Length > 0)]; }
            finally { wait.Complete(); }
            await Import(paths, into);
        }
        catch (Exception x) when (AppLibrary.IsDiskError(x)) { _live.Announce($"Import did not work: {x.Message}"); }
    }

    // ---- Folders ----

    void OnNewBinFolder(object sender, RoutedEventArgs e) => NewBinFolder((FrameworkElement)sender, (BinFolders.SelectedItem as BinFolder)?.IsAudio == true);

    void NewBinFolder(FrameworkElement at, bool audio) =>
        Ask.Name(at, audio ? "New audio folder" : "New media folder", "", "Create", name => Ask.Try("New folder", () =>
        {
            var made = Library.AddFolder(audio ? FolderKind.Audio : FolderKind.Media, name);
            BinFolders.SelectedItem = (audio ? _audioFolders : _mediaFolders).FirstOrDefault(f => f.Folder?.Id == made.Id);
        }));

    void OnBinFolderMenu(UIElement sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        var f = FolderAt(e.OriginalSource);
        var row = f is null ? null : (FrameworkElement?)BinFolders.ContainerFromItem(f);
        var at = row ?? BinFolders;
        bool audio = (f ?? BinFolders.SelectedItem as BinFolder)?.IsAudio == true;
        var menu = new MenuFlyout();
        menu.Items.Add(MenuCommand("New folder…", "\uE8F4", MediaBin.CanChange, () => NewBinFolder(at, audio)));
        if (f?.Folder is { } folder)
        {
            menu.Items.Add(MenuCommand("Rename…", "\uE8AC", MediaBin.CanChange, () => Ask.Name(at, "Name", folder.Name, "Rename", name => Ask.Try("Rename", () => Library.RenameFolder(folder, name)))));
            menu.Items.Add(MenuCommand("Delete folder", "\uE74D", MediaBin.CanChange, () => DeleteBinFolder(folder)));
        }
        UndoMenu.Fill(menu, "folders");
        if (e.TryGetPosition(at, out var p)) menu.ShowAt(at, new FlyoutShowOptions { Position = p });
        else menu.ShowAt(at);
    }

    static void DeleteBinFolder(StoredFolder folder) => Ask.Try("Delete folder", () => Library.DeleteFolder(folder));

    void OnBinFolderKey(object sender, KeyRoutedEventArgs e)
    {
        if (!MediaBin.CanChange || BinFolders.SelectedItem is not BinFolder { Folder: { } folder } f) return;
        if (e.Key == Windows.System.VirtualKey.Delete) { DeleteBinFolder(folder); e.Handled = true; }
        else if (e.Key == Windows.System.VirtualKey.F2 && BinFolders.ContainerFromItem(f) is FrameworkElement row)
        {
            Ask.Name(row, "Name", folder.Name, "Rename", name => Ask.Try("Rename", () => Library.RenameFolder(folder, name)));
            e.Handled = true;
        }
    }

    // ---- Shaders ----

    void OnShaderGalleryOpening(object sender, object e) => ShaderGallery.Fill();

    /// <summary>Makes a media item from a background of the app, in the open folder.</summary>
    void OnShaderPicked(EffectTile tile)
    {
        ShaderFlyout.Hide();
        var shader = ShaderCatalog.Made(tile.Effect);
        AddShader($"Add {shader.Name}", shader);
        _live.Announce($"{shader.Name} is a media item now. Edit in its menu changes its colors and values");
    }

    /// <summary>Makes an empty background and opens it in the editor.</summary>
    void OnShaderOwn()
    {
        ShaderFlyout.Hide();
        var shader = ShaderCatalog.Blank(ShaderUse.Background);
        AddShader("New shader", shader);
        EditPage.Open(shader);
    }

    void AddShader(string step, Shader shader)
    {
        var open = BinFolders.SelectedItem as BinFolder;
        if (open is { IsAudio: false, Folder: { } folder }) shader.FolderId = folder.Id;
        ContentLists.Add(step, shader);
        if (open is null or { IsAudio: true }) BinFolders.SelectedItem = _mediaFolders.FirstOrDefault(f => f.Folder is null) ?? open;
        BinFilter.Text = "";
        // The bin fills again first, and then it has the tile.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => ShowInBin(shader.Id));
    }

    /// <summary>Selects a tile of the open media folder and scrolls to it.</summary>
    void ShowInBin(Guid id)
    {
        if (MediaGrid.ItemsSource is not List<BinItem> items || items.FindIndex(i => i.Id == id) is not (>= 0 and var at)) return;
        _mediaSel?.Select(items[at]);
        MediaGrid.StartBringItemIntoView(at, new BringIntoViewOptions { AnimationDesired = true });
    }

    // ---- Item menu ----

    void OnBinItemMenu(UIElement sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        var d = e.OriginalSource as DependencyObject;
        while (d is not null and not ItemContainer && d != sender) d = VisualTreeHelper.GetParent(d);
        var menu = new MenuFlyout();
        var at = d as FrameworkElement ?? (FrameworkElement)sender;
        if (d is ItemContainer { Tag: BinItem i }) BinMenu.Fill(menu.Items, i, at, () => CueBinItem(i), () => CueBinItem(i, ready: true));
        else menu.Items.Add(MenuCommand("Import files…", "\uE710", ImportButton.IsEnabled, () => OnImport(ImportButton, new RoutedEventArgs())));
        if (d is not ItemContainer && BinFolders.SelectedItem is not BinFolder { IsAudio: true }) menu.Items.Add(MenuCommand("New shader", Edit.Glyphs.Shader, MediaBin.CanChange, () => ShaderFlyout.ShowAt(NewShaderButton)));
        UndoMenu.Fill(menu, "media");
        if (e.TryGetPosition(at, out var p)) menu.ShowAt(at, new FlyoutShowOptions { Position = p });
        else menu.ShowAt(at);
    }

    // ---- Services ----

    void OnNewPlan(object sender, RoutedEventArgs e) { PlanFlyout.Hide(); NewPlan(null); }

    /// <summary>Makes a service and opens it.</summary>
    async void NewPlan(ServicePlan? from)
    {
        if (await PlanDialog.NewAsync(XamlRoot, from) is not { } plan) return;
        OpenPlan(plan);
    }

    /// <summary>The music group of a service decides which version of a song it takes, for the songs that are in it and for those that come.</summary>
    void UseFolder(ServicePlan p, Guid? folder)
    {
        int changed = SongVersions.UseFolder(p, folder);
        UpdatePlanButton();
        _live.Announce(folder is null ? $"{p.Name} has no music group" : $"{p.Name} is for {Library.FolderName(folder)}{changed switch { 0 => "", 1 => ", and 1 song has its version", _ => $", and {changed} songs have their version" }}");
    }

    void OnPlanMore(object sender, RoutedEventArgs e) { if (sender is Button { Tag: ServicePlan p } b) PlanMenu(p).ShowAt(b); }

    void OnPlanMenu(UIElement sender, ContextRequestedEventArgs e)
    {
        var d = e.OriginalSource as DependencyObject;
        while (d is not null and not ListViewItem) d = VisualTreeHelper.GetParent(d);
        if (d is not ListViewItem row || PlanList.ItemFromContainer(row) is not ServicePlan p) return;
        e.Handled = true;
        PlanMenu(p).ShowAt(row);
    }

    MenuFlyout PlanMenu(ServicePlan p)
    {
        var menu = new MenuFlyout();
        void Add(string text, string glyph, bool enabled, Action act) => menu.Items.Add(MenuCommand(text, glyph, enabled, act));
        if (p.IsTemplate) Add("New service from this template…", "\uE710", true, () => { PlanFlyout.Hide(); NewPlan(p); });
        else
        {
            Add("Open", "\uE8E5", !p.IsCurrent, () => { PlanFlyout.Hide(); OpenPlan(p); });
            Add("Duplicate…", "\uE8C8", true, () => { PlanFlyout.Hide(); NewPlan(p); });
            Add("Save as template", "\uE8A1", true, () => { Plans.SaveAsTemplate(p); PlanTabs.SelectedItem = PlanTabs.Items[2]; FillPlans(); });
        }
        Add(p.IsTemplate ? "Rename…" : "Name and date…", "\uE8AC", true, async () => { PlanFlyout.Hide(); if (await PlanDialog.EditAsync(XamlRoot, p)) UpdatePlanButton(); });
        if (SongVersions.Groups(p.SongFolder) is { Count: > 0 } folders)
        {
            var groups = AddSub(menu.Items, "Music group", "\uE716");
            void Choice(string text, Guid? folder) => AddChoice(groups, text, "musicgroup", p.SongFolder == folder || folder is null && p.SongFolderName.Length == 0, () => { PlanFlyout.Hide(); UseFolder(p, folder); });
            Choice("None", null);
            foreach (var f in folders) Choice(f.Name, f.Id);
        }
        Add("Export…", "\uEDE1", true, () => { PlanFlyout.Hide(); _ = ExportDialog.ShowAsync(XamlRoot, (Commands.Kinds.Of("playlist"), p.Id.ToString())); });
        // The text gives the reason, because a disabled menu item shows no tooltip.
        Add(p.IsCurrent ? "Delete (open now)" : "Delete", "\uE74D", !p.IsCurrent, () => { Plans.Delete(p); FillPlans(); });
        UndoMenu.Fill(menu, "plans", FillPlans);
        return menu;
    }
}
