using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ChurchPresenter.Data;

namespace ChurchPresenter.Commands;

/// <summary>Work on JSON that a person or an agent wrote. Property names match in any case, as they do when the app reads them.</summary>
static class Json
{
    static readonly JsonNodeOptions AnyCase = new() { PropertyNameCaseInsensitive = true };
    static readonly JsonDocumentOptions Relaxed = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    public static JsonObject Object() => new(AnyCase);
    /// <summary>Throws a JsonException for text that is not JSON, or an object that has one name twice.</summary>
    public static JsonNode? Parse(string text)
    {
        var node = JsonNode.Parse(text, AnyCase, Relaxed);
        Touch(node);
        return node;
    }
    public static JsonObject Of(object value) => (JsonObject)Parse(ContentJson.Write(value))!;
    public static JsonNode Copy(JsonNode node) => Parse(node.ToJsonString(Text))!;
    /// <summary>Letters and signs as they are, for a person to read.</summary>
    public static readonly JsonSerializerOptions Text = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>A JsonObject finds a doubled name only when something reads it, so read all of it here.</summary>
    static void Touch(JsonNode? node)
    {
        try
        {
            if (node is JsonObject o) foreach (var (_, v) in o) Touch(v);
            else if (node is JsonArray a) foreach (var v in a) Touch(v);
        }
        catch (ArgumentException e) { throw new JsonException($"An object has the same property twice. {e.Message}"); }
    }

    /// <summary>What names an entry of a list: its Id, or the Key of a screen, a layer or an output.</summary>
    static string? IdOf(JsonNode? n) => n is JsonObject o && (o["Id"] ?? o["Key"]) is JsonValue v && v.TryGetValue<string>(out var s) ? s.ToLowerInvariant() : null;

    /// <summary>
    /// The object now, with the properties of another one put over it. A list is replaced as a whole; an entry whose Id is in the
    /// list now keeps the properties that the new entry leaves out.
    /// </summary>
    public static JsonObject Merge(JsonObject now, JsonObject over)
    {
        var result = (JsonObject)Copy(now);
        foreach (var (name, value) in over)
        {
            var next = value is null ? null : Copy(value);
            if (next is JsonArray list && result[name] is JsonArray old)
                for (int i = 0; i < list.Count; i++)
                    if (IdOf(list[i]) is { } id && old.FirstOrDefault(o => IdOf(o) == id) is JsonObject same) list[i] = Merge(same, (JsonObject)list[i]!);
            result[name] = next;
        }
        return result;
    }

    const int MostLines = 40;

    /// <summary>Adds a line for each value that differs, such as "Slides[0].Text: a → b". An entry with an Id is found by it.</summary>
    public static void Compare(JsonNode? was, JsonNode? now, string path, List<string> lines)
    {
        if (Same(was, now)) return;
        if (lines.Count == MostLines) lines.Add("… and more");
        if (lines.Count > MostLines) return;
        if (was is JsonObject a && now is JsonObject b)
        {
            foreach (var name in a.Select(p => p.Key).Concat(b.Select(p => p.Key)).Distinct(StringComparer.OrdinalIgnoreCase))
                Compare(a[name], b[name], path.Length == 0 ? name : $"{path}.{name}", lines);
            return;
        }
        if (was is JsonArray x && now is JsonArray y)
        {
            var ids = x.Select(IdOf).ToList();
            bool byId = ids.Count > 0 && ids.All(i => i is not null);
            var kept = new List<int>();
            for (int i = 0; i < y.Count; i++)
            {
                int at = byId ? IdOf(y[i]) is { } id ? ids.IndexOf(id) : -1 : i < x.Count ? i : -1;
                if (at < 0) Line($"{path}[{i}]: new, {Short(y[i])}");
                else { kept.Add(at); Compare(x[at], y[i], $"{path}[{i}]", lines); }
            }
            foreach (var i in Enumerable.Range(0, x.Count).Except(kept)) Line($"{path}[{i}]: removed, {Short(x[i])}");
            if (!kept.SequenceEqual(kept.Order())) Line($"{path}: new order");
            return;
        }
        Line($"{path}: {Short(was)} → {Short(now)}");
        void Line(string text) { if (lines.Count < MostLines) lines.Add(text); }
    }

    /// <summary>Notes each value that the app stored as another value than the agent wrote, such as a size below the smallest one.</summary>
    public static void Adjusted(JsonNode? written, JsonNode? stored, string path, List<string> notes)
    {
        if (written is JsonObject a && stored is JsonObject b)
            foreach (var (name, v) in a) Adjusted(v, b[name], path.Length == 0 ? name : $"{path}.{name}", notes);
        else if (written is JsonArray x && stored is JsonArray y && x.Count == y.Count)
            for (int i = 0; i < x.Count; i++) Adjusted(x[i], y[i], $"{path}[{i}]", notes);
        // Something that is not in the stored form is a default, and a choice such as "bottom" is read as "Bottom".
        else if (written is JsonValue && stored is JsonValue && !Same(written, stored) && !written.ToString().Equals(stored.ToString(), StringComparison.OrdinalIgnoreCase) && notes.Count < MostLines) notes.Add($"{path}: {Short(written)} became {Short(stored)}.");
    }

    static bool Same(JsonNode? a, JsonNode? b)
    {
        if (JsonNode.DeepEquals(a, b)) return true;
        if (a is not JsonValue || b is not JsonValue) return false;
        if (a.GetValueKind() == JsonValueKind.Number && b.GetValueKind() == JsonValueKind.Number) return a.GetValue<double>() == b.GetValue<double>();
        if (a.GetValueKind() != JsonValueKind.String || b.GetValueKind() != JsonValueKind.String) return false;
        string s = a.GetValue<string>(), t = b.GetValue<string>();
        // "#1F2937" is the color "#FF1F2937".
        return Color(s) == Color(t) && Color(s) is not null
            || Time(s) is { } d && d == Time(t);
        static DateTime? Time(string c) => c.Length >= 10 && c[4] == '-' && DateTime.TryParse(c, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : null;
        static string? Color(string c) => c.Length is 7 or 9 && c[0] == '#' && c[1..].All(char.IsAsciiHexDigit) ? (c.Length == 7 ? $"FF{c[1..]}" : c[1..]).ToUpperInvariant() : null;
    }

    static string Short(JsonNode? n)
    {
        if (n is null) return "none";
        if (n is JsonObject o)
            foreach (var name in new[] { "Name", "Title", "Text", "Key", "$type", "Kind" }) if (o[name] is JsonValue v && v.ToString().Length > 0) return Short(v);
        var text = n.ToJsonString(Text);
        return text.Length > 70 ? text[..68] + "…" : text;
    }

    // ---- One value by its path ----

    /// <summary>
    /// Sets one value, such as Slides[0].Text or Screens[lobby].Look. A list takes a place from 0, "+" for a new entry at its
    /// end, or the id, name or key of an entry.
    /// </summary>
    public static void Set(JsonObject root, string path, string value)
    {
        JsonNode at = root;
        var steps = Steps(path);
        for (int i = 0; i < steps.Count; i++)
        {
            bool last = i == steps.Count - 1;
            var (name, isIndex) = steps[i];
            if (!isIndex)
            {
                if (at is not JsonObject o) throw CommandException.Usage($"{path}: {name} is not in an object.");
                if (last) { o[name] = Value(value, o[name]); return; }
                at = o[name] ?? (o[name] = steps[i + 1].IsIndex ? new JsonArray(AnyCase) : Object());
                continue;
            }
            if (at is not JsonArray list) throw CommandException.Usage($"{path}: [{name}] is not in a list.");
            int index = name == "+" ? list.Count : int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n
                : list.ToList().FindIndex(e => e is JsonObject x && new[] { "Id", "Name", "Title", "Key" }.Any(k => x[k] is JsonValue v && v.ToString().Equals(name, StringComparison.OrdinalIgnoreCase)));
            if (index < 0 || index > list.Count || index == list.Count && name != "+") throw CommandException.Usage($"{path}: the list has no entry {name}. It has {list.Count}, counted from 0.");
            if (index == list.Count) list.Add(last ? null : Object());
            if (last) { list[index] = Value(value, list[index]); return; }
            at = list[index] ?? throw CommandException.Usage($"{path}: entry {name} is empty.");
        }
    }

    static List<(string Name, bool IsIndex)> Steps(string path)
    {
        var steps = new List<(string, bool)>();
        for (int i = 0; i < path.Length;)
        {
            if (path[i] == '.') { i++; continue; }
            if (path[i] == '[')
            {
                int end = path.IndexOf(']', i);
                if (end < 0) throw CommandException.Usage($"{path}: a [ has no ].");
                steps.Add((path[(i + 1)..end], true));
                i = end + 1;
            }
            else
            {
                int end = path.IndexOfAny(['.', '['], i);
                if (end < 0) end = path.Length;
                steps.Add((path[i..end], false));
                i = end;
            }
        }
        return steps.Count > 0 ? steps : throw CommandException.Usage("A value needs a path before the =.");
    }

    /// <summary>The value as JSON when it is JSON, else as text. Where a text is now, a number stays a text.</summary>
    static JsonNode? Value(string text, JsonNode? now)
    {
        bool quoted = text.Length > 1 && text[0] == '"' && text[^1] == '"';
        if (!quoted && now?.GetValueKind() == JsonValueKind.String && text != "null") return JsonValue.Create(text);
        try { return Parse(text); } catch (JsonException) { return JsonValue.Create(text); }
    }
}
