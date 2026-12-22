namespace ChurchPresenter.Data;

/// <summary>One presentation in the library. The shared library browser lists these; the Show page adds them to a service.</summary>
public sealed class LibraryEntry
{
    public string Title { get; init; } = "";
    public ItemKind Kind { get; init; }
    /// <summary>Folder inside its kind, for example "Hymns" or "Christmas".</summary>
    public string Folder { get; init; } = "";
    int _slides;
    /// <summary>The slide count: one slide per part for an entry with written slides, otherwise the stored count.</summary>
    public int Slides { get => Parts.Length > 0 ? Parts.Length : _slides; init => _slides = value; }
    /// <summary>A song's words or a presentation's slides, one entry per slide, each with its group name.</summary>
    public (string Group, string Text)[] Parts { get; init; } = [];
    /// <summary>A scripture entry's passage, such as "John 3:16–21", which <see cref="Scripture.Match"/> resolves.</summary>
    public string Reference { get; init; } = "";
    public string Groups { get; init; } = "";
    public int Arrangements { get; init; } = 1;
    /// <summary>The theme slide the entry uses, as a "Theme/Slide" path that <see cref="ThemeCatalog.Find"/> resolves.</summary>
    public string Theme { get; init; } = "";
    public string ThemeText => Theme.Replace("/", " · ");
    public string Modified { get; init; } = "";
    public string[] UsedIn { get; init; } = [];

    public string KindName => Kind switch { ItemKind.Song => "Song", ItemKind.Scripture => "Scripture", ItemKind.Media => "Media", _ => Folder.Length > 0 ? Folder.TrimEnd('s') : "Presentation" };
    public string Glyph => Kind switch { ItemKind.Song => "", ItemKind.Scripture => "", _ => "" };
    public string SlidesText => Slides == 1 ? "1 slide" : $"{Slides} slides";
    public string Detail => Kind == ItemKind.Song ? $"{Groups} · {Arrangements} arrangement{(Arrangements == 1 ? "" : "s")}" : SlidesText;
    public string UsedInText => UsedIn.Length == 0 ? "Not in a service" : string.Join(", ", UsedIn);
}

public static class Library
{
    public const string SectionName = "Library";
    static readonly Dictionary<LibraryEntry, ServiceItem> _opened = [];

    /// <summary>
    /// The editable item for a library entry that is not in the service. Ensures: the same entry gives the same item, so its
    /// tab and its edits stay until it is added to a service.
    /// </summary>
    public static ServiceItem Open(LibraryEntry e)
    {
        if (!_opened.TryGetValue(e, out var item)) _opened[e] = item = LiveState.FromLibrary(e, SectionName);
        return item;
    }

    static readonly Dictionary<LibraryEntry, ServiceItem> _looks = [];

    /// <summary>
    /// An item to draw a library entry with. Ensures: an entry that was opened shows its edits, and looking at another
    /// entry does not open it.
    /// </summary>
    public static ServiceItem Look(LibraryEntry e)
    {
        if (_opened.TryGetValue(e, out var item)) return item;
        if (!_looks.TryGetValue(e, out item)) _looks[e] = item = LiveState.FromLibrary(e, SectionName);
        return item;
    }

    /// <summary>True for an item opened from the library that is not in the service.</summary>
    public static bool IsOpened(ServiceItem item) => _opened.ContainsValue(item);

    /// <summary>Lets go of an opened item once it joins the service; Reopen puts it back when that is undone.</summary>
    public static void Release(ServiceItem item)
    {
        foreach (var k in _opened.Where(p => ReferenceEquals(p.Value, item)).Select(p => p.Key).ToList()) _opened.Remove(k);
    }

    public static void Reopen(LibraryEntry e, ServiceItem item) => _opened[e] = item;

    public static LibraryEntry? EntryOf(ServiceItem item) => _opened.FirstOrDefault(p => ReferenceEquals(p.Value, item)).Key;

    public static readonly string[] Services = ["Sunday 9:00 · Dec 20", "Sunday 11:00 · Dec 20", "Christmas Eve · Dec 24"];

    public static List<LibraryEntry> All { get; } =
    [
        new() { Title = "Amazing Grace", Kind = ItemKind.Song, Folder = "Hymns", Groups = "V1 V2 V3 E", Arrangements = 3, Theme = "Worship/Lyrics full", Modified = "Dec 14", UsedIn = ["Sunday 9:00", "Sunday 11:00"],
            Parts = [("Verse 1", "Amazing grace, how sweet the sound\nThat saved a wretch like me"), ("Verse 1", "I once was lost, but now am found\nWas blind, but now I see"),
                      ("Verse 2", "'Twas grace that taught my heart to fear\nAnd grace my fears relieved"), ("Verse 2", "How precious did that grace appear\nThe hour I first believed"),
                      ("Verse 3", "Through many dangers, toils and snares\nI have already come"), ("Verse 3", "'Tis grace hath brought me safe thus far\nAnd grace will lead me home"),
                      ("Ending", "The earth shall soon dissolve like snow\nThe sun forbear to shine"), ("Ending", "But God, who called me here below\nWill be forever mine")] },
        new() { Title = "Be Thou My Vision", Kind = ItemKind.Song, Folder = "Hymns", Groups = "V1 V2 V3 V4", Theme = "Clean/Lyrics full", Modified = "Nov 9",
            Parts = [("Verse 1", "Be Thou my vision, O Lord of my heart\nNaught be all else to me, save that Thou art"), ("Verse 1", "Thou my best thought, by day or by night\nWaking or sleeping, Thy presence my light"),
                      ("Verse 2", "Be Thou my wisdom, and Thou my true word\nI ever with Thee and Thou with me, Lord"), ("Verse 2", "Thou my great Father, I Thy true son\nThou in me dwelling, and I with Thee one"),
                      ("Verse 3", "Riches I heed not, nor man's empty praise\nThou mine inheritance, now and always"), ("Verse 3", "Thou and Thou only, first in my heart\nHigh King of heaven, my treasure Thou art"),
                      ("Verse 4", "High King of heaven, my victory won\nMay I reach heaven's joys, O bright heaven's Sun"), ("Verse 4", "Heart of my own heart, whatever befall\nStill be my vision, O Ruler of all")] },
        new() { Title = "Come Thou Fount", Kind = ItemKind.Song, Folder = "Hymns", Groups = "V1 V2 V3", Arrangements = 2, Theme = "Clean/Lyrics full", Modified = "Oct 19",
            Parts = [("Verse 1", "Come, Thou Fount of every blessing\nTune my heart to sing Thy grace\nStreams of mercy, never ceasing\nCall for songs of loudest praise"),
                      ("Verse 1", "Teach me some melodious sonnet\nSung by flaming tongues above\nPraise the mount! I'm fixed upon it\nMount of Thy redeeming love"),
                      ("Verse 2", "Here I raise mine Ebenezer\nHither by Thy help I'm come\nAnd I hope, by Thy good pleasure\nSafely to arrive at home"),
                      ("Verse 2", "Jesus sought me when a stranger\nWandering from the fold of God\nHe, to rescue me from danger\nInterposed His precious blood"),
                      ("Verse 3", "O to grace how great a debtor\nDaily I'm constrained to be!\nLet Thy goodness, like a fetter\nBind my wandering heart to Thee"),
                      ("Verse 3", "Prone to wander, Lord, I feel it\nProne to leave the God I love\nHere's my heart, O take and seal it\nSeal it for Thy courts above")] },
        new() { Title = "Doxology", Kind = ItemKind.Song, Folder = "Hymns", Groups = "V", Theme = "Clean/Lyrics full", Modified = "Sep 7", UsedIn = ["Sunday 9:00", "Sunday 11:00"],
            Parts = [("Verse", "Praise God, from whom all blessings flow\nPraise Him, all creatures here below"), ("Verse", "Praise Him above, ye heavenly host\nPraise Father, Son, and Holy Ghost")] },
        new() { Title = "Holy, Holy, Holy", Kind = ItemKind.Song, Folder = "Hymns", Groups = "V1 V2", Theme = "Clean/Lyrics full", Modified = "Nov 2", UsedIn = ["Sunday 9:00"],
            Parts = [("Verse 1", "Holy, holy, holy! Lord God Almighty!\nEarly in the morning our song shall rise to Thee"), ("Verse 1", "Holy, holy, holy! Merciful and mighty!\nGod in three Persons, blessed Trinity!"),
                      ("Verse 2", "Holy, holy, holy! All the saints adore Thee\nCasting down their golden crowns around the glassy sea"), ("Verse 2", "Cherubim and seraphim falling down before Thee\nWhich wert, and art, and evermore shalt be")] },
        new() { Title = "It Is Well with My Soul", Kind = ItemKind.Song, Folder = "Hymns", Groups = "V1 C V2", Arrangements = 2, Theme = "Worship/Lyrics lower third", Modified = "Dec 7", UsedIn = ["Sunday 9:00"],
            Parts = [("Verse 1", "When peace like a river attendeth my way\nWhen sorrows like sea billows roll"), ("Verse 1", "Whatever my lot, Thou hast taught me to say\nIt is well, it is well with my soul"),
                      ("Chorus", "It is well with my soul\nIt is well, it is well with my soul"),
                      ("Verse 2", "Though Satan should buffet, though trials should come\nLet this blest assurance control"), ("Verse 2", "That Christ has regarded my helpless estate\nAnd hath shed His own blood for my soul"),
                      ("Chorus", "It is well with my soul\nIt is well, it is well with my soul")] },
        new() { Title = "O Come, All Ye Faithful", Kind = ItemKind.Song, Folder = "Christmas", Groups = "V1 C V2", Theme = "Clean/Lyrics lower third", Modified = "Dec 1", UsedIn = ["Christmas Eve"],
            Parts = [("Verse 1", "O come, all ye faithful\nJoyful and triumphant"), ("Verse 1", "O come ye, O come ye to Bethlehem\nCome and behold Him, born the King of angels"),
                      ("Chorus", "O come, let us adore Him\nO come, let us adore Him"), ("Chorus", "O come, let us adore Him\nChrist the Lord"),
                      ("Verse 2", "Sing, choirs of angels\nSing in exultation"), ("Verse 2", "Sing, all ye citizens of heaven above\nGlory to God in the highest")] },
        new() { Title = "Silent Night", Kind = ItemKind.Song, Folder = "Christmas", Groups = "V1 V2 V3", Theme = "Clean/Lyrics full", Modified = "Dec 1", UsedIn = ["Christmas Eve"],
            Parts = [("Verse 1", "Silent night, holy night\nAll is calm, all is bright\nRound yon virgin mother and child\nHoly infant so tender and mild"), ("Verse 1", "Sleep in heavenly peace\nSleep in heavenly peace"),
                      ("Verse 2", "Silent night, holy night\nShepherds quake at the sight\nGlories stream from heaven afar\nHeavenly hosts sing Alleluia"), ("Verse 2", "Christ the Saviour is born\nChrist the Saviour is born"),
                      ("Verse 3", "Silent night, holy night\nSon of God, love's pure light\nRadiant beams from Thy holy face\nWith the dawn of redeeming grace"), ("Verse 3", "Jesus, Lord, at Thy birth\nJesus, Lord, at Thy birth")] },
        new() { Title = "Joy to the World", Kind = ItemKind.Song, Folder = "Christmas", Groups = "V1 V2 V3 V4", Theme = "Worship/Lyrics full", Modified = "Nov 30", UsedIn = ["Christmas Eve"],
            Parts = [("Verse 1", "Joy to the world! The Lord is come\nLet earth receive her King"), ("Verse 1", "Let every heart prepare Him room\nAnd heaven and nature sing"),
                      ("Verse 2", "Joy to the earth! The Saviour reigns\nLet men their songs employ"), ("Verse 2", "While fields and floods, rocks, hills and plains\nRepeat the sounding joy"),
                      ("Verse 3", "No more let sins and sorrows grow\nNor thorns infest the ground"), ("Verse 3", "He comes to make His blessings flow\nFar as the curse is found"),
                      ("Verse 4", "He rules the world with truth and grace\nAnd makes the nations prove"), ("Verse 4", "The glories of His righteousness\nAnd wonders of His love")] },
        new() { Title = "Jesus Loves Me", Kind = ItemKind.Song, Folder = "Kids", Groups = "V C", Theme = "Worship/Lyrics full", Modified = "Aug 3",
            Parts = [("Verse", "Jesus loves me! This I know\nFor the Bible tells me so"), ("Verse", "Little ones to Him belong\nThey are weak, but He is strong"),
                      ("Chorus", "Yes, Jesus loves me!\nYes, Jesus loves me!"), ("Chorus", "Yes, Jesus loves me!\nThe Bible tells me so")] },
        new() { Title = "Sermon: Grace Upon Grace", Kind = ItemKind.Presentation, Folder = "Sermons", Theme = "Worship/Sermon title", Modified = "Thursday", UsedIn = ["Sunday 9:00", "Sunday 11:00"],
            Parts = [("Title", "Grace Upon Grace"), ("Text", "John 1:16"), ("Point 1", "1. Grace finds us"), ("Point 2", "2. Grace frees us"), ("Point 3", "3. Grace forms us"), ("Close", "Grace upon grace,\nevery day")] },
        new() { Title = "Sermon: The Word Became Flesh", Kind = ItemKind.Presentation, Folder = "Sermons", Theme = "Worship/Sermon title", Modified = "Dec 10", UsedIn = ["Christmas Eve"],
            Parts = [("Title", "The Word Became Flesh"), ("Text", "John 1:1–14"),
                     ("Scripture", "And the Word was made flesh, and dwelt among us, (and we beheld his glory, the glory as of the only begotten of the Father,) full of grace and truth.\nJohn 1:14 (KJV)"),
                     ("Intro", "God did not stay far away"),
                     ("Point 1", "1. The Word was with God"), ("Point 1", "In the beginning was the Word, and the Word was with God, and the Word was God.\nJohn 1:1 (KJV)"),
                     ("Point 2", "2. The Word became flesh"), ("Point 2", "He came unto his own, and his own received him not.\nJohn 1:11 (KJV)"),
                     ("Point 3", "3. The Word dwelt among us"), ("Point 3", "\"Dwelt\" means \"pitched his tent\"\nGod moved into the neighborhood"),
                     ("Point 4", "4. We beheld his glory"),
                     ("Response", "Where is God making his home\nin you this Christmas?"),
                     ("Close", "Full of grace and truth"), ("Prayer", "Let us pray")] },
        new() { Title = "Sermon: Rooted", Kind = ItemKind.Presentation, Folder = "Sermons", Theme = "Worship/Sermon title", Modified = "Nov 23",
            Parts = [("Title", "Rooted"), ("Title", "Growing deep in Christ"), ("Text", "Colossians 2:6–7"),
                     ("Scripture", "As ye have therefore received Christ Jesus the Lord, so walk ye in him:\nColossians 2:6 (KJV)"),
                     ("Scripture", "Rooted and built up in him, and stablished in the faith, as ye have been taught, abounding therein with thanksgiving.\nColossians 2:7 (KJV)"),
                     ("Intro", "Trees grow down\nbefore they grow up"),
                     ("Point 1", "1. Rooted in grace"), ("Point 1", "You received Christ as a gift\nYou walk with him the same way"),
                     ("Point 2", "2. Rooted in the Word"),
                     ("Point 2", "And he shall be like a tree planted by the rivers of water, that bringeth forth his fruit in his season; his leaf also shall not wither.\nPsalm 1:3 (KJV)"),
                     ("Point 3", "3. Rooted in community"), ("Point 3", "Roots hold the soil together"),
                     ("Point 4", "4. Rooted in thanksgiving"), ("Point 4", "Abounding therein with thanksgiving"),
                     ("Recap", "Grace · Word · Community · Thanksgiving"),
                     ("Response", "Where do your roots\nneed to go deeper?"),
                     ("Close", "Rooted and built up in him"), ("Prayer", "Let us pray")] },
        new() { Title = "Welcome announcements", Kind = ItemKind.Presentation, Folder = "Announcements", Slides = 6, Theme = "Worship/Announcement", Modified = "Yesterday", UsedIn = ["Sunday 9:00", "Sunday 11:00"] },
        new() { Title = "Christmas Eve candlelight", Kind = ItemKind.Presentation, Folder = "Announcements", Slides = 24, Theme = "Worship/Announcement", Modified = "Draft", UsedIn = ["Christmas Eve"] },
        new() { Title = "Baptism Sunday order", Kind = ItemKind.Presentation, Folder = "Announcements", Slides = 9, Theme = "Worship/Announcement", Modified = "Nov 30" },
        new() { Title = "John 3:16–21 (KJV)", Kind = ItemKind.Scripture, Folder = "Scripture", Reference = "John 3:16–21", Slides = 6, Theme = "Worship/Scripture", Modified = "Dec 18", UsedIn = ["Sunday 9:00"] },
        new() { Title = "Luke 2:1–20 (KJV)", Kind = ItemKind.Scripture, Folder = "Scripture", Reference = "Luke 2:1–20", Slides = 20, Theme = "Worship/Scripture", Modified = "Dec 16", UsedIn = ["Christmas Eve"] },
    ];
}
