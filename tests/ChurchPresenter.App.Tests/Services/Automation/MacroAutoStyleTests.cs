using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.Structure;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>The automatic icon and color generators (C825): pure, repeatable, and limited to keys and colors the pickers offer.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroAutoStyleTests
{
    private static MacroDefinition With(params MacroAction[] actions) => new() { Id = "m", Name = "M", Actions = actions };

    private static string Nucleo(string stem) => MacroPanelChoices.NucleoIconPrefix + stem;

    private static MacroCatalog CatalogOf(params MacroDefinition[] macros) =>
        new(macros.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase), [], 1);

    [TestMethod]
    public void A_macro_with_no_actions_shows_the_default_m()
    {
        Assert.AreEqual(MacroPanelChoices.DefaultIcon, MacroAutoStyle.IconFor(With()));
    }

    [TestMethod]
    public void Actions_of_one_kind_name_the_macro()
    {
        Assert.AreEqual("broom", MacroAutoStyle.IconFor(With(new ClearAllAction(), new ClearLayersAction([]))));
        Assert.AreEqual(Nucleo("monitor"), MacroAutoStyle.IconFor(With(new SetLookAction("a"))));
        Assert.AreEqual(Nucleo("timer"), MacroAutoStyle.IconFor(With(new TimerAction("t", MacroTimerVerb.Start))));
    }

    [TestMethod]
    public void Logic_actions_weigh_less_so_waits_do_not_name_a_macro()
    {
        Assert.AreEqual(Nucleo("monitor"), MacroAutoStyle.IconFor(With(
            new WaitAction(TimeSpan.FromSeconds(1)), new SetLookAction("a"), new WaitAction(TimeSpan.FromSeconds(1)))));
        Assert.AreEqual(Nucleo("hourglass"), MacroAutoStyle.IconFor(With(new WaitAction(TimeSpan.FromSeconds(1)))), "only logic still has an icon");
    }

    [TestMethod]
    public void A_category_names_a_mix_inside_it_and_a_wider_mix_falls_back()
    {
        // Timer, message, and prop are all Overlays, and no one of them has half the weight.
        Assert.AreEqual(Nucleo("layers-stacked"), MacroAutoStyle.IconFor(With(
            new TimerAction("t", MacroTimerVerb.Start), new MessageAction("m", true), new PropAction("p", true))));
        Assert.AreEqual(MacroAutoStyle.MixedIcon, MacroAutoStyle.IconFor(With(
            new ClearAllAction(), new SetLookAction("a"), new TimerAction("t", MacroTimerVerb.Start))));
    }

    [TestMethod]
    public void A_tie_goes_to_the_earlier_action()
    {
        Assert.AreEqual("broom", MacroAutoStyle.IconFor(With(new ClearAllAction(), new SetLookAction("a"))));
        Assert.AreEqual(Nucleo("monitor"), MacroAutoStyle.IconFor(With(new SetLookAction("a"), new ClearAllAction())));
    }

    [TestMethod]
    public void If_branches_count_and_turned_off_actions_do_not()
    {
        var branch = new IfAction(new MacroCondition.All([]), [new SetLookAction("a"), new SetLookAction("b")]);
        Assert.AreEqual(Nucleo("monitor"), MacroAutoStyle.IconFor(With(branch)));
        Assert.AreEqual(Nucleo("monitor"), MacroAutoStyle.IconFor(With(new ClearAllAction { Enabled = false }, new SetLookAction("a"))));
        Assert.AreEqual("broom", MacroAutoStyle.IconFor(With(new ClearAllAction { Enabled = false })), "all off: the off actions still describe it");
    }

    [TestMethod]
    public void Every_kind_is_known_and_every_result_is_a_picker_icon()
    {
        string[] kinds = [.. typeof(MacroActionKinds).GetFields().Select(f => (string)f.GetValue(null)!).Where(k => k != MacroActionKinds.AudioInput)];
        CollectionAssert.AreEquivalent(kinds, MacroAutoStyle.KnownKinds.ToArray(), "a new action kind needs an automatic icon");
        string[] offered = [.. MacroPanelChoices.Icons.Select(i => i.Key)];
        CollectionAssert.IsSubsetOf(MacroAutoStyle.AllIcons.ToArray(), offered, "an automatic icon is one the picker offers, so it never looks like a command");
    }

    [TestMethod]
    public void Resolved_icon_keeps_a_picked_icon_and_resolves_an_automatic_one()
    {
        MacroDefinition macro = With(new SetLookAction("a"));
        Assert.AreEqual(Nucleo("monitor"), MacroAutoStyle.ResolvedIcon(macro));
        Assert.AreEqual(Nucleo("monitor"), MacroAutoStyle.ResolvedIcon(macro with { Icon = "AUTO" }));
        Assert.AreEqual("camera", MacroAutoStyle.ResolvedIcon(macro with { Icon = "camera" }));
        Assert.AreEqual(MacroPanelChoices.DefaultIcon, MacroAutoStyle.ResolvedIcon(macro with { Icon = MacroPanelChoices.DefaultIcon }));
    }

    [TestMethod]
    public void A_raw_glyph_from_an_older_build_reads_as_its_key_or_automatic_and_stays_stored()
    {
        Assert.AreEqual("camera", MacroAutoStyle.StoredKey("\uE722"), "a glyph the grid draws reads as its key");
        Assert.IsNull(MacroAutoStyle.StoredKey("\uE756"), "the old default glyph is in no picker, so the icon is automatic");
        Assert.AreEqual("bolt", MacroAutoStyle.StoredKey("bolt"), "a key, known or not, stays");
        Assert.AreEqual("M", MacroAutoStyle.StoredKey("M"), "a text character is not a raw glyph");

        // Both stored shapes: the legacy iconKey and a v2 macro that an older build saved after the upgrade.
        MacroDefinition saved = With(new ClearAllAction()) with { Icon = "\uE756" };
        Assert.IsTrue(MacroAutoStyle.IsAuto(saved));
        Assert.AreEqual("broom", MacroAutoStyle.ResolvedIcon(saved));
        Assert.AreEqual("\uE756", saved.Icon, "the stored string is kept (I164)");
        Assert.AreEqual("\uE756", MacroLegacyUpgrade.Upgrade(new ChurchPresenter.Models.Settings.ShowMacroDefinition { Id = "l", IconKey = "\uE756" }).Icon);

        MacroPanelRow row = MacroPanelLayout.Rows(CatalogOf(saved), MacroPanelLayout.AllMacrosId, "", _ => MacroValidationResult.Valid, new HashSet<string>(),
            new ActionPalette(new MacroActionHandlerRegistry([])), _ => null).Single();
        Assert.AreEqual(MacroPanelChoices.GlyphOf("broom"), row.IconGlyph, "the row shows the automatic icon, not the M");
    }

    [TestMethod]
    public void Color_is_repeatable_readable_and_spreads_over_the_hues()
    {
        MacroCatalog empty = CatalogOf();
        Assert.AreEqual(MacroAutoStyle.ColorFor(empty, "abc"), MacroAutoStyle.ColorFor(empty, "ABC"), "the same id gives the same color");
        Assert.IsTrue(MacroAutoStyle.Colors.All(c => MacroAutoStyle.ContrastWithWhite(c) >= MacroAutoStyle.MinContrast), "the white tile glyph stays readable");
        CollectionAssert.IsSubsetOf(MacroPanelChoices.Swatches.Skip(24).Take(8).ToArray(), MacroAutoStyle.Colors.ToArray(), "all eight hues are offered");
        Assert.AreEqual(1.0, MacroAutoStyle.ContrastWithWhite("#FFFFFF"), 0.001);
        Assert.AreEqual(21.0, MacroAutoStyle.ContrastWithWhite("#000000"), 0.001);
        CollectionAssert.DoesNotContain(MacroAutoStyle.Colors.ToArray(), "#F1C40F", "yellow is too light for a white glyph");
        CollectionAssert.IsSubsetOf(MacroAutoStyle.Colors.ToArray(), MacroPanelChoices.Swatches.ToArray());

        // With every color but one used once, the new macro takes the unused one, whatever its id.
        string free = MacroAutoStyle.Colors[5];
        MacroDefinition[] others = [.. MacroAutoStyle.Colors.Where(c => c != free).Select((c, i) => new MacroDefinition { Id = $"o{i}", Name = "o", Color = c.ToLowerInvariant() })];
        foreach (string id in new[] { "a", "b", "new-id" })
            Assert.AreEqual(free, MacroAutoStyle.ColorFor(CatalogOf(others), id));

        // The macro's own stored color does not count against it.
        MacroDefinition self = new() { Id = "self", Name = "s", Color = free };
        Assert.AreEqual(free, MacroAutoStyle.ColorFor(CatalogOf([.. others, self]), "self"));
    }

    [TestMethod]
    public void Nucleo_keys_resolve_only_to_bundled_stems_that_have_an_svg()
    {
        // Changed with the macro icon set: the macro icons have their own folder, and the interface icons stay resolvable but are not offered.
        string folder = Path.Combine(StructureSources.AppsWindows, "ChurchPresenter", "Assets", "Icons", "Nucleo");
        string[] macroFiles = [.. Directory.GetFiles(Path.Combine(folder, "Macro"), "*.svg").Select(Path.GetFileNameWithoutExtension).OfType<string>()];
        string[] interfaceFiles = [.. Directory.GetFiles(folder, "*.svg").Select(Path.GetFileNameWithoutExtension).OfType<string>()];
        CollectionAssert.AreEquivalent(macroFiles, MacroPanelChoices.NucleoStems.ToArray(), "the offered stems and the Macro folder match");
        CollectionAssert.AreEquivalent(interfaceFiles, MacroPanelChoices.InterfaceNucleoStems.ToArray(), "the interface stems and the interface folder match");
        Assert.IsFalse(MacroPanelChoices.NucleoStems.Intersect(MacroPanelChoices.InterfaceNucleoStems, StringComparer.OrdinalIgnoreCase).Any(), "no interface icon is offered");
        Assert.IsTrue(MacroPanelChoices.IsMacroNucleoStem("music"));
        Assert.IsFalse(MacroPanelChoices.IsMacroNucleoStem("star"), "an interface stem draws from the interface folder");
        Assert.IsFalse(MacroPanelChoices.Icons.Any(i => i.Key == "nucleo:star"), "the picker no longer offers an interface icon");

        Assert.AreEqual("star", MacroPanelChoices.NucleoStem("nucleo:star"), "a key that an older build stored still draws");
        Assert.AreEqual("star", MacroPanelChoices.NucleoStem("NUCLEO:Star"));
        Assert.IsNull(MacroPanelChoices.NucleoStem("nucleo:../secret"));
        Assert.IsNull(MacroPanelChoices.NucleoStem("star"));
        Assert.IsNull(MacroPanelChoices.NucleoStem(null));
        Assert.AreEqual(MacroPanelChoices.GlyphOf(null), MacroPanelChoices.GlyphOf("nucleo:star"), "a Nucleo key has the default glyph under it");
    }
}
