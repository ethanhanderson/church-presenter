using ChurchPresenter.Storage;

namespace ChurchPresenter.Data;

/// <summary>
/// One song with several versions, such as one for each music group. A version is a presentation of its own, with its own slides, arrangements, theme and
/// notes, so an edit of one never changes another, and a service names exactly one. The versions of a song have the same <see cref="ServiceItem.Song"/>.
/// The song has one title, and an edit of the details goes to all versions. The folder of a version is its music group.
/// Ensures: each change here is one undo step, and no change here touches a slide.
/// </summary>
public static class SongVersions
{
    /// <summary>The versions of the song of this entry, in the order of the folders; only the entry when it has no other.</summary>
    public static IReadOnlyList<LibraryEntry> Of(LibraryEntry e) => e.Song is { } song ? InOrder(Library.All.Where(x => x.Song == song)) : [e];

    /// <summary>The same for an item of a service; none when the library does not list it.</summary>
    public static IReadOnlyList<LibraryEntry> Of(ServiceItem item) => Library.Find(item.Id) is { } e ? Of(e) : [];

    static List<LibraryEntry> InOrder(IEnumerable<LibraryEntry> entries)
    {
        var order = FolderOrder();
        return entries.OrderBy(e => order.GetValueOrDefault(e.FolderId ?? default, int.MaxValue)).ThenBy(e => e.VersionName, Library.ByName).ThenBy(e => e.Id).ToList();
    }

    static Dictionary<Guid, int> FolderOrder() => Library.FoldersOf(FolderKind.Presentations).Select((f, at) => (f.Id, at)).ToDictionary(x => x.Id, x => x.at);

    /// <summary>What a list calls a version: its folder, its name, or both. Two that would read the same get a number.</summary>
    public static string Label(LibraryEntry e)
    {
        var like = Of(e).Where(x => Plain(x) == Plain(e)).ToList();
        return like.Count < 2 || like.IndexOf(e) < 1 ? Plain(e) : $"{Plain(e)} {like.IndexOf(e) + 1}";

        static string Plain(LibraryEntry e) => string.Join(" · ", new[] { e.Folder, e.VersionName }.Where(t => t.Length > 0)) is { Length: > 0 } text ? text : "No folder";
    }

    /// <summary>The folders that hold a version of a song with more than one, in their order. These are the music groups that a service can be for.</summary>
    /// <param name="with">A folder that is in the list too, because a service has it already.</param>
    public static List<StoredFolder> Groups(Guid? with = null)
    {
        var used = Library.All.Where(e => e.Song is not null).GroupBy(e => e.Song).Where(g => g.Skip(1).Any()).SelectMany(g => g).Select(e => e.FolderId).ToHashSet();
        return Library.FoldersOf(FolderKind.Presentations).Where(f => used.Contains(f.Id) || f.Id == with).ToList();
    }

    /// <summary>The label for an item of a service; empty for a song with one version, and for an item that is no song.</summary>
    public static string LabelOf(ServiceItem item) => item.Song is not null && Library.Find(item.Id) is { } e && Of(e).Count > 1 ? Label(e) : "";

    /// <summary>The title, with the version when the song has more than one.</summary>
    public static string NameOf(LibraryEntry e) => Of(e).Count > 1 ? $"{e.Title} ({Label(e)})" : e.Title;

    // ---- Which version ----

    /// <summary>
    /// The folder that the songs of the open service come from: the music group of the service, or else the folder that most of its songs are in.
    /// Null when nothing says it.
    /// </summary>
    public static Guid? FolderOfService
    {
        get
        {
            if (Plans.All.FirstOrDefault(p => p.IsCurrent)?.SongFolder is { } chosen && Library.Folders.Any(f => f.Id == chosen)) return chosen;
            return LiveState.Current.Items.Where(i => i.IsSong).Select(i => Library.Find(i.Id)?.FolderId).OfType<Guid>().GroupBy(f => f).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;
        }
    }

    /// <summary>
    /// The versions in the order in which the open service would take them: the one that is in it already, the one of its music group, the one that a service
    /// used last, and then by folder. Use one chooser for a whole list, because it reads all services.
    /// </summary>
    public static Func<IEnumerable<LibraryEntry>, LibraryEntry> Chooser()
    {
        var (here, group, order, last) = (LiveState.Current.Items.Select(i => i.Id).ToHashSet(), FolderOfService, FolderOrder(), new Dictionary<Guid, DateTime>());
        foreach (var p in Plans.All.Where(p => !p.IsTemplate))
            foreach (var i in p.Sections.SelectMany(s => s.Items)) if (last.GetValueOrDefault(i.Presentation) < p.Date) last[i.Presentation] = p.Date;
        return versions => versions.OrderByDescending(e => here.Contains(e.Id)).ThenByDescending(e => group is not null && e.FolderId == group).ThenByDescending(e => last.GetValueOrDefault(e.Id))
            .ThenBy(e => order.GetValueOrDefault(e.FolderId ?? default, int.MaxValue)).ThenBy(e => e.Id).First();
    }

    /// <summary>The list with one row for each song, in the place of its first one: of the rows with the best rank, the version that the service takes.</summary>
    public static List<T> OnePerSong<T>(IReadOnlyList<T> rows, Func<T, LibraryEntry?> entry, Func<T, int> rank)
    {
        var songs = rows.Where(r => entry(r)?.Song is not null).GroupBy(r => entry(r)!.Song!.Value).Where(g => g.Skip(1).Any()).ToDictionary(g => g.Key, g => g.ToList());
        if (songs.Count == 0) return [.. rows];
        var choose = Chooser();
        var (made, done) = (new List<T>(rows.Count), new HashSet<Guid>());
        foreach (var row in rows)
        {
            if (entry(row)?.Song is not { } song || !songs.TryGetValue(song, out var versions)) { made.Add(row); continue; }
            if (!done.Add(song)) continue;
            int best = versions.Min(rank);
            var among = versions.Where(r => rank(r) == best).ToList();
            var it = choose(among.Select(r => entry(r)!));
            made.Add(among.Find(r => entry(r) == it)!);
        }
        return made;
    }

    // ---- Which songs are the same ----

    /// <summary>With this part of the words in common, two songs with one title are one song. Hymns that only share a line have less.</summary>
    public const double Enough = 0.6;

    /// <summary>
    /// How much of the shorter song is in the other one, from 0 to 1. It counts runs of three words, so the order of the verses does not matter, and two songs
    /// with the same few words in other lines are not alike.
    /// </summary>
    public static double Agreement(LibraryEntry a, LibraryEntry b) => Agreement(Runs(a), Runs(b));
    internal static double Agreement(HashSet<string> a, HashSet<string> b) => Math.Min(a.Count, b.Count) is > 0 and var least ? (double)(a.Count < b.Count ? a.Count(b.Contains) : b.Count(a.Contains)) / least : 0;

    internal static HashSet<string> Runs(LibraryEntry e) => Runs(e.Searched.Slides);
    internal static HashSet<string> Runs(PresentationSummary s) => Runs((s.Words ?? []).Select(LibrarySearch.Fold));
    static HashSet<string> Runs(IEnumerable<string> slides)
    {
        var words = string.Join(' ', slides).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 3) return words.Length == 0 ? [] : [string.Join(' ', words)];
        return Enumerable.Range(0, words.Length - 2).Select(i => $"{words[i]} {words[i + 1]} {words[i + 2]}").ToHashSet();
    }

    /// <summary>True when the titles are the same but for letter case, accents and punctuation, and the words agree well. Only then does the app join songs by itself.</summary>
    public static bool AreOne(LibraryEntry a, LibraryEntry b) => a.Kind == ItemKind.Song && b.Kind == ItemKind.Song && a.Searched.Title == b.Searched.Title && Agreement(a, b) >= Enough;

    /// <summary>Songs that look like one song and are not joined.</summary>
    /// <param name="SameTitle">The titles are the same. Then the words decide if the app can join them by itself.</param>
    public sealed record Pair(LibraryEntry A, LibraryEntry B, double Agreement, bool SameTitle) { public bool IsSure => SameTitle && Agreement >= Enough; }

    /// <summary>The pairs that are or may be one song: those with one title, and those with other titles and nearly the same words. The sure ones come first.</summary>
    public static List<Pair> Likely(IReadOnlyList<LibraryEntry>? among = null)
    {
        var songs = (among ?? Library.All).Where(e => e.Kind == ItemKind.Song).Select(e => (Entry: e, Runs: Runs(e), e.Song)).ToList();
        var found = new List<Pair>();
        for (int i = 0; i < songs.Count; i++)
            for (int j = i + 1; j < songs.Count; j++)
            {
                var (a, b) = (songs[i], songs[j]);
                if (a.Song is not null && a.Song == b.Song) continue;
                bool same = a.Entry.Searched.Title == b.Entry.Searched.Title;
                double part = Agreement(a.Runs, b.Runs);
                // A song of a few words is in many others.
                if (same || part >= 0.75 && Math.Min(a.Runs.Count, b.Runs.Count) >= 12) found.Add(new(a.Entry, b.Entry, part, same));
            }
        return found.OrderByDescending(p => p.IsSure).ThenByDescending(p => p.SameTitle).ThenByDescending(p => p.Agreement).ToList();
    }

    /// <summary>The songs to join by themselves, each group with the song that gives the title first.</summary>
    public static List<List<LibraryEntry>> SureGroups(IReadOnlyList<LibraryEntry>? among = null)
    {
        var groups = new List<List<LibraryEntry>>();
        foreach (var p in Likely(among).Where(p => p.IsSure))
        {
            var (a, b) = (groups.Find(g => g.Contains(p.A)), groups.Find(g => g.Contains(p.B)));
            if (a is not null && a == b) continue;
            if (a is null && b is null) groups.Add([p.A, p.B]);
            else if (a is not null && b is not null) { a.AddRange(b); groups.Remove(b); }
            else if (a is not null) a.Add(p.B);
            else b!.Add(p.A);
        }
        // The spelling that most of them have, and of two as common the one of the first folder.
        return groups.Select(g => InOrder(g)).Select(g => g.OrderByDescending(e => g.Count(x => x.Title == e.Title)).ToList()).OrderBy(g => g[0].Title, Library.ByName).ToList();
    }

    // ---- Changes ----

    /// <summary>What a join and a split change of a presentation: never a slide.</summary>
    internal sealed record State(Guid Id, string Title, Guid? Song, string VersionName, SongInfo? Info);

    internal static State Now(LibraryEntry e) { var item = Library.Open(e); return new(e.Id, e.Title, item.Song, item.VersionName, item.Info); }

    static void Put(IEnumerable<State> states)
    {
        foreach (var s in states) PutOne(s);
        Refresh();
    }

    /// <summary>Gives a presentation these values. Requires: the caller calls Refresh after the last one.</summary>
    internal static void PutOne(State s)
    {
        foreach (var i in Library.Copies(s.Id)) (i.Song, i.VersionName, i.Info) = (s.Song, s.VersionName, s.Info);
        Library.Title(s.Id, s.Title);
        // The lists and the search read the summary, and they must not wait for the save.
        if (Library.Find(s.Id) is { } e && Library.LoadedOf(s.Id) is { } item) e.Summary = PresentationSummary.Of(item);
    }

    internal static void Refresh()
    {
        ContentNames.Sync();
        foreach (var i in LiveState.Current.Items) i.VersionsChanged();
        LiveState.Current.RebuildSlides();
        Library.RaiseChanged();
    }

    static void Do(string step, List<State> before, List<State> after)
    {
        if (!before.SequenceEqual(after)) UndoStack.Edit.Do(step, () => Put(after), () => Put(before));
    }

    /// <summary>
    /// Makes one song of several, as one undo step. The first one gives the title. One with another title keeps that as the name of its version, and a song
    /// that has versions already brings all of them. Blank details are filled from the other versions; a value that is there stays. A song that the library
    /// cannot read stays apart.
    /// </summary>
    public static void Join(params IReadOnlyList<LibraryEntry> songs)
    {
        var (before, after) = Joined(new[] { songs });
        Do($"Join {songs[0].Title}", before, after);
    }

    /// <summary>What a join of each group changes. A group of fewer than two songs is left out.</summary>
    internal static (List<State> Before, List<State> After) Joined(IEnumerable<IReadOnlyList<LibraryEntry>> groups)
    {
        var (before, after) = (new List<State>(), new List<State>());
        foreach (var songs in groups)
        {
            var all = songs.SelectMany(Of).Distinct().Where(e => e.Kind == ItemKind.Song && !Library.Open(e).IsUnreadable).Select(Now).ToList();
            if (all.Count < 2) continue;
            var (title, song, info) = (songs[0].Title, all.Select(s => s.Song).FirstOrDefault(s => s is not null) ?? Guid.CreateVersion7(), all.Select(s => s.Info).Aggregate(Fill));
            before.AddRange(all);
            after.AddRange(all.Select(s => s with { Title = title, Song = song, Info = Fill(s.Info, info), VersionName = NameAs(s.VersionName, s.Title, title) }));
        }
        return (before, after);
    }

    /// <summary>The name of a version in a song with this title. It keeps an old title that says something else.</summary>
    static string NameAs(string versionName, string was, string title) => versionName.Length > 0 || LibrarySearch.Fold(was) == LibrarySearch.Fold(title) ? versionName : was;

    /// <summary>The details with the blank ones from the other.</summary>
    internal static SongInfo? Fill(SongInfo? mine, SongInfo? other)
    {
        if (mine is null || other is null) return mine ?? other;
        static string Or(string a, string b) => a.Length > 0 ? a : b;
        return mine with
        {
            Title = Or(mine.Title, other.Title), Author = Or(mine.Author, other.Author), Artist = Or(mine.Artist, other.Artist), Publisher = Or(mine.Publisher, other.Publisher),
            Album = Or(mine.Album, other.Album), Year = Or(mine.Year, other.Year), Number = Or(mine.Number, other.Number), ShowsCopyright = mine.ShowsCopyright || other.ShowsCopyright,
        };
    }

    /// <summary>Makes a version a song of its own, with the same title.</summary>
    public static void Split(LibraryEntry e)
    {
        if (Of(e).Count > 1) Do($"Split off {NameOf(e)}", [Now(e)], [Now(e) with { Song = null }]);
    }

    /// <summary>Names a version, beside its folder. An empty name takes the name away.</summary>
    public static void Name(LibraryEntry e, string name) => Do($"Name version of {e.Title}", [Now(e)], [Now(e) with { VersionName = name.Trim() }]);

    /// <summary>Makes another version from this one, in a folder, as one undo step. Returns it.</summary>
    public static LibraryEntry Make(LibraryEntry from, Guid? folder)
    {
        var before = Now(from);
        var copy = CopyFor(from, before.Song ?? Guid.CreateVersion7());
        LibraryEntry? entry = null;
        UndoStack.Edit.Do($"New version of {from.Title}", () =>
        {
            Put(new[] { before with { Song = copy.Song } });
            if (entry is null) entry = Library.Add(copy, folder); else Library.PutBack(entry);
            LiveState.Current.RebuildSlides(); // The header of the song shows that there is another one.
        }, () => { Library.Withdraw(entry!); Put(new[] { before }); });
        return entry!;
    }

    /// <summary>A copy of a version, for the same song. It is not in the library yet.</summary>
    internal static ServiceItem CopyFor(LibraryEntry from, Guid song)
    {
        var item = Library.Open(from);
        var copy = SongEdit.CopyOf(item);
        // The arrangement on the item can be the choice of the open service. A new version starts with the one marked in the library.
        if (item.MarkedArrangement is { } marked) copy.Arrangement = marked.Name;
        (copy.Title, copy.Section, copy.Song) = (from.Title, Library.SectionName, song);
        return copy;
    }

    /// <summary>Gives the details that changed to all versions, as one undo step. Another value that a version has of its own stays.</summary>
    public static void SetInfo(ServiceItem song, SongInfo now)
    {
        var was = song.Info ?? new();
        var all = Of(song) is { Count: > 0 } versions ? versions.Select(Now).ToList() : [new State(song.Id, song.Title, song.Song, song.VersionName, song.Info)];
        string Pick(Func<SongInfo, string> of, SongInfo its) => of(was) == of(now) ? of(its) : of(now);
        Do($"Details of {song.Title}", all, all.Select(s =>
        {
            var its = s.Info ?? new();
            var next = its with
            {
                Author = Pick(i => i.Author, its), Artist = Pick(i => i.Artist, its), Publisher = Pick(i => i.Publisher, its), Album = Pick(i => i.Album, its), Year = Pick(i => i.Year, its), Number = Pick(i => i.Number, its),
            };
            return s with { Info = next == new SongInfo() ? null : next };
        }).ToList());
    }

    // ---- The music group of a service ----

    /// <summary>The version of a song that this folder has, when that is not the one that plays now.</summary>
    static LibraryEntry? OtherIn(Guid folder, Guid presentation) =>
        Library.Find(presentation) is { } now && now.FolderId != folder ? Of(now).FirstOrDefault(v => v.FolderId == folder) : null;

    /// <summary>How many songs of a service would change their version with this folder. What is on the screens now stays.</summary>
    public static int CountFor(ServicePlan plan, Guid folder)
    {
        AppLibrary.ReadCurrentPlan();
        return plan.IsCurrent ? LiveState.Current.Items.Count(i => OtherIn(folder, i.Id) is not null && !LiveState.Current.IsOnAir(i)) : Swap(plan.Sections, folder).Changed;
    }

    /// <summary>The running order with each song in the version of this folder. A song that has none there stays.</summary>
    static (PlanSection[] Sections, int Changed) Swap(PlanSection[] sections, Guid folder)
    {
        int changed = 0;
        PlanEntry Other(PlanEntry e)
        {
            if (OtherIn(folder, e.Presentation) is not { } to || Library.Find(e.Presentation) is not { } now) return e;
            changed++;
            var (was, next) = (Library.Open(now), Library.Open(to));
            var chosen = was.Arrangements.FirstOrDefault(a => a.Id == e.Arrangement);
            return new(to.Id, to.Title, chosen is null || chosen == was.MarkedArrangement ? null : next.Arrangements.FirstOrDefault(a => a.Name == chosen.Name)?.Id);
        }
        return ([.. sections.Select(s => s with { Items = [.. s.Items.Select(Other)] })], changed);
    }

    /// <summary>
    /// Gives a service its music group, and its songs the version of that group, as one undo step. A song that is on the screens now stays as it is.
    /// Returns how many songs changed.
    /// </summary>
    public static int UseFolder(ServicePlan plan, Guid? folder)
    {
        const string step = "Music group of the service";
        AppLibrary.ReadCurrentPlan();
        var (was, before, after, changed) = (plan.SongFolder, plan.Sections, plan.Sections, 0);
        if (folder is { } f && !plan.IsCurrent) (after, changed) = Swap(plan.Sections, f);
        if (was == folder && folder is null) return 0;
        // The sections of the open service come from what is on the page.
        void Set(Guid? to, PlanSection[] sections) { plan.SongFolder = to; if (changed > 0 && !plan.IsCurrent) plan.Sections = sections; Library.RaiseChanged(); }
        UndoStack.Edit.Do(step, () => Set(folder, after), () => Set(was, before), about: plan);
        if (folder is not { } into || !plan.IsCurrent) return changed;
        foreach (var item in LiveState.Current.Items.Where(i => !LiveState.Current.IsOnAir(i)).ToList())
            if (OtherIn(into, item.Id) is { } to && LiveState.Current.ChangeVersion(item, to) is not null) { changed++; UndoStack.Edit.Join(step); }
        return changed;
    }
}
