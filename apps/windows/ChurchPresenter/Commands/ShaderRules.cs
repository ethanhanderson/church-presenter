using System.Text.Json.Nodes;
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
                }
                break;
            case Theme theme:
                for (int i = 0; i < theme.Slides.Count; i++) Check(theme.Slides[i].Objects, batch, $"content.Slides[{i}].Objects", wrong);
                break;
            case PropItem prop:
                Check(prop.Move, batch, "content.Transition", wrong);
                break;
            case Shader shader:
                if (ShaderCatalog.All.Find(s => s.Id == shader.Id) is { } now && now.Use != shader.Use) wrong($"content.Use: it is a {now.Use}, and that cannot change.");
                if (ShaderCatalog.Taken(shader.Use, shader).Contains(shader.Name, StringComparer.OrdinalIgnoreCase)) wrong($"another {(shader.Use == ShaderUse.Background ? "media item or shader" : "filter or transition")} has the name \"{shader.Name}\".");
                Check(shader.Transition, batch, "content.Transition", wrong);
                if (shader.Use == ShaderUse.Background)
                {
                    if (shader.Layers.Count == 0) wrong("a Background needs at least one object in content.Layers.");
                    if (shader.Code.Length > 0) wrong("the code of a Background is in the Code of its Layers, not in content.Code.");
                    Check(shader.Layers, batch, "content.Layers", wrong);
                    if (ShaderCatalog.IsLoop(shader.Name, shader.Layers)) wrong("content.Layers shows this shader in itself.");
                }
                else
                {
                    if (shader.Layers.Count > 0) wrong($"a {shader.Use} has its code in content.Code and no Layers.");
                    if (ShaderCode.Problem(shader.Code) is { } error) wrong($"content.Code: {error}");
                }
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
        foreach (var o in objects)
        {
            var here = $"{where}[{at++}]";
            if (o.Kind == CanvasKind.Shader)
            {
                if (o.Code.Length == 0 == (o.Shader.Length == 0)) wrong($"{here}: an object of the Kind Shader needs Code, or in Shader the name of a shader of the library.");
                if (o.Code.Length > 0 && ShaderCode.Problem(o.Code) is { } error) wrong($"{here}.Code: {error}");
                if (o.Shader.Length > 0 && !IsBackground(o.Shader, batch)) wrong($"{here}.Shader: no shader has the name \"{o.Shader}\".");
                if ((o.Code.Length > 0 || ShaderCatalog.Find(o.Shader) is not null) && ShaderCode.Problem(ShaderCatalog.InputsOf(o), o.Values) is { } value) wrong($"{here}.Values: {value}.");
            }
            else if (o.Code.Length > 0 || o.Shader.Length > 0) wrong($"{here}: only an object of the Kind Shader has Code or Shader.");
            if (o.Kind == CanvasKind.Filter && o.Filters.Count == 0) wrong($"{here}: an object of the Kind Filter needs at least one of Filters.");
            foreach (var f in o.Filters)
            {
                if (batch.Names.Contains((ContentKind.Shader, f.Name))) continue;
                if (ShaderCatalog.FindEffect(ShaderUse.Filter, f.Name) is not { } filter) wrong($"{here}.Filters: no filter has the name \"{f.Name}\". See list effect.");
                else if (ShaderCode.Problem(filter.Inputs, f.Values) is { } value) wrong($"{here}.Filters: {f.Name}: {value}.");
            }
        }
    }
}

/// <summary>The filters and transitions that every library has. An agent can read them and copy their code into a shader of the library.</summary>
sealed class EffectKind : Kind
{
    sealed record Content_(ShaderUse Use, string Category, string Note, IReadOnlyList<ShaderInput> Inputs, string Code);

    public override Type ContentType => typeof(Content_);
    static string IdOf(Effect e) => $"{e.Use}/{e.Name}";
    static IEnumerable<Effect> All => ShaderCatalog.Effects(ShaderUse.Transition).Concat(ShaderCatalog.Effects(ShaderUse.Filter)).Where(e => e.Category != ShaderCatalog.Mine);
    public static Effect ById(string id) => All.First(e => IdOf(e) == id);
    /// <summary>A filter and a transition can have one name, so the name here says which it is.</summary>
    public override IEnumerable<Listed> List() => All.Select(e => new Listed(IdOf(e), IdOf(e), "", $"{e.Category}. {e.Note}"));
    public override JsonObject Content(string id) => ById(id) is var e ? Json.Of(new Content_(e.Use, e.Category, e.Note, e.Inputs, e.Code)) : null!;
    public override Change Prepare(Document doc, Batch batch) => throw CommandException.Invalid($"{doc.Where}: the filters and transitions of the app cannot change. Put a copy of the code in a new shader with the Use Filter or Transition.");
}
