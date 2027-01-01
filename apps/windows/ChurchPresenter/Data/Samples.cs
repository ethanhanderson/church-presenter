using ChurchPresenter.Storage;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>
/// What a library starts with, and dummy content to try the app with: public-domain hymns, KJV text and made-up names. The design
/// scenarios show both without a library.
/// </summary>
static class Samples
{
    sealed class Item
    {
        public string Title { get; init; } = "";
        public ItemKind Kind { get; init; }
        public string Folder { get; init; } = "";
        public string Theme { get; init; } = "";
        /// <summary>One entry for each slide, with its group.</summary>
        public (string Group, string Text)[] Parts { get; init; } = [];
        /// <summary>The passage of a scripture item, which <see cref="Scripture.Match"/> resolves.</summary>
        public string Reference { get; init; } = "";
    }

    static readonly Item[] Items =
    [
        new() { Title = "Amazing Grace", Kind = ItemKind.Song, Folder = "Hymns", Theme = "Worship/Lyrics full",
            Parts = [("Verse 1", "Amazing grace, how sweet the sound\nThat saved a wretch like me"), ("Verse 1", "I once was lost, but now am found\nWas blind, but now I see"),
                      ("Verse 2", "'Twas grace that taught my heart to fear\nAnd grace my fears relieved"), ("Verse 2", "How precious did that grace appear\nThe hour I first believed"),
                      ("Verse 3", "Through many dangers, toils and snares\nI have already come"), ("Verse 3", "'Tis grace hath brought me safe thus far\nAnd grace will lead me home"),
                      ("Ending", "The earth shall soon dissolve like snow\nThe sun forbear to shine"), ("Ending", "But God, who called me here below\nWill be forever mine")] },
        new() { Title = "Be Thou My Vision", Kind = ItemKind.Song, Folder = "Hymns", Theme = "Clean/Lyrics full",
            Parts = [("Verse 1", "Be Thou my vision, O Lord of my heart\nNaught be all else to me, save that Thou art"), ("Verse 1", "Thou my best thought, by day or by night\nWaking or sleeping, Thy presence my light"),
                      ("Verse 2", "Be Thou my wisdom, and Thou my true word\nI ever with Thee and Thou with me, Lord"), ("Verse 2", "Thou my great Father, I Thy true son\nThou in me dwelling, and I with Thee one"),
                      ("Verse 3", "Riches I heed not, nor man's empty praise\nThou mine inheritance, now and always"), ("Verse 3", "Thou and Thou only, first in my heart\nHigh King of heaven, my treasure Thou art"),
                      ("Verse 4", "High King of heaven, my victory won\nMay I reach heaven's joys, O bright heaven's Sun"), ("Verse 4", "Heart of my own heart, whatever befall\nStill be my vision, O Ruler of all")] },
        new() { Title = "Come Thou Fount", Kind = ItemKind.Song, Folder = "Hymns", Theme = "Clean/Lyrics full",
            Parts = [("Verse 1", "Come, Thou Fount of every blessing\nTune my heart to sing Thy grace\nStreams of mercy, never ceasing\nCall for songs of loudest praise"),
                      ("Verse 1", "Teach me some melodious sonnet\nSung by flaming tongues above\nPraise the mount! I'm fixed upon it\nMount of Thy redeeming love"),
                      ("Verse 2", "Here I raise mine Ebenezer\nHither by Thy help I'm come\nAnd I hope, by Thy good pleasure\nSafely to arrive at home"),
                      ("Verse 2", "Jesus sought me when a stranger\nWandering from the fold of God\nHe, to rescue me from danger\nInterposed His precious blood"),
                      ("Verse 3", "O to grace how great a debtor\nDaily I'm constrained to be!\nLet Thy goodness, like a fetter\nBind my wandering heart to Thee"),
                      ("Verse 3", "Prone to wander, Lord, I feel it\nProne to leave the God I love\nHere's my heart, O take and seal it\nSeal it for Thy courts above")] },
        new() { Title = "Doxology", Kind = ItemKind.Song, Folder = "Hymns", Theme = "Clean/Lyrics full",
            Parts = [("Verse", "Praise God, from whom all blessings flow\nPraise Him, all creatures here below"), ("Verse", "Praise Him above, ye heavenly host\nPraise Father, Son, and Holy Ghost")] },
        new() { Title = "Holy, Holy, Holy", Kind = ItemKind.Song, Folder = "Hymns", Theme = "Clean/Lyrics full",
            Parts = [("Verse 1", "Holy, holy, holy! Lord God Almighty!\nEarly in the morning our song shall rise to Thee"), ("Verse 1", "Holy, holy, holy! Merciful and mighty!\nGod in three Persons, blessed Trinity!"),
                      ("Verse 2", "Holy, holy, holy! All the saints adore Thee\nCasting down their golden crowns around the glassy sea"), ("Verse 2", "Cherubim and seraphim falling down before Thee\nWhich wert, and art, and evermore shalt be")] },
        new() { Title = "It Is Well with My Soul", Kind = ItemKind.Song, Folder = "Hymns", Theme = "Worship/Lyrics lower third",
            Parts = [("Verse 1", "When peace like a river attendeth my way\nWhen sorrows like sea billows roll"), ("Verse 1", "Whatever my lot, Thou hast taught me to say\nIt is well, it is well with my soul"),
                      ("Chorus", "It is well with my soul\nIt is well, it is well with my soul"),
                      ("Verse 2", "Though Satan should buffet, though trials should come\nLet this blest assurance control"), ("Verse 2", "That Christ has regarded my helpless estate\nAnd hath shed His own blood for my soul"),
                      ("Chorus", "It is well with my soul\nIt is well, it is well with my soul")] },
        new() { Title = "O Come, All Ye Faithful", Kind = ItemKind.Song, Folder = "Christmas", Theme = "Clean/Lyrics lower third",
            Parts = [("Verse 1", "O come, all ye faithful\nJoyful and triumphant"), ("Verse 1", "O come ye, O come ye to Bethlehem\nCome and behold Him, born the King of angels"),
                      ("Chorus", "O come, let us adore Him\nO come, let us adore Him"), ("Chorus", "O come, let us adore Him\nChrist the Lord"),
                      ("Verse 2", "Sing, choirs of angels\nSing in exultation"), ("Verse 2", "Sing, all ye citizens of heaven above\nGlory to God in the highest")] },
        new() { Title = "Silent Night", Kind = ItemKind.Song, Folder = "Christmas", Theme = "Clean/Lyrics full",
            Parts = [("Verse 1", "Silent night, holy night\nAll is calm, all is bright\nRound yon virgin mother and child\nHoly infant so tender and mild"), ("Verse 1", "Sleep in heavenly peace\nSleep in heavenly peace"),
                      ("Verse 2", "Silent night, holy night\nShepherds quake at the sight\nGlories stream from heaven afar\nHeavenly hosts sing Alleluia"), ("Verse 2", "Christ the Saviour is born\nChrist the Saviour is born"),
                      ("Verse 3", "Silent night, holy night\nSon of God, love's pure light\nRadiant beams from Thy holy face\nWith the dawn of redeeming grace"), ("Verse 3", "Jesus, Lord, at Thy birth\nJesus, Lord, at Thy birth")] },
        new() { Title = "Joy to the World", Kind = ItemKind.Song, Folder = "Christmas", Theme = "Worship/Lyrics full",
            Parts = [("Verse 1", "Joy to the world! The Lord is come\nLet earth receive her King"), ("Verse 1", "Let every heart prepare Him room\nAnd heaven and nature sing"),
                      ("Verse 2", "Joy to the earth! The Saviour reigns\nLet men their songs employ"), ("Verse 2", "While fields and floods, rocks, hills and plains\nRepeat the sounding joy"),
                      ("Verse 3", "No more let sins and sorrows grow\nNor thorns infest the ground"), ("Verse 3", "He comes to make His blessings flow\nFar as the curse is found"),
                      ("Verse 4", "He rules the world with truth and grace\nAnd makes the nations prove"), ("Verse 4", "The glories of His righteousness\nAnd wonders of His love")] },
        new() { Title = "Jesus Loves Me", Kind = ItemKind.Song, Folder = "Kids", Theme = "Worship/Lyrics full",
            Parts = [("Verse", "Jesus loves me! This I know\nFor the Bible tells me so"), ("Verse", "Little ones to Him belong\nThey are weak, but He is strong"),
                      ("Chorus", "Yes, Jesus loves me!\nYes, Jesus loves me!"), ("Chorus", "Yes, Jesus loves me!\nThe Bible tells me so")] },
        new() { Title = "Sermon: Grace Upon Grace", Kind = ItemKind.Presentation, Folder = "Sermons", Theme = "Worship/Sermon title",
            Parts = [("Title", "Grace Upon Grace"), ("Text", "John 1:16"), ("Point 1", "1. Grace finds us"), ("Point 2", "2. Grace frees us"), ("Point 3", "3. Grace forms us"), ("Close", "Grace upon grace,\nevery day")] },
        new() { Title = "Sermon: The Word Became Flesh", Kind = ItemKind.Presentation, Folder = "Sermons", Theme = "Worship/Sermon title",
            Parts = [("Title", "The Word Became Flesh"), ("Text", "John 1:1–14"),
                     ("Scripture", "And the Word was made flesh, and dwelt among us, (and we beheld his glory, the glory as of the only begotten of the Father,) full of grace and truth.\nJohn 1:14 (KJV)"),
                     ("Intro", "God did not stay far away"),
                     ("Point 1", "1. The Word was with God"), ("Point 1", "In the beginning was the Word, and the Word was with God, and the Word was God.\nJohn 1:1 (KJV)"),
                     ("Point 2", "2. The Word became flesh"), ("Point 2", "He came unto his own, and his own received him not.\nJohn 1:11 (KJV)"),
                     ("Point 3", "3. The Word dwelt among us"), ("Point 3", "\"Dwelt\" means \"pitched his tent\"\nGod moved into the neighborhood"),
                     ("Point 4", "4. We beheld his glory"),
                     ("Response", "Where is God making his home\nin you this Christmas?"),
                     ("Close", "Full of grace and truth"), ("Prayer", "Let us pray")] },
        new() { Title = "Sermon: Rooted", Kind = ItemKind.Presentation, Folder = "Sermons", Theme = "Worship/Sermon title",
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
        new() { Title = "Welcome announcements", Kind = ItemKind.Presentation, Folder = "Announcements", Theme = "Worship/Announcement",
            Parts = [("Welcome", "Welcome to\nNorth City Bible Fellowship"), ("Christmas Eve", "Christmas Eve candlelight\nDecember 24 · 6 pm"), ("Kids", "Kids check-in opens at 8:40\nin the west wing"),
                     ("Serve", "Serve team sign-ups\nin the lobby after service"), ("Giving", "Give online\nScan the QR or text GIVE"), ("Next steps", "Next steps class\nSunday, January 11")] },
        new() { Title = "Christmas Eve candlelight", Kind = ItemKind.Presentation, Folder = "Announcements", Theme = "Worship/Announcement",
            Parts = [("Welcome", "Christmas Eve candlelight\nMerry Christmas"), ("Candles", "Take a candle\nfrom the basket at the door"), ("Kids", "Children stay with us tonight"), ("Lighting", "Light your candle\nfrom the person beside you"), ("Close", "Go in peace\nChrist is born")] },
        new() { Title = "Baptism Sunday order", Kind = ItemKind.Presentation, Folder = "Announcements", Theme = "Worship/Announcement",
            Parts = [("Welcome", "Baptism Sunday"), ("Text", "Buried with him in baptism,\nwherein also ye are risen with him\nColossians 2:12 (KJV)"), ("Invite", "Families may come forward\nto the west side"), ("Close", "Rejoice with those who rejoice")] },
        new() { Title = "John 3:16–21 (KJV)", Kind = ItemKind.Scripture, Folder = "Scripture", Reference = "John 3:16–21", Theme = "Worship/Scripture" },
        new() { Title = "Luke 2:1–20 (KJV)", Kind = ItemKind.Scripture, Folder = "Scripture", Reference = "Luke 2:1–20", Theme = "Worship/Scripture" },
    ];

    static Color C(uint rgb) => Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    /// <summary>The sample folders keep one id each, so a first start that was cut off does not make them twice.</summary>
    static StoredFolder Folder(FolderKind kind, string name, int order) =>
        new() { Id = new Guid(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes($"{kind}/{name}"))), Kind = kind, Name = name, Order = order };

    static void AddFolders()
    {
        foreach (var (kind, names) in new[]
        {
            (FolderKind.Presentations, (string[])["Hymns", "Christmas", "Kids", "Sermons", "Announcements", "Scripture"]),
            (FolderKind.Media, ["Backgrounds", "Countdowns", "Videos"]),
            (FolderKind.Audio, ["Pre-service", "Walk-in and out", "Sound effects"]),
        })
            for (int i = 0; i < names.Length; i++)
                if (FolderId(kind, names[i]) is null) Library.Folders.Add(Folder(kind, names[i], i));
    }

    static Guid? FolderId(FolderKind kind, string name) => Library.Folders.FirstOrDefault(f => f.Kind == kind && f.Name == name)?.Id;

    // ---- Media ----

    /// <summary>The small media files that come with the app, for a new library.</summary>
    static readonly (string File, FolderKind Kind, string Folder, string Detail, bool Loop)[] Files =
    [
        ("Clouds loop.mp4", FolderKind.Media, "Backgrounds", "", true),
        ("Bokeh lights loop.mp4", FolderKind.Media, "Backgrounds", "", true),
        ("Mountain dusk.jpg", FolderKind.Media, "Backgrounds", "", false),
        ("Countdown 5 min.mp4", FolderKind.Media, "Countdowns", "", false),
        ("Welcome bumper.mp4", FolderKind.Media, "Videos", "", false),
        ("Walk-in pad (C major).m4a", FolderKind.Audio, "Walk-in and out", "Ambient pad", true),
        ("Doxology intro.m4a", FolderKind.Audio, "Pre-service", "Piano", false),
        ("Countdown riser.m4a", FolderKind.Audio, "Sound effects", "Sound effect", false),
        ("Soft chime.m4a", FolderKind.Audio, "Sound effects", "Sound effect", false),
    ];

    /// <summary>
    /// Fills a new library: the media files first, then all content in one save. A start that is cut off in between runs this
    /// again, and a file that is already in is not added twice.
    /// </summary>
    public static void Seed(LibraryStore store, MediaStore media)
    {
        AppLibrary.Read(() => { LiveState.Current.Reset(); AddFolders(); });
        AddFolderRows(store);
        FilesFor(store, media)();
        AppLibrary.Read(() => { MediaBin.Reload(); Fill(LiveState.Current, library: true, longNames: false); });
        if (!AppLibrary.SaveNow()) throw new IOException(AppLibrary.SaveError);
    }

    /// <summary>Fills a new library with only what every church needs: themes, groups, looks and layouts, and one empty service. New presentations start with the first theme.</summary>
    public static void SeedEmpty()
    {
        AppLibrary.Read(ShowEmpty);
        if (!AppLibrary.SaveNow()) throw new IOException(AppLibrary.SaveError);
    }
    const string EmptyService = "New service";

    /// <summary>Shows what a new library has. Without a library, nothing of it is saved.</summary>
    public static void ShowEmpty()
    {
        LiveState.Current.Reset();
        if (AppLibrary.Store is null) MediaBin.Show([]); else MediaBin.Reload();
        FillStart(LiveState.Current);
        ThemeCatalog.All[0].ForNew = true;
        Plans.All.Add(new() { Name = EmptyService, Date = AppLibrary.NextSunday(), IsCurrent = true, Sections = [new("Service", [])] });
        if (AppLibrary.Store is null) LiveState.Current.StartLibrary(Plans.Current); else LiveState.Current.FillService(Plans.Current);
    }

    /// <summary>
    /// Adds the samples to the open library, next to what is there, and returns the service to open. Nothing is taken away but an empty service that
    /// the app made itself. Requires: <see cref="AppLibrary.IsOpen"/>. The caller saves, and then reads the library again.
    /// </summary>
    public static async Task<ServicePlan> AddAsync(LibraryStore store, MediaStore media)
    {
        AppLibrary.ReadCurrentPlan(); // Another service opens below, and the running order is only in the live state until then.
        AddFolders();
        AddFolderRows(store);
        await Task.Run(FilesFor(store, media));
        if (AppLibrary.Store != store || !AppLibrary.IsOpen) throw new IOException("The library closed.");
        MediaBin.Reload();
        if (Plans.Current is { Name: EmptyService } own && own.Sections.All(s => s.Items.Length == 0)) Plans.All.Remove(own);
        var next = FillSamples(LiveState.Current, library: true, longNames: false);
        foreach (var p in Plans.All) p.IsCurrent = p == next;
        LiveState.Current.FillService(next);
        return next;
    }

    /// <summary>A media file names its folder, so the folders have to be in the database first.</summary>
    static void AddFolderRows(LibraryStore store)
    {
        var folders = Library.Folders.Select(f => new StoredFolder { Id = f.Id, Kind = f.Kind, Name = f.Name, Order = f.Order }).ToList();
        store.Write(db => { foreach (var f in folders) if (db.Folders.Find(f.Id) is null) db.Folders.Add(f); });
    }

    /// <summary>The work that copies the media files into the library. It can run on any thread.</summary>
    static Action FilesFor(LibraryStore store, MediaStore media)
    {
        var files = Files.Select(f => (f.File, Folder: FolderId(f.Kind, f.Folder), f.Detail, f.Loop)).ToList();
        return () =>
        {
            var known = store.Read(db => db.Cues.Select(c => c.Name).ToHashSet());
            foreach (var (file, folder, detail, loop) in files)
            {
                var source = Path.Combine(AppContext.BaseDirectory, "Assets", "Samples", file);
                if (known.Contains(Path.GetFileNameWithoutExtension(file)) || !File.Exists(source)) continue;
                media.Import(source, folder, probe: f => MediaProbe.Read(f, store.Paths, out _), setUp: c => { c.Detail = detail; c.AtEnd = loop ? EndAction.Loop : EndAction.Hold; });
            }
        };
    }

    /// <summary>The bins of a design scenario: names, lengths and colors with no files behind them.</summary>
    static List<BinItem> Bins()
    {
        BinItem M(string name, string folder, MediaKind kind, double seconds, bool loop, int height, uint a, uint b, string picture = "", bool missing = false, string input = "") => new()
        {
            Name = name, FolderId = FolderId(FolderKind.Media, folder), Kind = kind, FileSeconds = seconds, AtEnd = loop ? EndAction.Loop : EndAction.Hold, Width = height * 16 / 9, Height = height,
            TintA = C(a), TintB = C(b), Picture = picture, IsMissing = missing, Input = input,
        };
        BinItem A(string name, string artist, string folder, double seconds, bool loop, uint a, uint b) => new()
        {
            IsAudio = true, Name = name, Detail = artist, FolderId = FolderId(FolderKind.Audio, folder), Kind = MediaKind.Audio, FileSeconds = seconds, AtEnd = loop ? EndAction.Loop : EndAction.Hold, TintA = C(a), TintB = C(b),
        };
        const MediaKind video = MediaKind.Video, image = MediaKind.Image;
        return
        [
            M("Worship loop (blue)", "Backgrounds", video, 45, true, 2160, 0x4a2a14, 0x21152b),
            M("Clouds loop", "Backgrounds", video, 30, true, 1080, 0x2c1747, 0x14233f, "Media/Clouds_Loop.jpg"),
            M("Bokeh lights loop", "Backgrounds", video, 45, true, 1080, 0x2c1747, 0x14233f, "Media/Bokeh_Lights_Loop.jpg"),
            M("Mountain dusk", "Backgrounds", image, 0, false, 1080, 0x3a3a3a, 0x151515, "Media/Mountain_Dusk.jpg"),
            M("Sunrise over the hills, slow drone", "Backgrounds", video, 150, true, 2160, 0x5c3a0e, 0x2a1f1f),
            M("Ocean slow", "Backgrounds", video, 58, true, 1080, 0x0e4a5c, 0x0f1f2a),
            M("Paper texture warm", "Backgrounds", image, 0, false, 1080, 0x5a4a36, 0x2b2218),
            M("Countdown 5 min", "Countdowns", video, 300, false, 1080, 0x1d2b53, 0x0f172a, "Media/Countdown_5min.jpg"),
            M("Countdown 10 min", "Countdowns", video, 600, false, 1080, 0x1d3b53, 0x0f1a2a),
            M("Baptism video", "Videos", video, 222, false, 1080, 0x123b33, 0x1b2238, missing: true),
            M("Welcome bumper", "Videos", video, 32, false, 1080, 0x0e3a5c, 0x2a1f4f),
            M("Missions update: Kenya", "Videos", video, 258, false, 1080, 0x4a3a14, 0x1f1a0b),
            M("Camera 1 · Pulpit", "Videos", video, 0, false, 1080, 0x262626, 0x0d0d0d, input: "NDI · signal"),
            M("Camera 2 · Wide", "Videos", video, 0, false, 1080, 0x1a1a1a, 0x0a0a0a, input: "SDI · no signal"),
            A("Fairest Lord Jesus", "Piano instrumental", "Pre-service", 321, false, 0x1e3a8a, 0x6d28d9),
            A("Crown Him with Many Crowns", "House band recording", "Pre-service", 284, false, 0x065f46, 0x1e3a8a),
            A("Abide with Me", "Piano instrumental", "Pre-service", 291, false, 0x3b82f6, 0xa855f7),
            A("Rock of Ages", "House band recording", "Pre-service", 362, false, 0x9a3412, 0x7c2d12),
            A("Doxology intro", "Piano", "Pre-service", 12, false, 0x9a3412, 0x7c2d12),
            A("Walk-in pad (C major)", "Ambient pad", "Walk-in and out", 720, true, 0x334155, 0x0f172a),
            A("Walk-out instrumental", "House band recording", "Walk-in and out", 238, true, 0x713f12, 0x292524),
            A("Countdown riser", "Sound effect", "Sound effects", 8, false, 0x52525b, 0x27272a),
            A("Soft chime", "Sound effect", "Sound effects", 2, false, 0x52525b, 0x27272a),
        ];
    }

    // ---- Content ----

    /// <summary>
    /// Puts the sample content in the empty live state and opens its service. Requires: <see cref="LiveState.Reset"/> ran, and
    /// for a library its media is in the bins. Ensures: a library gets no name of a file that it does not have.
    /// </summary>
    public static void Fill(LiveState live, bool library, bool longNames)
    {
        if (!library) { AddFolders(); MediaBin.Show(Bins()); }
        FillStart(live);
        FillSamples(live, library, longNames).IsCurrent = true;
        // A save reads the running order into the open plan, so the order has to be there before the first save.
        live.FillService(Plans.Current);
    }

    /// <summary>What every library starts with. It has no songs, no media, no backgrounds and nothing with a made-up name.</summary>
    static void FillStart(LiveState live)
    {
        foreach (var t in ThemeCatalog.Samples()) ThemeCatalog.All.Add(t);
        GroupCatalog.All.AddRange(GroupCatalog.Samples());
        LabelCatalog.All.AddRange(LabelCatalog.Samples());
        MaskCatalog.All.AddRange(MaskCatalog.Samples());
        MediaBin.ShowContent();
        StageLayout.All.AddRange(StageLayout.Samples());
        LookCatalog.All.AddRange(LookCatalog.Samples());
        foreach (var l in LookPresets.Samples()) LookPresets.All.Add(l);
        foreach (var g in ClearGroups.Seed(live.Layers)) live.ClearGroups.Add(g);
        // A ready color wash, off, for fades to black. The operator can add more layers on the Show page.
        live.AddLayer("Wash", LayerKind.Color).Opacity = 0;
    }

    /// <summary>Adds an item, unless the list has one with this name: content finds each item by its name.</summary>
    static void Join<T>(ICollection<T> list, IEnumerable<T> items) where T : IContent
    {
        foreach (var i in items) if (list.All(x => !x.Name.Equals(i.Name, StringComparison.OrdinalIgnoreCase))) list.Add(i);
    }

    /// <summary>Adds the songs, the talks, the services and all that they use. Returns the service of next Sunday. Requires: the library has its start.</summary>
    static ServicePlan FillSamples(LiveState live, bool library, bool longNames)
    {
        Join(PropCatalog.All, PropCatalog.Samples());
        Join(VideoInputs.All, VideoInputs.Samples());
        Join(ShaderCatalog.All, ShaderCatalog.Samples());
        MediaBin.ShowContent();
        FillTimersAndMessages(live, library);
        foreach (var list in new AudioPlaylist[]
        {
            new("Pre-service", "Fairest Lord Jesus", "Crown Him with Many Crowns", "Abide with Me", "Rock of Ages", "Doxology intro"),
            new("Walk-in and out", "Walk-in pad (C major)", "Walk-out instrumental"),
            new("Sound effects", "Countdown riser", "Soft chime"),
        })
        {
            foreach (var gone in list.Tracks.Where(t => SourceCatalog.Find(t) is null).ToList()) list.Tracks.Remove(gone);
            Join(live.Playlists, new[] { list });
        }
        foreach (var name in new[] { "Service flow", "Logic" }) if (!live.MacroCollections.Contains(name)) live.MacroCollections.Add(name);
        foreach (var m in LiveState.DefaultMacros())
        {
            m.Collections.Add(m.Steps.Any(s => s is IfStep or RepeatStep or SetVariableStep) ? "Logic" : "Service flow");
            Join(live.Macros, new[] { m });
        }

        var made = new Dictionary<string, ServiceItem>();
        foreach (var i in Items)
        {
            var item = Make(i);
            made[i.Title] = item;
            Library.Add(item, FolderId(FolderKind.Presentations, i.Folder));
        }
        var countdown = LiveState.MediaItem("Countdown loop", new(MediaKind.Video, "Countdown 5 min"));
        var baptism = LiveState.MediaItem("Baptism video", new(MediaKind.Video, "Baptism video"));
        Library.Keep(countdown);
        if (!library) Library.Keep(baptism);
        Decorate(made);
        if (longNames)
        {
            var grace = made["Amazing Grace"];
            grace.Title = "Amazing Grace (traditional hymn, four verses with ending)";
            grace.Slides[5].Text += "\nAnd grace will lead me home";
        }
        made["It Is Well with My Soul"].Arrangement = "Short";
        return AddPlans(made, countdown, library ? null : baptism);
    }

    static ServiceItem Make(Item i)
    {
        if (i.Kind == ItemKind.Scripture && Scripture.Match(i.Reference, out var verses) is { } passage)
        {
            var read = LiveState.ScriptureItem(passage, "KJV", verses, new ScriptureOptions(), Library.SectionName);
            read.Theme = ThemeCatalog.Exists(i.Theme) ? i.Theme : "";
            return read;
        }
        bool song = i.Kind == ItemKind.Song;
        var item = LiveState.Make(i.Title, i.Kind, Library.SectionName, song ? "" : LiveState.SlidesText(i.Parts.Length), i.Parts, GroupPalette.Slate, C(0x1f2937), C(0x0b1220),
            song ? i.Parts.Select(p => GroupCatalog.ColorOf(p.Group)).ToArray() : null);
        item.Theme = ThemeCatalog.Exists(i.Theme) ? i.Theme : ""; // The user can have deleted it.
        if (i.Folder == "Announcements") item.Destination = Destination.Announcements;
        return item;
    }

    /// <summary>Media actions, slide actions, notes and shaders, so the samples show what a slide can carry.</summary>
    static void Decorate(Dictionary<string, ServiceItem> items)
    {
        Slide S(string title, int number) => items[title].Slides[number - 1];
        // Media actions, as a song often starts its background loop on its first slide.
        S("Amazing Grace", 1).Media = new(MediaKind.Video, "Clouds loop");
        S("It Is Well with My Soul", 1).Media = new(MediaKind.Image, "Mountain dusk");
        S("Holy, Holy, Holy", 1).Media = new(MediaKind.Video, "Bokeh lights loop");
        S("Doxology", 1).Media = new(MediaKind.Audio, "Doxology intro");
        // Slide actions: the sermon's first slide starts its timer, shows the title bar and tells the band.
        S("Sermon: Grace Upon Grace", 1).Actions.Add(new TimerStep { Timer = "Sermon", Op = TimerOp.Restart });
        S("Sermon: Grace Upon Grace", 1).Actions.Add(new PropStep { Prop = "Sermon title bar" });
        S("Sermon: Grace Upon Grace", 1).Actions.Add(new StageMessageStep { Text = "Pastor is up" });
        S("Welcome announcements", 1).Actions.Add(new MessageStep { Message = "Welcome guests", Show = true });
        S("Amazing Grace", 1).Notes = "Band starts alone; lyrics on the first sung word";
        S("It Is Well with My Soul", 3).Notes = "After verse 2, repeat the chorus twice, then hold";
        S("Sermon: Grace Upon Grace", 1).Notes = "Pastor walks up after the last song";
        S("Sermon: Grace Upon Grace", 5).Notes = "Hold until the pastor says \"forms us\"";
        S("Doxology", 1).Notes = "Congregation stands";
        // Shaders of the library: the first is the background of its slides, and the second plays on the media layer until another cue comes.
        foreach (var s in items["Doxology"].Slides) s.Shader = "Light rays";
        S("Welcome announcements", 1).Media = new(MediaKind.Shader, "Waves");
    }

    /// <summary>Adds the services and the templates. Returns the service of next Sunday.</summary>
    static ServicePlan AddPlans(Dictionary<string, ServiceItem> made, ServiceItem countdown, ServiceItem? baptism)
    {
        PlanEntry E(ServiceItem i) => new(i.Id, i.Title, i.Arrangements.FirstOrDefault(a => a.Name == i.Arrangement)?.Id);
        PlanSection S(string name, params string[] titles) => new(name, [.. titles.Select(t => E(made[t]))]);
        PlanSection[] sunday =
        [
            new("Pre-service", [E(countdown), E(made["Welcome announcements"])]),
            S("Worship", "Amazing Grace", "It Is Well with My Soul", "Holy, Holy, Holy"),
            baptism is null ? S("Message", "John 3:16–21 (KJV)", "Sermon: Grace Upon Grace") : new("Message", [E(made["John 3:16–21 (KJV)"]), E(made["Sermon: Grace Upon Grace"]), E(baptism)]),
            S("Response", "Doxology"),
        ];
        PlanSection[] christmas =
        [
            S("Pre-service", "Christmas Eve candlelight"),
            S("Worship", "O Come, All Ye Faithful", "Joy to the World"),
            S("Message", "Luke 2:1–20 (KJV)", "Sermon: The Word Became Flesh"),
            S("Response", "Silent Night"),
        ];
        PlanSection[] rooted =
        [
            S("Pre-service", "Welcome announcements"),
            S("Worship", "Come Thou Fount", "Be Thou My Vision"),
            S("Message", "Sermon: Rooted"),
            S("Response", "Doxology"),
        ];
        PlanSection[] prayer = [S("Worship", "Be Thou My Vision"), S("Prayer", "It Is Well with My Soul")];
        PlanSection[] dunk = [S("Pre-service", "Baptism Sunday order"), S("Worship", "Come Thou Fount", "Jesus Loves Me"), S("Response", "Doxology")];

        ServicePlan Add(string name, DateTime date, PlanSection[] sections) { var p = new ServicePlan { Name = name, Date = date, Sections = [.. sections] }; Plans.All.Add(p); return p; }
        void Template(string name, PlanSection[] sections) => Plans.All.Add(new() { Name = name, IsTemplate = true, Sections = [.. sections] });
        var next = AppLibrary.NextSunday().Date;
        var first = Add("Sunday 9:00", next.AddHours(9), sunday);
        Add("Sunday 11:00", next.AddHours(11), sunday);
        Add("Midweek prayer", next.AddDays(3).AddHours(19), prayer);
        Add("Sunday 9:00", next.AddDays(7).AddHours(9), rooted);
        var eve = new DateTime(DateTime.Today.Year, 12, 24, 18, 0, 0);
        Add("Christmas Eve candlelight", eve.Date < DateTime.Today ? eve.AddYears(1) : eve, christmas);
        Add("Sunday 9:00", next.AddDays(-7).AddHours(9), rooted);
        Add("Baptism Sunday", next.AddDays(-14).AddHours(13), dunk);
        Template("Sunday service", sunday);
        Template("Christmas Eve", christmas);
        Template("Midweek prayer", prayer);
        return first;
    }

    static void FillTimersAndMessages(LiveState live, bool library)
    {
        Join(live.Timers, new[]
        {
            new ShowTimer { Name = "Service countdown", Kind = TimerKind.CountdownTo, Target = library ? new TimeSpan(9, 0, 0) : DateTime.Now.AddSeconds(252).TimeOfDay, Shows = "Audience, Stage" },
            new ShowTimer { Name = "Sermon", Kind = TimerKind.Elapsed, CueAt = 35 * 60, Shows = "Stage" },
            new ShowTimer { Name = "Walk-in", Kind = TimerKind.Countdown, Duration = 5 * 60, Shows = "Audience" },
        });
        if (!library) live.Timers[0].Start(); // In a scenario the pre-service countdown is already running.

        void Add(ShowMessage m) => Join(live.Messages, new[] { m });
        Add(new ShowMessage { Name = "Welcome guests", Template = "Welcome! Grab a coffee in the lobby." });
        var pickup = new ShowMessage { Name = "Child pickup", Template = "Parents of #{Number}, please come to {Room}.", AutoHide = 30 };
        pickup.Fields.Add(new MessageField { Name = "Number", Value = "214" });
        pickup.Fields.Add(new MessageField { Name = "Room", Options = ["Nursery", "Toddlers", "Pre-K"], Value = "Nursery" });
        Add(pickup);
        var car = new ShowMessage { Name = "Car lights on", Template = "The car with plate {Plate} has its lights on.", AutoHide = 20 };
        car.Fields.Add(new MessageField { Name = "Plate", Value = "7KX 214" });
        Add(car);
        Add(new ShowMessage { Name = "Service starting", Template = "Service begins in {timer:Service countdown}" });
        // A macro variable in a message: Smart start counts the services, so the welcome names which one it is.
        Add(new ShowMessage { Name = "Service number", Template = "Welcome to service {var:services} today" });
    }
}
