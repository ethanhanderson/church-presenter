using System.Text.Json.Nodes;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Commands;

/// <summary>
/// Songs of ProPresenter that are read, and that can come into the open library. Nothing changes before <see cref="Run"/>. An import only adds: a song with
/// a title that its folder has already stays as it is, so the same files can come again when there are new ones between them.
/// </summary>
public sealed class ProPresenterImport
{
    /// <summary>A file as a song for a folder.</summary>
    /// <param name="Folder">The name of the folder in the library; empty for none.</param>
    /// <param name="Problem">Why the file is not read; then there is no File.</param>
    public sealed record Song(string Path, string Title, string Folder, ProPresenterFile? File, string Problem = "")
    {
        string? _plain;
        HashSet<string>? _runs;
        internal string Plain => _plain ??= LibrarySearch.Fold(Title);
        /// <summary>The song that the folder has with this title, or one that had it before it became a version of another song. Null when there is none.</summary>
        internal LibraryEntry? Here => Library.All.Find(e => (e.Searched.Title == Plain || e.VersionName.Length > 0 && LibrarySearch.Fold(e.VersionName) == Plain) && e.Folder.Equals(Folder, StringComparison.OrdinalIgnoreCase));
        public bool IsHere => Here is not null;
        internal HashSet<string> Runs => _runs ??= SongVersions.Runs(PresentationSummary.Of(File!.Item));
        /// <summary>The song of the library that this is another version of: it has the title and nearly the same words. Null when there is none.</summary>
        public LibraryEntry? VersionOf => File?.Item.IsSong != true ? null : Library.All.Where(e => e.Kind == ItemKind.Song && e.Searched.Title == Plain)
            .Select(e => (Entry: e, Part: SongVersions.Agreement(SongVersions.Runs(e), Runs))).Where(x => x.Part >= SongVersions.Enough).OrderByDescending(x => x.Part).FirstOrDefault().Entry;
        public bool Comes => File is not null && !IsHere;
    }

    ProPresenterImport(List<Song> songs, List<Theme> themes)
    {
        (Songs, Themes) = (songs, themes);
        Missing = songs.SelectMany(s => s.File?.Fonts ?? []).Distinct(StringComparer.OrdinalIgnoreCase).Where(f => !Controls.Editor.FontFacts.Has(f)).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>By folder, then by title.</summary>
    public IReadOnlyList<Song> Songs { get; }
    public IReadOnlyList<Theme> Themes { get; }
    /// <summary>The fonts of the songs that this PC does not have.</summary>
    public IReadOnlyList<string> Missing { get; }

    /// <summary>True for a song file, and for a folder, which can have songs and themes of ProPresenter.</summary>
    public static bool IsOne(string path) => ProPresenterFile.IsOne(path) || Directory.Exists(path);

    /// <summary>Reads files and folders on other threads. A file that is no good is in the list with the reason. Nothing to read is an IOException.</summary>
    /// <param name="folder">The library folder for all songs; null for the name of the folder that each file is in, when a folder was chosen.</param>
    public static async Task<ProPresenterImport> OpenAsync(IReadOnlyList<string> paths, string? folder = null, ItemKind kind = ItemKind.Song, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        var (songs, themes) = await Task.Run(() =>
        {
            var files = paths.SelectMany(p => Directory.Exists(p) ? Directory.EnumerateFiles(p, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 8 })
                .Where(f => ProPresenterFile.IsOne(f) || ProPresenterFile.IsTheme(f)).Select(f => (Path: f, Folder: folder ?? Path.GetFileName(Path.GetDirectoryName(f)) ?? "")) : new[] { (Path: p, Folder: folder ?? "") }).DistinctBy(f => f.Path, StringComparer.OrdinalIgnoreCase).ToList();
            if (files.Count == 0) throw new ProPresenterError("There are no songs of ProPresenter in this folder. In ProPresenter, select the songs and choose File › Export. They are files with the ending .pro.");
            var (found, looks, done) = (new Song?[files.Count], new Theme?[files.Count], 0);
            Parallel.For(0, files.Count, new ParallelOptions { CancellationToken = cancel, MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 8) }, i =>
            {
                var (path, to) = files[i];
                var title = Path.GetFileNameWithoutExtension(path).Trim();
                try
                {
                    if (ProPresenterFile.IsOne(path)) found[i] = new(path, title, to, ProPresenterFile.Read(path, kind));
                    else looks[i] = ProPresenterFile.ReadTheme(path).Theme;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { found[i] = new(path, title, to, null, e.Message); }
                progress?.Report((double)Interlocked.Increment(ref done) / files.Count);
            });
            return (found.OfType<Song>().OrderBy(s => s.Folder, Library.ByName).ThenBy(s => s.Title, Library.ByName).ToList(), looks.OfType<Theme>().OrderBy(t => t.Name, Library.ByName).ToList());
        }, cancel);
        return new(songs, themes);
    }

    /// <summary>
    /// Brings in the songs that are not here, as one undo step, with the folders, the themes and the groups that the library does not have. A song that the
    /// library has for another music group becomes a version of it. Ensures: no slide that is in the library changes.
    /// </summary>
    /// <param name="which">The songs to bring in; null for all.</param>
    /// <param name="apart">Each song stays a song of its own.</param>
    public JsonObject Run(bool dryRun = false, IReadOnlyCollection<Song>? which = null, bool apart = false)
    {
        Editor.SaveFirst();
        var (batch, changes) = (new Batch { KeepsIds = true }, new List<Change>());
        // Two files can have one title for one folder; the first one comes.
        var come = (which ?? Songs).Where(s => s.Comes).DistinctBy(s => (s.Folder.ToUpperInvariant(), s.Title.ToUpperInvariant())).ToList();
        foreach (var name in come.Select(s => s.Folder)) NeedFolder(FolderKind.Presentations, name, batch, changes);
        var themes = Themes.Where(t => ThemeCatalog.All.All(x => !x.Name.Equals(t.Name, StringComparison.OrdinalIgnoreCase))).DistinctBy(t => t.Name.ToUpperInvariant()).ToList();
        foreach (var t in themes) changes.Add(New("theme", t, batch));
        var used = Themes.Select(t => ThemeCatalog.All.FirstOrDefault(x => x.Name.Equals(t.Name, StringComparison.OrdinalIgnoreCase)) ?? t).ToList();
        var versions = Add(come, used, apart, batch, changes);
        var result = new JsonObject();
        if (dryRun) result["dryRun"] = true;
        if (changes.Count > 0) Editor.Commit(changes, batch, dryRun, come.Count == 1 ? $"Import {come[0].Title}" : $"Import {come.Count} songs");
        result["songs"] = new JsonArray(Songs.Select(s =>
        {
            var o = new JsonObject { ["title"] = s.Title, ["folder"] = s.Folder, ["result"] = s.File is null ? "not read" : come.Contains(s) ? "created" : "already here" };
            if (s.Problem.Length > 0) o["problem"] = s.Problem;
            if (!come.Contains(s)) return (JsonNode)o;
            (o["id"], o["slides"], o["arrangements"]) = (s.File!.Item.Id.ToString(), s.File.Item.Slides.Count, s.File.Item.Arrangements.Count);
            if (versions.TryGetValue(s, out var song)) o["versionOf"] = song;
            if (s.File.Item.Theme.Length > 0) o["theme"] = s.File.Item.Theme;
            if (s.File.Notes.Count > 0) o["differences"] = Editor.Lines(s.File.Notes.Select(n => n.Slides.Count > 0 ? $"{n.Text} {n.Where}." : n.Text));
            return o;
        }).ToArray());
        result["created"] = come.Count;
        result["alreadyHere"] = Songs.Count(s => s.File is not null) - come.Count;
        result["notRead"] = Songs.Count(s => s.File is null);
        if (themes.Count > 0) result["themes"] = Editor.Lines(themes.Select(t => t.Name));
        if (batch.Names.Where(n => n.Item1 == ContentKind.Group).Select(n => n.Item2).ToList() is { Count: > 0 } groups) result["groups"] = Editor.Lines(groups);
        if (Missing.Count > 0) result["missingFonts"] = Editor.Lines(Missing);
        if (!dryRun && come.Count > 0) LiveState.Current.Announce($"{Caller.Now.Subject} imported {(come.Count == 1 ? come[0].Title : $"{come.Count} songs")}");
        return result;
    }

    /// <summary>The change that makes a folder which neither the library nor the batch has yet.</summary>
    internal static void NeedFolder(FolderKind kind, string name, Batch batch, List<Change> changes)
    {
        if (name.Length == 0 || batch.Folders.ContainsKey((kind, name.ToUpperInvariant())) || Library.FoldersOf(kind).Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return;
        changes.Add(Kinds.Of("folder").Prepare(new(Kinds.Of("folder"), null, null, name, null, new JsonObject { ["Holds"] = kind.ToString() }, name), batch));
    }

    static Change New(string kind, IContent item, Batch batch)
    {
        var content = Json.Of(item);
        foreach (var p in new[] { "Id", "Name" }) content.Remove(p);
        return Kinds.Of(kind).Prepare(new(Kinds.Of(kind), null, null, item.Name, null, content, item.Name), batch);
    }

    /// <summary>Adds the changes that bring in songs, with the groups that the library does not have. Requires: it has their folders. Returns the song that each one is a version of.</summary>
    /// <param name="themes">A song that has the look of one of these uses it.</param>
    internal static Dictionary<Song, string> Add(List<Song> come, IReadOnlyList<Theme> themes, bool apart, Batch batch, List<Change> changes)
    {
        foreach (var g in come.SelectMany(s => s.File!.Groups).DistinctBy(g => g.Name).Where(g => GroupCatalog.Find(g.Name) is null).OrderBy(g => g.Name, Library.ByName)) changes.Add(New("group", g, batch));
        var joins = Joins(come, apart);
        foreach (var s in come)
        {
            if (themes.FirstOrDefault(t => ThemeCatalog.Fits(t, s.File!.Item)) is { } theme) s.File!.Item.Theme = theme.Name;
            changes.Add(Kinds.Presentation.ChangeTo(new(Kinds.Presentation, null, null, s.File!.Item.Title, s.Folder, Json.Object(), s.Title), s.File.Item, s.Folder.Length > 0 ? s.Folder : null, batch));
        }
        changes.AddRange(VersionChanges.Of(joins.Before, joins.After));
        return joins.To;

        // The songs get the title and the id of the song that they are a version of, and that one gets the details that it did not have.
        static (List<SongVersions.State> Before, List<SongVersions.State> After, Dictionary<Song, string> To) Joins(List<Song> come, bool apart)
        {
            var (before, after, to) = (new List<SongVersions.State>(), new List<SongVersions.State>(), new Dictionary<Song, string>());
            foreach (var s in come) (s.File!.Item.Song, s.File.Item.Title) = (null, s.Title);
            if (apart) return (before, after, to);
            var groups = new List<(LibraryEntry? Here, List<Song> Songs)>();
            foreach (var s in come.Where(s => s.File!.Item.IsSong))
            {
                var here = s.VersionOf;
                var group = groups.Find(g => here is not null ? g.Here is { } h && (h == here || h.Song is not null && h.Song == here.Song) : g.Songs.Any(x => x.Plain == s.Plain && SongVersions.Agreement(x.Runs, s.Runs) >= SongVersions.Enough));
                if (group.Songs is null) groups.Add((here, [s])); else group.Songs.Add(s);
            }
            foreach (var (here, songs) in groups.Where(g => g.Here is not null || g.Songs.Count > 1))
            {
                var mates = here is null ? [] : SongVersions.Of(here).Select(SongVersions.Now).ToList();
                var (title, song) = (here?.Title ?? songs[0].Title, here?.Song ?? Guid.CreateVersion7());
                var info = mates.Select(m => m.Info).Concat(songs.Select(s => s.File!.Item.Info)).Aggregate(SongVersions.Fill);
                foreach (var s in songs)
                {
                    var item = s.File!.Item;
                    (item.Title, item.Song, item.Info, to[s]) = (title, song, SongVersions.Fill(item.Info, info), here is null ? title : SongVersions.NameOf(here));
                }
                before.AddRange(mates);
                after.AddRange(mates.Select(m => m with { Song = song, Info = SongVersions.Fill(m.Info, info) }));
            }
            return (before, after, to);
        }
    }
}
