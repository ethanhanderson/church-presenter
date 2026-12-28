using System.Text.Json.Nodes;

namespace ChurchPresenter.Storage;

/// <summary>
/// Makes a stage layout of an old library, which had places for fixed elements, into a canvas with objects. It works on the stored text only,
/// so a later change of the layout class does not change what this does.
/// </summary>
static class StageUpgrade
{
    /// <summary>The name of this step as a function of the database, for the migration.</summary>
    public const string Function = "canvas_stage";

    const string White = "#FFFFFFFF", Gray = "#FFA1A1AA", Amber = "#FFFBBF24", Red = "#FFC42B1C";

    /// <summary>Ensures: each element is where it was. A layout that has objects already, or that cannot be read, stays as it is.</summary>
    public static string Convert(string json)
    {
        JsonNode? document;
        try { document = JsonNode.Parse(json); }
        catch (System.Text.Json.JsonException) { return json; }
        if (document?["Content"] is not JsonObject layout || layout["Regions"] is not JsonArray regions || layout.ContainsKey("Objects")) return json;
        var objects = new JsonArray();
        foreach (var region in regions.OfType<JsonObject>()) foreach (var o in Objects(region)) objects.Add(o);
        layout.Remove("Regions");
        layout["Objects"] = objects;
        return document.ToJsonString(Plain);
    }

    static IEnumerable<JsonObject> Objects(JsonObject region)
    {
        double Of(string name) => region[name] is JsonValue v && v.TryGetValue(out double d) ? d : 0;
        double x = Of("X"), y = Of("Y"), w = Of("W"), h = Of("H"), fit = Math.Min(h * 0.42, w * 0.12);
        JsonObject Words(string name, string text, double top, double height, double size, string color, bool bold) => new()
        {
            ["Kind"] = "Text", ["Name"] = name, ["Text"] = text, ["X"] = x, ["Y"] = top, ["W"] = w, ["H"] = height, ["FontSize"] = Math.Round(size), ["TextColor"] = color, ["Bold"] = bold, ["Shadow"] = false,
        };
        switch (region["Kind"]?.ToString())
        {
            case "Next": yield return Words("Next slide", "{next}", y, h, Math.Min(h * 0.2, 60), Gray, false); break;
            case "Clock": yield return Words("Clock", "{clock}", y, h, fit * 1.3, White, true); break;
            case "Timer":
                yield return Words("Timer", "{timer}", y, h * 0.8, fit * 1.1, Amber, true);
                yield return Words("Timer name", "{timer name}", y + h * 0.8, h * 0.2, Math.Clamp(h * 0.14, 16, 40), Gray, false);
                break;
            case "Message":
                var message = Words("Stage message", "{message}", y, h, 48, White, true);
                (message["Fill"], message["Show"]) = (Red, "HasWords");
                yield return message;
                break;
            case "Notes":
                var notes = Words("Slide notes", "{notes}", y, h, Math.Min(h * 0.07, 56), White, false);
                (notes["Align"], notes["VAlign"], notes["FontFamily"], notes["LineSpacing"]) = ("Left", "Top", "Segoe UI Variable Text", 1.2);
                yield return notes;
                break;
            default: yield return Words("Current slide", "{words}", y, h, Math.Min(h * 0.2, 110), White, true); break;
        }
    }

    static readonly System.Text.Json.JsonSerializerOptions Plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}
