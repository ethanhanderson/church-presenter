using System.Text.Json.Nodes;
using ChurchPresenter.Data;

namespace ChurchPresenter.Commands;

/// <summary>What the content of an agent says about saved styles, in the form that the app reads.</summary>
static class StyleRules
{
    /// <summary>
    /// Gives each object in a document the values of its styles that the document leaves out. A value that it does write stays, and is the
    /// object's own when the style has another one. Ensures: StyleOwn is gone, so the values alone say what is own.
    /// </summary>
    public static JsonObject Fill(JsonObject content) { Walk(content); return content; }

    static void Walk(JsonNode? node)
    {
        if (node is JsonArray list) foreach (var n in list) Walk(n);
        if (node is not JsonObject o) return;
        foreach (var (name, child) in o) if (!Is(name, nameof(CanvasObject.Versions))) Walk(child);
        var own = (o[nameof(CanvasObject.StyleOwn)] as JsonArray)?.Select(n => n?.ToString() ?? "").ToHashSet() ?? [];
        o.Remove(nameof(CanvasObject.StyleOwn));
        var kind = Enum.TryParse<CanvasKind>(o[nameof(CanvasObject.Kind)]?.ToString(), true, out var k) ? k : default;
        Fill(o, kind, own, "");
        if (o[nameof(CanvasObject.Versions)] is JsonObject versions) foreach (var (set, version) in versions) if (version is JsonObject v) Fill(v, kind, own, set + "/");
    }

    static bool Is(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    static void Fill(JsonObject o, CanvasKind kind, HashSet<string> own, string set)
    {
        foreach (var slot in SavedStyles.Slots)
        {
            if (o[slot.Name] is not JsonValue v || !v.TryGetValue<string>(out var name) || SavedStyles.Find(slot.Use, name) is not { } style) continue;
            var sample = new CanvasObject { Kind = kind };
            SavedStyles.Put(sample, slot, style, _ => false);
            string[][] groups = slot.Paint switch
            {
                null => TextLook.Parts.Select(p => p.Name == nameof(TextLook.Weight) ? new[] { p.Name, nameof(CanvasObject.Bold) } : new[] { p.Name }).ToArray(),
                PaintPart.Box when kind == CanvasKind.Shape => [[nameof(CanvasObject.Fill), nameof(CanvasObject.Fills), nameof(CanvasObject.Material), nameof(CanvasObject.Values)]],
                PaintPart.Box => [[nameof(CanvasObject.Fill), nameof(CanvasObject.Fills)]],
                PaintPart.Words => [[nameof(CanvasObject.TextColor), nameof(CanvasObject.TextFills)]],
                _ => [[nameof(CanvasObject.StrokeColor), nameof(CanvasObject.StrokeFills)]],
            };
            foreach (var group in groups)
                if (!group.Any(o.ContainsKey) && !own.Contains(set + (slot.Paint is null ? group[0] : slot.Name)))
                    foreach (var p in group) o[p] = Json.Parse(ContentJson.Write(ObjectVersions.Parts[p].Get(sample)!));
        }
    }

    /// <summary>Reports a name of a style that no style has.</summary>
    public static void Check(CanvasObject o, string where, Action<string> wrong)
    {
        foreach (var slot in SavedStyles.Slots)
            if (slot.Get(o) is { Length: > 0 } name && SavedStyles.Find(slot.Use, name) is null && Storage.ContentKind.Style is var kind && ContentNames.Find(kind, name) is null)
                wrong($"{where}.{slot.Name}: no style for {(slot.Use == StyleUse.Text ? "text" : "fills")} has the name \"{name}\". Make a new style in an apply of its own, before the content that uses it.");
    }

    static LiveState Live => LiveState.Current;

    /// <summary>Whether something on the screens has this style.</summary>
    public static bool IsOnAir(SavedStyle style)
    {
        bool Sets(ScreenGroup group, Func<string, bool> uses) => Kinds.AnyOn && Live.ScreensIn(group).Any(s => s.IsEnabled && uses(s.Look));
        IEnumerable<object> on = PresentationKind.OnAirNow.Cast<object>().Concat(PropCatalog.All.Where(p => p.IsLive))
            .Concat(StageLayout.All.Where(l => Sets(ScreenGroup.Stage, look => look == l.Name)))
            .Concat(MaskCatalog.All.Where(m => Sets(ScreenGroup.Audience, look => LookCatalog.Find(look).Masks.Values.Contains(m.Name))))
            .Concat(ThemeCatalog.All.Where(t => Sets(ScreenGroup.Audience, look => LookCatalog.Find(look).Theme is var theme && (theme == t.Name || theme.StartsWith(t.Name + "/", StringComparison.Ordinal)))))
            .Concat(ShaderCatalog.All.Where(_ => Kinds.AnyOn));
        var users = SavedStyles.Users(style).ToHashSet();
        return users.Count > 0 && on.SelectMany(SavedStyles.ObjectsOf).Any(users.Contains);
    }
}
