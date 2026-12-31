namespace ChurchPresenter.Data;

/// <summary>What a drop of slides does. Text says it beside the pointer, before the drop.</summary>
public sealed record SlideMove(string Text, Action Run);

/// <summary>
/// The edits of the Show page. Each one takes slides, also of more than one item, and is one step of <see cref="UndoStack.Edit"/>.
/// Requires: each slide is in the slides of its item.
/// Ensures: a change of words, labels or media keeps the running order as it is, so the pages do not build their lists again.
/// </summary>
public static class SlideEdits
{
    static string Label(string verb, int count) => count == 1 ? $"{verb} slide" : $"{verb} {count} slides";

    /// <summary>Does a change of slides, groups or their order. The change does not have to number the slides.</summary>
    static void Do(string name, IEnumerable<ServiceItem> of, Action change)
    {
        UndoStack.Edit.Settle();
        var items = of.Distinct().ToList();
        foreach (var song in items.Where(i => i.IsSong)) SongEdit.EnsureArrangements(song);
        var before = items.Select(SongEdit.Take).ToList();
        List<SongEdit.Snapshot>? after = null;
        void Restore(List<SongEdit.Snapshot> to) { for (int i = 0; i < items.Count; i++) SongEdit.Restore(items[i], to[i]); }
        UndoStack.Edit.Do(name, () =>
        {
            if (after is not null) { Restore(after); return; }
            change();
            items.ForEach(SongEdit.Finish);
            after = items.Select(SongEdit.Take).ToList();
        }, () => Restore(before));
    }

    static void Show(IEnumerable<Slide> slides)
    {
        foreach (var item in slides.Select(s => s.Item).Distinct().ToList()) item.RaiseSlidesChanged();
        LiveState.Current.NotifyOutput();
    }

    static void Set<T>(string name, IReadOnlyList<Slide> slides, Func<Slide, T> get, Action<Slide, T> set, T value)
    {
        var changes = slides.Select(s => (Slide: s, Was: get(s))).Where(c => !EqualityComparer<T>.Default.Equals(c.Was, value)).ToList();
        if (changes.Count == 0) return;
        UndoStack.Edit.Do(name, () => { foreach (var c in changes) set(c.Slide, value); Show(slides); }, () => { foreach (var c in changes) set(c.Slide, c.Was); Show(slides); });
    }

    // ---- Words, label, group ----

    /// <summary>Changes the words of a slide. The marks of the words that stay do not change.</summary>
    public static void SetWords(Slide slide, string words)
    {
        words = words.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd();
        var (was, marks) = (slide.Text, slide.Marks);
        if (words == was) return;
        UndoStack.Edit.Do("Edit words", () => { slide.Text = words; Show(new[] { slide }); }, () =>
        {
            slide.Text = was;
            if (marks is not null) slide.Objects.First(o => o.IsSlideText).Marks = marks;
            Show(new[] { slide });
        });
    }

    public static void SetEnabled(IReadOnlyList<Slide> slides, bool on) => Set(Label(on ? "Enable" : "Disable", slides.Count), slides, s => s.IsEnabled, (s, v) => s.IsEnabled = v, on);

    public static void SetLabel(IReadOnlyList<Slide> slides, string label) => Set("Change label", slides, s => s.SlideLabel, (s, v) => s.SlideLabel = v, label.Trim());

    /// <summary>Moves slides to a group of their item. Requires: group is not empty.</summary>
    public static void SetGroup(IReadOnlyList<Slide> slides, string group)
    {
        var others = slides.Where(s => s.Group != group).ToList();
        if (others.Count > 0) Do("Change group", others.Select(s => s.Item), () => { foreach (var s in others) Join(s, group); });
    }

    static void Join(Slide s, string group)
    {
        if (s.Group == group) return;
        var color = SongEdit.GroupColor(s.Item, group);
        ThemeCatalog.Regroup(s, group);
        s.GroupColor = color;
    }

    // ---- Copies ----

    /// <summary>Puts a copy of the slides after them, after each run of neighbors in one group. Returns the copies.</summary>
    public static IReadOnlyList<Slide> Duplicate(IReadOnlyList<Slide> slides)
    {
        var made = new List<Slide>();
        Do(Label("Duplicate", slides.Count), slides.Select(s => s.Item), () =>
        {
            foreach (var item in slides.Select(s => s.Item).Distinct())
            {
                var to = new List<Slide>();
                var run = new List<Slide>();
                for (int i = 0; i < item.Slides.Count; i++)
                {
                    var s = item.Slides[i];
                    to.Add(s);
                    if (!slides.Contains(s)) continue;
                    run.Add(s);
                    if (i + 1 < item.Slides.Count && slides.Contains(item.Slides[i + 1]) && item.Slides[i + 1].Group == s.Group) continue;
                    var copies = run.Select(r => SongEdit.CopyOf(item, r, r.Text, full: true)).ToList();
                    to.AddRange(copies);
                    made.AddRange(copies);
                    run.Clear();
                }
                item.Slides.Clear();
                item.Slides.AddRange(to);
            }
        });
        return made;
    }

    /// <summary>The slides as a text for the clipboard. Its first line is the presentation of the first slide, and the size of its slides when that is not the usual one.</summary>
    public static string Copy(IReadOnlyList<Slide> slides) => $"{slides[0].Item.Id} {slides[0].Size.Key}\n{ContentJson.Write(slides.ToArray())}";

    /// <summary>
    /// Puts slides from <see cref="Copy"/> after a slide. Returns them; none when the text is something else.
    /// Ensures: in a song they are in the group of that slide, because the arrangement plays a group as one. From another presentation,
    /// they take the look and the size of this one.
    /// </summary>
    public static IReadOnlyList<Slide> Paste(string text, Slide after)
    {
        int cut = text.IndexOf('\n');
        if (cut < 0 || text[..cut].Split(' ') is not [var id, .. var rest] || !Guid.TryParse(id, out var from) || SlideSize.Parse(rest is [var key] ? key : "") is not { } size) return [];
        Slide[] read;
        try { read = ContentJson.Read<Slide[]>(text[(cut + 1)..]); } catch (System.Text.Json.JsonException) { return []; }
        if (read.Length == 0) return read;
        var item = after.Item;
        // Until they are in an item, slides with only the usual words have those of the normal size.
        foreach (var s in read)
        {
            var was = s.HasObjects ? size : SlideSize.Normal;
            foreach (var o in s.Objects) SlideSize.Fit(o, was, item.Size);
        }
        var made = read.Select(s => SongEdit.CopyOf(item, s, s.Text, full: true)).ToList();
        Do(Label("Paste", made.Count), new[] { item }, () =>
        {
            foreach (var s in made)
            {
                if (item.IsSong) Join(s, after.Group);
                if (item.Id != from) ThemeCatalog.Join(s);
            }
            item.Slides.InsertRange(item.Slides.IndexOf(after) + 1, made);
        });
        return made;
    }

    // ---- Delete ----

    /// <summary>Says why these slides cannot be deleted; null when they can.</summary>
    public static string? WhyKeep(IReadOnlyList<Slide> slides) =>
        slides.Any(s => !s.Item.HasWords) ? "not a slide with words"
        : slides.Any(LiveState.Current.IsOnAir) ? "on screen now"
        : slides.GroupBy(s => s.Item).Any(g => g.Key.Slides.All(g.Contains)) ? "a presentation keeps one slide" : null;

    /// <summary>Requires: <see cref="WhyKeep"/> gives null.</summary>
    public static void Delete(IReadOnlyList<Slide> slides, string verb = "Delete") =>
        Do(Label(verb, slides.Count), slides.Select(s => s.Item), () => { foreach (var s in slides) s.Item.Slides.Remove(s); });

    // ---- The order in the editor ----

    /// <summary>Gives the slides of an item this order. Requires: they are the same slides.</summary>
    public static void Arrange(ServiceItem item, IReadOnlyList<Slide> order, int moved)
    {
        if (!order.SequenceEqual(item.Slides)) Do(Label("Move", moved), new[] { item }, () => { item.Slides.Clear(); item.Slides.AddRange(order); });
    }

    /// <summary>Moves slides of one item by one place, over the slide before them or after them.</summary>
    public static void Shift(IReadOnlyList<Slide> slides, bool up)
    {
        if (slides.Count == 0) return;
        var item = slides[0].Item;
        var order = item.Slides.ToList();
        // The first one in the direction goes first, so that two selected ones do not pass each other.
        foreach (var s in up ? order.Where(slides.Contains).ToList() : order.Where(slides.Contains).Reverse().ToList())
        {
            int at = order.IndexOf(s), to = at + (up ? -1 : 1);
            if (to >= 0 && to < order.Count && !slides.Contains(order[to])) (order[at], order[to]) = (order[to], order[at]);
        }
        Arrange(item, order, slides.Count);
    }

    /// <summary>Joins slides that follow each other, or one slide with the slide before it. Returns the slide kept, or null with the reason why not.</summary>
    public static Slide? Merge(IReadOnlyList<Slide> slides, out string? why)
    {
        why = null;
        var item = slides[0].Item;
        var all = item.Slides.Where(slides.Contains).ToList();
        int first = item.Slides.IndexOf(all[0]);
        if (all.Count == 1) { if (first == 0) { why = "no slide is before it"; return null; } all.Insert(0, item.Slides[--first]); }
        if (item.Slides.IndexOf(all[^1]) != first + all.Count - 1) why = "the slides do not follow each other";
        else if (all.Any(s => s.IsMedia)) why = "not a slide with words";
        else if (all.Skip(1).Any(LiveState.Current.IsOnAir)) why = "on screen now";
        if (why is not null) return null;
        Do(all.Count == 2 ? "Merge slides" : $"Merge {all.Count} slides", new[] { item }, () => { for (int i = 1; i < all.Count; i++) SongEdit.MergeWithPrevious(item, all[i]); });
        return all[0];
    }

    // ---- Media and actions ----

    static bool IsSound(string name) => SourceCatalog.Find(name)?.Layer == "audio";

    /// <summary>True when these items of the media bin can play with the slides. A slide shows one picture or video at a time.</summary>
    public static bool CanPlay(IReadOnlyList<Slide> slides, IReadOnlyList<string> media) =>
        slides.Count > 0 && media.Count > 0 && slides.All(s => s.Item.Kind != ItemKind.Media) && media.All(n => SourceCatalog.Find(n) is { Missing: false })
        && (slides.All(s => !s.Item.HasWords) || media.Count(n => !IsSound(n)) <= 1);

    /// <summary>
    /// Makes media play with the slides. Requires: <see cref="CanPlay"/>.
    /// Ensures: a picture or a video takes the place of the one that the slide had. A sound is one of its actions, so it plays beside a picture.
    /// </summary>
    public static void Play(IReadOnlyList<Slide> slides, IReadOnlyList<string> media)
    {
        var changes = slides.Select(s =>
        {
            var picture = s.Item.HasWords ? media.Where(n => !IsSound(n)).Select(n => new SlideMedia(SourceCatalog.Find(n)!.Cue.Kind, n)).FirstOrDefault() : null;
            var steps = media.Where(n => n != picture?.Name).ToList();
            // The slide has one place for media. A sound that is there goes to the actions, and does not end.
            if (picture is not null && s.Media is { Kind: MediaKind.Audio } sound) steps.Insert(0, sound.Name);
            else steps.Remove(s.Media?.Name ?? "");
            return (Slide: s, Was: s.Media, Now: picture ?? s.Media, Steps: steps.Except(s.Actions.Steps.OfType<CueStep>().Select(a => a.Source)).Select(n => new CueStep { Source = n }).ToList());
        }).Where(c => c.Was != c.Now || c.Steps.Count > 0).ToList();
        if (changes.Count == 0) return;
        UndoStack.Edit.Do($"Play {media[0]} with {(slides.Count == 1 ? "a slide" : $"{slides.Count} slides")}", () =>
        {
            foreach (var c in changes) { c.Slide.Media = c.Now; foreach (var step in c.Steps) c.Slide.Actions.Add(step); }
            Show(slides);
        }, () =>
        {
            foreach (var c in changes) { c.Slide.Media = c.Was; foreach (var step in c.Steps) c.Slide.Actions.Remove(step); }
            Show(slides);
        });
    }

    public static void RemoveMedia(IReadOnlyList<Slide> slides) => Set<SlideMedia?>("Remove media", slides, s => s.Media, (s, v) => s.Media = v, null);

    /// <summary>Adds an action at the end of each slide. Requires: step is an <see cref="ISlideAction"/>. Returns the action of each slide.</summary>
    public static IReadOnlyList<MacroStep> AddAction(IReadOnlyList<Slide> slides, MacroStep step)
    {
        var made = slides.Select(s => (Slide: s, Step: step.Copy())).ToList();
        UndoStack.Edit.Do($"Add action: {step.Summary}", () => { foreach (var (s, a) in made) s.Actions.InsertExisting(s.Actions.Count, a); }, () => { foreach (var (s, a) in made) s.Actions.Remove(a); });
        return made.Select(m => m.Step).ToList();
    }

    // ---- Drag ----

    /// <summary>The slides as the show plays them. Turn counts the places of the arrangement, or the runs of a group when no arrangement gives the order.</summary>
    static List<(Slide Slide, int Turn)> Turns(ServiceItem item, out SongArrangement? order)
    {
        order = null;
        if (!item.IsSong) return item.Slides.Select(s => (s, 0)).ToList();
        SongEdit.EnsureArrangements(item);
        var playing = SongEdit.PlayingArrangement(item);
        var turns = playing.Order.SelectMany((name, turn) => item.Slides.Where(s => s.Group == name).Select(s => (s, turn))).ToList();
        if (turns.Count > 0) { order = playing; return turns; }
        int run = 0;
        return item.Slides.Select((s, i) => (s, i > 0 && item.Slides[i - 1].Group != s.Group ? ++run : run)).ToList();
    }

    /// <summary>
    /// What it does to drop cards of an item beside another card of it; null when nothing changes. Cards count the slides as the show plays them.
    /// Whole groups of a song that come between two groups change their place in the arrangement. Other slides go to that place in the
    /// presentation, and in a song they join the group there: between two groups, their own one, or the one of the card beside them.
    /// </summary>
    public static SlideMove? Move(ServiceItem item, IReadOnlyCollection<int> cards, int beside, bool after)
    {
        var plays = Turns(item, out var order);
        int to = after ? beside + 1 : beside;
        var chosen = cards.Where(c => c >= 0 && c < plays.Count).Distinct().Order().ToList();
        if (chosen.Count == 0 || beside < 0 || beside >= plays.Count) return null;
        bool edge = to == 0 || to == plays.Count || plays[to - 1].Turn != plays[to].Turn;
        var turns = chosen.Select(c => plays[c].Turn).ToHashSet();
        if (item.IsSong && edge && plays.Count(p => turns.Contains(p.Turn)) == chosen.Count)
        {
            var groups = chosen.Select(c => plays[c].Slide.Group).Distinct().ToList();
            string text = groups.Count == 1 ? $"Move {groups[0]}" : $"Move {turns.Count} groups";
            if (order is null)
            {
                var was = plays.Select(p => p.Slide).ToList();
                var rest = Enumerable.Range(0, plays.Count).Where(i => !chosen.Contains(i)).ToList();
                rest.InsertRange(rest.Count(i => i < to), chosen);
                var now = rest.Select(i => was[i]).ToList();
                return now.SequenceEqual(was) ? null : new(text, () => Do(text, new[] { item }, () => { item.Slides.Clear(); item.Slides.AddRange(now); }));
            }
            var names = order.Order.ToList();
            int turn = to < plays.Count ? plays[to].Turn : names.Count;
            var next = names.Where((_, i) => !turns.Contains(i)).ToList();
            next.InsertRange(Enumerable.Range(0, turn).Count(i => !turns.Contains(i)), names.Where((_, i) => turns.Contains(i)));
            return next.SequenceEqual(names) ? null : new(text, () => Do(text, new[] { item }, () => { order.Order.Clear(); foreach (var n in next) order.Order.Add(n); }));
        }

        var moved = chosen.Select(c => plays[c].Slide).Distinct().ToList();
        var (near, behind) = (plays[beside].Slide, after);
        if (item.IsSong && edge && moved.Select(s => s.Group).Distinct().ToList() is [var own])
        {
            if (to > 0 && plays[to - 1].Slide.Group == own) (near, behind) = (plays[to - 1].Slide, true);
            else if (to < plays.Count && plays[to].Slide.Group == own) (near, behind) = (plays[to].Slide, false);
        }
        int at = item.Slides.IndexOf(near) + (behind ? 1 : 0);
        var slides = item.Slides.Where(s => !moved.Contains(s)).ToList();
        slides.InsertRange(at - moved.Count(s => item.Slides.IndexOf(s) < at), moved);
        string group = near.Group;
        bool joins = item.IsSong && moved.Any(s => s.Group != group);
        if (!joins && slides.SequenceEqual(item.Slides)) return null;
        return new(joins ? $"Move into {group}" : "Move here", () => Do(Label("Move", moved.Count), new[] { item }, () =>
        {
            if (joins) foreach (var s in moved) Join(s, group);
            item.Slides.Clear();
            item.Slides.AddRange(slides);
        }));
    }
}
