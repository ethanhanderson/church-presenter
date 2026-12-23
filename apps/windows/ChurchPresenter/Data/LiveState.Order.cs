namespace ChurchPresenter.Data;

/// <summary>Edits to the running order from the item menus. Each one rebuilds the slide list; the live slide keeps its place.</summary>
public sealed partial class LiveState
{
    ServiceSection? SectionOf(ServiceItem item) => Service.FirstOrDefault(s => s.Contains(item));

    /// <summary>True while the item's words or media card are on screen. A cleared slide layer does not count.</summary>
    public bool IsOnAir(ServiceItem item) => LiveSlide is { } s && s.Item == item && (s.IsMedia || L("slide").IsOn);

    /// <summary>
    /// The place one step up (-1) or down (1) in the running order, or null at its ends. Past the edge of a section, the
    /// place is the near end of the next section.
    /// </summary>
    public (ServiceSection Section, int Index)? PlaceBeside(ServiceItem item, int by)
    {
        if (SectionOf(item) is not { } section) return null;
        int to = section.IndexOf(item) + by;
        if (to >= 0 && to < section.Count) return (section, to);
        int next = Service.IndexOf(section) + by;
        if (next < 0 || next >= Service.Count) return null;
        return (Service[next], by < 0 ? Service[next].Count : 0);
    }

    /// <summary>Moves an item to a place in the running order, as one undo step. Index counts without the item itself.</summary>
    public void MoveItem(ServiceItem item, ServiceSection section, int index)
    {
        if (SectionOf(item) is not { } from) return;
        int at = from.IndexOf(item);
        if (from == section && at == index) return;
        UndoStack.Edit.Do($"Move {item.Title}", () => PlaceItem(item, section, index), () => PlaceItem(item, from, at));
    }

    // An undo can run after the item was removed or another service was opened; then there is nothing to move.
    void PlaceItem(ServiceItem item, ServiceSection section, int index)
    {
        if (SectionOf(item) is not { } from || !Service.Contains(section)) return;
        from.Remove(item);
        section.Insert(Trash.At(index, section.Count), item);
        item.Section = section.Name;
        RebuildSlides();
    }

    /// <summary>Puts an independent copy of the item right after it, as one undo step. Returns the copy.</summary>
    public ServiceItem? DuplicateItem(ServiceItem item)
    {
        if (SectionOf(item) is not { } section) return null;
        var copy = SongEdit.CopyOf(item);
        Library.Keep(copy);
        UndoStack.Edit.Do($"Duplicate {item.Title}",
            () =>
            {
                if (!Service.Contains(section)) return;
                section.Insert(section.IndexOf(item) is var at && at >= 0 ? at + 1 : section.Count, copy);
                copy.Section = section.Name;
                RebuildSlides();
            },
            () => { if (SectionOf(copy) is { } s) { s.Remove(copy); RebuildSlides(); } });
        return copy;
    }

    public void RenameItem(ServiceItem item, string title)
    {
        string before = item.Title;
        if (before == title) return;
        void Set(string name) => Library.Rename(item, name);
        UndoStack.Edit.Do("Rename", () => Set(title), () => Set(before));
    }

    /// <summary>
    /// False while the item is on screen, because the output would go blank, and for the last item with words, because the
    /// editors always need one.
    /// </summary>
    public bool CanRemoveItem(ServiceItem item) =>
        !IsOnAir(item) && (item.Kind == ItemKind.Media || Items.Any(i => i != item && i.Kind != ItemKind.Media));

    /// <summary>Takes the item out of the service. Ctrl+Z on the Show page puts it back in its place.</summary>
    public void RemoveItem(ServiceItem item)
    {
        if (!CanRemoveItem(item) || SectionOf(item) is not { } section) return;
        int at = section.IndexOf(item);
        var arrangement = item.Arrangement;
        section.RemoveAt(at);
        Library.LeaveService(item);
        RebuildSlides();
        Trash.Push("service", item.Title, () =>
        {
            if (!Service.Contains(section) || section.Contains(item)) return;
            Library.Join(item, arrangement);
            section.Insert(Trash.At(at, section.Count), item);
            item.Section = section.Name;
            RebuildSlides();
        });
    }
}
