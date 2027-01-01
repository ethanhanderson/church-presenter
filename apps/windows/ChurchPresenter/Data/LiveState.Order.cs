using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>Edits to the running order from the item menus. Each one rebuilds the slide list; the live slide keeps its place.</summary>
public sealed partial class LiveState
{
    internal ServiceSection? SectionOf(ServiceItem item) => Service.FirstOrDefault(s => s.Contains(item));

    /// <summary>True while this slide is on screen. A cleared layer does not count.</summary>
    public bool IsOnAir(Slide slide) => Spots.Any(spot => On(spot) == slide && Shows(spot, slide));
    /// <summary>True while one of the slides or the media card of the item is on screen. A cleared layer does not count.</summary>
    public bool IsOnAir(ServiceItem item) => Spots.Any(spot => On(spot) is { } s && s.Item == item && Shows(spot, s));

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
    public void MoveItem(ServiceItem item, ServiceSection section, int index) => MoveItems(new[] { item }, section, index);

    /// <summary>Moves items to one place, one after the other in the order of the list, as one undo step. Index counts without the items themselves.</summary>
    public void MoveItems(IReadOnlyList<ServiceItem> items, ServiceSection section, int index)
    {
        var from = items.Distinct().Where(i => SectionOf(i) is not null).Select(i => (Item: i, Section: SectionOf(i)!, Index: SectionOf(i)!.IndexOf(i))).ToList();
        var to = from.Select((f, n) => (f.Item, Section: section, Index: index + n)).ToList();
        if (from.SequenceEqual(to)) return;
        UndoStack.Edit.Do($"Move {NameOf(from.Select(f => f.Item).ToList())}", () => PlaceItems(to), () => PlaceItems([.. from.OrderBy(f => f.Index)]));
    }

    static string NameOf(IReadOnlyList<ServiceItem> items) => items.Count == 1 ? items[0].Title : $"{items.Count} items";

    // An undo can run after an item was removed or another service was opened; then there is nothing to move.
    void PlaceItems(List<(ServiceItem Item, ServiceSection Section, int Index)> places)
    {
        var now = places.Where(p => SectionOf(p.Item) is not null && Service.Contains(p.Section)).ToList();
        foreach (var p in now) SectionOf(p.Item)!.Remove(p.Item);
        foreach (var p in now)
        {
            p.Section.Insert(Trash.At(p.Index, p.Section.Count), p.Item);
            p.Item.Section = p.Section.Name;
        }
        RebuildSlides();
    }

    // ---- Headers ----

    /// <summary>Adds a header with no items after another one, or at the end of the service, as one undo step. Returns it.</summary>
    public ServiceSection AddSection(string name, Color? color = null, ServiceSection? after = null)
    {
        var section = new ServiceSection(name, []) { Color = color };
        UndoStack.Edit.Do($"Add header {name}", () => { if (!Service.Contains(section)) Service.Insert(after is not null && Service.IndexOf(after) is >= 0 and var at ? at + 1 : Service.Count, section); RebuildSlides(); },
            () => { if (section.Count == 0 && Service.Count > 1) Service.Remove(section); RebuildSlides(); });
        return section;
    }

    /// <summary>Gives a header a name and a color, as one undo step.</summary>
    public void EditSection(ServiceSection section, string name, Color? color)
    {
        var before = (section.Name, section.Color);
        if (before == (name, color)) return;
        void Set((string Name, Color? Color) to)
        {
            (section.Name, section.Color) = to;
            foreach (var i in section) i.Section = to.Name;
            RebuildSlides();
        }
        UndoStack.Edit.Do("Change header", () => Set((name, color)), () => Set(before));
    }

    /// <summary>Moves a header with its items one place up (-1) or down (1).</summary>
    public void MoveSection(ServiceSection section, int by)
    {
        int at = Service.IndexOf(section), to = at + by;
        if (at < 0 || to < 0 || to >= Service.Count) return;
        void Put(int place) { if (Service.Remove(section)) { Service.Insert(Trash.At(place, Service.Count), section); RebuildSlides(); } }
        UndoStack.Edit.Do($"Move {section.Name}", () => Put(to), () => Put(at));
    }

    /// <summary>Takes a header away. Its items go under the header above it, or below it for the first one. The last header stays.</summary>
    public void RemoveSection(ServiceSection section)
    {
        int at = Service.IndexOf(section);
        if (at < 0 || Service.Count < 2) return;
        var other = Service[at == 0 ? 1 : at - 1];
        var items = section.ToList();
        UndoStack.Edit.Do($"Remove header {section.Name}", () =>
        {
            if (!Service.Remove(section)) return;
            var moved = section.ToList();
            section.Clear();
            other.InsertRange(at == 0 ? 0 : other.Count, moved);
            foreach (var i in moved) i.Section = other.Name;
            RebuildSlides();
        }, () =>
        {
            if (Service.Contains(section)) return;
            foreach (var i in items.Where(i => other.Remove(i))) { section.Add(i); i.Section = section.Name; }
            Service.Insert(Trash.At(at, Service.Count), section);
            RebuildSlides();
        });
    }

    // ---- New items ----

    /// <summary>Gives a cue a new name and new actions, as one undo step. Requires: each action is one that a slide can carry.</summary>
    public void EditCue(ServiceItem cue, string title, IReadOnlyList<MacroStep> actions)
    {
        if (cue.Slides is not [var card, ..]) return;
        var before = (cue.Title, Actions: card.Actions.Steps.ToArray());
        void Set((string Title, MacroStep[] Actions) to)
        {
            foreach (var step in card.Actions.Steps.ToList()) card.Actions.Remove(step);
            foreach (var step in to.Actions) card.Actions.InsertExisting(card.Actions.Count, step);
            if (cue.Title != to.Title) Library.Rename(cue, to.Title); // Rebuilds the slides.
            else RebuildSlides();
        }
        UndoStack.Edit.Do($"Edit {before.Title}", () => Set((title, [.. actions])), () => Set(before));
    }

    /// <summary>
    /// Puts an item in the service under a header, as one undo step. No header gives the last one, and no index the end. The undo keeps a
    /// slide of the item on the screens until the next one is taken.
    /// </summary>
    public void AddItem(ServiceItem item, ServiceSection? under = null, int? index = null, string verb = "Add")
    {
        Library.Keep(item);
        var section = under is not null && Service.Contains(under) ? under : LastSection;
        int at = index ?? section.Count;
        string? arrangement = null;
        UndoStack.Edit.Do($"{verb} {item.Title}", () =>
        {
            if (!Service.Contains(section) || SectionOf(item) is not null) return;
            if (arrangement is not null) Library.Join(item, arrangement);
            section.Insert(Trash.At(at, section.Count), item);
            item.Section = section.Name;
            RebuildSlides();
        }, () =>
        {
            if (SectionOf(item) is null) return;
            arrangement = item.Arrangement;
            TakeOut(item);
            RebuildSlides();
        });
    }

    /// <summary>
    /// A new item takes the place of another one, as one undo step together with the step that added it. A slide of the old item stays on the screens
    /// until the next one is taken. Requires: the new item was added right before this.
    /// </summary>
    public void Replace(ServiceItem old, ServiceItem added, string verb = "Replace")
    {
        if (old == added || SectionOf(old) is not { } section || SectionOf(added) is not { } into) return;
        int from = into.IndexOf(added), at = section.IndexOf(old), to = section == into && from < at ? at - 1 : at;
        string arrangement = old.Arrangement;
        UndoStack.Edit.Do("Replace", () =>
        {
            if (SectionOf(old) is null || SectionOf(added) is not { } now) return;
            TakeOut(old);
            now.Remove(added);
            section.Insert(Trash.At(to, section.Count), added);
            added.Section = section.Name;
            RebuildSlides();
        }, () =>
        {
            if (!Service.Contains(section) || SectionOf(old) is not null || SectionOf(added) is not { } now) return;
            now.Remove(added);
            Library.Join(old, arrangement);
            section.Insert(Trash.At(to, section.Count), old); // Before the new one goes back to its first place.
            old.Section = section.Name;
            into.Insert(Trash.At(from, into.Count), added);
            added.Section = into.Name;
            RebuildSlides();
        });
        UndoStack.Edit.Join($"{verb} {old.Title}");
    }

    /// <summary>
    /// Another version of its song takes the place of an item, as one undo step. It plays its own arrangement, or the one with the same name when the
    /// operator chose one. A slide of the old version stays on the screens until the next one is taken. Returns the new item, or null when nothing changes.
    /// </summary>
    public ServiceItem? ChangeVersion(ServiceItem item, LibraryEntry to)
    {
        if (item.Id == to.Id || SectionOf(item) is not { } section) return null;
        var next = Library.ForService(to.Id, to.Title);
        if (item.Arrangement != item.MarkedArrangement?.Name && next.Arrangements.Any(a => a.Name == item.Arrangement)) next.Arrangement = item.Arrangement;
        AddItem(next, section, section.IndexOf(item) + 1);
        Replace(item, next, "Change version of");
        return next;
    }

    /// <summary>Takes an item out of the service. What the screens show of it stays. Requires: the item is in the service, and the slides are built again after this.</summary>
    void TakeOut(ServiceItem item)
    {
        var held = Spots.Where(spot => On(spot) is { } s && s.Item == item && Shows(spot, s)).Select(spot => (Spot: spot, Slide: On(spot))).ToList();
        var after = ItemsAfter(item);
        SectionOf(item)!.Remove(item);
        Library.LeaveService(item);
        foreach (var (spot, slide) in held) { spot.Set(-1, slide, keeps: true); spot.After = after; }
    }

    /// <summary>Puts an independent copy of the item right after it, as one undo step. Returns the copy.</summary>
    public ServiceItem? DuplicateItem(ServiceItem item)
    {
        if (SectionOf(item) is not { } section) return null;
        var copy = SongEdit.CopyOf(item);
        AddItem(copy, section, section.IndexOf(item) + 1, "Duplicate");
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
    public bool CanRemoveItem(ServiceItem item) => Removable(new[] { item }).Count > 0;

    /// <summary>Those of the items that <see cref="RemoveItems"/> can take out together, by the rule of <see cref="CanRemoveItem"/>.</summary>
    public List<ServiceItem> Removable(IEnumerable<ServiceItem> items)
    {
        var go = items.Distinct().Where(i => !IsOnAir(i)).ToList();
        if (go.Find(i => i.HasWords) is { } words && !Items.Any(i => i.HasWords && !go.Contains(i))) go.Remove(words);
        return go;
    }

    /// <summary>Takes the item out of the service. Ctrl+Z on the Show page puts it back in its place.</summary>
    public void RemoveItem(ServiceItem item) => RemoveItems(new[] { item });

    /// <summary>Takes the items that can go out of the service, as one delete. Ctrl+Z on the Show page puts all of them back in their places.</summary>
    public void RemoveItems(IEnumerable<ServiceItem> items)
    {
        var gone = Removable(items).Where(i => SectionOf(i) is not null).Select(i => (Item: i, Section: SectionOf(i)!, Index: SectionOf(i)!.IndexOf(i), i.Arrangement)).OrderBy(g => g.Index).ToList();
        if (gone.Count == 0) return;
        foreach (var g in gone)
        {
            g.Section.Remove(g.Item);
            Library.LeaveService(g.Item);
        }
        RebuildSlides();
        Trash.Push("service", NameOf(gone.Select(g => g.Item).ToList()), () =>
        {
            foreach (var (item, section, at, arrangement) in gone)
            {
                if (!Service.Contains(section) || section.Contains(item)) continue;
                Library.Join(item, arrangement);
                section.Insert(Trash.At(at, section.Count), item);
                item.Section = section.Name;
            }
            RebuildSlides();
        });
    }
}
