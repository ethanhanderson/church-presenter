using System.Globalization;
using System.Text.Json.Nodes;

namespace ChurchPresenter.Storage;

/// <summary>
/// Makes a prop of an old library, which was one box with words, into a prop with objects. It works on the stored text only, so a later
/// change of the prop class does not change what this does.
/// </summary>
static class PropUpgrade
{
    /// <summary>The name of this step as a function of the database, for the migration.</summary>
    public const string Function = "canvas_prop";

    /// <summary>The old sizes were in units of 1/160 of the frame.</summary>
    const double Unit = 12, Width = 1920, Height = 1080;

    /// <summary>Ensures: the box is where it was and looks as it did. A prop that has objects already, or that cannot be read, stays as it is.</summary>
    public static string Convert(string json)
    {
        JsonNode? document;
        try { document = JsonNode.Parse(json); }
        catch (System.Text.Json.JsonException) { return json; }
        if (document?["Content"] is not JsonObject prop || prop.ContainsKey("Objects")) return json;
        T Of<T>(string name, T other) => prop[name] is JsonValue v && v.TryGetValue(out T? value) ? value : other;
        double w = Of("W", 40.0) * Unit, h = Of("H", 12.0) * Unit;
        var margin = Of("Place", "").Split(',').Select(t => double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d * Unit : 0).ToArray();
        if (margin.Length != 4) margin = new double[4];
        string across = Of("HAlign", "Left"), down = Of("VAlign", "Top"), words = Of("Mark", "");
        static double At(double size, double all, double near, double far, bool isNear, bool isFar) => isNear ? near : isFar ? all - size - far : (all - size + near - far) / 2;
        var box = new JsonObject
        {
            ["Kind"] = words.Length > 0 ? "Text" : "Shape", ["Name"] = words.Length > 0 ? words : "Box", ["Text"] = words,
            ["X"] = At(w, Width, margin[0], margin[2], across == "Left", across == "Right"), ["Y"] = At(h, Height, margin[1], margin[3], down == "Top", down == "Bottom"), ["W"] = w, ["H"] = h,
            ["Fill"] = Of("FillColor", "#00000000"), ["TextColor"] = Of("MarkColor", "#FFFFFFFF"), ["CornerRadius"] = 24, ["FontSize"] = Math.Min(h * 0.5, 72),
            ["Bold"] = true, ["Shadow"] = false, ["ScaleToFit"] = false,
        };
        if (prop["Filters"] is JsonArray filters) box["Filters"] = filters.DeepClone();
        foreach (var old in new[] { "W", "H", "Place", "Mark", "MarkColor", "FillColor", "Filters" }) prop.Remove(old);
        // A stretched prop sat in the middle, and it still does.
        (prop["HAlign"], prop["VAlign"]) = (across == "Stretch" ? "Center" : across, down == "Stretch" ? "Center" : down);
        prop["Objects"] = new JsonArray(box);
        return document.ToJsonString(Plain);
    }

    static readonly System.Text.Json.JsonSerializerOptions Plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}
