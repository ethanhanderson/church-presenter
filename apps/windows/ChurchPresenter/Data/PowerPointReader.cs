using System.Xml.Linq;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>
/// Makes the slides. Each file of this class has one topic: this one the presentation and its slides, and the others the look, the words, the shapes,
/// the pictures and the builds.
/// </summary>
sealed partial class PowerPointReader(PowerPointParts parts, string folder, string title, IProgress<double>? progress, CancellationToken cancel)
{
    /// <summary>English Metric Units, the unit of Office, in one point.</summary>
    const double Point = 12700;

    /// <summary>A slide, its layout or its master. A sheet takes what it does not say itself from Under.</summary>
    sealed record Sheet(PowerPointParts.Part Part, Sheet? Under, OfficeTheme Theme, IReadOnlyDictionary<string, string> Colors)
    {
        public XElement Root => Part.Root;
        public XElement? Tree => Root.E("cSld", "spTree");
    }

    XElement? _defaults;
    /// <summary>Output pixels in one unit of the file.</summary>
    double _k;
    SlideSize _size = SlideSize.Normal;
    /// <summary>The number of the slide that is read now.</summary>
    int _number;

    // ---- What is lost ----

    readonly List<(string Text, SortedSet<int> Slides)> _notes = [];

    void Note(string text)
    {
        var known = _notes.Find(n => n.Text == text);
        if (known.Slides is null) _notes.Add(known = (text, []));
        if (_number > 0) known.Slides.Add(_number);
    }

    // ---- The presentation ----

    public PowerPointFile Read()
    {
        var start = parts.Find("_rels/.rels")?.Root.All("Relationship").FirstOrDefault(r => r.A("Type")?.EndsWith("/officeDocument", StringComparison.OrdinalIgnoreCase) == true).A("Target")?.TrimStart('/') ?? "ppt/presentation.xml";
        if (parts.Find(start) is not { Root.Name.LocalName: "presentation" } show) throw new PowerPointError("This is not a PowerPoint file, or it is damaged.");
        _defaults = show.Root.E("defaultTextStyle");
        double cx = Math.Max(show.Root.E("sldSz").N("cx", 12192000), 1), cy = Math.Max(show.Root.E("sldSz").N("cy", 6858000), 1);
        // The short side is as long as that of the usual sizes.
        _k = Math.Min(1080 / Math.Min(cx, cy), SlideSize.Most / Math.Max(cx, cy));
        _size = SlideSize.Of(cx * _k, cy * _k);

        var ids = show.Root.E("sldIdLst").All("sldId").Select(s => (Id: s.A("id") ?? "", Part: s.Link("id") is { } r && show.Links.TryGetValue(r, out var l) && !l.IsOutside ? l.Target : "")).ToList();
        if (ids.Count == 0) throw new PowerPointError("This PowerPoint file has no slides.");
        if (ids.Count > SongEdit.MostSlides) throw new PowerPointError($"This file has {ids.Count} slides. One presentation can have at most {SongEdit.MostSlides}.");
        var sections = SectionsOf(show.Root);

        var item = new ServiceItem { Title = title.Length > 0 ? title : "PowerPoint", Kind = ItemKind.Presentation, Section = Library.SectionName, Size = _size };
        var colors = new Dictionary<string, Color>();
        for (int i = 0; i < ids.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            _number = i + 1;
            var group = sections.GetValueOrDefault(ids[i].Id) ?? "Slide";
            if (!colors.TryGetValue(group, out var color)) colors[group] = color = GroupCatalog.Find(group)?.Color ?? (group == "Slide" ? GroupPalette.Slate : GroupPalette.Next(colors.Values));
            var slide = new Slide { Item = item, Number = i + 1, Group = group, GroupColor = color, BgA = White, BgB = White };
            if (parts.Find(ids[i].Part, keep: false) is { } part) Fill(slide, SheetOf(part));
            else Note("A slide is damaged, so it is empty here.");
            slide.StoredObjects ??= new() { CanvasObject.SlideText(slide) };
            item.Slides.Add(slide);
            progress?.Report((i + 1.0) / ids.Count);
        }
        _number = 0;
        item.KnownGroups = SongEdit.Groups(item);
        item.Detail = item.Slides.Count == 1 ? "1 slide" : $"{item.Slides.Count} slides";
        item.Loops = parts.Find(show.Of("presProps"))?.Root.E("showPr").Yes("loop") == true;
        return new(item, _media, _notes.OrderBy(n => n.Text.Contains(LeftOut) ? 0 : 1).Select(n => new PowerPointNote(n.Text, n.Slides.ToList())).ToList(), _fonts.Order(StringComparer.CurrentCultureIgnoreCase).ToList());
    }

    const string LeftOut = PowerPointNote.LeftOut;
    static readonly Color White = Color.FromArgb(255, 255, 255, 255), Black = Color.FromArgb(255, 0, 0, 0);

    /// <summary>The name of the section of each slide, by the id of the slide.</summary>
    static Dictionary<string, string> SectionsOf(XElement show)
    {
        var found = new Dictionary<string, string>();
        foreach (var section in show.Descendants().Where(e => e.Name.LocalName == "section"))
            foreach (var s in section.E("sldIdLst").All("sldId"))
                if (section.A("name")?.Trim() is { Length: > 0 } name && s.A("id") is { } id) found.TryAdd(id, name);
        return found;
    }

    readonly Dictionary<string, Sheet> _sheets = new(StringComparer.OrdinalIgnoreCase);

    Sheet SheetOf(PowerPointParts.Part part)
    {
        if (_sheets.TryGetValue(part.Name, out var known)) return known;
        bool slide = part.Root.Name.LocalName == "sld";
        var under = part.Root.Name.LocalName is "sldMaster" or "notes" ? null : parts.Find(part.Of(slide ? "slideLayout" : "slideMaster")) is { } p && p != part ? SheetOf(p) : null;
        var theme = parts.Find(part.Of("theme")) is { } t ? ThemeOf(t) : under?.Theme ?? OfficeTheme.Usual;
        var map = part.Root.E("clrMap") ?? part.Root.E("clrMapOvr", "overrideClrMapping");
        var sheet = new Sheet(part, under, theme, map?.Attributes().Where(a => a.Name.NamespaceName.Length == 0).ToDictionary(a => a.Name.LocalName, a => a.Value) ?? under?.Colors ?? UsualColors);
        if (!slide) _sheets[part.Name] = sheet;
        return sheet;
    }

    static readonly Dictionary<string, string> UsualColors = new() { ["bg1"] = "lt1", ["tx1"] = "dk1", ["bg2"] = "lt2", ["tx2"] = "dk2" };

    // ---- One slide ----

    /// <summary>The objects that each shape of the file became, for the builds.</summary>
    readonly Dictionary<string, List<CanvasObject>> _byId = [];
    /// <summary>The text objects of the slide with what they are for: title, body, or another text. Only these can hold the words of the slide.</summary>
    readonly List<(CanvasObject Object, string Role)> _texts = [];
    List<CanvasObject> _objects = [];

    void Fill(Slide slide, Sheet sheet)
    {
        _byId.Clear();
        _texts.Clear();
        _objects = [];
        slide.IsEnabled = sheet.Root.Yes("show") != false;
        Background(slide, sheet);
        // The shapes of the master and of the layout are behind those of the slide. Their placeholders only say how the slide looks.
        if (sheet.Root.Yes("showMasterSp") != false && sheet.Under is { } layout)
        {
            if (layout.Root.Yes("showMasterSp") != false && layout.Under is { } master) Shapes(master.Tree, master, Same, null, null, 0);
            Shapes(layout.Tree, layout, Same, null, null, 0);
        }
        _byId.Clear();
        _texts.Clear();
        _slide = slide;
        Shapes(sheet.Tree, sheet, Same, null, null, 0);

        // The words of a slide are what the stage, the search and the words editor show: the main text, or else the title.
        var words = _texts.Where(t => t.Role == "body").OrderByDescending(t => t.Object.Text.Length).FirstOrDefault().Object ?? _texts.Find(t => t.Role == "title").Object
            ?? _texts.Where(t => t.Role == "other").OrderBy(t => t.Object.Within.Length > 0).ThenByDescending(t => t.Object.Text.Length).FirstOrDefault().Object;
        if (_texts.Find(t => t.Role == "title").Object is { } head && head != words && head.Text.ReplaceLineEndings(" ").Trim() is var label) slide.SlideLabel = label.Length > 60 ? label[..60].TrimEnd() + "…" : label;
        if (words is null) _objects.Insert(_objects.TakeWhile(o => o.IsLocked).Count(), CanvasObject.SlideText(slide));
        else (slide.Text, words.IsSlideText) = (words.Text, true);

        foreach (var o in _objects) o.Name = Library.FreeName(o.Name, _objects.TakeWhile(x => x != o).Select(x => x.Name));
        Builds(sheet.Root);
        Transition(slide, sheet.Root);
        ObjectTree.Settle(_objects);
        slide.StoredObjects = new(_objects);
        if (parts.Find(sheet.Part.Of("notesSlide"), keep: false) is { } notes)
            slide.Notes = string.Join("\n", notes.Root.E("cSld", "spTree").All("sp").Where(s => s.E("nvSpPr", "nvPr", "ph").A("type") == "body").Select(s => PlainText(s.E("txBody")))).Trim();
    }

    Slide _slide = null!;

    static string PlainText(XElement? body) => string.Join("\n", body.All("p").Select(p => string.Concat(p.Kids().Select(r => r.Name.LocalName switch { "r" or "fld" => r.E("t")?.Value ?? "", "br" => "\n", _ => "" }))));

    /// <summary>The background is an object that covers the slide, so that it is on the screens as it is in the file, and the user can change it.</summary>
    void Background(Slide slide, Sheet sheet)
    {
        for (var at = sheet; at is not null; at = at.Under)
        {
            if (at.Root.E("cSld", "bg") is not { } bg) continue;
            // The colors of a layout can mean other ones on this slide.
            var look = at with { Colors = sheet.Colors };
            FillUse? fill;
            if (bg.E("bgPr") is { } own) fill = PaintOf(own, look, null).Use;
            else
            {
                var name = bg.E("bgRef");
                int index = (int)name.N("idx") - 1001;
                fill = index >= 0 && index < at.Theme.Backgrounds.Count ? PaintOf(at.Theme.Backgrounds[index], look, ColorIn(name, look), at.Theme.Part).Use : ColorIn(name, look) is { } c ? FillUse.Of(c) : null;
            }
            if (fill is null) return;
            var o = Box("Background", new(0, 0, _size.W, _size.H));
            o.IsLocked = true;
            Paint(o, fill);
            _objects.Add(o);
            if (o.Fill.A > 0) (slide.BgA, slide.BgB) = (o.Fill, o.Fill);
            else if (fill.Stops.Count > 0) (slide.BgA, slide.BgB) = (fill.Stops[0].Color, fill.Stops[^1].Color);
            return;
        }
    }

    // ---- How the slide comes, and how long it stays ----

    static readonly Dictionary<string, string> Moves = new()
    {
        ["fade"] = Data.Transition.DissolveName, ["cut"] = Data.Transition.CutName, ["push"] = "Push", ["wipe"] = "Wipe", ["cover"] = "Move In", ["pull"] = "Reveal", ["dissolve"] = "Random Squares", ["blinds"] = "Blinds",
        ["checker"] = "Checker", ["circle"] = "Iris", ["diamond"] = "Diamond", ["split"] = "Door Wipe", ["wheel"] = "Clock", ["wheelReverse"] = "Clock", ["randomBar"] = "Random Bars", ["zoom"] = "Zoom", ["flip"] = "Flip", ["prism"] = "Cube", ["ripple"] = "Ripple",
        ["doors"] = "Door", ["window"] = "Door", ["reveal"] = "Reveal", ["gallery"] = "Move In", ["conveyor"] = "Push", ["pan"] = "Push", ["warp"] = "Zoom", ["flythrough"] = "Zoom", ["shred"] = "Random Squares", ["glitter"] = "Random Pixels", ["vortex"] = "Random Pixels", ["ferris"] = "Push",
    };

    void Transition(Slide slide, XElement root)
    {
        // The newer form has the length in milliseconds, so it wins over the one for old versions.
        if (root.Descendants().FirstOrDefault(e => e.Name.LocalName == "transition") is not { } t) return;
        if (t.A("advTm") is not null) slide.Seconds = (int)Math.Clamp(Math.Round(t.N("advTm") / 1000), 1, 3600);
        if (t.Elements().FirstOrDefault(e => e.Name.LocalName is not ("sndAc" or "extLst")) is not { } how) return;
        var kind = how.Name.LocalName == "prstTrans" ? how.A("prst") ?? "" : how.Name.LocalName;
        if (kind == "morph") { Note("The transition Morph is left out."); return; }
        if (!Moves.TryGetValue(kind, out var name)) return;
        double seconds = t.Attributes().FirstOrDefault(a => a.Name.LocalName == "dur") is { } dur ? OfficeXml.Number(dur.Value, 700) / 1000 : t.A("spd") switch { "slow" => 1.5, "med" => 1, _ => 0.6 };
        slide.Transition = name == Data.Transition.CutName ? Data.Transition.Cut : new(name, Math.Clamp(Math.Round(seconds, 2), 0.1, Data.Transition.Longest));
    }

    // ---- Builds ----

    /// <summary>
    /// The effects that bring an object in or take it out are builds. PowerPoint writes them as a tree of times; only the order, what starts each one, its
    /// wait and its length count here.
    /// </summary>
    void Builds(XElement root)
    {
        int order = 0;
        (string Id, bool Goes) last = default;
        var main = root.E("timing").Kids().SelectMany(e => e.DescendantsAndSelf()).Where(e => e.Name.LocalName == "cTn").ToList();
        foreach (var effect in main.Where(e => e.A("presetClass") is not null))
        {
            if (effect.Ancestors().Any(a => a.Name.LocalName == "cTn" && a.A("nodeType") == "interactiveSeq")) { Note($"Animations that start with a click on an object are {LeftOut}."); continue; }
            var kind = effect.A("presetClass");
            if (kind is "mediacall") continue;
            if (kind is not ("entr" or "exit")) { Note($"Animations that move or change an object are {LeftOut}. Those that bring an object in or take it out are here."); continue; }
            var target = effect.Descendants().FirstOrDefault(e => e.Name.LocalName == "spTgt");
            if (target.A("spid") is not { } id || !_byId.TryGetValue(id, out var objects)) continue;
            bool goes = kind == "exit", byLine = target.E("txEl", "pRg") is not null;
            // Each paragraph is an effect of its own there. Here the object has one, and its lines come one after the other.
            if (byLine && last == (id, goes)) continue;
            last = byLine ? (id, goes) : default;
            var start = effect.A("nodeType") switch { "withEffect" => BuildStart.With, "afterEffect" => BuildStart.After, _ => BuildStart.Click };
            double wait = Math.Clamp(effect.E("stCondLst", "cond").N("delay") / 1000, 0, ObjectBuild.LongestDelay);
            double seconds = effect.Descendants().Where(e => e.Name.LocalName == "cTn").Select(e => e.N("dur")).Where(d => d is > 1 and < 60_000).DefaultIfEmpty().Max() / 1000;
            var move = (int)effect.N("presetID") switch
            {
                1 => Data.Transition.CutName, 22 => "Wipe", 3 => "Blinds", 5 => "Checker", 4 or 6 => "Iris", 8 => "Diamond", 9 => "Random Squares", 14 => "Random Bars", 16 => "Door Wipe", 21 => "Clock", 2 or 12 or 42 or 47 => "Move In", 23 or 53 => "Zoom",
                _ => Data.Transition.DissolveName,
            };
            var how = move == Data.Transition.CutName ? Data.Transition.Cut : new Transition(move, Math.Clamp(Math.Round(seconds > 0 ? seconds : 0.4, 2), 0.1, Data.Transition.Longest));
            // The words of a shape can be in a group with its form.
            foreach (var o in byLine ? objects.Concat(_objects.Where(o => objects.Any(g => g.GroupKey.Length > 0 && g.GroupKey == o.Within))).Where(o => o.Kind == CanvasKind.Text).Take(1) : objects)
            {
                var build = new ObjectBuild(start, start == BuildStart.With && order > 0 && objects.IndexOf(o) > 0 ? 0 : wait, how, byLine && o.Kind == CanvasKind.Text, order++);
                // An object has one way in and one way out. PowerPoint can bring it in twice; the first time counts.
                if (goes) o.GoesOut ??= build; else o.ComesIn ??= build;
                start = BuildStart.With;
            }
        }
    }
}
