namespace ChurchPresenter.Data;

/// <summary>One presentation in the library. The Library page manages these; the Show page only adds them to a service.</summary>
public sealed class LibraryEntry
{
    public string Title { get; init; } = "";
    public ItemKind Kind { get; init; }
    /// <summary>Folder inside its kind, for example "Hymns" or "Christmas".</summary>
    public string Folder { get; init; } = "";
    public int Slides { get; init; }
    public string Groups { get; init; } = "";
    public int Arrangements { get; init; } = 1;
    public string Theme { get; init; } = "";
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
        new() { Title = "Amazing Grace", Kind = ItemKind.Song, Folder = "Hymns", Slides = 8, Groups = "V1 V2 V3 E", Arrangements = 3, Theme = "Lyrics full", Modified = "Dec 14", UsedIn = ["Sunday 9:00", "Sunday 11:00"] },
        new() { Title = "Be Thou My Vision", Kind = ItemKind.Song, Folder = "Hymns", Slides = 8, Groups = "V1 V2 V3 V4", Theme = "Hymn classic", Modified = "Nov 9" },
        new() { Title = "Come Thou Fount", Kind = ItemKind.Song, Folder = "Hymns", Slides = 6, Groups = "V1 V2 V3", Arrangements = 2, Theme = "Hymn classic", Modified = "Oct 19" },
        new() { Title = "Doxology", Kind = ItemKind.Song, Folder = "Hymns", Slides = 2, Groups = "V", Theme = "Hymn classic", Modified = "Sep 7", UsedIn = ["Sunday 9:00", "Sunday 11:00"] },
        new() { Title = "Holy, Holy, Holy", Kind = ItemKind.Song, Folder = "Hymns", Slides = 4, Groups = "V1 V2", Theme = "Hymn classic", Modified = "Nov 2", UsedIn = ["Sunday 9:00"] },
        new() { Title = "It Is Well with My Soul", Kind = ItemKind.Song, Folder = "Hymns", Slides = 6, Groups = "V1 C V2", Arrangements = 2, Theme = "Lyrics lower third", Modified = "Dec 7", UsedIn = ["Sunday 9:00"] },
        new() { Title = "O Come, All Ye Faithful", Kind = ItemKind.Song, Folder = "Christmas", Slides = 6, Groups = "V1 V2 C", Theme = "Christmas lights", Modified = "Dec 1", UsedIn = ["Christmas Eve"] },
        new() { Title = "Silent Night", Kind = ItemKind.Song, Folder = "Christmas", Slides = 6, Groups = "V1 V2 V3", Theme = "Candlelight", Modified = "Dec 1", UsedIn = ["Christmas Eve"] },
        new() { Title = "Joy to the World", Kind = ItemKind.Song, Folder = "Christmas", Slides = 8, Groups = "V1 V2 V3 V4", Theme = "Christmas lights", Modified = "Nov 30", UsedIn = ["Christmas Eve"] },
        new() { Title = "Jesus Loves Me", Kind = ItemKind.Song, Folder = "Kids", Slides = 4, Groups = "V C", Theme = "Kids bright", Modified = "Aug 3" },
        new() { Title = "Sermon: Grace Upon Grace", Kind = ItemKind.Presentation, Folder = "Sermons", Slides = 6, Theme = "Sermon clean", Modified = "Thursday", UsedIn = ["Sunday 9:00", "Sunday 11:00"] },
        new() { Title = "Sermon: The Word Became Flesh", Kind = ItemKind.Presentation, Folder = "Sermons", Slides = 14, Theme = "Sermon clean", Modified = "Dec 10", UsedIn = ["Christmas Eve"] },
        new() { Title = "Sermon: Rooted", Kind = ItemKind.Presentation, Folder = "Sermons", Slides = 18, Theme = "Sermon clean", Modified = "Nov 23" },
        new() { Title = "Welcome announcements", Kind = ItemKind.Presentation, Folder = "Announcements", Slides = 6, Theme = "Announcements", Modified = "Yesterday", UsedIn = ["Sunday 9:00", "Sunday 11:00"] },
        new() { Title = "Christmas Eve candlelight", Kind = ItemKind.Presentation, Folder = "Announcements", Slides = 24, Theme = "Candlelight", Modified = "Draft", UsedIn = ["Christmas Eve"] },
        new() { Title = "Baptism Sunday order", Kind = ItemKind.Presentation, Folder = "Announcements", Slides = 9, Theme = "Announcements", Modified = "Nov 30" },
        new() { Title = "John 3:16–21 (KJV)", Kind = ItemKind.Scripture, Folder = "Scripture", Slides = 6, Theme = "Scripture", Modified = "Dec 18", UsedIn = ["Sunday 9:00"] },
        new() { Title = "Luke 2:1–20 (KJV)", Kind = ItemKind.Scripture, Folder = "Scripture", Slides = 20, Theme = "Scripture", Modified = "Dec 16", UsedIn = ["Christmas Eve"] },
    ];
}
