using System.Globalization;
using System.Reflection;
using System.Text.Json.Nodes;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Commands;

/// <summary>One command as it came in. See <see cref="AgentProtocol"/> for the names and the options.</summary>
public sealed record Request(string Command, string[] Args, Dictionary<string, string> Flags, (string Name, string Text)[] Inputs)
{
    public bool Has(string flag) => Flags.TryGetValue(flag, out var v) && v != "false";
    public string? Flag(string name) => Flags.GetValueOrDefault(name);
    /// <summary>The device that asks; null for an agent on this computer.</summary>
    internal Caller? By { get; init; }
    /// <summary>The folder of the library that the request is for.</summary>
    internal string Library { get; init; } = AppLibrary.Folder;
}

/// <summary>
/// The commands of agents. Every way in goes through here: cpres.exe, and the devices of the network with <see cref="RemoteServer"/>. A command never opens a
/// dialog, and either does all that it says or throws a CommandException. Runs on the UI thread, one command at a time.
/// </summary>
public static class AgentCommands
{
    static LiveState Live => LiveState.Current;
    /// <summary>One command at a time.</summary>
    internal static readonly SemaphoreSlim One = new(1);

    /// <summary>These answer also when agents may not edit, so that an agent can tell the user why it cannot work.</summary>
    static readonly string[] Free = ["status", "show", "stop"];

    public static async Task<JsonNode> Run(Request r)
    {
        // The operator pressed Next now, not after a long import. So a live command that must wait is dropped.
        if (r.Command != "live") await One.WaitAsync();
        else if (!await One.WaitAsync(TimeSpan.FromSeconds(2))) throw new CommandException("conflict", "The app is busy with a long command, so nothing was done. Try again when it is over.");
        Caller.Set(r.By);
        try
        {
            if (r.Library != AppLibrary.Folder) throw Left();
            if (AgentProtocol.Commands.FirstOrDefault(c => c.Name == r.Command) is not { } info) throw CommandException.Usage($"There is no command \"{r.Command}\". The commands are {string.Join(", ", AgentProtocol.Commands.Select(c => c.Name))}.");
            var known = info.Options;
            if (r.Flags.Keys.FirstOrDefault(f => !known.Contains(f)) is { } other) throw CommandException.Usage($"{info.Name} has no option --{other}, so nothing was done. {(known.Length == 0 ? "It has no options." : $"It has {string.Join(", ", known.Select(k => $"--{k}"))}.")}");
            if (r.Flags.FirstOrDefault(f => AgentProtocol.Switches.Contains(f.Key) && f.Value is not ("true" or "false")) is { Key: { } unclear }) throw CommandException.Usage($"--{unclear} is on or off: --{unclear}, or --{unclear}=false.");
            if (!Free.Contains(info.Name) && !Caller.Now.CanRead) throw new CommandException("denied", $"Agents may not use this library. The user can allow that with the switch \"Read and edit content\" in {AgentAccess.Page}.");
            return info.Name switch
            {
                "status" => Status(),
                "kinds" => List(Kinds.All, k => new() { ["kind"] = k.Key, ["count"] = k.List().Count(), ["help"] = k.Help }),
                "describe" => Describe(r),
                "list" => await ListItems(r),
                "get" => Get(r),
                "apply" => await Apply(Editor.Parse(r.Inputs), r),
                "set" => await Set(r),
                "delete" => Delete(r),
                "restore" => r.Args.Length == 0 ? Editor.Deleted() : Editor.Restore(string.Join(' ', r.Args)),
                "undo" => Editor.UndoLast(),
                "text" => Text(r),
                "set-text" => SetText(r),
                "apply-theme" => ApplyTheme(r),
                "versions" => Versions(r),
                "resize" => Resize(r),
                "import" => await Import(r),
                "export" => await Export(r),
                "render" => await Render(r),
                "live" => RunLive(r),
                "pattern" => Pattern(r),
                "performance" => Speed(r),
                "open" => Open(r),
                "show" => App.ShowWindow() ? new JsonObject { ["window"] = true } : throw new CommandException("not-open", "The app is closing."),
                "stop" => Stop(),
                _ => throw new InvalidOperationException($"{info.Name} has no code."),
            };
        }
        finally { Caller.Set(null); One.Release(); }
    }

    /// <summary>For a request that waited while the user went to another workspace.</summary>
    internal static CommandException Left() => new("not-open", "The app opened another workspace, so nothing was done.");

    static JsonArray List<T>(IEnumerable<T> items, Func<T, JsonObject> item) => new(items.Select(i => (JsonNode?)item(i)).ToArray());
    static CommandException Usage(Request r) => CommandException.Usage($"Usage: cpres {r.Command} {AgentProtocol.Commands.First(c => c.Name == r.Command).Usage}");
    static Kind KindArg(Request r) => r.Args.Length > 0 ? Kinds.Of(r.Args[0]) : throw Usage(r);
    static void NeedLibrary() { if (AppLibrary.IsOpen) { ContentNames.Sync(); AppLibrary.ReadCurrentPlan(); } else Editor.SaveFirst(); }

    // ---- Read ----

    static JsonObject Status()
    {
        var on = Live.Layers.Where(l => l.IsOn).ToList();
        var result = new JsonObject
        {
            ["version"] = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3),
            ["workspace"] = AppLibrary.Workspace?.Name,
            ["isDemo"] = AppLibrary.Workspace?.IsDemo,
            ["library"] = AppLibrary.Folder,
            ["window"] = App.Window is not null,
            ["saved"] = AppLibrary.Store is not null && AppLibrary.SaveError.Length == 0,
            ["permissions"] = new JsonObject { ["edit"] = Caller.Now.CanEdit, ["live"] = Caller.Now.CanGoLive },
        };
        if (AppLibrary.Problem.Length > 0) result["problem"] = AppLibrary.Problem;
        if (AppLibrary.SaveError.Length > 0) result["saveError"] = AppLibrary.SaveError;
        if (!Caller.Now.CanRead) return result;
        result["service"] = Plans.All.FirstOrDefault(p => p.IsCurrent) is { } plan ? new JsonObject { ["name"] = plan.Name, ["date"] = plan.Date.ToString("s"), ["id"] = plan.Id.ToString() } : null;
        result["problems"] = List(SetupChecks.Find(), p => new() { ["area"] = p.Area.ToString(), ["text"] = p.Text, ["detail"] = p.Detail });
        static JsonObject Slide(Slide s) => new() { ["item"] = s.Item.Title, ["group"] = s.Group, ["slide"] = s.Number, ["onScreens"] = Live.IsOnAir(s.Item) };
        if (Live.LiveSlide is { } s) result["live"] = Slide(s);
        if (Live.Announcement is { } a) result["announcement"] = Slide(a);
        result["layers"] = List(on, l =>
        {
            var shown = new JsonObject { ["key"] = l.Key, ["name"] = l.Name, ["shows"] = l.Content };
            if (Live.SlideOn(l) is { } its) shown["slide"] = Slide(its);
            return shown;
        });
        var sounds = Live.PictureSounds();
        result["audioInputs"] = List(AudioInputs.All.Where(Live.IsHeard), a =>
        {
            var o = new JsonObject { ["name"] = a.Name, ["muted"] = a.IsMuted, ["signal"] = Math.Round(Live.InputLevel?.Invoke(a) ?? 0) };
            if (sounds.TryGetValue(a, out var video)) o["onWith"] = video.Name;
            if (Controls.Rendering.InputSounds.LatencyOf(a) is > 0 and var late) o["latencyMs"] = Math.Round(late * 1000);
            if (Controls.Rendering.InputSounds.Trouble(a) is { Length: > 0 } why) o["problem"] = why;
            return o;
        });
        result["captures"] = List(Live.CaptureRuns, c => new() { ["name"] = c.Preset.Name, ["state"] = c.Line });
        result["screens"] = List(Live.Screens, x => new() { ["key"] = x.Key, ["name"] = x.Name, ["on"] = x.IsEnabled && Live.IsGroupOn(x.Group), ["look"] = x.Look, ["shows"] = x.Device });
        return result;
    }

    static JsonNode Describe(Request r)
    {
        if (r.Args is ["live"]) return List(ScriptFunctions.All, f => new() { ["use"] = f.Usage, ["help"] = f.Help, ["does"] = f.Command ? "changes the output" : "gives a value" });
        var kind = KindArg(r);
        var result = new JsonObject { ["kind"] = kind.Key, ["help"] = kind.Help, ["canCreate"] = kind.CanCreate, ["canDelete"] = kind.CanDelete };
        if (kind.Rules.Length > 0) result["rules"] = Editor.Lines(kind.Rules);
        if (kind is SettingKind)
        {
            result["settings"] = List(kind.List().Where(s => r.Args.Length < 2 || s.Id == r.Args[1]), s => new() { ["name"] = s.Id, ["help"] = s.Detail, ["content"] = ContentJson.Schema(SettingKind.TypeOf(s.Id)) });
            return result;
        }
        result["document"] = $"{{\"kind\":\"{kind.Key}\", \"id\":…, \"revision\":…, \"name\":…, {(kind.Folders is null ? "" : "\"folder\":…, ")}\"content\":{{…}}}} from get. A new item has no id and no revision. A property of content that you leave out stays as it is; a list replaces the whole list.";
        var schema = ContentJson.Schema(kind.ContentType);
        foreach (var p in kind.Hidden.Append("Id").Append(kind.Key == "presentation" ? "Title" : "Name"))
        {
            (schema["properties"] as JsonObject)?.Remove(p);
            if (schema["required"] is JsonArray required && required.FirstOrDefault(n => n?.ToString() == p) is { } name) required.Remove(name);
        }
        result["content"] = schema;
        return result;
    }

    static async Task<JsonNode> ListItems(Request r)
    {
        var kind = KindArg(r);
        NeedLibrary();
        var items = kind.List();
        if (r.Has("unused"))
        {
            if (kind.Key != "media") throw CommandException.Usage("Only media has --unused.");
            var unused = await UnusedMedia.FindAsync();
            if (unused.Problem.Length > 0) throw new CommandException("conflict", unused.Problem);
            var ids = unused.Items.Select(i => i.Id.ToString()).ToHashSet();
            items = items.Where(i => ids.Contains(i.Id));
        }
        if (r.Flag("folder") is { } folder) items = items.Where(i => i.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase));
        if ((r.Flag("find") ?? (r.Args.Length > 1 ? string.Join(' ', r.Args[1..]) : null)) is { } find)
        {
            // A presentation is found by its words too, and the best match comes first.
            if (kind == Kinds.Presentation) { var all = items.ToDictionary(i => i.Id); items = LibrarySearch.Find(find).Select(h => all.GetValueOrDefault(h.Entry.Id.ToString())).Where(i => i is not null)!; }
            else items = items.Where(i => i.Name.Contains(find, StringComparison.OrdinalIgnoreCase) || i.Detail.Contains(find, StringComparison.OrdinalIgnoreCase));
        }
        return List(items, i =>
        {
            var o = new JsonObject { ["name"] = i.Name, ["id"] = i.Id };
            if (i.Folder.Length > 0) o["folder"] = i.Folder;
            if (i.Detail.Length > 0) o["detail"] = i.Detail;
            return o;
        });
    }

    static JsonNode Get(Request r)
    {
        var kind = KindArg(r);
        NeedLibrary();
        if (r.Has("all")) return new JsonArray(kind.List().ToList().Select(i => (JsonNode?)kind.Read(i.Id)).ToArray());
        if (r.Args.Length < 2) throw Usage(r);
        var found = r.Args[1..].Select(kind.Find).ToList();
        return found.Count == 1 ? kind.Read(found[0].Id) : new JsonArray(found.Select(i => (JsonNode?)kind.Read(i.Id)).ToArray());
    }

    static JsonObject Text(Request r)
    {
        if (r.Args.Length == 0) throw Usage(r);
        NeedLibrary();
        var found = Kinds.Presentation.Find(string.Join(' ', r.Args));
        return new() { ["text"] = SongEdit.ToReflow(PresentationKind.Open(found.Id)) + "\n", ["revision"] = Kinds.Presentation.Revision(found.Id) };
    }

    // ---- Edit ----

    static async Task<JsonNode> Apply(List<Document> docs, Request r)
    {
        await ShaderRules.Measure(docs.Select(d => d.Content));
        return Editor.Apply(docs, r.Has("dry-run"), r.Has("force"));
    }

    static async Task<JsonNode> Set(Request r)
    {
        // The name can come without quotes: what has an = starts the values.
        int values = Array.FindIndex(r.Args, a => a.Contains('='));
        if (values < 2) throw Usage(r);
        var kind = KindArg(r);
        Editor.SaveFirst();
        var item = kind.Find(string.Join(' ', r.Args[1..values]));
        var content = kind.Content(item.Id);
        string? name = null, folder = null;
        foreach (var a in r.Args[values..])
        {
            int cut = a.IndexOf('=');
            if (cut <= 0) throw CommandException.Usage($"\"{a}\" is not path=value.");
            var (path, value) = (a[..cut].Trim(), a[(cut + 1)..]);
            if (path.Equals("name", StringComparison.OrdinalIgnoreCase)) name = value;
            else if (path.Equals("folder", StringComparison.OrdinalIgnoreCase)) folder = value;
            else Json.Set(content, path, value);
        }
        return await Apply([new(kind, item.Id, kind.Revision(item.Id), name, folder, content, item.Name)], r);
    }

    static JsonObject Delete(Request r)
    {
        var kind = KindArg(r);
        if (r.Args.Length < 2) throw Usage(r);
        Editor.SaveFirst();
        return Editor.Delete(kind, r.Args[1..].Select(kind.Find).DistinctBy(i => i.Id).ToList(), r.Has("dry-run"), r.Has("force"));
    }

    static JsonObject SetText(Request r)
    {
        if (r.Args.Length == 0) throw Usage(r);
        if (r.Inputs is not [var (input, text)]) throw CommandException.Usage("set-text takes one text.");
        if (text.Trim().Length == 0) throw CommandException.Invalid("The text is empty.");
        try { text = TextFile.Clean(text); }
        catch (InvalidDataException e) { throw CommandException.Invalid($"{input}: {e.Message}"); }
        Editor.SaveFirst();
        var title = string.Join(' ', r.Args);
        var now = Kinds.Presentation.List().Any(i => i.Name.Equals(title, StringComparison.OrdinalIgnoreCase) || i.Id == title) ? Kinds.Presentation.Find(title) : null;
        var kind = ItemKind.Song;
        if (r.Flag("kind") is { } word && (!Enum.TryParse(word, true, out kind) || kind is ItemKind.Media or ItemKind.Scripture or ItemKind.Cue || int.TryParse(word, out _))) throw CommandException.Usage("--kind is song or presentation.");
        if (r.Has("headings") && (now is not null || kind != ItemKind.Song)) throw CommandException.Usage("--headings is for a new song. Write [Group] lines for the others.");
        var batch = new Batch { Force = r.Has("force") };
        if (now is not null)
        {
            if (r.Flag("revision") is { } seen && seen != Kinds.Presentation.Revision(now.Id) && !batch.Force) throw new CommandException("conflict", $"Someone changed {now.Name} after you read it. Read the text again and repeat your change.");
            if (r.Flag("kind") is not null && PresentationKind.Open(now.Id).Kind != kind) throw CommandException.Invalid($"{now.Name} is a {PresentationKind.Open(now.Id).Kind}, and that cannot change.");
        }
        else if (r.Flag("revision") is not null) throw CommandException.NotFound($"No presentation has the name \"{title}\".");

        ServiceItem copy;
        if (now is not null) copy = PresentationKind.Copy(now.Id);
        else
        {
            copy = SongEdit.FromText(title, kind, text, r.Has("headings")) ?? throw CommandException.Invalid("The text has no words.");
            copy.Title = title;
        }
        if (now is not null) SongEdit.ApplyReflow(copy, text);
        PresentationKind.CheckLength(copy, now is null ? null : PresentationKind.Open(now.Id), input);
        if (r.Flag("theme") is { } theme) Style(copy, theme);
        return Editor.Commit([Change(copy, now, r.Flag("folder"), batch)], batch, r.Has("dry-run"));
    }

    static JsonObject ApplyTheme(Request r)
    {
        var folder = r.Flag("folder");
        if (r.Args.Length == 0 || r.Args.Length == 1 && folder is null) throw Usage(r);
        Editor.SaveFirst();
        var items = r.Args[1..].Select(Kinds.Presentation.Find).ToList();
        if (folder is not null)
        {
            var there = Kinds.Presentation.List().Where(i => i.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase)).ToList();
            if (there.Count == 0) throw CommandException.NotFound($"No presentation is in a folder \"{folder}\".");
            items.AddRange(there);
        }
        var batch = new Batch();
        return Editor.Commit(items.DistinctBy(i => i.Id).ToList().Select(now =>
        {
            var copy = PresentationKind.Copy(now.Id);
            Style(copy, r.Args[0]);
            return Change(copy, now, null, batch);
        }).ToList(), batch, r.Has("dry-run"));
    }

    /// <summary>Lists, joins, splits and makes the versions of songs.</summary>
    static JsonObject Versions(Request r)
    {
        LibraryEntry Song(string name) => Library.Find(Guid.Parse(Kinds.Presentation.Find(name).Id)) ?? throw CommandException.Invalid($"{name} is only in a service, and not in the library.");
        if (r.Args.Length == 0)
        {
            if (r.Flags.Count > 0) throw Usage(r);
            NeedLibrary();
            return VersionChanges.List();
        }
        Editor.SaveFirst();
        bool dryRun = r.Has("dry-run");
        switch (r.Args)
        {
            case ["join", ..] when r.Has("all"):
                // With folders, only the songs of these. A library can hold other songs with the same titles that should stay as they are.
                var folders = r.Args[1..].Select(name => Library.FoldersOf(FolderKind.Presentations).Where(f => f.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)).Select(f => f.Name).FirstOrDefault() ?? throw CommandException.Invalid($"no presentation folder is named {name}.")).ToList();
                return VersionChanges.Join(SongVersions.SureGroups(folders.Count == 0 ? null : Library.All.Where(e => folders.Contains(e.Folder)).ToList()), dryRun);
            case ["join", _, _, ..] when !r.Has("all"):
                var songs = r.Args[1..].Select(Song).Distinct().ToList();
                if (songs.Find(s => s.Kind != ItemKind.Song) is { } other) throw CommandException.Invalid($"{other.Title} is no song, so it has no versions.");
                if (songs.Count < 2) throw Usage(r);
                return VersionChanges.Join(new[] { songs }, dryRun);
            case ["split", var name]: return VersionChanges.Split(Song(name), dryRun);
            case ["new", var name] when r.Flag("folder") is { } folder: return VersionChanges.New(Song(name), folder, dryRun);
            default: throw Usage(r);
        }
    }

    /// <summary>Changes the size of the slides, with their objects.</summary>
    static JsonObject Resize(Request r)
    {
        if (r.Args.Length < 2 || r.Args[0].ToLowerInvariant().Split('x', '×') is not [var w, var h]) throw Usage(r);
        if (!int.TryParse(w, out int wide) || !int.TryParse(h, out int high) || new SlideSize(wide, high) is var size && size != SlideSize.Of(wide, high)) throw CommandException.Usage($"A size is WIDTHxHEIGHT, each from {SlideSize.Least} to {SlideSize.Most}, such as 1440x1080.");
        Editor.SaveFirst();
        var batch = new Batch();
        return Editor.Commit(r.Args[1..].Select(Kinds.Presentation.Find).DistinctBy(i => i.Id).ToList().Select(now =>
        {
            var copy = PresentationKind.Copy(now.Id);
            SlideSize.Put(copy, size);
            return Change(copy, now, null, batch);
        }).ToList(), batch, r.Has("dry-run"));
    }

    static void Style(ServiceItem copy, string path)
    {
        var theme = Kinds.All.First(k => k.Key == "theme");
        if (!path.Contains('/')) { ThemeCatalog.Steps(ThemeCatalog.All.First(t => t.Id.ToString() == theme.Find(path).Id), null, copy.Slides).Do(); return; }
        var found = ThemeCatalog.All.SelectMany(t => t.Slides.Select(s => (Theme: t, Slide: s))).Where(x => ThemeCatalog.PathOf(x.Theme, x.Slide).Equals(path, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count == 0) throw CommandException.NotFound($"No theme slide is \"{path}\". They are {string.Join(", ", ThemeCatalog.All.SelectMany(t => t.Slides.Select(s => ThemeCatalog.PathOf(t, s))))}.");
        ThemeCatalog.Apply(found[0].Theme, found[0].Slide, copy.Slides);
    }

    static Change Change(ServiceItem copy, Listed? now, string? folder, Batch batch)
    {
        var doc = new Document(Kinds.Presentation, now?.Id, null, copy.Title, folder, Json.Object(), now?.Name ?? copy.Title);
        return Kinds.Presentation.ChangeTo(doc, now, copy, now?.Name ?? copy.Title, Kinds.Presentation.FolderOf(doc, now, batch), batch);
    }

    static async Task<JsonNode> Export(Request r)
    {
        var kind = KindArg(r);
        if (r.Flag("out") is not { Length: > 0 } file || !Path.IsPathFullyQualified(file)) throw CommandException.Usage("export needs --out with the full path of a file.");
        if (!Path.GetExtension(file).Equals(Package.Extension, StringComparison.OrdinalIgnoreCase)) throw CommandException.Usage($"The name of a package ends with {Package.Extension}.");
        if (!Package.Moves(kind)) throw CommandException.Invalid($"A {kind.Key} belongs to one PC, so it does not go in a package.");
        if (r.Args.Length < 2 && !r.Has("all")) throw Usage(r);
        NeedLibrary();
        var export = new PackageExport((r.Has("all") ? kind.List() : r.Args.Skip(1).Select(kind.Find)).Select(i => (kind, i.Id)));
        try { await export.WriteAsync(file, !r.Has("no-media"), without: r.Has("no-fonts") ? export.Fonts.ToHashSet(StringComparer.OrdinalIgnoreCase) : null); }
        catch (Exception e) when (AppLibrary.IsDiskError(e)) { throw new CommandException("not-saved", $"There is no package. {e.Message}"); }
        var result = new JsonObject { ["package"] = file, ["bytes"] = new FileInfo(file).Length, ["items"] = List(export.Items, i => new() { ["kind"] = i.Kind.Key, ["name"] = i.Name, ["chosen"] = i.IsRoot }) };
        if (export.Missing.Any()) result["missingFiles"] = Editor.Lines(export.Missing.Select(i => i.Name));
        bool Goes(LibraryFont f) => f.Files.Count > 0 && !r.Has("no-fonts") && !LibraryFonts.LeftOut.Contains(f.Family);
        if (export.FontFiles.Any(Goes)) result["fonts"] = Editor.Lines(export.FontFiles.Where(Goes).Select(f => f.Family));
        if (export.FontFiles.Any(f => !Goes(f))) result["fontsNotInside"] = Editor.Lines(export.FontFiles.Where(f => !Goes(f)).Select(f => $"{f.Family}: {(f.Files.Count > 0 ? "left out" : LibraryFonts.WhyNoCopy(f))}"));
        if (export.Stays.Count > 0) result["staysHere"] = Editor.Lines(export.Stays.Select(s => $"{s.Kind}: {s.Name}"));
        if (export.Problems.Count > 0) result["problems"] = Editor.Lines(export.Problems);
        return result;
    }

    static async Task<JsonNode> ImportPackage(Request r, string file)
    {
        var import = await PackageImport.OpenAsync(file);
        if (r.Flag("different") is { } what)
        {
            var choice = what switch { "keep" => PackageChoice.Leave, "replace" => PackageChoice.Replace, "both" => PackageChoice.Both, _ => throw CommandException.Usage("--different is keep, replace or both.") };
            foreach (var i in import.Items.Where(i => i.State == PackageState.Different && i.Choices.Contains(choice))) i.Choice = choice;
            import.Check();
        }
        var result = new JsonObject();
        if (r.Has("dry-run")) result["dryRun"] = true;
        var items = List(import.Items.Where(i => i.State != PackageState.Same), i =>
        {
            var o = new JsonObject { ["kind"] = i.Kind.Key, ["name"] = i.Name, ["result"] = !i.Comes ? "left out" : i.Choice switch { PackageChoice.Replace => "updated", PackageChoice.Both => "created as a second one", _ => "created" } };
            if (i.Problem.Length > 0) o["problem"] = i.Problem;
            if (i.IsWithoutFile && i.Comes) o["missingFile"] = true;
            if (i.OnAir is { } live) o["live"] = live;
            return o;
        });
        if (!r.Has("dry-run") && import.Items.Any(i => i.Comes)) await import.RunAsync();
        result["items"] = items;
        result["same"] = import.Items.Count(i => i.State == PackageState.Same);
        if (import.Fonts.Count > 0) result["missingFonts"] = Editor.Lines(import.Fonts);
        if (import.Installable.Count > 0) result["fontsToInstall"] = Editor.Lines(import.Installable);
        if (import.FontProblems.Count > 0) result["fontProblems"] = Editor.Lines(import.FontProblems);
        if (import.Unknown.Count > 0) result["notHere"] = Editor.Lines(import.Unknown.Select(u => $"{u.Kind}: {u.Name}"));
        return result;
    }

    static async Task<JsonNode> ImportSongs(Request r)
    {
        if (r.Args.FirstOrDefault(f => !Path.IsPathFullyQualified(f)) is { } part) throw CommandException.Usage($"{part}: give the full path.");
        if (r.Args.FirstOrDefault(f => !ProPresenterImport.IsOne(f)) is { } other) throw CommandException.Usage($"{other}: import songs of ProPresenter without other files.");
        if (r.Args.FirstOrDefault(f => !Path.Exists(f)) is { } gone) throw CommandException.NotFound($"{gone}: there is no such file.");
        if (r.Flag("different") is not null) throw CommandException.Usage("--different is for a package.");
        var kind = r.Flag("kind") switch { null or "song" => ItemKind.Song, "presentation" => ItemKind.Presentation, _ => throw CommandException.Usage("--kind is song or presentation.") };
        try { return (await ProPresenterImport.OpenAsync(r.Args, r.Flag("folder"), kind)).Run(r.Has("dry-run"), apart: r.Has("apart")); }
        catch (IOException e) { throw CommandException.Invalid(e.Message); }
    }

    static async Task<JsonNode> ImportPlaylist(Request r)
    {
        if (r.Args is not [var file]) throw CommandException.Usage("Import one playlist file at a time.");
        if (!Path.IsPathFullyQualified(file)) throw CommandException.Usage($"{file}: give the full path.");
        if (!File.Exists(file)) throw CommandException.NotFound($"{file}: there is no such file.");
        foreach (var other in new[] { "different", "kind", "folder" }) if (r.Flag(other) is not null) throw CommandException.Usage($"--{other} is not for a playlist.");
        try
        {
            using var import = await PlaylistImport.OpenAsync(file);
            if (r.Flag("time") is { } time) import.Time = TimeSpan.TryParseExact(time, ["h\\:mm", "hh\\:mm"], CultureInfo.InvariantCulture, out var at) ? at : throw CommandException.Usage("--time is a time of day such as 09:30.");
            if (r.Flag("name") is { } name) import.Name = name;
            foreach (var out_ in (r.Flag("without") ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var lines = import.Services.SelectMany(s => s.Lines).Where(l => l.Name.Equals(out_, StringComparison.OrdinalIgnoreCase)).ToList();
                if (lines.Count == 0) throw CommandException.NotFound($"--without: no item has the name \"{out_}\".");
                foreach (var l in lines) l.IsOn = false;
            }
            return await import.RunAsync(r.Has("dry-run"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw CommandException.Invalid($"{file}: {e.Message}"); }
    }

    static async Task<JsonNode> Import(Request r)
    {
        if (r.Args.Length == 0) throw Usage(r);
        Editor.SaveFirst();
        if (r.Args.Any(ProPresenterPlaylistFile.IsOne)) return await ImportPlaylist(r);
        foreach (var only in new[] { "without", "name", "time" }) if (r.Flag(only) is not null) throw CommandException.Usage($"--{only} is for a playlist of ProPresenter.");
        if (r.Args.Any(ProPresenterImport.IsOne)) return await ImportSongs(r);
        if (r.Has("apart")) throw CommandException.Usage("--apart is for songs of ProPresenter.");
        bool package = r.Args.Any(f => Path.GetExtension(f).Equals(Package.Extension, StringComparison.OrdinalIgnoreCase));
        bool slides = r.Args.Any(PowerPointFile.IsOne);
        if ((package || slides) && r.Args.Length > 1) throw CommandException.Usage($"Import one {(package ? "package" : "PowerPoint file")} at a time.");
        if (!package && r.Flag("different") is not null) throw CommandException.Usage("--different is for a package.");
        if (!package && !slides && r.Has("dry-run")) throw CommandException.Usage("--dry-run is for a package, a PowerPoint file or songs of ProPresenter.");
        foreach (var f in r.Args)
        {
            if (!Path.IsPathFullyQualified(f)) throw CommandException.Usage($"{f}: give the full path.");
            if (!File.Exists(f)) throw CommandException.NotFound($"{f}: there is no such file.");
            if (package) return await ImportPackage(r, f);
            if (slides)
            {
                try { using var import = await PowerPointImport.OpenAsync(f); return await import.RunAsync(r.Flag("folder"), r.Has("dry-run")); }
                catch (IOException e) { throw CommandException.Invalid($"{f}: {e.Message}"); }
            }
            if (!MediaStore.Types.ContainsKey(Path.GetExtension(f))) throw CommandException.Invalid($"{f}: the app cannot play this type. It can play {string.Join(", ", MediaStore.Types.Keys.Order())}.");
        }
        Guid? media = null, audio = null;
        if (r.Flag("folder") is { Length: > 0 } name)
        {
            media = Library.FoldersOf(FolderKind.Media).FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Id;
            audio = Library.FoldersOf(FolderKind.Audio).FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Id;
            foreach (var f in r.Args)
                if ((MediaStore.Types[Path.GetExtension(f)] == MediaType.Audio ? audio : media) is null)
                    throw CommandException.NotFound($"There is no folder \"{name}\" for {(MediaStore.Types[Path.GetExtension(f)] == MediaType.Audio ? "audio" : "media")}. Make it with apply and a document of the kind folder.");
        }
        var (added, failed) = await MediaBin.ImportAsync(r.Args, media, audio);
        AppLibrary.RefreshStillsAsync().Watch();
        if (added.Count == 0) throw CommandException.Invalid($"Nothing was imported. {string.Join(" ", failed)}");
        Live.Announce($"{Caller.Now.Subject} imported {(added.Count == 1 ? added[0].Name : $"{added.Count} files")}");
        var result = new JsonObject { ["imported"] = List(added, i => new() { ["kind"] = "media", ["name"] = i.Name, ["id"] = i.Id.ToString(), ["folder"] = i.Folder }) };
        if (failed.Count > 0) result["failed"] = Editor.Lines(failed);
        return result;
    }

    // ---- Pictures ----

    static async Task<JsonNode> Render(Request r)
    {
        if (r.Args.Length < 2) throw Usage(r);
        if (!int.TryParse(r.Flag("width") ?? "1280", NumberStyles.None, CultureInfo.InvariantCulture, out var width) || width is < 160 or > 3840) throw CommandException.Usage("--width goes from 160 to 3840.");
        var name = string.Join(' ', r.Args[1..]);
        NeedLibrary();
        if (r.Args[0].ToLowerInvariant() is "screen" or "screens")
        {
            var screen = Live.FindScreen(name)
                ?? throw CommandException.NotFound($"No screen has the name \"{name}\". They are {string.Join(", ", Live.Screens.Select(s => s.Name))}.");
            return await Picture(ItemPicture.OfScreen(screen), width);
        }
        var kind = Kinds.Of(r.Args[0]);
        var item = kind.Find(name);
        return await Picture(kind.Key switch
        {
            "presentation" => Pick(PresentationKind.Open(item.Id).Slides, s => s.Number.ToString(), ItemPicture.OfSlide),
            "theme" => Pick(ThemeCatalog.All.First(t => t.Id.ToString() == item.Id).Slides, s => s.Name, ItemPicture.OfThemeSlide),
            "prop" => ItemPicture.OfProp(PropCatalog.All.First(p => p.Id.ToString() == item.Id)),
            "mask" => ItemPicture.Of(MaskCatalog.All.First(m => m.Id.ToString() == item.Id)),
            "stage-layout" => ItemPicture.Of(StageLayout.All.First(l => l.Id.ToString() == item.Id)),
            "shader" => ItemPicture.Of(ShaderCatalog.All.First(s => s.Id.ToString() == item.Id)),
            "effect" => ItemPicture.Of(EffectKind.ById(item.Id)),
            _ => throw CommandException.Invalid($"A {kind.Key} has no picture. render works for a presentation, theme, prop, mask, stage-layout, shader, effect and screen."),
        }, width);

        OutputPlan Pick<T>(IList<T> slides, Func<T, string> named, Func<T, OutputPlan> plan)
        {
            var want = r.Flag("slide") ?? "1";
            return plan(int.TryParse(want, out var n) && n >= 1 && n <= slides.Count ? slides[n - 1] : slides.FirstOrDefault(s => named(s).Equals(want, StringComparison.OrdinalIgnoreCase)) ?? throw CommandException.NotFound($"{item.Name} has no slide {want}. It has {slides.Count}, counted from 1."));
        }
    }

    static async Task<JsonNode> Picture(OutputPlan plan, int width)
    {
        int height = width * 9 / 16;
        return new JsonObject { ["file"] = Convert.ToBase64String(await StillPictures.Png(plan, width, height)), ["type"] = "image/png", ["width"] = width, ["height"] = height };
    }

    // ---- The outputs ----

    static JsonObject Pattern(Request r)
    {
        if (r.Args.Length > 1) throw Usage(r);
        if (r.Args is [var name])
        {
            bool off = name.Equals("off", StringComparison.OrdinalIgnoreCase);
            if (!off && !TestPattern.All.Any(p => p.Kind.ToString().Equals(name, StringComparison.OrdinalIgnoreCase))) throw Usage(r);
            if (!Caller.Now.CanGoLive) throw CommandException.Live("A test pattern covers the screens.");
            if (App.Window is null) throw new CommandException("not-open", "The app has no window open, so no screen shows. Use show first.");
            var screen = r.Flag("screen") is not { } s ? "" : Live.FindScreen(s)?.Key ?? throw CommandException.NotFound($"No screen has the name \"{s}\". They are {string.Join(", ", Live.Screens.Select(x => x.Name))}.");
            if (r.Flag("logo") is { Length: > 0 } logo && MediaBin.Find(logo) is not { Kind: MediaKind.Image }) throw CommandException.NotFound($"No image in the library has the name \"{logo}\".");
            var color = r.Flag("color") ?? "#FFFFFF";
            if (!(color.Length == 7 && color[0] == '#' && color[1..].All(char.IsAsciiHexDigit))) throw CommandException.Usage("--color is #RRGGBB.");
            OutputWindows.Pattern = off ? null : new(Enum.Parse<PatternKind>(name, true), screen, r.Flag("text") ?? "", color, r.Flag("logo") ?? "");
        }
        var result = new JsonObject { ["pattern"] = OutputWindows.Pattern?.Kind.ToString().ToLowerInvariant() ?? "off" };
        if (OutputWindows.Pattern is { } p) result["screen"] = p.Screen.Length == 0 ? "every screen" : Live.FindScreen(p.Screen)?.Name;
        return result;
    }

    static JsonObject Speed(Request r)
    {
        if (r.Args.Length > 0) throw Usage(r);
        if (r.Has("reset")) Performance.Reset();
        static JsonNode Ms(double ms) => Math.Round(ms, 1);
        static JsonObject? Time(Timed kind, double limit) => Performance.Of(kind) is not { } t ? null : new() { ["count"] = t.Count, ["lastMs"] = Ms(t.Last), ["medianMs"] = Ms(t.Median), ["longestMs"] = Ms(t.Longest), ["limitMs"] = limit };
        static JsonObject Series(PictureCount.Series s) => new() { ["pictures"] = s.Pictures, ["late"] = s.Late, ["longestMs"] = Ms(s.Longest), ["heldFor1To5Pictures"] = new JsonArray([.. s.Held.Select(n => (JsonNode)n)]) };
        return new()
        {
            ["since"] = Performance.Since.ToString("s"),
            ["start"] = Performance.Start is { } start ? new JsonObject { ["ms"] = Ms(start), ["limitMs"] = Performance.StartLimit } : null,
            ["click"] = Time(Timed.Click, Performance.ClickLimit),
            ["command"] = Time(Timed.Command, Performance.ClickLimit),
            ["screensOn"] = Time(Timed.On, Performance.SwitchLimit),
            ["screensOff"] = Time(Timed.Off, Performance.SwitchLimit),
            ["outputs"] = List(OutputWindows.Counts, o =>
            {
                var n = o.Count.Now;
                var result = new JsonObject { ["screen"] = o.Screen.Name, ["shows"] = o.Output.Label, ["picturesEachSecond"] = Ms(n.Rate), ["bits"] = n.Bits, ["moves"] = Series(n.Moves) };
                if (n.Video.Pictures > 0) { result["video"] = Series(n.Video); result["video"]!["normalMs"] = Ms(n.Normal); result["video"]!["limitMs"] = Performance.VideoLimit; }
                return result;
            }),
            ["pagesInMemory"] = new JsonObject(Performance.Pages.Select(p => KeyValuePair.Create(p.Name, (JsonNode?)p.Count))),
            ["about"] = "Each time ends when Windows gives the picture to the display. The delay of the display comes after that. start: from the start of the program to its first picture. click: from the mouse or the key to the first picture of the change; a transition only begins there. command: the same for a change from a menu, a macro, a timer or an agent. screensOff ends when Windows hides the output. moves: pictures of all that moves, late by half a picture or more. video: new pictures of a video, late when the one before them stayed longer than normalMs; a video with 24 each second holds some for 50 ms on a display with 60. A window that another window covers has no numbers, because Windows does not show it. pagesInMemory: 2 or 3 of one page are normal; a number that grows with each visit is a fault.",
        };
    }

    // ---- The live show ----

    static JsonObject RunLive(Request r)
    {
        var code = r.Args.Length > 0 ? string.Join('\n', r.Args) : r.Inputs is [var (_, text)] ? text : throw Usage(r);
        bool dry = r.Has("dry-run");
        if (!dry && !Caller.Now.CanGoLive) throw CommandException.Live("This command changes the screens.");
        if (!dry && !Live.IsAttended) throw new CommandException("not-open", "The app has no window open, so nobody sees the live output. Use show first.");
        if (Script.Check(code, script: true) is { } wrong) throw CommandException.Invalid($"{wrong}. See describe live.");
        var macro = new Macro { Name = "Agent" };
        macro.Steps.Add(new ScriptStep { Code = code });
        var (_, changes, notes) = Live.DryRun(macro);
        var bad = notes.Where(n => n.StartsWith("Line ", StringComparison.Ordinal)).Concat(Live.DrySkips).Distinct().ToList();
        if (bad.Count > 0 && !r.Has("force")) throw CommandException.Invalid($"Nothing changed. {string.Join(" ", bad)}");
        if (dry) return new() { ["dryRun"] = true, ["changes"] = Editor.Lines(changes), ["notes"] = Editor.Lines(notes) };
        Live.RunMacro(macro, Caller.Now.Name);
        return new() { ["done"] = Editor.Lines(macro.Log), ["live"] = Status()["live"]?.DeepClone() };
    }

    static JsonObject Open(Request r)
    {
        if (r.Args.Length == 0) throw Usage(r);
        Editor.SaveFirst();
        var id = Kinds.Of("playlist").Find(string.Join(' ', r.Args)).Id;
        var plan = Plans.All.First(p => p.Id.ToString() == id);
        if (plan.IsTemplate) throw CommandException.Invalid($"{plan.Name} is a template. Make a playlist from it first.");
        // With a window, this changes the running order that the operator works with.
        if (!plan.IsCurrent && App.Window is not null && !Caller.Now.CanGoLive) throw CommandException.Live("The operator has another service open.");
        Live.OpenPlan(plan);
        return new() { ["open"] = plan.Name, ["date"] = plan.Date.ToString("s") };
    }

    static JsonObject Stop()
    {
        if (App.Window is not null) throw new CommandException("in-use", "The app has its window open, so the user closes it.");
        if (AppLibrary.IsOpen) Editor.SaveFirst();
        App.EndSoon();
        return new() { ["stopped"] = true };
    }
}
