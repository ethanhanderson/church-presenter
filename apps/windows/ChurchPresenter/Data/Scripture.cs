namespace ChurchPresenter.Data;

public sealed class Verse
{
    public int Number { get; set; }
    public string Text { get; set; } = "";
    public string NumberText => Number.ToString();
}

/// <summary>A chapter of dummy Bible text. Public-domain KJV only, so the prototype carries no licensed text.</summary>
public sealed class Passage
{
    public string Book { get; init; } = "";
    public int Chapter { get; init; }
    public List<Verse> Verses { get; init; } = [];
    public string Heading => $"{Book} {Chapter}";
}

/// <summary>
/// How a passage becomes slides. ProPresenter keeps these under its Bible panel's Options; here they sit next to the
/// passage, so the operator sees the slide count change before the passage goes live.
/// </summary>
public sealed record ScriptureOptions(int VersesPerSlide = 1, bool VerseNumbers = false, bool ReferenceOnSlide = true)
{
    /// <summary>The last options used, shared by the live flyout and the planning dialog.</summary>
    public static ScriptureOptions Last { get; set; } = new();
}

/// <summary>Where a scripture item came from, so the operator can keep reading past the planned verses.</summary>
public sealed record ScriptureSource(Passage Passage, string Translation, int FirstVerse, int LastVerse, ScriptureOptions Options)
{
    public string Reference => FirstVerse == LastVerse ? $"{Passage.Heading}:{FirstVerse}" : $"{Passage.Heading}:{FirstVerse}–{LastVerse}";
    public Verse? NextVerse => Passage.Verses.FirstOrDefault(v => v.Number > LastVerse);
}

public static class Scripture
{
    /// <summary>Passages used this session, newest first, as one-click choices in the lookup.</summary>
    public static System.Collections.ObjectModel.ObservableCollection<string> Recent { get; } = [];

    public static void Remember(string reference)
    {
        if (Recent.IndexOf(reference) is var i and >= 0) Recent.RemoveAt(i);
        Recent.Insert(0, reference);
        while (Recent.Count > 4) Recent.RemoveAt(Recent.Count - 1);
    }

    /// <summary>
    /// Splits verses into slides. Each slide is named for its verses, and with ReferenceOnSlide the reference is the
    /// slide's last line, so a congregation that joins mid-passage still sees where it is.
    /// </summary>
    public static (string Group, string Text)[] Slides(Passage p, IList<Verse> verses, ScriptureOptions o)
    {
        var size = Math.Clamp(o.VersesPerSlide, 1, 3);
        return verses.OrderBy(v => v.Number).Chunk(size).Select(chunk =>
        {
            var reference = Reference(p, chunk);
            var body = string.Join(" ", chunk.Select(v => o.VerseNumbers ? $"{v.Number} {v.Text}" : v.Text));
            return (reference, o.ReferenceOnSlide ? $"{body}\n{reference}" : body);
        }).ToArray();
    }

    public static readonly string[] Translations = ["KJV", "WEB", "ASV"];

    public static List<Passage> All { get; } =
    [
        new() { Book = "John", Chapter = 3, Verses =
        [
            new() { Number = 16, Text = "For God so loved the world, that he gave his only begotten Son, that whosoever believeth in him should not perish, but have everlasting life." },
            new() { Number = 17, Text = "For God sent not his Son into the world to condemn the world; but that the world through him might be saved." },
            new() { Number = 18, Text = "He that believeth on him is not condemned: but he that believeth not is condemned already, because he hath not believed in the name of the only begotten Son of God." },
            new() { Number = 19, Text = "And this is the condemnation, that light is come into the world, and men loved darkness rather than light, because their deeds were evil." },
            new() { Number = 20, Text = "For every one that doeth evil hateth the light, neither cometh to the light, lest his deeds should be reproved." },
            new() { Number = 21, Text = "But he that doeth truth cometh to the light, that his deeds may be made manifest, that they are wrought in God." },
        ] },
        new() { Book = "Psalm", Chapter = 23, Verses =
        [
            new() { Number = 1, Text = "The LORD is my shepherd; I shall not want." },
            new() { Number = 2, Text = "He maketh me to lie down in green pastures: he leadeth me beside the still waters." },
            new() { Number = 3, Text = "He restoreth my soul: he leadeth me in the paths of righteousness for his name's sake." },
            new() { Number = 4, Text = "Yea, though I walk through the valley of the shadow of death, I will fear no evil: for thou art with me; thy rod and thy staff they comfort me." },
            new() { Number = 5, Text = "Thou preparest a table before me in the presence of mine enemies: thou anointest my head with oil; my cup runneth over." },
            new() { Number = 6, Text = "Surely goodness and mercy shall follow me all the days of my life: and I will dwell in the house of the LORD for ever." },
        ] },
        new() { Book = "Luke", Chapter = 2, Verses =
        [
            new() { Number = 1, Text = "And it came to pass in those days, that there went out a decree from Caesar Augustus, that all the world should be taxed." },
            new() { Number = 2, Text = "(And this taxing was first made when Cyrenius was governor of Syria.)" },
            new() { Number = 3, Text = "And all went to be taxed, every one into his own city." },
            new() { Number = 4, Text = "And Joseph also went up from Galilee, out of the city of Nazareth, into Judaea, unto the city of David, which is called Bethlehem; (because he was of the house and lineage of David:)" },
            new() { Number = 5, Text = "To be taxed with Mary his espoused wife, being great with child." },
            new() { Number = 6, Text = "And so it was, that, while they were there, the days were accomplished that she should be delivered." },
            new() { Number = 7, Text = "And she brought forth her firstborn son, and wrapped him in swaddling clothes, and laid him in a manger; because there was no room for them in the inn." },
            new() { Number = 8, Text = "And there were in the same country shepherds abiding in the field, keeping watch over their flock by night." },
            new() { Number = 9, Text = "And, lo, the angel of the Lord came upon them, and the glory of the Lord shone round about them: and they were sore afraid." },
            new() { Number = 10, Text = "And the angel said unto them, Fear not: for, behold, I bring you good tidings of great joy, which shall be to all people." },
            new() { Number = 11, Text = "For unto you is born this day in the city of David a Saviour, which is Christ the Lord." },
            new() { Number = 12, Text = "And this shall be a sign unto you; Ye shall find the babe wrapped in swaddling clothes, lying in a manger." },
            new() { Number = 13, Text = "And suddenly there was with the angel a multitude of the heavenly host praising God, and saying," },
            new() { Number = 14, Text = "Glory to God in the highest, and on earth peace, good will toward men." },
            new() { Number = 15, Text = "And it came to pass, as the angels were gone away from them into heaven, the shepherds said one to another, Let us now go even unto Bethlehem, and see this thing which is come to pass, which the Lord hath made known unto us." },
            new() { Number = 16, Text = "And they came with haste, and found Mary, and Joseph, and the babe lying in a manger." },
            new() { Number = 17, Text = "And when they had seen it, they made known abroad the saying which was told them concerning this child." },
            new() { Number = 18, Text = "And all they that heard it wondered at those things which were told them by the shepherds." },
            new() { Number = 19, Text = "But Mary kept all these things, and pondered them in her heart." },
            new() { Number = 20, Text = "And the shepherds returned, glorifying and praising God for all the things that they had heard and seen, as it was told them." },
        ] },
        new() { Book = "John", Chapter = 1, Verses =
        [
            new() { Number = 14, Text = "And the Word was made flesh, and dwelt among us, (and we beheld his glory, the glory as of the only begotten of the Father,) full of grace and truth." },
            new() { Number = 15, Text = "John bare witness of him, and cried, saying, This was he of whom I spake, He that cometh after me is preferred before me: for he was before me." },
            new() { Number = 16, Text = "And of his fulness have all we received, and grace for grace." },
            new() { Number = 17, Text = "For the law was given by Moses, but grace and truth came by Jesus Christ." },
        ] },
    ];

    /// <summary>Finds the chapter for a typed reference such as "jn 3:16", "Psalm 23" or "john 1". Falls back to the first chapter.</summary>
    public static (Passage passage, int? from, int? to) Find(string reference)
    {
        var q = reference.Trim().ToLowerInvariant().Replace("jn ", "john ").Replace("ps ", "psalm ").Replace("psalms", "psalm");
        var parts = q.Split(' ', 2);
        int chapter = 0; int? from = null, to = null;
        if (parts.Length == 2)
        {
            var cv = parts[1].Split(':');
            int.TryParse(cv[0], out chapter);
            if (cv.Length > 1)
            {
                var range = cv[1].Split('-', '–');
                if (int.TryParse(range[0], out var f)) from = f;
                if (range.Length > 1 && int.TryParse(range[1], out var t)) to = t;
            }
        }
        var p = All.FirstOrDefault(x => x.Book.ToLowerInvariant().StartsWith(parts[0]) && (chapter == 0 || x.Chapter == chapter))
             ?? All.FirstOrDefault(x => x.Book.ToLowerInvariant().StartsWith(parts[0])) ?? All[0];
        return (p, from, to);
    }

    /// <summary>
    /// The passage a search query names, or null when the query is not a reference to a chapter the app has. Unlike
    /// <see cref="Find"/>, it never falls back to another book. Ensures: on success, verses is not empty; a reference
    /// without verses ("psalm 23") gives the whole chapter, and one verse ("jn 3:16") gives that verse.
    /// </summary>
    public static Passage? Match(string query, out List<Verse> verses)
    {
        verses = [];
        var m = System.Text.RegularExpressions.Regex.Match(query.Trim(), @"^((?:\d\s?)?[a-zA-Z]{2,})\.?\s+(\d+)(?::(\d+)(?:\s*[-–]\s*(\d+))?)?$");
        if (!m.Success) return null;
        var book = m.Groups[1].Value.ToLowerInvariant() switch { "jn" or "jhn" => "john", "ps" or "psa" or "psalms" => "psalm", var b => b };
        int chapter = int.Parse(m.Groups[2].Value);
        var p = All.FirstOrDefault(x => x.Book.StartsWith(book, StringComparison.OrdinalIgnoreCase) && x.Chapter == chapter);
        if (p is null) return null;
        int from = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : int.MinValue;
        int to = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : m.Groups[3].Success ? from : int.MaxValue;
        verses = p.Verses.Where(v => v.Number >= from && v.Number <= to).ToList();
        return verses.Count > 0 ? p : null;
    }

    /// <summary>"John 3:16–18", from the chapter and the selected verse numbers.</summary>
    public static string Reference(Passage p, IList<Verse> verses)
    {
        if (verses.Count == 0) return p.Heading;
        int a = verses.Min(v => v.Number), b = verses.Max(v => v.Number);
        return a == b ? $"{p.Heading}:{a}" : $"{p.Heading}:{a}–{b}";
    }

    public static IEnumerable<string> Suggestions(string q) =>
        All.Select(p => $"{p.Heading}:{p.Verses[0].Number}–{p.Verses[^1].Number}")
           .Where(r => q.Length == 0 || r.Contains(q, StringComparison.OrdinalIgnoreCase) || r.Split(' ')[0].StartsWith(q.Split(' ')[0], StringComparison.OrdinalIgnoreCase));
}
