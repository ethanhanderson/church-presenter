using System.Collections.Concurrent;
using ChurchPresenter.Controls.Rendering;
using Microsoft.Graphics.Canvas.Text;

namespace ChurchPresenter.Controls.Editor;

/// <summary>
/// What the fonts of this computer can do. Each fact is read once, when somebody asks for it. The list stays as it was at the start of the app: a font
/// that comes later counts after the next start. <see cref="Data.SystemFonts"/> has the fonts of now.
/// </summary>
static class FontFacts
{
    static readonly Lazy<string[]> Names = new(() => [.. CanvasTextFormat.GetSystemFontFamilies().Distinct().Order(StringComparer.CurrentCultureIgnoreCase)]);
    /// <summary>
    /// The font in the place of one that was not here when the app started. Win2D draws with it by itself, but it also draws with a font as soon as somebody
    /// installs it. XAML measures the lines, and it knows that font only after the next start. So the words would change on the screens in the middle of a
    /// service, with lines of the wrong height. With a name of its own the picture stays as it is until then.
    /// </summary>
    internal const string StandIn = "Segoe UI";
    static readonly ConcurrentDictionary<string, string> Drawn = new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, Family> Known = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="Weights">From light to heavy.</param>
    /// <param name="Features">The OpenType names of the choices that a user may want, in the order of <see cref="Choices"/>.</param>
    internal sealed record Family(IReadOnlyList<int> Weights, IReadOnlyList<int> Widths, IReadOnlyList<string> Features);

    /// <summary>The names of all fonts.</summary>
    internal static IReadOnlyList<string> All => Names.Value;
    internal static bool Has(string name) => name.Length > 0 && (Lists(name) || DrawnAs(name) != StandIn);
    static bool Lists(string name) => Names.Value.Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The name that Win2D knows a font by. Windows splits some fonts into families by their optical size, such as "Fraunces 9pt" for the files of
    /// Fraunces, while other programs and the XAML controls use the name of the whole font. Ensures: <see cref="StandIn"/> for a font that is not here. Any thread can call it.
    /// </summary>
    internal static string DrawnAs(string name) => Drawn.GetOrAdd(name, static name =>
    {
        if (name.Length == 0 || Lists(name)) return name;
        using var all = CanvasFontSet.GetSystemFontSet();
        using var set = all.GetMatchingFonts([new CanvasFontProperty { Identifier = CanvasFontPropertyIdentifier.PreferredFamilyName, Value = name, Locale = "" }]);
        // The family with the most faces is the usual one. Another one can be a special form, such as "Fraunces 9pt SuperSoft".
        return set.GetPropertyValues(CanvasFontPropertyIdentifier.FamilyName).Select(f => f.Value).Where(Lists).Distinct()
            .OrderByDescending(f => set.CountFontsMatchingProperty(new CanvasFontProperty { Identifier = CanvasFontPropertyIdentifier.FamilyName, Value = f, Locale = "" })).ThenBy(f => f, StringComparer.Ordinal)
            .FirstOrDefault() ?? StandIn;
    });

    internal static Family Of(string name)
    {
        if (Known.TryGetValue(name, out var known)) return known;
        using var all = CanvasFontSet.GetSystemFontSet();
        using var set = all.GetMatchingFonts([new CanvasFontProperty { Identifier = CanvasFontPropertyIdentifier.FamilyName, Value = DrawnAs(name), Locale = "" }]);
        var faces = set.Fonts;
        try
        {
            var letters = new CanvasTextAnalyzer("Hg12", CanvasTextDirection.LeftToRightThenTopToBottom).GetScript();
            var has = faces.Count == 0 || letters.Count == 0 ? [] : faces[0].GetSupportedTypographicFeatureNames(letters[0].Value).Select(FontFeatures.NameOf).ToHashSet();
            return Known[name] = new(faces.Select(f => (int)f.Weight.Weight).Where(w => w > 0).Distinct().Order().ToList(), faces.Select(f => (int)f.Stretch).Where(w => w > 0).Distinct().Order().ToList(),
                Choices.Where(c => has.Contains(c.Tag[..4])).Select(c => c.Tag).ToList());
        }
        finally { foreach (var f in faces) f.Dispose(); }
    }

    internal static readonly (string Tag, string Name)[] Choices =
    [
        ("tnum", "Figures of one width, for a timer"), ("onum", "Old-style figures"), ("zero", "Zero with a line"), ("frac", "Fractions"), ("smcp", "Small capitals"), ("c2sc", "Capitals as small capitals"),
        ("case", "Signs that fit capitals"), ("liga=0", "No joined letters"), ("dlig", "More joined letters"), ("swsh", "Swashes"), ("salt", "Other letter forms"),
        .. Enumerable.Range(1, 20).Select(i => ($"ss{i:00}", $"Style set {i}")),
    ];

    internal static string NameOf(string tag) => Array.Find(Choices, c => c.Tag == tag).Name ?? tag;

    internal static string WeightName(int weight) => weight switch
    {
        100 => "Thin", 200 => "Extra light", 300 => "Light", 350 => "Semilight", 400 => "Regular", 500 => "Medium", 600 => "Semibold", 700 => "Bold", 800 => "Extra bold", 900 => "Black", 950 => "Extra black", _ => $"Weight {weight}",
    };

    internal static readonly string[] WidthNames = ["", "Ultra-condensed", "Extra-condensed", "Condensed", "Semi-condensed", "Normal width", "Semi-expanded", "Expanded", "Extra-expanded", "Ultra-expanded"];
}
