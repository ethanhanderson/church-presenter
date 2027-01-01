using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>
/// Makes the song. The numbers are those of the fields in the files of ProPresenter 7 to 22. This file of the class has the song, its groups and its
/// slides; the other one has the boxes and the words.
/// </summary>
sealed partial class ProPresenterReader
{
    // ---- What is lost ----

    readonly List<(string Text, SortedSet<int> Slides)> _notes = [];
    /// <summary>The number of the slide that is read now.</summary>
    int _number;

    void Note(string text)
    {
        var known = _notes.Find(n => n.Text == text);
        if (known.Slides is null) _notes.Add(known = (text, []));
        if (_number > 0) known.Slides.Add(_number);
    }

    static string IdOf(ProtoMessage m) => m.Text(1);

    // ---- The song ----

    public ProPresenterFile Song(ProtoMessage file, string title, ItemKind kind)
    {
        var cues = new Dictionary<string, ProtoMessage>();
        foreach (var c in file.All(13)) cues.TryAdd(IdOf(c.Message(1)), c);
        // Each kind of file has one of these. An empty song has the facts about the program, and no cues.
        if (cues.Count == 0 && !file.Has(1)) throw new InvalidDataException();
        if (cues.Count == 0) throw new ProPresenterError("This file has no slides.");
        if (cues.Count > SongEdit.MostSlides) throw new ProPresenterError($"This file has {cues.Count} slides. One presentation can have at most {SongEdit.MostSlides}.");

        var first = cues.Values.Select(SlideOf).FirstOrDefault(s => s.Has(6));
        var size = first?.Message(6) is { } s && s.Double(1) > 0 && s.Double(2) > 0 ? SlideSize.Of(s.Double(1), s.Double(2)) : SlideSize.Normal;
        var item = new ServiceItem { Title = title, Kind = kind, Section = Library.SectionName, Size = size };
        var groups = GroupsOf(file, cues);
        foreach (var g in groups)
            foreach (var id in g.Cues)
            {
                _number = item.Slides.Count + 1;
                var slide = new Slide { Item = item, Number = _number, Group = g.Name, GroupColor = g.Color, BgA = Top, BgB = Bottom, IsTransparent = true };
                Fill(slide, cues[id]);
                item.Slides.Add(slide);
            }
        _number = 0;
        if (kind == ItemKind.Song) Arrange(item, file, groups);
        item.KnownGroups = SongEdit.Groups(item);
        item.Info = InfoOf(file.Message(14));
        if (file.Text(7).Trim() is { Length: > 0 } notes) Note($"The notes of the presentation are {LeftOut}: {notes}");
        if (file.Has(18)) Note($"The transition of the presentation is {LeftOut}.");
        if (file.Message(17).Has(1)) Note($"The timeline is {LeftOut}.");
        return new(item, _notes.OrderBy(n => n.Slides.FirstOrDefault()).Select(n => new ImportNote(n.Text, n.Slides.ToList())).ToList(), FontsOf(item.Slides.SelectMany(s => s.Objects)),
            groups.Where(g => g.Own.Length > 0).DistinctBy(g => g.Own).Select(g => new SlideGroup { Name = g.Own, Color = g.Color, Shortcut = KeyOf(g.Key) }).ToList());
    }

    const string LeftOut = ImportNote.LeftOut;
    /// <summary>What a new song has behind its slides in the thumbnails.</summary>
    static readonly Color Top = Color.FromArgb(255, 0x1f, 0x29, 0x37), Bottom = Color.FromArgb(255, 0x0b, 0x12, 0x20);

    static SongInfo? InfoOf(ProtoMessage m)
    {
        var info = new SongInfo
        {
            Title = m.Text(3).Trim(), Author = m.Text(1).Trim(), Artist = m.Text(2).Trim(), Publisher = m.Text(4).Trim(), Album = m.Text(8).Trim(),
            Year = m.Int(5) > 0 ? m.Int(5).ToString() : "", Number = m.Int(6) > 0 ? m.Int(6).ToString() : "", ShowsCopyright = m.Bool(7),
        };
        return info == new SongInfo() ? null : info;
    }

    /// <summary>"A" for 1, "0" for 27. ProPresenter has other keys too, and here only a letter or a digit can be one.</summary>
    static string KeyOf(int code) => code switch { >= 1 and <= 26 => ((char)('A' + code - 1)).ToString(), >= 27 and <= 36 => ((char)('0' + code - 27)).ToString(), _ => "" };

    // ---- Groups and arrangements ----

    /// <summary>A group of the song. Own is its name in the file, which can be empty, or be the one of another group too.</summary>
    sealed record Group(string Id, string Own, string Name, Color Color, int Key, List<string> Cues);

    /// <summary>
    /// The groups in the order of the file. Ensures: each one has a name that no other one has, because here slides and arrangements know a group by its
    /// name; each cue is in one of them.
    /// </summary>
    List<Group> GroupsOf(ProtoMessage file, Dictionary<string, ProtoMessage> cues)
    {
        const string None = "Slide";
        var found = new List<(string Id, string Own, Color? Color, int Key, List<string> Cues)>();
        void Add(string id, string name, ProtoMessage color, ProtoMessage key, IEnumerable<string> ids) => found.Add((id, string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)), ColorOf(color), key.Int(1), ids.ToList()));
        if (file.Has(12))
            foreach (var g in file.All(12)) Add(IdOf(g.Message(1).Message(1)), g.Message(1).Text(2), g.Message(1).Message(3), g.Message(1).Message(4), g.All(2).Select(IdOf));
        else
            // A newer file has one list: a group, and then its cues.
            foreach (var node in file.All(24))
                if (node.Has(2)) Add(IdOf(node.Message(1)), node.Message(2).Text(1), node.Message(2).Message(2), node.Message(2).Message(3), []);
                else if (node.Has(3))
                {
                    if (found.Count == 0) Add("", "", node.Message(2), node.Message(2), []);
                    found[^1].Cues.Add(IdOf(node.Message(3)));
                }
        var placed = new HashSet<string>();
        foreach (var g in found) g.Cues.RemoveAll(id => !cues.ContainsKey(id) || !placed.Add(id));
        if (cues.Keys.Where(id => !placed.Contains(id)).ToList() is { Count: > 0 } loose)
        {
            found.Add(("", "", null, 0, loose));
            if (placed.Count > 0) Note($"{(loose.Count == 1 ? "A slide that is" : $"{loose.Count} slides that are")} in no group {(loose.Count == 1 ? "is" : "are")} at the end.");
        }
        bool arranged = file.Has(11);
        var groups = new List<Group>();
        foreach (var (id, own, color, key, ids) in found)
        {
            if (ids.Count == 0) { if (own.Length > 0) Note($"The group {own} has no slides, so it is {LeftOut}."); continue; }
            // Slides with no group are only one run of slides, as long as no arrangement knows them as more than one.
            if (own.Length == 0 && !arranged && groups.LastOrDefault() is { Own: "" } before) { before.Cues.AddRange(ids); continue; }
            var name = Library.FreeName(own.Length > 0 ? own : None, groups.Select(g => g.Name));
            if (own.Length > 0 && name != own) Note($"The song has more than one group {own}. One of them is {name} here.");
            groups.Add(new(id, own, name, color ?? GroupCatalog.ColorOf(own.Length > 0 ? own : None), key, ids));
        }
        return groups;
    }

    /// <summary>Gives the song its arrangements. Ensures: one of them has all groups in the order of the file, so nothing of the song is out of reach.</summary>
    void Arrange(ServiceItem item, ProtoMessage file, List<Group> groups)
    {
        var written = groups.Select(g => g.Name).ToList();
        var byId = groups.Where(g => g.Id.Length > 0).DistinctBy(g => g.Id).ToDictionary(g => g.Id, g => g.Name);
        var selected = IdOf(file.Message(10));
        Guid? marked = null;
        void Add(string name, IEnumerable<string> order, bool isMarked)
        {
            var a = new SongArrangement { Name = Library.FreeName(name, item.Arrangements.Select(x => x.Name)) };
            foreach (var g in order) a.Order.Add(g);
            item.Arrangements.Add(a);
            if (isMarked) marked = a.Id;
        }
        foreach (var a in file.All(11))
        {
            var ids = a.All(3).Select(IdOf).ToList();
            var name = a.Text(2).Trim() is { Length: > 0 } own ? own : "Arrangement";
            if (ids.Any(id => !byId.ContainsKey(id))) Note($"The arrangement {name} names a group that the file does not have. That place is {LeftOut}.");
            Add(name, ids.Where(byId.ContainsKey).Select(id => byId[id]), selected.Length > 0 && IdOf(a.Message(1)) == selected);
        }
        // ProPresenter calls the order of the slides Master, and it is always there.
        if (item.Arrangements.Count == 0) Add("Default", written, true);
        else if (item.Arrangements.All(a => !a.Order.SequenceEqual(written))) Add("Master", written, false);
        item.DefaultArrangement = marked ?? (item.Arrangements.FirstOrDefault(a => a.Name.Equals("Default", StringComparison.OrdinalIgnoreCase)) ?? item.Arrangements[0]).Id;
        item.UseDefaultArrangement();
    }

    // ---- One slide ----

    static IEnumerable<ProtoMessage> SlideActions(ProtoMessage cue) => cue.All(10).Where(a => a.Int(9) == 11 && a.Message(23).Has(2));
    static ProtoMessage SlideOf(ProtoMessage cue) => SlideActions(cue).FirstOrDefault()?.Message(23).Message(2).Message(1) ?? ProtoMessage.Empty;

    void Fill(Slide slide, ProtoMessage cue)
    {
        slide.IsEnabled = cue.Bool(12);
        slide.HotKey = KeyOf(cue.Message(8).Int(1));
        if (cue.Int(3) != 0) Note($"What comes after the slide by itself is {LeftOut}.");
        var content = SlideActions(cue).FirstOrDefault();
        foreach (var a in cue.All(10).Where(a => !ReferenceEquals(a, content) && !(content is not null && IdOf(a.Message(1)) == IdOf(content.Message(1)))))
            if (a.Int(9) == 2) Note($"The media {MediaName(a)} is {LeftOut}.");
            else Note($"An action other than words is {LeftOut}: {(a.Text(2).Trim() is { Length: > 0 } name ? name : $"type {a.Int(9)}")}.");
        if (content is null) { Note("A slide has no words, because it is only an action."); slide.StoredObjects = [CanvasObject.SlideText(slide)]; return; }
        // ProPresenter gives a slide the name of its background as a label. That is no label that a person wrote.
        if (content.Message(3).Text(2).Trim() is { Length: > 0 } label && !Storage.MediaStore.Types.ContainsKey(Path.GetExtension(label))) slide.SlideLabel = label;
        var page = content.Message(23).Message(2);
        if (page.Has(5) && page.Message(5).Has(2)) Note($"The transition of a slide is {LeftOut}.");
        if (page.Has(4) && page.Message(4).Text(1).Length > 0) Note($"A chord chart is {LeftOut}.");
        slide.Notes = RichText.Read(page.Message(2).Bytes(1)).Text.Trim();
        var sheet = page.Message(1);
        var (objects, words) = Objects(sheet, slide.Size);
        if (sheet.Bool(4) && ColorOf(sheet.Message(5)) is { } back)
        {
            (slide.BgA, slide.BgB, slide.IsTransparent) = (back, back, false);
            objects.Insert(0, new() { Kind = CanvasKind.Shape, Name = "Background", X = 0, Y = 0, W = slide.Size.W, H = slide.Size.H, Fill = back, IsLocked = true });
        }
        if (words is null) objects.Add(Empty(slide));
        else
        {
            words.IsSlideText = true;
            words.Name = "Words";
            slide.Text = words.Text;
        }
        foreach (var o in objects) o.Name = Library.FreeName(o.Name, objects.TakeWhile(x => x != o).Select(x => x.Name));
        slide.StoredObjects = new(objects);
    }

    /// <summary>The words object of a slide that has no text. It looks as that of the slide before it, so words that the user types there fit in.</summary>
    static CanvasObject Empty(Slide slide)
    {
        var words = CanvasObject.SlideText(slide);
        if (slide.Item.Slides.LastOrDefault()?.Objects.FirstOrDefault(o => o.IsSlideText) is { } like) words.CopyStyleFrom(like, geometry: true);
        return words;
    }

    static string MediaName(ProtoMessage action)
    {
        // A video, a picture or a sound, each with its own place for the file, or the older place for all of them.
        var media = action.Message(20).Message(5);
        foreach (var file in new[] { media.Message(6).Message(5).Message(1), media.Message(5).Message(2).Message(1), media.Message(4).Message(3).Message(1), media.Message(2) })
            if ((file.Text(1) is { Length: > 0 } whole ? whole : file.Message(4).Text(2)) is { Length: > 0 } path) return Uri.UnescapeDataString(path[(path.LastIndexOfAny(['/', '\\']) + 1)..]);
        return action.Text(2).Trim() is { Length: > 0 } name ? name : "item";
    }

    // ---- A theme ----

    public (Theme, IReadOnlyList<string>) Theme(ProtoMessage file, string name)
    {
        var theme = new Theme { Name = name };
        foreach (var s in file.All(3))
        {
            var sheet = s.Message(1);
            var size = sheet.Message(6) is var z && z.Double(1) > 0 && z.Double(2) > 0 ? SlideSize.Of(z.Double(1), z.Double(2)) : SlideSize.Normal;
            var (objects, words) = Objects(sheet, size, keepEmpty: true);
            if (words is null) continue;
            var slide = new ThemeSlide { Name = Library.FreeName(s.Text(2).Trim() is { Length: > 0 } own ? own : $"Slide {theme.Slides.Count + 1}", theme.Slides.Select(t => t.Name)), Sample = words.Text };
            if (sheet.Bool(4) && ColorOf(sheet.Message(5)) is { } back) slide.Background = back;
            // The style of a theme slide is the one of its first text object.
            foreach (var o in objects.Where(o => o == words || o.Kind != CanvasKind.Text)) slide.Objects.Add(SlideSize.Fit(o, size, SlideSize.Normal));
            words.Name = "Words";
            words.Text = "";
            theme.Slides.Add(slide);
        }
        if (theme.Slides.Count == 0) throw new ProPresenterError("This theme has no slides with words.");
        // The theme slide for a title has that name, and then it is only for the group Title.
        (theme.Slides.FirstOrDefault(s => !s.Name.Equals("Title", StringComparison.OrdinalIgnoreCase)) ?? theme.Slides[0]).IsDefault = true;
        return (theme, FontsOf(theme.Slides.SelectMany(s => s.Objects)));
    }
}
