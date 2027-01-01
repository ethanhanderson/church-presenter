using System.Text.Json;
using System.Text.RegularExpressions;
using ChurchPresenter.Storage;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>
/// One name that content uses, and the item it means. Content holds names, because that is what the operator reads and types
/// (a script says play("Clouds loop")). The link keeps the id beside the name, so the name can follow a rename.
/// Part is the theme slide inside a theme, or null for the whole theme. Color is the color that a group had at the save: slides keep a color of their own, so
/// this tells whether the group got another one since then.
/// </summary>
public sealed record ContentLink(ContentKind Kind, Guid Id, string Name, Guid? Part = null, Color? Color = null);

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
                item.Transition = Transition(item.Transition);
                foreach (var s in item.Slides) Visit(s, visit);
                foreach (var a in item.Arrangements)
                    for (int i = 0; i < a.Order.Count; i++)
                        if (V(ContentKind.Group, a.Order[i]) is var part && part != a.Order[i]) a.Order[i] = part;
                // A group that only got another name is no new group.
                if (item.KnownGroups is { } known && known.Select(g => V(ContentKind.Group, g)).ToList() is var groups && !groups.SequenceEqual(known)) item.KnownGroups = groups;
                break;
            case Slide s:
                s.Group = V(ContentKind.Group, s.Group);
                s.SlideLabel = V(ContentKind.Label, s.SlideLabel);
                s.Theme = V(ContentKind.Theme, s.Theme);
                if (s.Media is { } m && V(ContentKind.MediaCue, m.Name) is var cue && cue != m.Name) s.Media = m with { Name = cue };
                foreach (var step in s.Actions.Steps) Visit(step, visit);
                s.Shader = V(ContentKind.MediaCue, s.Shader);
                s.Transition = Transition(s.Transition);
                foreach (var o in s.StoredObjects ?? []) Object(o);
                break;
            case Theme theme:
                foreach (var s in theme.Slides)
                {
                    s.MediaAction = V(ContentKind.MediaCue, s.MediaAction);
                    if (s.Groups.Select(g => V(ContentKind.Group, g)).ToArray() is var uses && !uses.SequenceEqual(s.Groups)) s.Groups = uses;
                    foreach (var o in s.Objects) Object(o);
                }
                break;
            case Shader shader:
                shader.Transition = Transition(shader.Transition);
                shader.Filters = Filters(shader.Filters);
                foreach (var o in shader.Layers) Object(o);
                break;
            case VideoInput input:
                input.Transition = Transition(input.Transition);
                input.Filters = Filters(input.Filters);
                input.Sound = V(ContentKind.AudioInput, input.Sound);
                break;
            case CapturePreset capture:
                capture.Input = V(ContentKind.AudioInput, capture.Input);
                break;
            case SavedStyle style:
                style.Fills = Fills(style.Fills);
                break;
            case Mask mask:
                foreach (var o in mask.Objects) Object(o);
                break;
            case StageLayout layout:
                foreach (var o in layout.Objects) Object(o);
                break;
            case PropItem prop:
                prop.Transition = V(ContentKind.Shader, prop.Transition);
                foreach (var o in prop.Objects) Object(o);
                break;
            case LookPreset look:
                foreach (var (screen, set) in look.Layers.ToList())
                    if (V(ContentKind.LayerSet, set) is var now && now != set) look.Layers[screen] = now;
                break;
            case Look set:
                set.Theme = V(ContentKind.Theme, set.Theme);
                foreach (var (layer, mask) in set.Masks.ToList())
                    if (V(ContentKind.Mask, mask) is var cuts && cuts != mask) set.Masks[layer] = cuts;
                break;
            case ShowMessage message:
                message.Template = Timers(message.Template);
                message.Theme = V(ContentKind.Theme, message.Theme);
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
                        TriggerKind.GroupLive => V(ContentKind.Group, t.Value),
                        TriggerKind.LookLive => V(ContentKind.Look, t.Value),
                        _ => t.Value,
                    };
                break;
            case PresentationSummary p:
                p.Theme = V(ContentKind.Theme, p.Theme);
                p.GroupNames = p.GroupNames?.Select(g => V(ContentKind.Group, g)).ToArray();
                if (p.First is { } first) Visit(first, visit);
                break;
            case MacroStep step: VisitStep(step, V); break;
        }
        string Timers(string text) => TimerToken().Replace(text, t => $"{{timer:{V(ContentKind.Timer, t.Groups[1].Value)}}}");
        // The names of the app's own filters and transitions are in no index, so they stay as they are.
        Transition? Transition(Transition? t) => t is not null && V(ContentKind.Shader, t.Name) is var now && now != t.Name ? t with { Name = now } : t;
        void Object(CanvasObject o)
        {
            o.MediaFile = V(ContentKind.MediaCue, o.MediaFile);
            o.Shader = V(ContentKind.MediaCue, o.Shader);
            o.Material = V(ContentKind.Shader, o.Material);
            o.Filters = Filters(o.Filters);
            o.Values = Values(o.Values);
            foreach (var slot in SavedStyles.Slots) slot.Set(o, V(ContentKind.Style, slot.Get(o)));
            if (o.ComesIn is { Move: { } comes } @in) o.ComesIn = @in with { Move = Transition(comes) };
            if (o.GoesOut is { Move: { } goes } @out) o.GoesOut = @out with { Move = Transition(goes) };
            (o.Fills, o.TextFills, o.StrokeFills) = (Fills(o.Fills), Fills(o.TextFills), Fills(o.StrokeFills));
            if (o.Text.Contains("{timer:")) o.Text = Timers(o.Text);
            if (o.Text.Contains("{recording:")) o.Text = CaptureToken().Replace(o.Text, t => $"{{recording:{V(ContentKind.Capture, t.Groups[1].Value)}}}");
            if (o.Show is ShowRule.TimerRuns or ShowRule.Captures) o.ShowFor = V(o.Show == ShowRule.TimerRuns ? ContentKind.Timer : ContentKind.Capture, o.ShowFor);
            if (o.Versions.Count > 0) o.Versions = o.Versions.Mapped(set => V(ContentKind.LayerSet, set), (own, name, value) => (name, value) switch
            {
                (nameof(CanvasObject.MediaFile) or nameof(CanvasObject.Shader), string media) => V(ContentKind.MediaCue, media),
                (nameof(CanvasObject.Material), string material) => V(ContentKind.Shader, material),
                (nameof(CanvasObject.TextStyle) or nameof(CanvasObject.FillStyle) or nameof(CanvasObject.TextColorStyle) or nameof(CanvasObject.BorderStyle), string style) => V(ContentKind.Style, style),
                (nameof(CanvasObject.Filters), IReadOnlyList<FilterUse> filters) => Filters(filters),
                (_, IReadOnlyList<FillUse> fills) => Fills(fills),
                (_, ShaderValues values) => Values(values),
                (nameof(CanvasObject.ShowFor), string what) when (own.GetValueOrDefault(nameof(CanvasObject.Show)) as ShowRule? ?? o.Show) is (ShowRule.TimerRuns or ShowRule.Captures) and var rule => V(rule == ShowRule.TimerRuns ? ContentKind.Timer : ContentKind.Capture, what),
                _ => value,
            });
        }
        string Filled(FillUse f) => f.Name.Length == 0 ? "" : V(f.Kind == FillKind.Material ? ContentKind.Shader : ContentKind.MediaCue, f.Name);
        IReadOnlyList<FillUse> Fills(IReadOnlyList<FillUse> all) => all.Any(f => Filled(f) != f.Name || !ReferenceEquals(Values(f.Values), f.Values)) ? all.Select(f => f with { Name = Filled(f), Values = Values(f.Values) }).ToArray() : all;
        IReadOnlyList<FilterUse> Filters(IReadOnlyList<FilterUse> all) => all.Any(f => V(ContentKind.Shader, f.Name) != f.Name || f.Values is { } v && !ReferenceEquals(Values(v), v))
            ? all.Select(f => f with { Name = V(ContentKind.Shader, f.Name), Values = f.Values is { } v ? Values(v) : null }).ToArray() : all;
        // A number can follow a timer.
        ShaderValues Values(ShaderValues all) => all.Count == 0 ? all : all.Mapped(f => (f.Source == FollowSource.Timer ? f with { Timer = V(ContentKind.Timer, f.Timer) } : f).ToString());
    }

    static void VisitStep(MacroStep step, Func<ContentKind, string, string> v)
    {
        switch (step)
        {
            case CueStep s: s.Source = v(ContentKind.MediaCue, s.Source); break;
            case MessageStep s: s.Message = v(ContentKind.Message, s.Message); break;
            case TimerStep s: s.Timer = v(ContentKind.Timer, s.Timer); break;
            case ClearGroupStep s: s.Group = v(ContentKind.ClearGroup, s.Group); break;
            case AudioInputStep s: s.Input = v(ContentKind.AudioInput, s.Input); break;
            case CaptureStep s: s.Capture = v(ContentKind.Capture, s.Capture); break;
            case PropStep s: s.Prop = v(ContentKind.Prop, s.Prop); break;
            case GoToStep s:
                s.Item = v(ContentKind.Presentation, s.Item);
                if (s.Pick is SlidePick.Group or SlidePick.Label) s.Name = v(s.Pick == SlidePick.Group ? ContentKind.Group : ContentKind.Label, s.Name);
                break;
            case RunMacroStep s: s.Macro = v(ContentKind.Macro, s.Macro); break;
            case StopMacroStep s: s.Macro = v(ContentKind.Macro, s.Macro); break;
            case WaitUntilStep s: s.Condition = Script(s.Condition, v); break;
            case LookStep s: s.Look = v(s.Screen.Length == 0 ? ContentKind.Look : ScreenLook(s.Screen), s.Look); break;
            // A color or a text on a layer is not a cue, and the names index then leaves it alone.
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
        // goto("Doxology", "Chorus") has two names. The second one is a group or a label.
        if (texts.Count == 2 && call.Groups["name"].Value.Equals("goto", StringComparison.OrdinalIgnoreCase))
        {
            var part = v(ContentKind.Group, texts[1].Value);
            if (part == texts[1].Value) part = v(ContentKind.Label, part);
            return With(With(call.Value, texts[1], part), texts[0], v(ContentKind.Presentation, texts[0].Value));
        }
        ContentKind? kind = (call.Groups["name"].Value.ToLowerInvariant(), texts.Count) switch
        {
            ("play" or "ready", 1) => ContentKind.MediaCue,
            ("show", 1) => ContentKind.Message,
            ("prop", 1) => ContentKind.Prop,
            ("look", 1) => ContentKind.Look,
            ("look", 2) => ScreenLook(texts[0].Value),
            ("layer", 2) => ContentKind.MediaCue,
            ("timer" or "running" or "start" or "stop" or "reset", 1) => ContentKind.Timer,
            ("cleargroup", 1) => ContentKind.ClearGroup,
            ("run" or "stopmacro" or "macro", 1) => ContentKind.Macro,
            ("input" or "mute" or "signal", 1) => ContentKind.AudioInput,
            ("capture" or "capturing", 1) => ContentKind.Capture,
            ("goto", 1) => ContentKind.Presentation,
            _ => null,
        };
        return kind is { } k ? With(call.Value, texts[at], v(k, texts[at].Value)) : call.Value;

        // A script has no way to write a quote inside a text, so a name with one keeps the old text.
        string With(string all, Capture text, string now)
        {
            int from = text.Index - call.Index;
            return now == text.Value || now.Contains('"') ? all : all[..from] + now + all[(from + text.Length)..];
        }
    });

    [GeneratedRegex(@"\{timer:([^}]+)\}")] private static partial Regex TimerToken();
    [GeneratedRegex(@"\{recording:([^}]+)\}")] private static partial Regex CaptureToken();
    [GeneratedRegex("""\b(?<name>[A-Za-z]+)\s*\(\s*"(?<text>[^"]*)"(?:\s*,\s*(?:"(?<text>[^"]*)"|\d+|true|false))?\s*\)""")] private static partial Regex Call();

    // ---- The stored form ----

    sealed record Envelope(ContentLink[]? Links, JsonElement Content);

    /// <summary>The content as the library stores it, with a link for each name in it.</summary>
    public static (string Json, IReadOnlyList<ContentLink> Links) Pack(object content) => Pack(content, []);

    static (string Json, IReadOnlyList<ContentLink> Links) Pack(object content, Dictionary<Guid, Color> earlier)
    {
        var links = new Dictionary<(ContentKind, string), ContentLink>();
        Visit(content, (kind, name) =>
        {
            if (!links.ContainsKey((kind, name)) && ContentNames.Find(kind, name) is { } to) links[(kind, name)] = new(kind, to.Id, name, to.Part, kind != ContentKind.Group ? null : earlier.TryGetValue(to.Id, out var color) ? color : ContentNames.ColorOf(to.Id));
            return name;
        });
        var list = links.Values.ToArray();
        return (ContentJson.Write(new Envelope(list.Length > 0 ? list : null, ContentJson.Element(content))), list);
    }

    /// <summary>
    /// The stored form of a presentation that is not open and only gets new links. Its slides keep the colors that they had at their last
    /// edit, and the links keep the color that each group had then. With the colors of now, a slide loses its own color for good.
    /// Requires: item was read from stored.
    /// </summary>
    public static (string Json, IReadOnlyList<ContentLink> Links) Repack(string stored, ServiceItem item)
    {
        var was = ContentJson.Read<Envelope>(stored);
        var groups = (was.Links ?? []).Where(l => l is { Kind: ContentKind.Group, Color: not null }).DistinctBy(l => l.Id).ToDictionary(l => l.Id, l => l.Color!.Value);
        var own = ((ServiceItem)ContentJson.Read(was.Content, typeof(ServiceItem))).Slides.DistinctBy(s => s.Id).ToDictionary(s => s.Id, s => s.GroupColor);
        var shown = item.Slides.Select(s => s.GroupColor).ToList();
        foreach (var s in item.Slides)
            if (ContentNames.Find(ContentKind.Group, s.Group) is { } group && groups.ContainsKey(group.Id) && own.TryGetValue(s.Id, out var color)) s.GroupColor = color;
        try { return Pack(item, groups); }
        finally { for (int i = 0; i < shown.Count; i++) item.Slides[i].GroupColor = shown[i]; } // The list of the library draws these slides.
    }

    /// <summary>
    /// Reads one empty item of each kind. .NET prepares each type at its first use, and that takes longer than all of the reading in a
    /// start. Another thread does it while the window is made.
    /// </summary>
    public static void WarmUp()
    {
        object[] all = [new Theme(), new PropItem(), new StageLayout(), new Look(), new LookPreset(), new ClearGroup(), new ShowTimer(), new ShowMessage(), new AudioPlaylist(), new Macro(), new ServicePlan(), new SlideGroup(), new SlideTag(), new Shader(), new Mask(), new VideoInput(), new AudioInput(), new CapturePreset(), new SavedStyle(), new ServiceItem { Slides = { new Slide() } }];
        // Without the names, which belong to the UI thread.
        foreach (var item in all) ContentJson.Read(ContentJson.Read<Envelope>(ContentJson.Write(new Envelope([], ContentJson.Element(item)))).Content, item.GetType());
    }

    /// <summary>
    /// Reads stored content. Ensures: a name whose item got a new name while this content was not loaded has the new one, and so
    /// has a slide whose group got a new color.
    /// </summary>
    public static T Unpack<T>(string json) where T : class => (T)Unpack(json, typeof(T));

    public static object Unpack(string json, Type type)
    {
        var e = ContentJson.Read<Envelope>(json);
        var content = ContentJson.Read(e.Content, type);
        if (e.Links is { Length: > 0 }) FollowLinks(content, e.Links);
        SavedStyles.Settle(content);
        return content;
    }

    static void FollowLinks(object content, ContentLink[] links)
    {
        var names = new Dictionary<(ContentKind, string), string>();
        var colors = new Dictionary<string, (Guid Group, Color Was, Color Now)>();
        foreach (var link in links)
        {
            if (ContentNames.NameOf(link.Kind, link.Id, link.Part) is { } now)
            {
                ContentNames.Prefer(link, now);
                if (now != link.Name) names[(link.Kind, link.Name)] = now;
                if (link.Color is { } was && ContentNames.ColorOf(link.Id) is { } color && color != was) colors[now] = (link.Id, was, color);
            }
            // The item is deleted. Its id stays known, so the next save keeps the link and a restore finds it again.
            else ContentNames.Remember(link);
        }
        if (names.Count > 0) Visit(content, (kind, name) => names.GetValueOrDefault((kind, name), name));
        if (content is ServiceItem item)
            foreach (var s in item.Slides)
                if (colors.TryGetValue(s.Group, out var c)) { ContentNames.KeepOwn(c.Group, c.Was, s); s.GroupColor = c.Now; }
    }

    /// <summary>Reads stored content as it is, without the names of the open library.</summary>
    public static T ReadContent<T>(string json) => (T)ContentJson.Read(ContentJson.Read<Envelope>(json).Content, typeof(T));

    /// <summary>The name by which stored content uses an item; null when it has no link to it.</summary>
    public static string? NameIn(string json, Guid id) => ContentJson.Read<Envelope>(json).Links?.FirstOrDefault(l => l.Id == id)?.Name;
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

    /// <summary>The color of each group and label at the last look, also of deleted ones.</summary>
    static readonly Dictionary<Guid, Color> _colors = [];
    /// <summary>
    /// One change of a group's color. A slide that had a color of its own gets it back when the change is taken back. Own has the ids
    /// of those slides, because each place of a presentation in the service has its own slide objects.
    /// </summary>
    sealed record Paint(Color From, Color To, Dictionary<Guid, Color> Own);
    static readonly Dictionary<Guid, List<Paint>> _paints = [];

    /// <summary>Call before a slide that was not in memory at the change gets the new color of its group. Was is the group's color at the save of the slide.</summary>
    public static void KeepOwn(Guid group, Color was, Slide slide)
    {
        if (slide.GroupColor != was && _paints.TryGetValue(group, out var paints)) paints.FindLast(p => p.From == was)?.Own.TryAdd(slide.Id, slide.GroupColor);
    }

    /// <summary>The color that a group had at the last look: the one that its slides follow now.</summary>
    public static Color? ColorOf(Guid id) => _colors.TryGetValue(id, out var c) ? c : null;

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

    public static void Remember(ContentLink link)
    {
        _gone[(link.Kind, link.Name)] = new(link.Id, link.Part);
        if (link.Color is { } color) _colors.TryAdd(link.Id, color);
    }

    public static void Clear() { _byName = []; _byId = []; _gone.Clear(); _former.Clear(); _colors.Clear(); _paints.Clear(); Typing = null; }

    /// <summary>Everything that has a name another item can use.</summary>
    static IEnumerable<(ContentKind Kind, Guid Id, Guid? Part, string Name)> Now()
    {
        var live = LiveState.Current;
        foreach (var e in Library.All) yield return (ContentKind.Presentation, e.Id, null, e.Title);
        foreach (var i in live.Items) if (Library.Find(i.Id) is null) yield return (ContentKind.Presentation, i.Id, null, i.Title);
        foreach (var t in ThemeCatalog.All)
        {
            yield return (ContentKind.Theme, t.Id, null, t.Name);
            foreach (var s in t.Slides) yield return (ContentKind.Theme, t.Id, s.Id, ThemeCatalog.PathOf(t, s));
        }
        foreach (var p in PropCatalog.All) yield return (ContentKind.Prop, p.Id, null, p.Name);
        foreach (var l in StageLayout.All) yield return (ContentKind.StageLayout, l.Id, null, l.Name);
        foreach (var l in LookCatalog.All) yield return (ContentKind.LayerSet, l.Id, null, l.Name);
        foreach (var l in LookPresets.All) yield return (ContentKind.Look, l.Id, null, l.Name);
        foreach (var t in live.Timers) yield return (ContentKind.Timer, t.Id, null, t.Name);
        foreach (var m in live.Messages) yield return (ContentKind.Message, m.Id, null, m.Name);
        foreach (var g in live.ClearGroups) yield return (ContentKind.ClearGroup, g.Id, null, g.Name);
        foreach (var m in live.Macros) yield return (ContentKind.Macro, m.Id, null, m.Name);
        foreach (var c in MediaBin.Items.Where(i => i.Content is null)) yield return (ContentKind.MediaCue, c.Id, null, c.Name);
        foreach (var g in GroupCatalog.All) yield return (ContentKind.Group, g.Id, null, g.Name);
        foreach (var l in LabelCatalog.All) yield return (ContentKind.Label, l.Id, null, l.Name);
        foreach (var m in MaskCatalog.All) yield return (ContentKind.Mask, m.Id, null, m.Name);
        foreach (var v in VideoInputs.All) yield return (ContentKind.MediaCue, v.Id, null, v.Name);
        foreach (var a in AudioInputs.All) yield return (ContentKind.AudioInput, a.Id, null, a.Name);
        foreach (var c in Captures.All) yield return (ContentKind.Capture, c.Id, null, c.Name);
        foreach (var s in SavedStyles.All) yield return (ContentKind.Style, s.Id, null, s.Name);
        foreach (var s in ShaderCatalog.All) yield return (s.Use == ShaderUse.Background ? ContentKind.MediaCue : ContentKind.Shader, s.Id, null, s.Name);
    }

    /// <summary>
    /// Takes in new, renamed and deleted items. Ensures: a name in loaded content that meant a renamed item has the item's
    /// new name; two items that swapped names swap in the content too; the slides of a group that got another color have it.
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
        // Slides whose own group joins the library now, because a new or a renamed group took its name. They get its color.
        var joins = new List<(Slide Slide, SlideGroup Group)>();
        foreach (var g in GroupCatalog.All)
            if (!AppLibrary.IsReading && byId[(ContentKind.Group, g.Id, null)] is var name && byName[(ContentKind.Group, name)].Id == g.Id && Find(ContentKind.Group, name)?.Id != g.Id)
                joins.AddRange(SlidesIn(name).Select(s => (s, g)));
        (_byName, _byId) = (byName, byId);
        foreach (var key in _gone.Keys.Where(byName.ContainsKey).ToList()) _gone.Remove(key);
        string Map(ContentKind kind, string name) => renamed.GetValueOrDefault((kind, name), name);
        if (renamed.Count > 0)
        {
            foreach (var content in AppLibrary.Loaded()) ContentLinks.Visit(content, Map);
            LiveState.Current.RenameLive(Map);
            MediaBin.FollowNames(Map);
        }
        foreach (var (slide, group) in joins) slide.GroupColor = group.Color;
        bool painted = Colors();
        if (painted || joins.Count > 0 || renamed.Keys.Any(k => k.Item1 is ContentKind.Group or ContentKind.Label)) ShowSlides();
    }

    /// <summary>The slides in memory that have this group, with those that the library list draws.</summary>
    static List<Slide> SlidesIn(string group) =>
        AppLibrary.Loaded().SelectMany(c => c switch { ServiceItem i => i.Slides, PresentationSummary { First: { } first } => new List<Slide> { first }, _ => new List<Slide>() }).Where(s => s.Group == group).ToList();

    /// <summary>Gives slides the new colors of their groups. Returns true when a group or a label looks different now.</summary>
    static bool Colors()
    {
        bool any = false;
        foreach (var l in LabelCatalog.All) { any |= _colors.TryGetValue(l.Id, out var was) && was != l.Color; _colors[l.Id] = l.Color; }
        foreach (var g in GroupCatalog.All)
        {
            bool changed = _colors.TryGetValue(g.Id, out var was) && was != g.Color;
            _colors[g.Id] = g.Color;
            if (!changed) continue;
            any = true;
            var name = NameOf(ContentKind.Group, g.Id)!;
            var slides = SlidesIn(name);
            if (!_paints.TryGetValue(g.Id, out var paints)) _paints[g.Id] = paints = [];
            // An undo gives back the color from before. The slides that had another one then get that one.
            var back = paints.Count > 0 && paints[^1].From == g.Color && paints[^1].To == was ? paints[^1] : null;
            if (back is not null) paints.Remove(back);
            else
            {
                var own = new Dictionary<Guid, Color>();
                foreach (var s in slides) if (s.GroupColor != was) own[s.Id] = s.GroupColor;
                paints.Add(new(was, g.Color, own));
            }
            foreach (var s in slides) s.GroupColor = back is not null && back.Own.TryGetValue(s.Id, out var color) ? color : g.Color;
        }
        return any;
    }

    /// <summary>Tells the pages that the groups of slides changed. A page that opens later reads them anyway.</summary>
    static void ShowSlides()
    {
        if (AppLibrary.IsReading) return;
        LiveState.Current.RebuildSlides();
        foreach (var item in LiveState.Current.Items.Concat(Library.Loaded).Distinct().ToList()) item.RaiseSlidesChanged();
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
        MediaBin.FollowNames(Map);
    }
}
