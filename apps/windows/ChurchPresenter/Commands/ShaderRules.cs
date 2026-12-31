using System.Text.Json.Nodes;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Commands;

/// <summary>What must be true of the shaders, filters and transitions that content uses.</summary>
static class ShaderRules
{
    /// <summary>Reports the first problem of an item before it goes into the library. The names that the same command makes count too.</summary>
    public static void Check(object content, Batch batch, Action<string> wrong)
    {
        switch (content)
        {
            case ServiceItem item:
                Check(item.Transition, batch, "content.Transition", wrong);
                for (int i = 0; i < item.Slides.Count; i++)
                {
                    var s = item.Slides[i];
                    if (s.Shader.Length > 0 && !IsBackground(s.Shader, batch)) wrong($"content.Slides[{i}].Shader: no shader has the name \"{s.Shader}\".");
                    Check(s.Transition, batch, $"content.Slides[{i}].Transition", wrong);
                    Check(s.StoredObjects ?? [], batch, $"content.Slides[{i}].Objects", wrong);
                    if ((s.StoredObjects ?? []).Any(o => o.Kind == CanvasKind.Live && LiveParts.ScreenOf(o.Source) is null)) wrong($"content.Slides[{i}].Objects: a slide cannot show slides. The Source of a Live object is screen: and the key of a screen here.");
                }
                break;
            case Theme theme:
                for (int i = 0; i < theme.Slides.Count; i++) Check(theme.Slides[i].Objects, batch, $"content.Slides[{i}].Objects", wrong);
                break;
            case SavedStyle style:
                Check(style.Fills, true, batch, "content.Fills", wrong);
                break;
            case Mask mask:
                Check(mask.Objects, batch, "content.Objects", wrong);
                break;
            case StageLayout layout:
                Check(layout.Objects, batch, "content.Objects", wrong);
                break;
            case PropItem prop:
                Check(prop.Move, batch, "content.Transition", wrong);
                Check(prop.Objects, batch, "content.Objects", wrong);
                break;
            case VideoInput input:
                Check(input.Transition, batch, "content.Transition", wrong);
                Check(input.Filters, batch, "content", wrong);
                break;
            case Shader shader:
                if (ShaderCatalog.All.Find(s => s.Id == shader.Id) is { } now && now.Use != shader.Use) wrong($"content.Use: it is a {now.Use}, and that cannot change.");
                if (ShaderCatalog.Taken(shader.Use, shader).Contains(shader.Name, StringComparer.OrdinalIgnoreCase)) wrong($"another {(shader.Use == ShaderUse.Background ? "media item or shader" : "filter, transition or shape")} has the name \"{shader.Name}\".");
                Check(shader.Transition, batch, "content.Transition", wrong);
                if (shader.Use == ShaderUse.Filter && ShaderCatalog.IsLoop(shader.Name, shader.Filters)) wrong("content.Filters has this preset in itself.");
                Check(shader.Filters, batch, "content", wrong);
                if (shader.Use == ShaderUse.Background)
                {
                    if (shader.Layers.Count == 0) wrong("a Background needs at least one object in content.Layers.");
                    if (shader.Code.Length > 0) wrong("the code of a Background is in the Code of its Layers, not in content.Code.");
                    Check(shader.Layers, batch, "content.Layers", wrong);
                    if (ShaderCatalog.IsLoop(shader.Name, shader.Layers)) wrong("content.Layers shows this shader in itself.");
                }
                else if (shader.Layers.Count > 0) wrong($"a {shader.Use} has its code in content.Code and no Layers.");
                else if (shader.Use == ShaderUse.Filter && shader.Filters.Count > 0)
                {
                    if (shader.Code.Length > 0) wrong("a Filter has content.Code, or as a preset content.Filters, but not both.");
                }
                else
                {
                    if (shader.Filters.Count > 0) wrong($"a {shader.Use} has no Filters.");
                    if (ShaderCode.Problem(shader.Code) is { } error) wrong($"content.Code: {error}");
                }
                break;
        }
    }

    // ---- Speed ----

    /// <summary>Measures the shaders that these documents name or have in them, so the notes of the command can say which ones are too slow.</summary>
    public static async Task Measure(IEnumerable<JsonNode> documents)
    {
        var codes = new HashSet<CodeUse>();
        void Read(JsonNode? node)
        {
            if (node is JsonArray list) { foreach (var n in list) Read(n); return; }
            if (node is not JsonObject o) return;
            foreach (var (key, value) in o)
                if (value is not JsonValue v || !v.TryGetValue<string>(out var text)) Read(value);
                else if (text.Length == 0) continue;
                else if (key.Equals("Code", StringComparison.OrdinalIgnoreCase)) codes.Add(new(text));
                else if (key.ToLowerInvariant() is "name" or "shader" or "material" or "transition") codes.UnionWith(CodesOf(text));
        }
        foreach (var d in documents) Read(d);
        if (codes.Count > 0) await ShaderSpeed.NoteAsync(codes);
    }

    static IEnumerable<CodeUse> CodesOf(string name) => Enum.GetValues<ShaderUse>().Select(use => ShaderCatalog.FindEffect(use, name)).OfType<Effect>().SelectMany(ShaderCatalog.CodesOf)
        .Concat(ShaderCatalog.Find(name) is { } s ? ShaderCatalog.CodesOf(s) : Array.Empty<CodeUse>());

    /// <summary>What an agent must know about the speed of the shaders in this content. It is no error, because another computer can be fast enough.</summary>
    public static IEnumerable<string> Notes(object content) => Places(content).Select(p => (p.Where, Note: ShaderSpeed.Note(p.Codes.Distinct()))).Where(p => p.Note is not null)
        .GroupBy(p => p.Note).Select(g => $"{g.First().Where}{(g.Count() > 1 ? $" and {g.Count() - 1} more" : "")}: {g.Key}");

    static IEnumerable<(string Where, IEnumerable<CodeUse> Codes)> Places(object content)
    {
        static CodeUse[] Move(Transition? t) => t is not null && ShaderCatalog.FindEffect(ShaderUse.Transition, t.Name) is { } e ? [new(e.Code, true)] : [];
        static IEnumerable<CodeUse> Builds(IEnumerable<CanvasObject> objects) => objects.SelectMany(o => new[] { o.ComesIn, o.GoesOut }).SelectMany(b => Move(b?.Move)).Distinct();
        switch (content)
        {
            case ServiceItem item:
                yield return ("content.Transition", Move(item.Transition));
                for (int i = 0; i < item.Slides.Count; i++)
                {
                    var s = item.Slides[i];
                    yield return ($"content.Slides[{i}]", ShaderCatalog.Find(s.Shader) is { } b ? ShaderCatalog.CodesOf(b).Concat(ShaderCatalog.CodesOf(s.StoredObjects ?? [], behind: true)) : ShaderCatalog.CodesOf(s.StoredObjects ?? []));
                    yield return ($"content.Slides[{i}].Transition", Move(s.Transition));
                    yield return ($"content.Slides[{i}].Objects", Builds(s.StoredObjects ?? []));
                }
                break;
            case Theme theme:
                for (int i = 0; i < theme.Slides.Count; i++) yield return ($"content.Slides[{i}]", ShaderCatalog.CodesOf(theme.Slides[i].Objects));
                break;
            case PropItem prop:
                yield return ("content.Objects", ShaderCatalog.CodesOf(prop.Objects));
                yield return ("content.Transition", Move(prop.Move));
                break;
            case StageLayout layout:
                yield return ("content.Objects", ShaderCatalog.CodesOf(layout.Objects));
                break;
            case Shader shader:
                yield return ("content", ShaderCatalog.CodesOf(shader));
                yield return ("content.Transition", Move(shader.Transition));
                break;
            case IReadOnlyList<FilterUse> filters:
                yield return ("content.Filters", ShaderCatalog.CodesOf(filters));
                break;
        }
    }

    static bool IsBackground(string name, Batch batch) => ShaderCatalog.Find(name) is not null || batch.Names.Contains((ContentKind.MediaCue, name));

    static void Check(Transition? t, Batch batch, string where, Action<string> wrong)
    {
        if (t is null || batch.Names.Contains((ContentKind.Shader, t.Name))) return;
        if (t.Problem is { } problem) wrong($"{where}: {problem}. See list effect.");
    }

    static void Check(IEnumerable<CanvasObject> objects, Batch batch, string where, Action<string> wrong)
    {
        int at = 0;
        var tree = new ObjectTree(objects.ToList());
        foreach (var o in tree.All)
        {
            var here = $"{where}[{at++}]";
            if (o.Kind == CanvasKind.Group != o.GroupKey.Length > 0) wrong($"{here}: an object of the Kind Group needs a GroupKey, and other objects have none.");
            else if (o.Kind == CanvasKind.Group && tree.All.Any(g => g != o && g.GroupKey == o.GroupKey)) wrong($"{here}.GroupKey: two groups have the key \"{o.GroupKey}\".");
            if (o.VersionOf is null && o.Within.Length > 0 && tree.Parent(o) is null) wrong($"{here}.Within: no group that this can be in has the GroupKey \"{o.Within}\".");
            StyleRules.Check(o, here, wrong);
            if (o.Kind != CanvasKind.Group && o.Stack != StackWay.None) wrong($"{here}: only an object of the Kind Group has a Stack.");
            if (o.Kind == CanvasKind.Shader)
            {
                if (o.Code.Length == 0 == (o.Shader.Length == 0)) wrong($"{here}: an object of the Kind Shader needs Code, or in Shader the name of a shader of the library.");
                if (o.Code.Length > 0 && ShaderCode.Problem(o.Code) is { } error) wrong($"{here}.Code: {error}");
                if (o.Shader.Length > 0 && !IsBackground(o.Shader, batch)) wrong($"{here}.Shader: no shader has the name \"{o.Shader}\".");
                if ((o.Code.Length > 0 || ShaderCatalog.Find(o.Shader) is not null) && ShaderCode.Problem(ShaderCatalog.InputsOf(o), o.Values) is { } value) wrong($"{here}.Values: {value}.");
            }
            else if (o.Code.Length > 0 || o.Shader.Length > 0) wrong($"{here}: only an object of the Kind Shader has Code or Shader.");
            if (o.Kind != CanvasKind.Shape && (o.Material.Length > 0 || o.Form != ShapeForm.Box)) wrong($"{here}: only an object of the Kind Shape has Form or Material.");
            if (o.Material.Length > 0 && !batch.Names.Contains((ContentKind.Shader, o.Material)))
            {
                if (ShaderCatalog.FindEffect(ShaderUse.Shape, o.Material) is not { } material) wrong($"{here}.Material: no shape material has the name \"{o.Material}\". See list effect.");
                else if (ShaderCode.Problem(material.Inputs, o.Values) is { } value) wrong($"{here}.Values: {value}.");
            }
            if (o.Kind == CanvasKind.Live)
            {
                if (LiveParts.ScreenOf(o.Source) is { } key ? LiveState.Current.FindScreen(key) is null : o.Source is not (LiveParts.CurrentSlide or LiveParts.NextSlide)) wrong($"{here}.Source: use slide, next, or screen: and the key of a screen ({string.Join(", ", LiveState.Current.Screens.Select(s => s.Key))}).");
            }
            else if (o.Source.Length > 0) wrong($"{here}: only an object of the Kind Live has a Source.");
            if (o.ShowFor.Length > 0 && o.Show is not (ShowRule.TimerRuns or ShowRule.Captures)) wrong($"{here}: ShowFor is for the Show TimerRuns or Captures.");
            if (o.Kind == CanvasKind.Filter && o.Filters.Count == 0) wrong($"{here}: an object of the Kind Filter needs at least one of Filters.");
            foreach (var (name, build) in new[] { ("ComesIn", o.ComesIn), ("GoesOut", o.GoesOut) })
            {
                if (build is null) continue;
                Check(build.Move, batch, $"{here}.{name}.Move", wrong);
                if ((build with { Move = null }).Problem is { } bad) wrong($"{here}.{name}: {bad}.");
                if (build.ByLine && o.Kind != CanvasKind.Text) wrong($"{here}.{name}: only an object of the Kind Text has ByLine.");
            }
            Check(o.Filters, batch, here, wrong);
            Check(o.Fills, o.Kind is CanvasKind.Text or CanvasKind.Shape or CanvasKind.Media or CanvasKind.Live, batch, $"{here}.Fills", wrong);
            if (o.TextFills.Count > 0 && o.Kind != CanvasKind.Text) wrong($"{here}: only an object of the Kind Text has TextFills.");
            Check(o.TextFills, false, batch, $"{here}.TextFills", wrong);
            Check(o.StrokeFills, false, batch, $"{here}.StrokeFills", wrong);
            foreach (var set in o.Versions.Sets)
            {
                if (!batch.Names.Contains((ContentKind.LayerSet, set)) && LookCatalog.All.All(l => l.Name != set)) wrong($"{here}.Versions: no layer set has the name \"{set}\". See list layer-set.");
                Check(new[] { o.Clone().VersionFor(new Look(set, "")) }, batch, $"{here}.Versions.{set}", wrong);
            }
        }
        // The places in a stack come from the stack, so an editor and the screens agree.
        if (!tree.All.Any(o => o.VersionOf is not null)) ObjectPlaces.Settle(tree.All);
    }

    /// <param name="glass">These fills can be materials.</param>
    static void Check(IReadOnlyList<FillUse> fills, bool glass, Batch batch, string where, Action<string> wrong)
    {
        for (int i = 0; i < fills.Count; i++)
        {
            var (f, here) = (fills[i], $"{where}[{i}]");
            if (f.Opacity is < 0 or > 1) wrong($"{here}.Opacity goes from 0 to 1.");
            if (f.IsGradient ? f.Stops.Count < 2 || f.Stops.Any(s => s.At is < 0 or > 1) : f.Stops.Count > 0) wrong($"{here}: a Linear or Radial fill needs two Stops or more, each with an At from 0 to 1. Other fills have none.");
            if (f.Kind == FillKind.Color ? f.Color is null : f.Color is not null) wrong($"{here}: a fill of the Kind Color needs a Color, and other fills have none.");
            if (f.Kind is FillKind.Color or FillKind.Linear or FillKind.Radial) { if (f.Name.Length > 0) wrong($"{here}: a {f.Kind} fill has no Name."); continue; }
            if (f.Kind == FillKind.Picture)
            {
                if (MediaBin.Find(f.Name) is null && !batch.Names.Contains((ContentKind.MediaCue, f.Name))) wrong($"{here}.Name: no media item has the name \"{f.Name}\". See list media.");
                continue;
            }
            if (f.Kind == FillKind.Material && !glass) { wrong($"{here}: a Material fills only boxes and shapes, not words or borders."); continue; }
            var (use, kind) = f.Kind == FillKind.Material ? (ShaderUse.Shape, ContentKind.Shader) : (ShaderUse.Background, ContentKind.MediaCue);
            if (batch.Names.Contains((kind, f.Name))) continue;
            var inputs = f.Kind == FillKind.Shader && ShaderCatalog.Find(f.Name) is { } s ? s.Inputs : ShaderCatalog.FindEffect(use, f.Name)?.Inputs;
            if (inputs is null) wrong($"{here}.Name: no {(use == ShaderUse.Shape ? "shape material" : "background")} has the name \"{f.Name}\". See list effect.");
            else if (ShaderCode.Problem(inputs, f.Values) is { } value) wrong($"{here}.Values: {value}.");
        }
    }

    /// <summary>The filters of an object, a media item, a background or a preset.</summary>
    public static void Check(IReadOnlyList<FilterUse> filters, Batch batch, string where, Action<string> wrong)
    {
        foreach (var f in filters)
        {
            if (batch.Names.Contains((ContentKind.Shader, f.Name))) continue;
            if (ShaderCatalog.FindEffect(ShaderUse.Filter, f.Name) is not { } filter) wrong($"{where}.Filters: no filter has the name \"{f.Name}\". See list effect.");
            else if (ShaderCode.Problem(filter.Inputs, f.Values) is { } value) wrong($"{where}.Filters: {f.Name}: {value}.");
        }
    }
}

/// <summary>The backgrounds, filters, transitions and shape materials that every library has. An agent can read them and copy their code into a shader of the library.</summary>
sealed class EffectKind : Kind
{
    sealed record Content_(ShaderUse Use, string Category, string Note, IReadOnlyList<ShaderInput> Inputs, string Code);

    public override Type ContentType => typeof(Content_);
    static string IdOf(Effect e) => $"{e.Use}/{e.Name}";
    static IEnumerable<Effect> All => Enum.GetValues<ShaderUse>().SelectMany(ShaderCatalog.Effects).Where(e => e.Category is not (ShaderCatalog.Mine or ShaderCatalog.Presets));
    public static Effect ById(string id) => All.First(e => IdOf(e) == id);
    /// <summary>A filter and a transition can have one name, so the name here says which it is.</summary>
    public override IEnumerable<Listed> List() => All.Select(e => new Listed(IdOf(e), IdOf(e), "", $"{e.Category}. {e.Note}"));
    public override JsonObject Content(string id) => ById(id) is var e ? Json.Of(new Content_(e.Use, e.Category, e.Note, e.Inputs, e.Code)) : null!;
    public override Change Prepare(Document doc, Batch batch) => throw CommandException.Invalid($"{doc.Where}: the effects of the app cannot change. Put a copy of the code in a new shader with the same Use. For a Background, the code goes into a layer of the Kind Shader.");
}
