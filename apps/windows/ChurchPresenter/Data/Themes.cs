using System.Collections.ObjectModel;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>
/// One layout inside a theme, such as "Lyrics lower third". Its first text object is the style that slides take when the
/// theme is applied; copies of the other objects, such as shapes, shaders and filters, go into those slides. A theme slide has no words of its own: Sample is preview text.
/// </summary>
public sealed class ThemeSlide : Observable
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    string _name = "", _sample = "", _media = "";
    Color _background = Color.FromArgb(0, 0, 0, 0);
    public string Name { get => _name; set => Set(ref _name, value); }
    /// <summary>Words that fill the text box in the editor when no real slide is previewed.</summary>
    public string Sample { get => _sample; set => Set(ref _sample, value); }
    /// <summary>The background color; transparent lets the layers behind show through.</summary>
    public Color Background { get => _background; set => Set(ref _background, value); }
    /// <summary>A media action that every slide gets with this theme slide, unless it has one of its own; empty for none.</summary>
    public string MediaAction { get => _media; set => Set(ref _media, value); }
    IReadOnlyList<string> _groups = [];
    IReadOnlyList<ItemKind> _kinds = [];
    /// <summary>The slide groups that take this theme slide when the theme matches by itself. "Verse" is also for "Verse 2".</summary>
    [SkipEmpty] public IReadOnlyList<string> Groups { get => _groups; set => Set(ref _groups, value ?? []); }
    /// <summary>The kinds of presentation whose slides take it, when no theme slide is for their group.</summary>
    [SkipEmpty] public IReadOnlyList<ItemKind> Kinds { get => _kinds; set => Set(ref _kinds, value ?? []); }
    bool _isDefault;
    /// <summary>Whether the slides that no theme slide is for take it. With none marked, that is the first one of the theme.</summary>
    [SkipUsual(false)] public bool IsDefault { get => _isDefault; set => Set(ref _isDefault, value); }
    public bool HasUse => Groups.Count + Kinds.Count > 0;
    /// <summary>What it is for, for a list of theme slides.</summary>
    public string UseText => ThemeCatalog.All.FirstOrDefault(t => t.Slides.Contains(this)) is { } theme ? ThemeCatalog.UseText(theme, this) : "";
    /// <summary>Call after a change of any slide of the theme, because the default can be another one then.</summary>
    internal void RaiseUse() => Raise(nameof(UseText));
    [Stored] public ObservableCollection<CanvasObject> Objects { get; } = [];
    static readonly CanvasObject s_plain = new() { Kind = CanvasKind.Text, X = 160, Y = 240, W = 1600, H = 600, FontSize = 72 };
    /// <summary>The text object whose style slides take. The editor keeps one; a theme slide from elsewhere that has none gives a plain one.</summary>
    public CanvasObject TextBox => Objects.FirstOrDefault(o => o.Kind == CanvasKind.Text) ?? s_plain;

    /// <summary>The place for a new background: over the backgrounds that are there, and below all other objects, so it hides no words.</summary>
    public int BackgroundPlace => CanvasObject.BackgroundPlace(Objects);

    CanvasObject? _backing;
    /// <summary>The objects that slides get with the style, in order: those below the words and those above them. A background color is the lowest one.</summary>
    internal (IEnumerable<CanvasObject> Below, IEnumerable<CanvasObject> Above) Layers()
    {
        int at = Objects.IndexOf(TextBox) is >= 0 and var words ? words : Objects.Count;
        var below = Objects.Take(at);
        if (Background.A > 0)
        {
            // The same object each time, so a screen that draws it again sees that nothing changed.
            if (_backing?.Fill != Background) _backing = new() { Kind = CanvasKind.Shape, Name = "Background", X = 0, Y = 0, W = 1920, H = 1080, Fill = Background };
            below = below.Prepend(_backing);
        }
        return (below, Objects.Skip(at + 1));
    }
}

public sealed class Theme : Observable, IContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    string _name = "";
    public string Name { get => _name; set => Set(ref _name, value); }
    [Stored] public ObservableCollection<ThemeSlide> Slides { get; } = [];
    bool _forNew;
    /// <summary>Whether new presentations start with it. <see cref="ThemeCatalog.SetForNew"/> keeps it to one theme.</summary>
    [SkipUsual(false)] public bool ForNew { get => _forNew; set => Set(ref _forNew, value); }
}

/// <summary>The themes of the open library.</summary>
public static class ThemeCatalog
{
    public static ObservableCollection<Theme> All { get; } = [];

    /// <summary>True for the name of a whole theme: each slide then takes the theme slide that is for it. "Theme/Slide" is one theme slide for all.</summary>
    public static bool Matches(string path) => path.Length > 0 && !path.Contains('/');

    /// <summary>The theme of a path of either form, or null.</summary>
    public static Theme? ThemeOf(string path) => path.IndexOf('/') is var cut && cut < 0 ? All.FirstOrDefault(t => t.Name == path) : All.FirstOrDefault(t => t.Name == path[..cut]);

    /// <summary>True when a path of either form names something that is there.</summary>
    public static bool Exists(string path) => Matches(path) ? ThemeOf(path) is not null : Find(path) is not null;

    /// <summary>The theme slide that a slide takes from a path of either form; null when there is none.</summary>
    public static ThemeSlide? For(string path, Slide slide) => Matches(path) ? ThemeOf(path) is { } theme ? Match(theme, slide) : null : Find(path);

    /// <summary>
    /// The theme slide that is for a slide: the one chosen for it by hand, in another theme the one with that name; then the one for its group; then the one
    /// for its group without the number; then the one for its kind; then the default. A theme slide that has the name of a group or a kind is for it too.
    /// </summary>
    public static ThemeSlide Match(Theme theme, Slide slide, bool byHand = true)
    {
        ThemeSlide? Of(string group) => theme.Slides.FirstOrDefault(t => t.Groups.Contains(group, StringComparer.OrdinalIgnoreCase)) ?? theme.Slides.FirstOrDefault(t => !t.HasUse && t.Name.Equals(group, StringComparison.OrdinalIgnoreCase));
        if (byHand && slide.Theme.IndexOf('/') is > 0 and var cut && theme.Slides.FirstOrDefault(t => t.Name == slide.Theme[(cut + 1)..]) is { } chosen) return chosen;
        if (slide.Group.Length > 0 && (Of(slide.Group) ?? Of(GroupCatalog.Family(slide.Group))) is { } ofGroup) return ofGroup;
        // Verses in the notes of a sermon look like scripture.
        var kind = GroupCatalog.IsReference(slide.Group) ? ItemKind.Scripture : slide.Item?.Kind ?? ItemKind.Presentation;
        return theme.Slides.FirstOrDefault(t => t.Kinds.Contains(kind)) ?? theme.Slides.FirstOrDefault(t => !t.HasUse && t.Name.Equals(kind.ToString(), StringComparison.OrdinalIgnoreCase)) ?? Default(theme);
    }

    /// <summary>The theme slide of the slides that no other one is for.</summary>
    public static ThemeSlide Default(Theme theme) => theme.Slides.FirstOrDefault(t => t.IsDefault) ?? theme.Slides[0];

    /// <summary>Gives the slides that no theme slide is for to this one, as one undo step.</summary>
    public static void SetDefault(Theme theme, ThemeSlide slide)
    {
        var before = theme.Slides.Where(s => s.IsDefault).ToList();
        void Mark(IReadOnlyList<ThemeSlide> which)
        {
            foreach (var s in theme.Slides) s.IsDefault = which.Contains(s);
            LiveState.Current.NotifyOutput();
        }
        UndoStack.Edit.Do("Change what the theme slide is for", () => Mark(new[] { slide }), () => Mark(before));
    }

    /// <summary>The theme that new songs, scripture and other presentations start with; null for none.</summary>
    public static Theme? ForNew => All.FirstOrDefault(t => t.ForNew);

    /// <summary>Makes this the theme of new presentations, or with null none, as one undo step. Those that are there stay as they are.</summary>
    public static void SetForNew(Theme? theme)
    {
        var before = All.Where(t => t.ForNew).ToList();
        if (theme is null ? before.Count == 0 : before.Count == 1 && before[0] == theme) return;
        void Mark(IReadOnlyList<Theme> which) { foreach (var t in All) t.ForNew = which.Contains(t); }
        UndoStack.Edit.Do("Change the theme of new presentations", () => Mark(theme is null ? Array.Empty<Theme>() : new[] { theme }), () => Mark(before));
    }

    /// <summary>
    /// Gives a presentation that was just made the theme of new ones: each slide the theme slide that is for it. Requires: it is in no list
    /// yet, so this is no step of its own. Returns the presentation.
    /// </summary>
    internal static ServiceItem DressNew(ServiceItem item) => ForNew is { Slides.Count: > 0 } theme ? Dress(item, theme, null) : item;

    /// <summary>Gives a presentation that was just made this theme: one theme slide, or with null the one that is for each slide. Requires: it is in no list yet.</summary>
    internal static ServiceItem Dress(ServiceItem item, Theme theme, ThemeSlide? slide)
    {
        foreach (var s in item.Slides) Put(s, Dressed(s, slide ?? Match(theme, s)));
        item.Theme = slide is null ? theme.Name : PathOf(theme, slide);
        return item;
    }

    /// <summary>True when the theme changes nothing of this presentation: the words of each slide have the style and the place of the theme slide that is for it.</summary>
    internal static bool Fits(Theme theme, ServiceItem item)
    {
        static string Look(CanvasObject o)
        {
            var look = new CanvasObject { Kind = CanvasKind.Text };
            look.CopyStyleFrom(o, geometry: true);
            return ContentJson.Write(look);
        }
        var looks = theme.Slides.ToDictionary(t => t, t => Look(t.TextBox));
        return item.Size.IsNormal && item.Slides.All(s => Match(theme, s) is var t && t.Background.A == 0 && t.Objects.Count == 1 && looks[t] == Look(WordsOf(s)));
    }

    /// <summary>The theme slide that the slides of a kind of presentation take when they are in no special group.</summary>
    public static ThemeSlide MatchKind(Theme theme, ItemKind kind) => Match(theme, LiveState.Make("", kind, Library.SectionName, "", [("", "")]).Slides[0]);

    /// <summary>What a theme slide is for, such as "Verse, Chorus, Scripture".</summary>
    public static string UseText(Theme theme, ThemeSlide slide)
    {
        var uses = slide.Groups.Concat(slide.Kinds.Select(KindName)).ToList();
        if (slide == Default(theme)) uses.Add(uses.Count > 0 ? "all other slides" : "All other slides");
        return uses.Count > 0 ? string.Join(", ", uses) : "Only when chosen";
    }

    public static string KindName(ItemKind kind) => kind switch { ItemKind.Song => "Songs", ItemKind.Presentation => "Presentations", _ => kind.ToString() };

    /// <summary>The kinds of presentation that a theme slide can be for.</summary>
    public static readonly ItemKind[] Kinds = [ItemKind.Song, ItemKind.Scripture, ItemKind.Presentation];

    /// <summary>The groups that a theme slide can be for: each group of the library once, without its number, and the usual ones of a talk.</summary>
    public static IReadOnlyList<string> Groups => GroupCatalog.All.Select(g => GroupCatalog.Family(g.Name)).Where(n => n != "Slide").Concat(Usual).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    static readonly string[] Usual = ["Title", "Point", "Blank"];

    /// <summary>A path as the app shows it.</summary>
    public static string TextOf(string path) => path.Length == 0 ? "No theme" : Matches(path) ? path : path.Replace("/", " › ");

    /// <summary>The theme slide an item uses: its <see cref="ServiceItem.Theme"/> path "Theme/Slide", or null.</summary>
    public static ThemeSlide? Find(string path)
    {
        int cut = path.IndexOf('/');
        if (cut <= 0) return null;
        return All.FirstOrDefault(t => t.Name == path[..cut])?.Slides.FirstOrDefault(s => s.Name == path[(cut + 1)..]);
    }

    public static string PathOf(Theme theme, ThemeSlide slide) => $"{theme.Name}/{slide.Name}";

    /// <summary>Service items that have a slide with this theme slide.</summary>
    public static IReadOnlyList<ServiceItem> UsedBy(Theme theme, ThemeSlide slide)
    {
        var path = PathOf(theme, slide);
        return LiveState.Current.Items.Where(i => i.Theme == path || i.HasWords && (i.Theme == theme.Name && i.Slides.Any(s => Match(theme, s) == slide) || i.Slides.Any(s => s.Theme == path))).ToList();
    }

    static CanvasObject WordsOf(Slide s) => s.Objects.First(o => o.IsSlideText);

    /// <summary>
    /// Applies a theme slide to slides: each slide's words object takes the theme text box's style and geometry, and the item's
    /// Theme is set when every slide of it is given. The words stay. The other objects of the theme slide come into the slides, below
    /// or above the words as in the theme, and take the place of those of an earlier theme. The slide's own objects stay.
    /// </summary>
    public static void Apply(Theme theme, ThemeSlide slide, IEnumerable<Slide> slides) => Steps(theme, slide, slides.ToList()).Do();

    /// <summary>The two halves of an undo step. Do can run again after Undo, and then the slides have the same objects again, because later steps know them.</summary>
    /// <param name="slide">The theme slide for all of them, or null: each slide takes the one that is for it.</param>
    /// <param name="byHand">The user chose for these slides, and not for their presentations. The choice stays with each slide.</param>
    public static (Action Do, Action Undo) Steps(Theme theme, ThemeSlide? slide, IReadOnlyList<Slide> slides, bool byHand = false)
    {
        var changes = slides.Select(s =>
        {
            var to = slide ?? (byHand ? Follows(s) : null) ?? Match(theme, s, !byHand);
            // The choice of a slide lasts until its presentation gets one theme slide for all.
            var own = byHand ? slide is null ? "" : PathOf(theme, slide) : slide is null ? s.Theme : "";
            return (Slide: s, Before: LookOf(s), After: Dressed(s, to) with { Theme = own });
        }).ToList();
        var items = slides.Select(s => s.Item).Distinct().Select(i => (Item: i, i.Theme, Whole: !byHand && i.Slides.All(slides.Contains))).ToList();
        var path = slide is null ? theme.Name : PathOf(theme, slide);

        void Show()
        {
            foreach (var i in items) i.Item.RaiseSlidesChanged();
            LiveState.Current.RebuildSlides();
        }
        return (() =>
        {
            foreach (var c in changes) Put(c.Slide, c.After);
            foreach (var i in items) if (i.Whole) i.Item.Theme = path;
            Show();
        }, () =>
        {
            foreach (var c in changes) Put(c.Slide, c.Before);
            foreach (var i in items) i.Item.Theme = i.Theme;
            Show();
        });
    }

    /// <summary>The theme slide that a slide has when nobody chose one for it alone.</summary>
    static ThemeSlide? Follows(Slide s) => Matches(s.Item.Theme) ? ThemeOf(s.Item.Theme) is { } theme ? Match(theme, s, false) : null : Find(s.Item.Theme);

    /// <summary>
    /// Says what a theme slide is for, as one undo step. Ensures: only one slide of the theme is for a group or a kind, so another one gives it up.
    /// </summary>
    public static void SetUse(Theme theme, ThemeSlide slide, IReadOnlyList<string> groups, IReadOnlyList<ItemKind> kinds)
    {
        var before = theme.Slides.Select(s => (Slide: s, s.Groups, s.Kinds)).ToList();
        UndoStack.Edit.Do("Change what the theme slide is for", () =>
        {
            foreach (var (s, g, k) in before)
                (s.Groups, s.Kinds) = s == slide ? (groups, kinds) : (g.Except(groups, StringComparer.OrdinalIgnoreCase).ToArray(), k.Except(kinds).ToArray());
            LiveState.Current.NotifyOutput();
        }, () =>
        {
            foreach (var (s, g, k) in before) (s.Groups, s.Kinds) = (g, k);
            LiveState.Current.NotifyOutput();
        });
    }

    /// <summary>What a theme gives a slide: its objects in order, the style and the place of its words, its media action, and the theme slide chosen by hand.</summary>
    internal sealed record SlideLook(IReadOnlyList<CanvasObject> Objects, CanvasObject Style, SlideMedia? Media, string Theme);

    internal static SlideLook LookOf(Slide s) => new(s.Objects.ToList(), WordsOf(s).Clone(), s.Media, s.Theme);

    /// <summary>The look that a slide gets from a theme slide. The slide does not change. Its own objects stay, and so does a media action that no theme gave it.</summary>
    static SlideLook Dressed(Slide s, ThemeSlide to)
    {
        CanvasObject Copy(CanvasObject o) { var c = SlideSize.Fit(o.Clone(), SlideSize.Normal, s.Size); c.FromTheme = true; return c; }
        var (below, above) = to.Layers();
        var own = s.Objects.Where(o => !o.FromTheme).ToList();
        own.InsertRange(own.IndexOf(WordsOf(s)) + 1, above.Select(Copy));
        var given = For(s.Theme.Length > 0 ? s.Theme : s.Item?.Theme ?? "", s)?.MediaAction ?? "";
        var media = s.IsMedia || s.Media is { } has && has.Name != given ? s.Media : SourceCatalog.Find(to.MediaAction) is { } source ? new SlideMedia(source.Cue.Kind, to.MediaAction) : null;
        var style = SlideSize.Fit(to.TextBox.Clone(), SlideSize.Normal, s.Size);
        // A theme with no builds for the words leaves those of the slide.
        if ((style.ComesIn ?? style.GoesOut) is null) (style.ComesIn, style.GoesOut) = (WordsOf(s).ComesIn, WordsOf(s).GoesOut);
        return new(below.Select(Copy).Concat(own).ToList(), style, media, s.Theme);
    }

    internal static void Put(Slide s, SlideLook look)
    {
        Put(s, look.Objects);
        var words = WordsOf(s);
        words.CopyStyleFrom(look.Style, geometry: true);
        (words.ComesIn, words.GoesOut) = (look.Style.ComesIn, look.Style.GoesOut);
        (s.Media, s.Theme) = (look.Media, look.Theme);
    }

    /// <summary>
    /// Moves a slide to a group. Ensures: in a presentation whose theme matches by itself, a slide that is now for another theme slide has the look of it.
    /// </summary>
    internal static void Regroup(Slide s, string group)
    {
        var theme = Matches(s.Item?.Theme ?? "") ? ThemeOf(s.Item!.Theme) : null;
        var before = theme is null ? null : Match(theme, s);
        s.Group = group;
        if (theme is not null && Match(theme, s) is var now && now != before) Put(s, Dressed(s, now));
    }

    /// <summary>Gives a slide that comes from another presentation the look of the one that it is in now. Its own objects stay. With no theme there, it keeps its look.</summary>
    internal static void Join(Slide s)
    {
        s.Theme = "";
        if (Follows(s) is { } to) Put(s, Dressed(s, to));
    }

    /// <summary>Makes these the objects of the slide. What stays is not taken out, so an editor that shows it keeps its selection.</summary>
    static void Put(Slide slide, IReadOnlyList<CanvasObject> objects)
    {
        var now = slide.Objects;
        for (int i = now.Count - 1; i >= 0; i--) if (!objects.Contains(now[i])) now.RemoveAt(i);
        for (int i = 0; i < objects.Count; i++)
            if (now.IndexOf(objects[i]) is var was && was < 0) now.Insert(i, objects[i]);
            else if (was != i) now.Move(was, i);
    }

    /// <summary>Gives a new slide the look of another one: the style of its words and what the theme put on it. A theme that matches by itself knows the look.</summary>
    public static void CopyLook(Slide from, Slide to)
    {
        if (Matches(from.Item.Theme) && ThemeOf(from.Item.Theme) is { } theme) { Put(to, Dressed(to, Match(theme, to))); return; }
        WordsOf(to).CopyStyleFrom(WordsOf(from), geometry: true);
        to.Theme = from.Theme;
        Put(to, from.Objects.Where(o => o.FromTheme || o.IsSlideText).Select(o => o.IsSlideText ? WordsOf(to) : o.Clone()).ToList());
    }

    /// <summary>Applies a theme to a whole item, as one undo step: one theme slide, or with null the one that is for each slide.</summary>
    public static void ApplyTo(ServiceItem item, Theme theme, ThemeSlide? slide)
    {
        var (apply, back) = Steps(theme, slide, item.Slides.ToList());
        UndoStack.Edit.Do("Apply theme", apply, back);
    }

    /// <summary>Gives some slides a theme slide of their own, or with null the one that is for each, as one undo step.</summary>
    public static void ApplyTo(IReadOnlyList<Slide> slides, Theme theme, ThemeSlide? slide)
    {
        var (apply, back) = Steps(theme, slide, slides, byHand: true);
        UndoStack.Edit.Do(slides.Count == 1 ? "Change theme slide" : $"Change theme slide of {slides.Count} slides", apply, back);
    }

    /// <summary>The themes a new library starts with: "Worship" (the default for songs) and "Clean".</summary>
    public static List<Theme> Samples() => [Worship(), Clean()];

    /// <summary>A new theme with one full-screen lyrics slide, named so it does not clash with a theme that exists.</summary>
    public static Theme Blank()
    {
        var name = "New theme";
        for (var n = 2; All.Any(t => t.Name == name); n++) name = $"New theme {n}";
        var theme = new Theme { Name = name };
        theme.Slides.Add(Layout("Lyrics full", "Amazing grace, how sweet the sound\nThat saved a wretch like me", Words(160, 240, 1600, 600, 96)));
        return theme;
    }

    static Theme Worship()
    {
        var bar = new CanvasObject { Kind = CanvasKind.Shape, Name = "Bar", X = 96, Y = 740, W = 1728, H = 280, Fill = Color.FromArgb(0xCC, 0x10, 0x10, 0x12), CornerRadius = 24 };
        var lower = Layout("Lyrics lower third", "Amazing grace, how sweet the sound\nThat saved a wretch like me", bar, Words(160, 770, 1600, 220, 64));
        var full = Layout("Lyrics full", "Holy, holy, holy! Lord God Almighty!\nEarly in the morning our song shall rise to Thee", Words(160, 240, 1600, 600, 96));
        var scripture = Words(160, 640, 1600, 300, 56);
        scripture.Align = TextAlign.Left;
        var title = Words(160, 380, 1600, 320, 120);
        title.AllCaps = true;
        var theme = new Theme { Name = "Worship" };
        foreach (var s in new[]
        {
            lower, full,
            Layout("Scripture", "For God so loved the world, that he gave his only begotten Son, that whosoever believeth in him should not perish, but have everlasting life.", scripture),
            Layout("Sermon title", "Grace upon grace", title),
            Layout("Announcement", "Welcome to worship. Fellowship lunch follows in the hall.", Words(160, 96, 1600, 400, 72)),
        }) theme.Slides.Add(s);
        full.Kinds = new[] { ItemKind.Song };
        theme.Slides[2].Kinds = new[] { ItemKind.Scripture };
        theme.Slides[3].Groups = new[] { "Title" };
        theme.Slides[4].Kinds = new[] { ItemKind.Presentation };
        return theme;
    }

    static Theme Clean()
    {
        var full = Words(160, 240, 1600, 600, 88);
        full.FontFamily = "Georgia";
        full.Bold = false;
        var theme = new Theme { Name = "Clean" };
        theme.Slides.Add(Layout("Lyrics full", "Holy, holy, holy! Lord God Almighty!\nEarly in the morning our song shall rise to Thee", full));
        theme.Slides.Add(Layout("Lyrics lower third", "Amazing grace, how sweet the sound\nThat saved a wretch like me", Words(160, 800, 1600, 200, 60)));
        return theme;
    }

    static CanvasObject Words(double x, double y, double w, double h, double size) =>
        new() { Kind = CanvasKind.Text, Name = "Words", X = x, Y = y, W = w, H = h, FontSize = size };

    /// <summary>A theme slide whose objects keep the given order. The text box shows the sample words.</summary>
    static ThemeSlide Layout(string name, string sample, params CanvasObject[] objects)
    {
        var slide = new ThemeSlide { Name = name, Sample = sample };
        foreach (var o in objects)
        {
            if (o.Kind == CanvasKind.Text) o.Text = sample;
            slide.Objects.Add(o);
        }
        return slide;
    }
}
