using System.Globalization;
using System.Text.RegularExpressions;

using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.Structure;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Icons;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>
/// The macro icon set (C825): the picker offers only icons that the app interface does not draw, every offered Nucleo icon draws, and a key
/// that an older build stored still draws after the picker stopped offering it.
/// </summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed partial class MacroIconSetTests
{
    // The tables of the icon set itself, and the file that names the retired keys, are not interface code.
    private static readonly string[] IconTableFiles = ["MacroPanelSupport.cs"];

    [TestMethod]
    public void No_offered_fluent_glyph_is_drawn_by_the_app_interface()
    {
        HashSet<string> offered = [.. MacroPanelChoices.Icons.Where(i => i.Set == MacroIconSet.Fluent).Select(i => CodeOf(i.Glyph))];
        var clashes = new List<string>();
        foreach (string file in StructureSources.EnumerateAppSources(".cs", ".xaml"))
        {
            if (IconTableFiles.Contains(Path.GetFileName(file), StringComparer.OrdinalIgnoreCase))
                continue;

            foreach (string code in GlyphCodes(File.ReadAllText(file)).Where(offered.Contains))
                clashes.Add($"{StructureSources.Relative(file)}: U+{code}");
        }

        Assert.IsEmpty(clashes, "a macro icon must not look like a command: " + string.Join(", ", clashes.Distinct()));
    }

    [TestMethod]
    public void Every_offered_nucleo_icon_parses_to_shapes()
    {
        string folder = Path.Combine(StructureSources.AppsWindows, "ChurchPresenter", "Assets", "Icons", "Nucleo", "Macro");
        foreach (string stem in MacroPanelChoices.NucleoStems)
        {
            NucleoUiSvgDocument document = NucleoUiSvgParser.Parse(File.ReadAllText(Path.Combine(folder, stem + ".svg")));
            Assert.IsNotEmpty(document.Primitives, $"{stem}.svg draws nothing (an element the parser does not read)");
        }
    }

    [TestMethod]
    public void Offered_icons_have_names_and_retired_keys_still_draw_without_being_offered()
    {
        IReadOnlyList<MacroIconChoice> icons = MacroPanelChoices.Icons;
        Assert.IsTrue(icons.Count(i => i.Set == MacroIconSet.Fluent) >= 60, "a large Fluent set");
        Assert.IsTrue(icons.Count(i => i.Set == MacroIconSet.Nucleo) >= 150, "a large Nucleo set");
        Assert.IsTrue(icons.All(i => i.Name.Length > 0), "every choice has a name");
        Assert.IsTrue(icons.Where(i => i.Set == MacroIconSet.Nucleo).All(i => !Regex.IsMatch(i.Name, @"\d")), "Nucleo names are words, not file stems");

        foreach (MacroIconChoice retired in MacroPanelChoices.RetiredIcons)
        {
            Assert.IsFalse(icons.Any(i => string.Equals(i.Key, retired.Key, StringComparison.OrdinalIgnoreCase)), $"{retired.Key} is retired, not offered");
            Assert.AreEqual(retired.Glyph, MacroPanelChoices.GlyphOf(retired.Key), $"a stored {retired.Key} still draws its glyph");
        }

        Assert.AreEqual("\uE768", MacroPanelChoices.GlyphOf("play"), "an old key keeps the glyph it always drew");
        Assert.AreEqual("play", MacroAutoStyle.StoredKey("\uE768"), "a raw glyph that an older build stored reads as its retired key");
    }

    private static string CodeOf(string glyph) => ((int)glyph[0]).ToString("X4", CultureInfo.InvariantCulture);

    // XAML entities, C# escapes, and private-use characters typed into the source.
    private static IEnumerable<string> GlyphCodes(string text) =>
        EscapedGlyph().Matches(text).Select(m => m.Groups[1].Value.ToUpperInvariant())
            .Concat(text.Where(c => c is >= '\uE000' and <= '\uF8FF').Select(c => ((int)c).ToString("X4", CultureInfo.InvariantCulture)));

    [GeneratedRegex(@"(?:&#x|\\u)([EF][0-9A-Fa-f]{3})")]
    private static partial Regex EscapedGlyph();
}
