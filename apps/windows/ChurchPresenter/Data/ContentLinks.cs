using System.Text.Json;
using System.Text.RegularExpressions;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Data;

/// <summary>
/// One name that content uses, and the item it means. Content holds names, because that is what the operator reads and types
/// (a script says play("Clouds loop")). The link keeps the id beside the name, so the name can follow a rename.
/// Part is the theme slide inside a theme.
/// </summary>
public sealed record ContentLink(ContentKind Kind, Guid Id, string Name, Guid? Part = null);

/// <summary>
/// Every place where content names other content. Save collects the names from here, load and rename change them here, so
/// the three can never disagree about where a name can be. A new field that names an item needs one line in Visit.
/// </summary>
public static partial class ContentLinks
{
    /// <summary>Calls visit with each name in the content and writes back what it returns. An empty name means "none" and is not visited.</summary>
    public static void Visit(object content, Func<ContentKind, string, string> visit)
    {
        string V(ContentKind kind, string name) => name.Length == 0 ? name : visit(kind, name);
        switch (content)
        {
            case ServiceItem item:
                item.Theme = V(ContentKind.Theme, item.Theme);
                foreach (var s in item.Slides) Visit(s, visit);
                break;
            case Slide s:
                if (s.Media is { } m && V(ContentKind.MediaCue, m.Name) is var cue && cue != m.Name) s.Media = m with { Name = cue };
                foreach (var step in s.Actions.Steps) Visit(step, visit);
                foreach (var o in s.StoredObjects ?? []) o.MediaFile = V(ContentKind.MediaCue, o.MediaFile);
                break;
            case Theme theme:
                foreach (var s in theme.Slides)
                {
                    s.MediaAction = V(ContentKind.MediaCue, s.MediaAction);
                    foreach (var o in s.Objects) o.MediaFile = V(ContentKind.MediaCue, o.MediaFile);
                }
                break;
            case LookPreset look:
                foreach (var (screen, set) in look.Layers.ToList())
                    if (V(ContentKind.LayerSet, set) is var now && now != set) look.Layers[screen] = now;
                break;
            case ShowMessage message:
                message.Template = TimerToken().Replace(message.Template, t => $"{{timer:{V(ContentKind.Timer, t.Groups[1].Value)}}}");
                break;
            case AudioPlaylist list:
                for (int i = 0; i < list.Tracks.Count; i++)
                    if (V(ContentKind.MediaCue, list.Tracks[i]) is var track && track != list.Tracks[i]) list.Tracks[i] = track;
                // A renamed song can take the name of a deleted one that still has a choice here. The song that is there wins.
                var loops = list.LoopChoices.Select(p => (Was: p.Key, Now: V(ContentKind.MediaCue, p.Key), p.Value)).OrderBy(p => p.Now != p.Was).ToList();
                if (loops.All(p => p.Now == p.Was)) break;
                list.LoopChoices.Clear();
                foreach (var p in loops) list.LoopChoices[p.Now] = p.Value;
                break;
            case Macro macro:
                foreach (var step in macro.Steps) Visit(step, visit);
                foreach (var t in macro.Triggers)
                    t.Value = t.Kind switch
                    {
                        TriggerKind.TimerEnds => V(ContentKind.Timer, t.Value),
                        TriggerKind.ItemLive => V(ContentKind.Presentation, t.Value),
                        _ => t.Value,
                    };
                break;
            case PresentationSummary p:
                p.Theme = V(ContentKind.Theme, p.Theme);
                if (p.First is { } first) Visit(first, visit);
                break;
            case MacroStep step: VisitStep(step, V); break;
        }
    }

    static void VisitStep(MacroStep step, Func<ContentKind, string, string> v)
    {
        switch (step)
        {
            case CueStep s: s.Source = v(ContentKind.MediaCue, s.Source); break;
            case MessageStep s: s.Message = v(ContentKind.Message, s.Message); break;
            case TimerStep s: s.Timer = v(ContentKind.Timer, s.Timer); break;
            case PropStep s: s.Prop = v(ContentKind.Prop, s.Prop); break;
            case GoToStep s: s.Item = v(ContentKind.Presentation, s.Item); break;
            case RunMacroStep s: s.Macro = v(ContentKind.Macro, s.Macro); break;
            case LookStep s: s.Look = v(s.Screen.Length == 0 ? ContentKind.Look : ScreenLook(s.Screen), s.Look); break;
            // A color, a text or a shader name on a layer is not a cue, and the names index then leaves it alone.
            case LayerStep s: s.Content = v(ContentKind.MediaCue, s.Content); break;
            case IfStep s: s.Condition = Script(s.Condition, v); break;
            case RepeatStep s: s.Times = Script(s.Times, v); break;
            case SetVariableStep s: s.Value = Script(s.Value, v); break;
            case ScriptStep s: s.Code = Script(s.Code, v); break;
        }
    }

    /// <summary>A screen's own choice is a layer set, or a stage layout on a stage screen. A macro names the screen by its name or key.</summary>
    static ContentKind ScreenLook(string screen) =>
        LiveState.Current.FindScreen(screen) is { Group: ScreenGroup.Stage } ? ContentKind.StageLayout : ContentKind.LayerSet;

    /// <summary>The names in script calls. Only a call whose arguments are plain quoted texts names content; an expression does not.</summary>
    static string Script(string code, Func<ContentKind, string, string> v) => Call().Replace(code, call =>
    {
        var texts = call.Groups["text"].Captures;
        int at = texts.Count == 1 ? 0 : 1;
        ContentKind? kind = (call.Groups["name"].Value.ToLowerInvariant(), texts.Count) switch
        {
            ("play", 1) => ContentKind.MediaCue,
            ("show", 1) => ContentKind.Message,
            ("prop", 1) => ContentKind.Prop,
            ("look", 1) => ContentKind.Look,
            ("look", 2) => ScreenLook(texts[0].Value),
            ("layer", 2) => ContentKind.MediaCue,
            ("timer" or "running" or "start" or "stop" or "reset", 1) => ContentKind.Timer,
            ("run", 1) => ContentKind.Macro,
            ("goto", 1) => ContentKind.Presentation,
            _ => null,
        };
        if (kind is not { } k) return call.Value;
        var text = texts[at];
        // A script has no way to write a quote inside a text, so a name with one keeps the old text.
        var now = v(k, text.Value);
        int from = text.Index - call.Index;
        return now == text.Value || now.Contains('"') ? call.Value : call.Value[..from] + now + call.Value[(from + text.Length)..];
    });

    [GeneratedRegex(@"\{timer:([^}]+)\}")] private static partial Regex TimerToken();
    [GeneratedRegex("""\b(?<name>[A-Za-z]+)\s*\(\s*"(?<text>[^"]*)"(?:\s*,\s*(?:"(?<text>[^"]*)"|\d+))?\s*\)""")] private static partial Regex Call();

    // ---- The stored form ----

    sealed record Envelope(ContentLink[]? Links, JsonElement Content);

    /// <summary>The content as the library stores it, with a link for each name in it.</summary>
    public static (string Json, IReadOnlyList<ContentLink> Links) Pack(object content)
    {
        var links = new Dictionary<(ContentKind, string), ContentLink>();
        Visit(content, (kind, name) =>
        {
            if (!links.ContainsKey((kind, name)) && ContentNames.Find(kind, name) is { } to) links[(kind, name)] = new(kind, to.Id, name, to.Part);
            return name;
        });
        var list = links.Values.ToArray();
        return (ContentJson.Write(new Envelope(list.Length > 0 ? list : null, ContentJson.Element(content))), list);
    }

    /// <summary>
    /// Reads one empty item of each kind. .NET prepares each type at its first use, and that takes longer than all of the reading in a
    /// start. Another thread does it while the window is made.
    /// </summary>
    public static void WarmUp()
    {
        object[] all = [new Theme(), new PropItem(), new StageLayout(), new Look(), new LookPreset(), new ClearGroup(), new ShowTimer(), new ShowMessage(), new AudioPlaylist(), new Macro(), new ServicePlan(), new ServiceItem { Slides = { new Slide() } }];
        // Without the names, which belong to the UI thread.
        foreach (var item in all) ContentJson.Read(ContentJson.Read<Envelope>(ContentJson.Write(new Envelope([], ContentJson.Element(item)))).Content, item.GetType());
    }

    /// <summary>
    /// Reads stored content. Ensures: a name whose item got a new name while this content was not loaded has the new one.
    /// </summary>
    public static T Unpack<T>(string json) where T : class => (T)Unpack(json, typeof(T));

    public static object Unpack(string json, Type type)
    {
        var e = ContentJson.Read<Envelope>(json);
        var content = ContentJson.Read(e.Content, type);
        if (e.Links is not { Length: > 0 }) return content;
        var names = new Dictionary<(ContentKind, string), string>();
        foreach (var link in e.Links)
        {
            if (ContentNames.NameOf(link.Kind, link.Id, link.Part) is { } now) { ContentNames.Prefer(link, now); if (now != link.Name) names[(link.Kind, link.Name)] = now; }
            // The item is deleted. Its id stays known, so the next save keeps the link and a restore finds it again.
            else ContentNames.Remember(link);
        }
        if (names.Count > 0) Visit(content, (kind, name) => names.GetValueOrDefault((kind, name), name));
        return content;
    }
}

/// <summary>
/// The names of everything in the open library. Sync runs before each save: it finds what got a new name since the last
/// time and changes that name in all loaded content and in what is on the screens.
/// </summary>
public static class ContentNames
{
    public readonly record struct Target(Guid Id, Guid? Part);

    static Dictionary<(ContentKind Kind, string Name), Target> _byName = [];
    static Dictionary<(ContentKind Kind, Guid Id, Guid? Part), string> _byId = [];
    /// <summary>Names of items that are gone. A name in content still means the deleted item until another item takes the name.</summary>
    static readonly Dictionary<(ContentKind Kind, string Name), Target> _gone = [];
    /// <summary>Names that items had before a rename. An undo can bring one back.</summary>
    static readonly Dictionary<(ContentKind Kind, string Name), Target> _former = [];

    /// <summary>
    /// The item whose name someone types now. Content keeps its last whole name until the typing ends, because a half-typed
    /// name can be empty or be the name of another item.
    /// </summary>
    public static Guid? Typing { get; set; }

    /// <summary>The item a name means now, a deleted one included, or null.</summary>
    public static Target? Find(ContentKind kind, string name) =>
        _byName.TryGetValue((kind, name), out var t) || _gone.TryGetValue((kind, name), out t) ? t : null;

    /// <summary>The name an item has now; null when it is deleted.</summary>
    public static string? NameOf(ContentKind kind, Guid id, Guid? part = null) => _byId.GetValueOrDefault((kind, id, part));

    /// <summary>Adds names before the items themselves are loaded, so that what is read first can already follow them.</summary>
    public static void Index(IEnumerable<(ContentKind Kind, Guid Id, Guid? Part, string Name)> names)
    {
        foreach (var (kind, id, part, name) in names) { _byName.TryAdd((kind, name), new(id, part)); _byId.TryAdd((kind, id, part), name); }
    }

    /// <summary>Two songs can have one title. Then the name means the one that stored content points to, as it did before the start.</summary>
    public static void Prefer(ContentLink link, string now) => _byName[(link.Kind, now)] = new(link.Id, link.Part);

    public static void Remember(ContentLink link) => _gone[(link.Kind, link.Name)] = new(link.Id, link.Part);

    public static void Clear() { _byName = []; _byId = []; _gone.Clear(); _former.Clear(); Typing = null; }

    /// <summary>Everything that has a name another item can use.</summary>
    static IEnumerable<(ContentKind Kind, Guid Id, Guid? Part, string Name)> Now()
    {
        var live = LiveState.Current;
        foreach (var e in Library.All) yield return (ContentKind.Presentation, e.Id, null, e.Title);
        foreach (var i in live.Items) if (Library.Find(i.Id) is null) yield return (ContentKind.Presentation, i.Id, null, i.Title);
        foreach (var t in ThemeCatalog.All) foreach (var s in t.Slides) yield return (ContentKind.Theme, t.Id, s.Id, ThemeCatalog.PathOf(t, s));
        foreach (var p in PropCatalog.All) yield return (ContentKind.Prop, p.Id, null, p.Name);
        foreach (var l in StageLayout.All) yield return (ContentKind.StageLayout, l.Id, null, l.Name);
        foreach (var l in LookCatalog.All) yield return (ContentKind.LayerSet, l.Id, null, l.Name);
        foreach (var l in LookPresets.All) yield return (ContentKind.Look, l.Id, null, l.Name);
        foreach (var t in live.Timers) yield return (ContentKind.Timer, t.Id, null, t.Name);
        foreach (var m in live.Messages) yield return (ContentKind.Message, m.Id, null, m.Name);
        foreach (var m in live.Macros) yield return (ContentKind.Macro, m.Id, null, m.Name);
        foreach (var c in MediaBin.Items) yield return (ContentKind.MediaCue, c.Id, null, c.Name);
    }

    /// <summary>
    /// Takes in new, renamed and deleted items. Ensures: a name in loaded content that meant a renamed item has the item's
    /// new name; two items that swapped names swap in the content too.
    /// </summary>
    public static void Sync()
    {
        var byName = new Dictionary<(ContentKind, string), Target>();
        var byId = new Dictionary<(ContentKind, Guid, Guid?), string>();
        foreach (var (kind, id, part, typed) in Now())
        {
            var name = id == Typing && _byId.TryGetValue((kind, id, part), out var whole) ? whole : typed;
            // Two songs can have one title. The item that had it first keeps it.
            if (!byName.TryAdd((kind, name), new(id, part)) && _byName.TryGetValue((kind, name), out var first) && first == new Target(id, part)) byName[(kind, name)] = first;
            byId.TryAdd((kind, id, part), name);
        }
        var renamed = new Dictionary<(ContentKind, string), string>();
        foreach (var ((kind, name), was) in _byName)
        {
            if (!byId.TryGetValue((kind, was.Id, was.Part), out var now)) _gone[(kind, name)] = was;
            else if (now != name) { renamed[(kind, name)] = now; _former[(kind, name)] = was; }
        }
        (_byName, _byId) = (byName, byId);
        foreach (var key in _gone.Keys.Where(byName.ContainsKey).ToList()) _gone.Remove(key);
        if (renamed.Count == 0) return;
        string Map(ContentKind kind, string name) => renamed.GetValueOrDefault((kind, name), name);
        foreach (var content in AppLibrary.Loaded()) ContentLinks.Visit(content, Map);
        LiveState.Current.RenameLive(Map);
    }

    /// <summary>
    /// Call after an undo or a redo. It can bring back content that was not there during a rename. Ensures: an old name that no
    /// item has now becomes the present name of the item that had it.
    /// </summary>
    public static void Refresh()
    {
        Sync();
        if (_former.Count == 0) return;
        string Map(ContentKind kind, string name) =>
            !_byName.ContainsKey((kind, name)) && _former.TryGetValue((kind, name), out var item) && NameOf(kind, item.Id, item.Part) is { } now ? now : name;
        foreach (var content in AppLibrary.Loaded()) ContentLinks.Visit(content, Map);
        LiveState.Current.RenameLive(Map);
    }
}
