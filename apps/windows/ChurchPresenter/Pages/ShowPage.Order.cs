using ChurchPresenter.Controls;
using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

namespace ChurchPresenter.Pages;

/// <summary>
/// Dragging in the outline: an item or a header goes to another place, and media from the bin becomes an item. A ListView with groups
/// cannot reorder by itself, so the page finds the place and draws the line.
/// </summary>
public sealed partial class ShowPage
{
    /// <summary>What the pointer drags in the outline: a list of items in their order, or a header; null for none.</summary>
    object? _dragged;

    /// <summary>A row of the outline that is on screen. Index is -1 for a header.</summary>
    readonly record struct OutlineRow(double Top, double Height, ServiceSection Section, int Index);

    /// <summary>Where a drop goes, and the height of its line. For a header, Index has no meaning: the drop goes before Section, or after it.</summary>
    readonly record struct OutlinePlace(ServiceSection Section, int Index, bool After, double Line);

    void OnServiceDragStarting(object sender, DragItemsStartingEventArgs e)
    {
        var items = InOrder(e.Items.OfType<ServiceItem>());
        if (items.Count == 0) { e.Cancel = true; return; }
        _dragged = items;
        e.Data.RequestedOperation = DataPackageOperation.Move;
        e.Data.SetText(string.Join("\n", items.Select(i => i.Title))); // The system starts no drag without data.
    }

    /// <summary>The items in the running order. A list gives a selection in the order of the clicks.</summary>
    List<ServiceItem> InOrder(IEnumerable<ServiceItem> items)
    {
        var some = items.ToHashSet();
        return [.. _live.Items.Where(some.Contains)];
    }

    /// <summary>What a command on a row is for: all the selected items when the row is one of them, else its item.</summary>
    List<ServiceItem> Chosen(ServiceItem item)
    {
        var all = ServiceList.SelectedItems.OfType<ServiceItem>().ToList();
        return all.Count > 1 && all.Contains(item) ? InOrder(all) : [item];
    }

    /// <summary>The index of a place once these items are out of the way.</summary>
    int Without(List<ServiceItem> items, OutlinePlace to) => to.Index - items.Count(i => to.Section.IndexOf(i) is >= 0 and var at && at < to.Index);

    bool StaysAt(List<ServiceItem> items, OutlinePlace to)
    {
        int first = Without(items, to);
        return items.Select((i, n) => to.Section.IndexOf(i) == first + n).All(same => same);
    }

    /// <summary>Takes items out of the service, and says which ones stay and why. The selection goes to the item beside them.</summary>
    void RemoveRows(List<ServiceItem> items)
    {
        string Why(ServiceItem i) => _live.IsOnAir(i) ? $"{i.Title} is on screen now" : $"{i.Title} is the only item with words";
        var go = _live.Removable(items);
        if (go.Count == 0) { _live.Announce(Why(items[0])); return; }
        var all = _live.Items.ToList();
        int at = all.FindLastIndex(go.Contains);
        var next = all.Skip(at + 1).Concat(all.Take(at).Reverse()).FirstOrDefault(i => !go.Contains(i));
        bool focused = Within(FocusManager.GetFocusedElement(XamlRoot) as DependencyObject, ServiceList);
        ServiceList.SelectedItem = next;
        _live.RemoveItems(go);
        if (items.Find(i => !go.Contains(i)) is { } kept) _live.Announce($"Removed {(go.Count == 1 ? go[0].Title : $"{go.Count} items")}. {Why(kept)}, so it stays.");
        if (focused && next is not null) DispatcherQueue.Post(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => (ServiceList.ContainerFromItem(next) as Control)?.Focus(FocusState.Keyboard));
    }

    void OnHeaderDragStarting(UIElement sender, DragStartingEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ServiceSection section }) { e.Cancel = true; return; }
        _dragged = section;
        e.AllowedOperations = DataPackageOperation.Move;
        e.Data.SetText(section.Name);
    }

    void OnServiceDragDone(ListViewBase sender, DragItemsCompletedEventArgs e) => EndOutlineDrag();
    void OnHeaderDragDone(UIElement sender, DropCompletedEventArgs e) => EndOutlineDrag();
    void OnServiceDragLeave(object sender, DragEventArgs e) => OutlineLine.Visibility = Visibility.Collapsed;
    void EndOutlineDrag() { _dragged = null; OutlineLine.Visibility = Visibility.Collapsed; }

    /// <summary>The rows of the outline from top to bottom. The header that stays at the top hides the rows below it, and it comes first.</summary>
    List<OutlineRow> OutlineRows()
    {
        var rows = new List<OutlineRow>();
        void Look(DependencyObject at)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
            {
                var child = VisualTreeHelper.GetChild(at, i);
                if (child is not (ListViewItem or ListViewHeaderItem)) { Look(child); continue; }
                var row = (FrameworkElement)child;
                double top = row.TransformToVisual(ServiceList).TransformPoint(default).Y;
                if (row.ActualHeight == 0 || top + row.ActualHeight < 0 || top > ServiceList.ActualHeight) continue;
                if (child is ListViewHeaderItem header) { if (Ui.FindChild<SectionHeader>(header)?.Tag is ServiceSection s && _live.Service.Contains(s)) rows.Add(new(top, row.ActualHeight, s, -1)); }
                else if (ServiceList.ItemFromContainer(row) is ServiceItem item && _live.SectionOf(item) is { } its) rows.Add(new(top, row.ActualHeight, its, its.IndexOf(item)));
            }
        }
        Look(ServiceList);
        return [.. rows.OrderBy(r => r.Top).ThenBy(r => r.Index)];
    }

    OutlinePlace? PlaceAt(double y)
    {
        var rows = OutlineRows();
        if (rows.Count == 0) return null;
        var under = rows.Where(r => y >= r.Top && y < r.Top + r.Height).Select(r => (OutlineRow?)r).FirstOrDefault() ?? rows.LastOrDefault(r => r.Top <= y, rows[0]);
        bool low = y > under.Top + under.Height / 2;
        if (_dragged is ServiceSection)
        {
            var own = rows.Where(r => r.Section == under.Section).ToList();
            double top = own.Min(r => r.Top), bottom = own.Max(r => r.Top + r.Height);
            bool after = y > (top + bottom) / 2;
            return new(under.Section, 0, after, after ? bottom : top);
        }
        // Over a header, the item becomes the first one under it. Above the first header there is no place.
        if (under.Index < 0) return new(under.Section, 0, false, under.Top + under.Height);
        return new(under.Section, under.Index + (low ? 1 : 0), false, low ? under.Top + under.Height : under.Top);
    }

    /// <summary>Files from another app, which come into the library and into the service.</summary>
    bool HasFiles(DragEventArgs e) => _dragged is null && _binDrag.Count == 0 && e.DataView.Contains(StandardDataFormats.StorageItems) && MediaBin.CanChange && !MediaImport.IsRunning;

    void OnServiceDragOver(object sender, DragEventArgs e)
    {
        bool files = HasFiles(e);
        if (_dragged is null && _binDrag.Count == 0 && !files) return;
        e.Handled = true;
        double y = e.GetPosition(ServiceList).Y;
        // Near an edge the list scrolls, so an item can go past what is in view.
        if (Ui.FindChild<ScrollViewer>(ServiceList) is { } scroll)
            if (y < 32) scroll.ChangeView(null, scroll.VerticalOffset - 24, null, disableAnimation: true);
            else if (y > ServiceList.ActualHeight - 32) scroll.ChangeView(null, scroll.VerticalOffset + 24, null, disableAnimation: true);
        var place = PlaceAt(y);
        e.AcceptedOperation = place is null ? DataPackageOperation.None : files ? DataPackageOperation.Copy : DataPackageOperation.Move;
        e.DragUIOverride.IsGlyphVisible = false;
        if (_dragged is null && place is { } p) e.DragUIOverride.Caption = $"Add to {p.Section.Name}";
        else e.DragUIOverride.IsCaptionVisible = false;
        // A drop beside its own place changes nothing, so no line shows there.
        bool stays = place is { } to && (_dragged is List<ServiceItem> items && StaysAt(items, to) || _dragged is ServiceSection s && StepsTo(s, to) == 0);
        OutlineLine.Visibility = Ui.Vis(place is not null && !stays);
        if (place is { } at) OutlineLine.Margin = new(12, Math.Clamp(at.Line - 1, 0, Math.Max(0, ServiceList.ActualHeight - 2)), 8, 0);
    }

    /// <summary>Puts files in the service, in their order: a PowerPoint file as a presentation, songs of ProPresenter through the library, and a video or an image as an item of its own. A sound goes to the audio bin.</summary>
    async Task AddFiles(IReadOnlyList<string> files, ServiceSection section, int index)
    {
        if (files.Any(f => Path.GetExtension(f).Equals(Commands.Package.Extension, StringComparison.OrdinalIgnoreCase))) { await Import(files); return; }
        // A playlist is whole services, so it does not go into this one.
        foreach (var playlist in files.Where(ProPresenterPlaylistFile.IsOne)) await ImportPlans(playlist);
        files = files.Where(f => !ProPresenterPlaylistFile.IsOne(f)).ToList();
        foreach (var file in files.Where(PowerPointFile.IsOne))
            if (await Edit.NewFromPowerPoint.ShowAsync(XamlRoot, file, section, index) is { } item) { index++; ShowAdded(item, null); }
        if (files.Where(ProPresenterFile.IsOne).ToList() is { Count: > 0 } songs)
            foreach (var song in await Edit.NewFromProPresenter.ShowAsync(XamlRoot, songs)) ShowAdded(_live.AddToService(song, section, index++), null);
        if (files.Where(f => !PowerPointFile.IsOne(f) && !ProPresenterFile.IsOne(f)).ToList() is not { Count: > 0 } media) return;
        foreach (var item in (await MediaImport.RunAsync(media, null, null)).Where(i => !i.IsAudio)) _live.AddMedia(item, section, index++);
    }

    int StepsTo(ServiceSection section, OutlinePlace place)
    {
        int from = _live.Service.IndexOf(section), to = _live.Service.IndexOf(place.Section) + (place.After ? 1 : 0);
        return (to > from ? to - 1 : to) - from;
    }

    async void OnServiceDrop(object sender, DragEventArgs e)
    {
        if (HasFiles(e))
        {
            e.Handled = true;
            var over = PlaceAt(e.GetPosition(ServiceList).Y);
            EndOutlineDrag();
            if (over is not { } at) return;
            var wait = e.GetDeferral();
            try
            {
                List<string> paths;
                try { paths = [.. (await e.DataView.GetStorageItemsAsync()).Select(i => i.Path).Where(p => p.Length > 0)]; }
                finally { wait.Complete(); }
                await AddFiles(paths, at.Section, at.Index);
            }
            catch (Exception x) when (AppLibrary.IsDiskError(x)) { _live.Announce($"Import did not work: {x.Message}"); }
            return;
        }
        var (dragged, media) = (_dragged, _binDrag);
        if (dragged is null && media.Count == 0) return;
        e.Handled = true;
        var place = PlaceAt(e.GetPosition(ServiceList).Y);
        EndOutlineDrag();
        if (place is not { } to) return;
        // The change makes the rows anew, so it waits until the list has ended its drag.
        DispatcherQueue.Post(() =>
        {
            if (dragged is List<ServiceItem> items) _live.MoveItems(items, to.Section, Without(items, to));
            else if (dragged is ServiceSection section) _live.MoveSection(section, StepsTo(section, to));
            else for (int i = 0; i < media.Count; i++) _live.AddMedia(media[i], to.Section, to.Index + i);
        });
    }
}
