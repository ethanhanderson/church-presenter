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
    /// <summary>A media action that fires with every slide that uses this theme slide; empty for none.</summary>
    public string MediaAction { get => _media; set => Set(ref _media, value); }
    [Stored] public ObservableCollection<CanvasObject> Objects { get; } = [];
    /// <summary>The text object whose style slides take. Requires: Objects has a text object.</summary>
    public CanvasObject TextBox => Objects.First(o => o.Kind == CanvasKind.Text);

    /// <summary>The place for a new background: over the backgrounds that are there, and below all other objects, so it hides no words.</summary>
    public int BackgroundPlace => Objects.TakeWhile(o => o.Kind is CanvasKind.Shader or CanvasKind.Media).Count();
}

public sealed class Theme : Observable, IContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    string _name = "";
    public string Name { get => _name; set => Set(ref _name, value); }
    [Stored] public ObservableCollection<ThemeSlide> Slides { get; } = [];
}

/// <summary>The themes of the open library.</summary>
public static class ThemeCatalog
{
    public static ObservableCollection<Theme> All { get; } = [];

    /// <summary>The theme slide an item uses: its <see cref="ServiceItem.Theme"/> path "Theme/Slide", or null.</summary>
    public static ThemeSlide? Find(string path)
    {
        int cut = path.IndexOf('/');
        if (cut <= 0) return null;
        return All.FirstOrDefault(t => t.Name == path[..cut])?.Slides.FirstOrDefault(s => s.Name == path[(cut + 1)..]);
    }

    public static string PathOf(Theme theme, ThemeSlide slide) => $"{theme.Name}/{slide.Name}";

    /// <summary>Service items whose Theme is this theme slide.</summary>
    public static IReadOnlyList<ServiceItem> UsedBy(Theme theme, ThemeSlide slide)
    {
        var path = PathOf(theme, slide);
        return LiveState.Current.Items.Where(i => i.Theme == path).ToList();
    }

    static CanvasObject WordsOf(Slide s) => s.Objects.First(o => o.IsSlideText);

    /// <summary>
    /// Applies a theme slide to slides: each slide's words object takes the theme text box's style and geometry, and the item's
    /// Theme is set when every slide of it is given. The words stay. The other objects of the theme slide come into the slides, below
    /// or above the words as in the theme, and take the place of those of an earlier theme. The slide's own objects stay.
    /// </summary>
    public static void Apply(Theme theme, ThemeSlide slide, IEnumerable<Slide> slides) => Steps(theme, slide, slides.ToList()).Do();

    /// <summary>The two halves of an undo step. Do can run again after Undo, and then the slides have the same objects again, because later steps know them.</summary>
    public static (Action Do, Action Undo) Steps(Theme theme, ThemeSlide slide, IReadOnlyList<Slide> slides)
    {
        var words = slide.TextBox;
        int at = slide.Objects.IndexOf(words);
        List<CanvasObject> Copies(Func<int, bool> which) => slide.Objects.Where((o, i) => i != at && which(i)).Select(o => { var c = o.Clone(); c.FromTheme = true; return c; }).ToList();
        var style = words.Clone();
        var changes = slides.Select(s =>
        {
            var before = s.Objects.ToList();
            var own = before.Where(o => !o.FromTheme).ToList();
            own.InsertRange(own.IndexOf(WordsOf(s)) + 1, Copies(i => i > at));
            return (Slide: s, Style: WordsOf(s).Clone(), Before: before, After: Copies(i => i < at).Concat(own).ToList());
        }).ToList();
        var items = slides.Select(s => s.Item).Distinct().Select(i => (Item: i, i.Theme, Whole: i.Slides.All(slides.Contains))).ToList();
        var path = PathOf(theme, slide);

        void Show()
        {
            foreach (var i in items) i.Item.RaiseSlidesChanged();
            LiveState.Current.RebuildSlides();
        }
        return (() =>
        {
            foreach (var c in changes) { Put(c.Slide, c.After); WordsOf(c.Slide).CopyStyleFrom(style, geometry: true); }
            foreach (var i in items) if (i.Whole) i.Item.Theme = path;
            Show();
        }, () =>
        {
            foreach (var c in changes) { Put(c.Slide, c.Before); WordsOf(c.Slide).CopyStyleFrom(c.Style, geometry: true); }
            foreach (var i in items) i.Item.Theme = i.Theme;
            Show();
        });
    }

    /// <summary>Makes these the objects of the slide. What stays is not taken out, so an editor that shows it keeps its selection.</summary>
    static void Put(Slide slide, List<CanvasObject> objects)
    {
        var now = slide.Objects;
        for (int i = now.Count - 1; i >= 0; i--) if (!objects.Contains(now[i])) now.RemoveAt(i);
        for (int i = 0; i < objects.Count; i++)
            if (now.IndexOf(objects[i]) is var was && was < 0) now.Insert(i, objects[i]);
            else if (was != i) now.Move(was, i);
    }

    /// <summary>Gives a new slide the look of another one: the style of its words and what the theme put on it.</summary>
    public static void CopyLook(Slide from, Slide to)
    {
        WordsOf(to).CopyStyleFrom(WordsOf(from), geometry: true);
        Put(to, from.Objects.Where(o => o.FromTheme || o.IsSlideText).Select(o => o.IsSlideText ? WordsOf(to) : o.Clone()).ToList());
    }

    /// <summary>Applies a theme slide to a whole item, as one undo step.</summary>
    public static void ApplyTo(ServiceItem item, Theme theme, ThemeSlide slide)
    {
        var (apply, back) = Steps(theme, slide, item.Slides.ToList());
        UndoStack.Edit.Do("Apply theme", apply, back);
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
