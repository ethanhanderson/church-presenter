using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.EntityFrameworkCore;

namespace ChurchPresenter.Commands;

/// <summary>
/// Playlists of ProPresenter that are read, and that can come into the open library as services. Nothing changes before <see cref="RunAsync"/>. An import
/// only adds: a song or a presentation that its folder has already is the one that the service plays, and a cue or a media file that is the same as one here
/// does not come twice. So the same file can come again with more services in it. Use it on the UI thread, and dispose it at the end.
/// </summary>
public sealed partial class PlaylistImport : IDisposable
{
    /// <summary>The library folder for the cues, and the media folder for what they play.</summary>
    public const string CueFolder = "Service cues";

    /// <summary>One line of a service.</summary>
    public sealed class Line
    {
        internal ProPresenterPlaylist.Item Item { get; init; } = null!;
        /// <summary>The header that it is under; empty for none.</summary>
        public required string Header { get; init; }
        public PlaylistItemKind Kind => Item.Kind;
        public string Name => Item.Name;
        /// <summary>The user wants it.</summary>
        public bool IsOn { get; set; } = true;
        /// <summary>For a presentation: its file, or the song or presentation of the library that is the same.</summary>
        internal ProPresenterImport.Song? Source { get; init; }
        internal LibraryEntry? Here { get; set; }
        /// <summary>The name of the arrangement that the service plays; empty for the one of the song.</summary>
        internal string Arrangement { get; init; } = "";
        public ServiceItem? Content => Item.Cue ?? Source?.File?.Item;
        /// <summary>Why it cannot come in; empty when it can.</summary>
        public string Problem { get; internal set; } = "";
        public bool Comes => IsOn && Problem.Length == 0;
        /// <summary>What is not the same here. What the library has already is its own, so it has no notes.</summary>
        public IReadOnlyList<ImportNote> Notes => Item.Notes.Count > 0 ? Item.Notes : Here is null && Source?.File is { } file ? file.Notes : [];
        /// <summary>What it is here, for a list.</summary>
        public string Text { get; internal set; } = "";
    }

    public sealed class Service
    {
        internal ProPresenterPlaylist Playlist { get; init; } = null!;
        internal DateTime? Day { get; init; }
        /// <summary>The name of the playlist without its date; empty when it is only a date.</summary>
        internal string Own { get; init; } = "";
        /// <summary>The playlist has no name for the service, so <see cref="PlaylistImport.Name"/> gives one.</summary>
        public bool HasOnlyDate => Own.Length == 0;
        public string Name { get; internal set; } = "";
        public DateTime Date { get; internal set; }
        public required IReadOnlyList<Line> Lines { get; init; }
        /// <summary>The service with this name on this day that the library has. It stays as it is.</summary>
        public ServicePlan? Here { get; internal set; }
        public bool IsOn { get; set; } = true;
        public bool Comes => IsOn && Here is null;
    }

    readonly ProPresenterPlaylistFile _file;
    /// <summary>The hash of each media file that is in the playlist file.</summary>
    readonly Dictionary<ProPresenterMedia, string> _hashes;
    string _name = "";
    TimeSpan _time;

    PlaylistImport(ProPresenterPlaylistFile file, List<Service> services, Dictionary<ProPresenterMedia, string> hashes)
    {
        (_file, Services, _hashes) = (file, services, hashes);
        _time = Plans.All.Where(p => !p.IsTemplate).MaxBy(p => p.Date)?.Date.TimeOfDay ?? TimeSpan.FromHours(9);
        Compare();
    }

    public IReadOnlyList<Service> Services { get; }
    /// <summary>The name of the services whose playlist has only a date as its name; empty for the usual one.</summary>
    public string Name { get => _name; set { _name = value.Trim(); Compare(); } }
    /// <summary>The time of day of all services, because a playlist has none.</summary>
    public TimeSpan Time { get => _time; set { _time = value; Compare(); } }

    public void Dispose() => _file.Dispose();

    // ---- Read ----

    /// <summary>Reads a file on another thread. A file that is no good gives an IOException with a message for the user.</summary>
    public static async Task<PlaylistImport> OpenAsync(string path, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        ProPresenterPlaylistFile? file = null;
        try
        {
            var (services, hashes) = await Task.Run(() =>
            {
                file = ProPresenterPlaylistFile.Open(path);
                var sources = new Dictionary<string, ProPresenterImport.Song>(StringComparer.OrdinalIgnoreCase);
                var found = file.Playlists.Select(p =>
                {
                    var header = "";
                    var (own, day) = DateIn(p.Name);
                    return new Service
                    {
                        Playlist = p, Own = own, Day = day,
                        Lines = p.Items.Select(i => new Line { Item = i, Header = i.Kind == PlaylistItemKind.Header ? header = i.Name : header, Source = i.Kind == PlaylistItemKind.Presentation ? Source(i) : null, Arrangement = file.ArrangementOf(i) }).ToList(),
                    };
                }).ToList();
                ProPresenterImport.Song Source(ProPresenterPlaylist.Item i)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (sources.TryGetValue(i.Path, out var known)) return known;
                    try { known = new(i.Path, i.Title, i.Folder, file.Presentation(i), "The file does not have this presentation."); }
                    catch (ProPresenterError e) { known = new(i.Path, i.Title, i.Folder, null, e.Message); }
                    return sources[i.Path] = known;
                }
                return (found, Hashes(file, progress, cancel));
            }, cancel);
            return new(file!, services, hashes);
        }
        catch { file?.Dispose(); throw; }
    }

    static Dictionary<ProPresenterMedia, string> Hashes(ProPresenterPlaylistFile file, IProgress<double>? progress, CancellationToken cancel)
    {
        // The same file can play in more than one way.
        var files = file.Media.GroupBy(m => (m.Path, m.Crop)).Select(m => (Uses: m.ToList(), File: file.FileOf(m.First()))).Where(m => m.File is not null).ToList();
        var (made, done, all) = (new Dictionary<ProPresenterMedia, string>(), 0L, Math.Max(1.0, files.Sum(f => (double)f.File!.Value.Bytes)));
        var part = new byte[1 << 20];
        foreach (var (uses, entry) in files)
        {
            using var from = entry!.Value.Open();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            for (int n; (n = from.Read(part)) > 0; done += n)
            {
                cancel.ThrowIfCancellationRequested();
                hash.AppendData(part, 0, n);
                progress?.Report(Math.Min(1, done / all));
            }
            var sha = Convert.ToHexStringLower(hash.GetHashAndReset());
            foreach (var m in uses) made[m] = sha;
        }
        return made;
    }

    /// <summary>"Evening, December 27, 2026" is the name "Evening" with that day.</summary>
    internal static (string Name, DateTime? Day) DateIn(string text)
    {
        if (DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.None, out var whole) && whole.Year > 1900 && text.Any(char.IsDigit) && text.Trim().Length > 5) return ("", whole.Date);
        foreach (Match m in Dates().Matches(text))
            if (DateTime.TryParse(Ordinal().Replace(m.Value, ""), CultureInfo.CurrentCulture, DateTimeStyles.None, out var day) || DateTime.TryParse(Ordinal().Replace(m.Value, ""), CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
                return (Spaces().Replace(text.Remove(m.Index, m.Length), " ").Trim(' ', '-', '–', '—', ':', '·', ',', '(', ')'), day.Date);
        return (text.Trim(), null);
    }

    [GeneratedRegex(@"\b(?:(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\.?\s+\d{1,2}(?:st|nd|rd|th)?,?\s+\d{4}|\d{1,2}(?:st|nd|rd|th)?\.?\s+(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\.?,?\s+\d{4}|\d{4}-\d{1,2}-\d{1,2}|\d{1,2}[/.]\d{1,2}[/.]\d{2,4})\b", RegexOptions.IgnoreCase)]
    private static partial Regex Dates();
    [GeneratedRegex(@"(?<=\d)(?:st|nd|rd|th)\b", RegexOptions.IgnoreCase)] private static partial Regex Ordinal();
    [GeneratedRegex(@"\s{2,}")] private static partial Regex Spaces();

    // ---- Compare ----

    /// <summary>Looks at the library again. Call it after a change of the library.</summary>
    public void Compare()
    {
        var taken = new HashSet<(string, DateTime)>();
        var free = DateTime.Today;
        foreach (var s in Services)
        {
            DateTime day;
            if (s.Day is { } own) day = own;
            else
            {
                // A playlist with no date gets the next Sunday that has no service yet.
                free = free.AddDays((7 - (int)free.DayOfWeek) % 7);
                while (Plans.All.Any(p => !p.IsTemplate && p.Date.Date == free) || Services.Any(x => x.Day == free)) free = free.AddDays(7);
                (day, free) = (free, free.AddDays(7));
            }
            var name = s.Own.Length > 0 ? s.Own : _name.Length > 0 ? _name : day.DayOfWeek == DayOfWeek.Sunday ? "Sunday service" : "Service";
            var first = name;
            for (int n = 2; !taken.Add((name.ToUpperInvariant(), day)); n++) name = $"{first} {n}";
            (s.Name, s.Date) = (name, day + _time);
            s.Here = Plans.All.FirstOrDefault(p => !p.IsTemplate && p.Date.Date == day && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            foreach (var l in s.Lines) Look(l);
        }
    }

    static void Look(Line l)
    {
        switch (l.Kind)
        {
            case PlaylistItemKind.Header: l.Text = "Header"; break;
            case PlaylistItemKind.Cue: l.Text = Describe(l.Content!); break;
            case PlaylistItemKind.Presentation:
                var source = l.Source!;
                l.Here = source.Here ?? (source.File is null ? Library.All.Find(e => e.Searched.Title == source.Plain) : null);
                l.Problem = l.Here is null && source.File is null ? source.Problem : "";
                bool isSong = l.Here?.Kind == ItemKind.Song || l.Here is null && source.File?.Item.IsSong == true;
                var wanted = l.Arrangement;
                bool has = wanted.Length == 0 || Arrangements(l).Any(a => a.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase));
                l.Text = l.Problem.Length > 0 ? "Not in the file" : string.Join(" · ", new[]
                {
                    l.Here is { } here ? here.Folder.Length > 0 ? $"In your library, in {here.Folder}" : "In your library" : isSong ? "New song" : "New presentation",
                    l.Here is null && source.Folder.Length > 0 ? $"for {source.Folder}" : "",
                    !isSong || wanted.Length == 0 ? "" : has ? $"arrangement {wanted}" : $"no arrangement {wanted} here, so it plays its usual one",
                }.Where(t => t.Length > 0));
                break;
            default: l.Problem = l.Text = "The app does not know this kind of item."; break;
        }
    }

    static IReadOnlyList<SongArrangement> Arrangements(Line l) => l.Here is { } here ? Library.Open(here).Arrangements : l.Source?.File?.Item.Arrangements ?? (IReadOnlyList<SongArrangement>)[];

    /// <summary>What a cue or the slide of a presentation does, with the names of its files.</summary>
    static string Describe(ServiceItem item)
    {
        var copy = ContentLinks.Unpack<ServiceItem>(ContentLinks.Pack(item).Json);
        ContentLinks.Visit(copy, (kind, name) => kind == ContentKind.MediaCue && name.Split(ProPresenterMedia.Mark) is [_, var file, _] ? file : name);
        var pictures = copy.Slides.SelectMany(s => s.Objects).Where(o => o.Kind == CanvasKind.Media).Select(o => $"Show {o.MediaFile}");
        var text = string.Join(" · ", pictures.Concat(copy.Slides[0].Media is { } media ? new[] { $"Play {media.Name}" } : []).Concat(copy.Slides[0].Actions.Steps.Select(SlideActions.TextOf)));
        return text.Length > 0 ? text : "Does nothing";
    }

    IEnumerable<Line> Coming => Services.Where(s => s.Comes).SelectMany(s => s.Lines).Where(l => l.Comes);

    /// <summary>What a coming cue or slide does outside of the app, such as the start of a stream, also through a macro of the library.</summary>
    public IReadOnlyList<string> Outside
    {
        get
        {
            var live = LiveState.Current;
            static IEnumerable<MacroStep> Working(IEnumerable<MacroStep> steps) => steps.Where(s => s.IsEnabled);
            IEnumerable<string> Of(IEnumerable<MacroStep> steps, string by, HashSet<string> seen) => Working(steps).SelectMany(step => step switch
            {
                CaptureStep c => new[] { $"{(c.On ? "starts" : "stops")} {c.Capture}{by}" },
                MidiStep => new[] { $"sends MIDI{by}" },
                RunMacroStep m when seen.Add(m.Macro) => live.Macros.FirstOrDefault(x => x.Name == m.Macro) is { } macro ? Of(macro.Steps, $" with the macro {m.Macro}", seen) : Enumerable.Empty<string>(),
                _ => Enumerable.Empty<string>(),
            });
            return Coming.Where(l => l.Here is null && l.Content is not null).SelectMany(l => l.Content!.Slides.SelectMany(s => Of(s.Actions.Steps, "", [])).Select(t => $"{(l.Header.Length > 0 && l.Kind == PlaylistItemKind.Cue ? $"{l.Header}, " : "")}{l.Name}: {t}")).Distinct().ToList();
        }
    }

    /// <summary>What the actions of the coming items name and the library does not have, such as "look Music". Such an action does nothing until an item has the name.</summary>
    public IReadOnlyList<string> NotHere
    {
        get
        {
            var names = new SortedSet<string>();
            foreach (var l in Coming.Where(l => l.Here is null && l.Content is not null))
                ContentLinks.Visit(l.Content!, (kind, name) =>
                {
                    bool own = kind is ContentKind.MediaCue or ContentKind.Group or ContentKind.Label or ContentKind.Shader or ContentKind.Presentation;
                    if (!own && (ContentNames.Find(kind, name) is not { } to || ContentNames.NameOf(kind, to.Id, to.Part) is null)) names.Add($"{Kinds.WordFor(kind).Replace('-', ' ')} {name}");
                    return name;
                });
            return names.ToList();
        }
    }

    // ---- Bring in ----

    /// <summary>What one import makes, by its name in the library.</summary>
    sealed record Made(List<Change> Changes, Batch Batch, List<(ProPresenterMedia Media, Guid Id, string Name)> Media, Dictionary<string, string> Names, List<ProPresenterImport.Song> Songs, List<ServiceItem> Others, List<(Service Service, string Id)> Services);

    /// <summary>The media that the coming items use, each with the library folder that they are for.</summary>
    Dictionary<ProPresenterMedia, string> NeededMedia()
    {
        var byKey = _file.Media.DistinctBy(m => m.Key).ToDictionary(m => m.Key);
        var needed = new Dictionary<ProPresenterMedia, string>();
        foreach (var l in Coming.Where(l => l.Here is null && l.Content is not null))
            ContentLinks.Visit(l.Content!, (kind, name) =>
            {
                if (kind == ContentKind.MediaCue && byKey.TryGetValue(name, out var m)) needed.TryAdd(m, l.Kind == PlaylistItemKind.Cue || l.Source!.Folder.Length == 0 ? CueFolder : l.Source.Folder);
                return name;
            });
        return needed;
    }

    /// <summary>For each file, the item of the bins that is the same: the same file that plays in the same way.</summary>
    static Dictionary<ProPresenterMedia, string> MediaHere(IEnumerable<ProPresenterMedia> media, Dictionary<ProPresenterMedia, string> hashes)
    {
        var files = AppLibrary.Store!.Read(db => db.Cues.AsNoTracking().Include(c => c.File).Where(c => c.DeletedAt == null && c.File != null).Select(c => new { c.Id, c.File!.Sha256 }).ToList()).ToDictionary(c => c.Id, c => c.Sha256);
        var items = MediaBin.Items.Where(i => i.Content is null).ToList();
        // A picture on a slide has its place and its size there, so how its item fills the screen does not count.
        static bool Plays(BinItem i, ProPresenterMedia m) => m == new ProPresenterMedia(m.Path, MediaKind.Image, Crop: m.Crop) ? i.Flip == Flip.None
            : (i.AtEnd, i.Foreground, i.Volume, i.Scale, i.Speed, i.Flip) == (m.AtEnd, m.Foreground, m.Volume, m.Scale, m.Speed, m.Flip) && Math.Abs(i.Start - m.Start) < 0.01 && Math.Abs(i.End - m.End) < 0.01;
        return media.Select(m => (Media: m, Item: items.Find(i => i.Kind == m.Kind && Plays(i, m)
            // A file that did not come along can be here already, and then only its name says so.
            && (hashes.TryGetValue(m, out var sha) ? files.GetValueOrDefault(i.Id) == sha : i.Name.Equals(m.Name, StringComparison.OrdinalIgnoreCase)))))
            .Where(p => p.Item is not null).ToDictionary(p => p.Media, p => p.Item!.Name);
    }

    /// <summary>Everything that decides whether two cues are the same one.</summary>
    static string Look(ServiceItem item) => string.Join('\n', item.Slides.Select(s => $"{item.Kind}|{s.Media?.Name}|{s.HotKey}|{s.IsEnabled}|{ContentJson.Write(s.Actions.Steps)}|{string.Join(",", s.Objects.Where(o => o.Kind == CanvasKind.Media).Select(o => o.MediaFile))}"));

    Made Prepare(List<(ProPresenterMedia Media, Guid Id)> arriving, Dictionary<ProPresenterMedia, string> here, Dictionary<ProPresenterMedia, string> folders)
    {
        // A name that the library does not have is no reason to stop: the step does nothing until something has the name.
        var batch = new Batch { KeepsIds = true };
        var made = new Made([], batch, [], here.ToDictionary(m => m.Key.Key, m => m.Value), [], [], []);
        var changes = made.Changes;
        var coming = Coming.ToList();

        // The media.
        var taken = ShaderCatalog.Taken(ShaderUse.Background).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var docs = new List<(Document, MediaKind)>();
        foreach (var (m, id) in arriving)
        {
            ProPresenterImport.NeedFolder(m.Kind == MediaKind.Audio ? FolderKind.Audio : FolderKind.Media, folders[m], batch, changes);
            var name = made.Names[m.Key] = Library.FreeName(m.Name, taken);
            taken.Add(name);
            made.Media.Add((m, id, name));
            var content = new JsonObject { ["AtEnd"] = m.AtEnd.ToString(), ["Volume"] = m.Volume, ["Start"] = m.Start, ["End"] = m.End };
            if (m.Kind != MediaKind.Audio) (content["Foreground"], content["Scale"], content["Flip"]) = (m.Foreground, m.Scale, (int)m.Flip);
            if (m.Kind == MediaKind.Video) content["Speed"] = m.Speed;
            docs.Add((new(Kinds.Media, id.ToString(), null, name, folders[m], content, name), m.Kind));
        }
        if (docs.Count > 0) changes.AddRange(Kinds.Media.Arrive(docs, batch));
        foreach (var item in Contents(coming)) Rename(item, made.Names);

        // The songs and the other presentations that the library does not have.
        var news = coming.Where(l => l.Kind == PlaylistItemKind.Presentation && l.Here is null).Select(l => l.Source!).Distinct().ToList();
        foreach (var s in news) ProPresenterImport.NeedFolder(FolderKind.Presentations, s.Folder, batch, changes);
        made.Songs.AddRange(news.Where(s => s.File!.Item.IsSong));
        if (made.Songs.Count > 0) ProPresenterImport.Add(made.Songs, [], false, batch, changes);
        void Add(ServiceItem item, string folder)
        {
            made.Others.Add(item);
            changes.Add(Kinds.Presentation.ChangeTo(new(Kinds.Presentation, null, null, item.Title, folder, Json.Object(), item.Title), item, folder.Length > 0 ? folder : null, batch));
        }
        foreach (var s in news.Where(s => !s.File!.Item.IsSong)) Add(s.File!.Item, s.Folder);

        // Cues with the same name and other actions get their header in their name.
        var cues = coming.Where(l => l.Kind == PlaylistItemKind.Cue).ToList();
        var ids = new Dictionary<string, (Guid Id, string Title)>();
        var ours = Library.All.Where(e => e.Kind != ItemKind.Song && e.Folder.Equals(CueFolder, StringComparison.OrdinalIgnoreCase)).ToList();
        var titles = ours.Select(e => e.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var looks = new Dictionary<Line, string>();
        foreach (var name in cues.GroupBy(l => l.Name, StringComparer.OrdinalIgnoreCase))
        {
            var (known, different) = (ours.Where(e => e.Title.StartsWith(name.Key, StringComparison.OrdinalIgnoreCase)).ToList(), new List<Line>());
            foreach (var l in name)
            {
                var look = looks[l] = $"{name.Key.ToUpperInvariant()}\n{Look(l.Content!)}";
                if (ids.ContainsKey(look)) continue;
                if (known.Find(e => look == $"{name.Key.ToUpperInvariant()}\n{Look(Library.Open(e))}") is { } same) ids[look] = (same.Id, same.Title);
                else { ids[look] = default; different.Add(l); }
            }
            bool alone = different.Count == 1 && known.Count == 0;
            foreach (var l in different)
            {
                if (!batch.Folders.Keys.Any(k => k.Item1 == FolderKind.Presentations && k.Item2 == CueFolder.ToUpperInvariant())) ProPresenterImport.NeedFolder(FolderKind.Presentations, CueFolder, batch, changes);
                var item = l.Content!;
                item.Title = Library.FreeName(alone || l.Header.Length == 0 ? l.Name : $"{l.Name} ({l.Header})", titles);
                titles.Add(item.Title);
                ids[looks[l]] = (item.Id, item.Title);
                Add(item, CueFolder);
            }
        }

        // The services.
        var kind = Kinds.Of("playlist");
        foreach (var s in Services.Where(s => s.Comes))
        {
            var sections = new JsonArray();
            void Header(string name, Windows.UI.Color? color) => sections.Add(new JsonObject { ["Name"] = name, ["Color"] = color is { } c ? ContentJson.ColorOf(c) : null, ["Items"] = new JsonArray() });
            foreach (var l in s.Lines.Where(l => l.Comes))
            {
                if (l.Kind == PlaylistItemKind.Header) { Header(l.Name.Length > 0 ? l.Name : "Header", l.Item.Color); continue; }
                if (sections.Count == 0) Header("Service", null);
                var entry = new JsonObject { ["Presentation"] = (l.Kind == PlaylistItemKind.Cue ? ids[looks[l]].Id : l.Here?.Id ?? l.Source!.File!.Item.Id).ToString() };
                if (Arrangements(l).FirstOrDefault(a => a.Name.Equals(l.Arrangement, StringComparison.OrdinalIgnoreCase)) is { } plays) entry["Arrangement"] = plays.Name;
                ((JsonArray)sections[^1]!["Items"]!).Add(entry);
            }
            var content = new JsonObject { ["Date"] = s.Date.ToString("s", CultureInfo.InvariantCulture), ["Sections"] = sections };
            // The songs of one music group say which group plays.
            var groups = s.Lines.Where(l => l.Comes && l.Kind == PlaylistItemKind.Presentation && (l.Here?.Kind == ItemKind.Song || l.Here is null && l.Source!.File!.Item.IsSong)).Select(l => l.Here?.Folder ?? l.Source!.Folder).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (groups is [{ Length: > 0 } group]) content["SongFolder"] = group;
            var id = Guid.CreateVersion7().ToString();
            changes.Add(kind.Prepare(new(kind, id, null, s.Name, null, content, $"{s.Name} {s.Date:yyyy-MM-dd}"), batch));
            made.Services.Add((s, id));
        }
        return made;
    }

    static IEnumerable<ServiceItem> Contents(IEnumerable<Line> lines) => lines.Where(l => l.Here is null).Select(l => l.Content).OfType<ServiceItem>().Distinct();
    static void Rename(ServiceItem item, Dictionary<string, string> names) => ContentLinks.Visit(item, (kind, name) => kind == ContentKind.MediaCue ? names.GetValueOrDefault(name, name) : name);

    /// <summary>
    /// Brings in the services that are on, with what they need, as one undo step. Ensures: nothing that is in the library changes; on an error or a cancel
    /// the library is as before, and a CommandException or an OperationCanceledException says so. Returns what came and what did not.
    /// </summary>
    /// <param name="by">Who imports; null is the caller of the command that runs.</param>
    internal async Task<JsonObject> RunAsync(bool dryRun = false, IProgress<(string File, double Part)>? progress = null, CancellationToken cancel = default, Caller? by = null)
    {
        Editor.SaveFirst();
        Compare();
        var folders = NeededMedia();
        var here = MediaHere(folders.Keys, _hashes);
        var arriving = folders.Keys.Where(m => !here.ContainsKey(m)).Select(m => (Media: m, Id: Guid.CreateVersion7())).ToList();
        var services = Services.Where(s => s.Comes).ToList();
        var outside = Outside;
        JsonObject Step()
        {
            Made? made = null;
            // The items go back to the keys of their media, so that the user can try again.
            void Back() { if (made is not null) { var was = made.Names.GroupBy(n => n.Value).ToDictionary(n => n.Key, n => n.First().Key); foreach (var i in Contents(Coming)) Rename(i, was); } }
            try
            {
                made = Prepare(arriving, here, folders);
                if (services.Count > 0) Editor.Commit(made.Changes, made.Batch, dryRun, services.Count == 1 ? $"Import {services[0].Name}, {services[0].Date:MMM d}" : $"Import {services.Count} services");
                var result = Tell(made, dryRun, outside);
                if (dryRun) Back();
                return result;
            }
            catch { Back(); throw; }
        }
        if (dryRun) return Step();
        var done = await StagedImport.RunAsync("An import of a playlist", (store, paths, added, stop) =>
        {
            for (int i = 0; i < arriving.Count; i++)
            {
                stop.ThrowIfCancellationRequested();
                var ((media, id), file) = (arriving[i], _file.FileOf(arriving[i].Media));
                progress?.Report((media.Name, (double)i / arriving.Count));
                int at = i;
                store.Stage(id, media.Kind == MediaKind.Audio, media.FileName, _hashes.GetValueOrDefault(media, ""), file?.Bytes ?? 0, file?.Open, f => MediaProbe.Read(f, paths, out _),
                    new Progress<double>(p => progress?.Report((media.Name, (at + p) / arriving.Count))), stop);
                added.Add(id);
            }
        }, () => by is null ? Step() : Caller.As(by, Step), cancel);
        var who = (by ?? Caller.Now).Subject;
        if (services.Count > 0) LiveState.Current.Announce($"{who} imported {(services.Count == 1 ? $"{services[0].Name}, {services[0].Date:MMM d}" : $"{services.Count} services")}");
        return done;
    }

    JsonObject Tell(Made made, bool dryRun, IReadOnlyList<string> outside)
    {
        var result = new JsonObject();
        if (dryRun) result["dryRun"] = true;
        result["services"] = new JsonArray(Services.Select(s =>
        {
            var o = new JsonObject { ["playlist"] = s.Playlist.Name, ["name"] = s.Name, ["date"] = s.Date.ToString("s", CultureInfo.InvariantCulture), ["result"] = s.Here is not null ? "already here" : s.IsOn ? "created" : "left out" };
            if (!s.Comes) return (JsonNode)o;
            if (!dryRun) o["id"] = made.Services.First(x => x.Service == s).Id;
            o["items"] = new JsonArray(s.Lines.Select(l =>
            {
                var line = new JsonObject { ["kind"] = l.Kind.ToString().ToLowerInvariant(), ["name"] = l.Name, ["is"] = l.Text };
                if (!l.IsOn) line["result"] = "left out";
                if (l.Problem.Length > 0) line["problem"] = l.Problem;
                if (l.Comes && l.Notes.Count > 0) line["differences"] = Editor.Lines(l.Notes.Select(n => n.Slides.Count > 0 ? $"{n.Text} {n.Where}." : n.Text));
                return (JsonNode?)line;
            }).ToArray());
            return o;
        }).ToArray());
        result["created"] = new JsonObject { ["services"] = made.Services.Count, ["songs"] = made.Songs.Count, ["presentations"] = Editor.Lines(made.Others.Select(i => i.Title)), ["media"] = Editor.Lines(made.Media.Select(m => m.Name)) };
        if (made.Media.Where(m => !_hashes.ContainsKey(m.Media)).Select(m => m.Name).ToList() is { Count: > 0 } lost) result["missingFiles"] = Editor.Lines(lost);
        if (made.Batch.Unknown.Count > 0) result["notHere"] = Editor.Lines(made.Batch.Unknown.Select(u => $"{Kinds.WordFor(u.Kind)}: {u.Name}").Order());
        if (outside.Count > 0) result["outside"] = Editor.Lines(outside);
        return result;
    }

    /// <summary>The services of the library that this import made. Requires: RunAsync is done.</summary>
    public IReadOnlyList<ServicePlan> MadeBy(JsonObject result) =>
        ((JsonArray)result["services"]!).Select(s => (string?)s!["id"]).OfType<string>().Select(id => Plans.All.FirstOrDefault(p => p.Id.ToString() == id)).OfType<ServicePlan>().ToList();
}
