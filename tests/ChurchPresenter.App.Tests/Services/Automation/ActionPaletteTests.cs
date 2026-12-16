using ChurchPresenter.App.Tests.Structure;
using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>The Action Palette contract (C802, C808).</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class ActionPaletteTests
{
    [TestMethod]
    public void Available_lists_kinds_with_a_handler_and_engine_native_kinds_and_never_audioInput_or_capture()
    {
        IActionPalette palette = new ActionPalette(new MacroActionHandlerRegistry([new FakeCommandHandler(typeof(ClearAllAction))]));

        string[] kinds = palette.Available.Select(descriptor => descriptor.Kind).ToArray();

        CollectionAssert.IsSubsetOf(new[] { MacroActionKinds.ClearAll, MacroActionKinds.Wait, MacroActionKinds.If, MacroActionKinds.RunMacro, MacroActionKinds.StopMacro, MacroActionKinds.WaitUntil }, kinds);
        CollectionAssert.DoesNotContain(kinds, MacroActionKinds.AudioInput);
        CollectionAssert.DoesNotContain(kinds, MacroActionKinds.Capture);
        CollectionAssert.DoesNotContain(kinds, MacroActionKinds.SetLook, "no handler registered");
        CollectionAssert.AreEqual(palette.Available.OrderBy(d => d.Category).ThenBy(d => d.DisplayName, StringComparer.Ordinal).ToArray(), palette.Available.ToArray());
    }

    [TestMethod]
    public void Describe_covers_every_known_kind_but_audioInput()
    {
        IActionPalette palette = new ActionPalette(new MacroActionHandlerRegistry([]));
        string[] known = typeof(MacroActionKinds).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToArray();

        foreach (string kind in known.Where(k => k != MacroActionKinds.AudioInput))
        {
            MacroActionDescriptor? descriptor = palette.Describe(kind);
            Assert.IsNotNull(descriptor, kind);
            Assert.IsFalse(string.IsNullOrWhiteSpace(descriptor.DisplayName), kind);
            Assert.IsFalse(string.IsNullOrWhiteSpace(descriptor.Glyph), kind);
        }

        Assert.IsNull(palette.Describe(MacroActionKinds.AudioInput));
        Assert.IsNull(palette.Describe("no-such-kind"));
    }

    [TestMethod]
    public void Every_default_action_validates_without_an_error_and_has_a_new_id()
    {
        var registry = new MacroActionHandlerRegistry([]);
        IActionPalette palette = new ActionPalette(registry);
        var validator = new MacroValidator(registry, new FakeMacroReferenceCatalog());
        string[] known = typeof(MacroActionKinds).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).Where(k => k != MacroActionKinds.AudioInput).ToArray();

        foreach (string kind in known)
        {
            MacroAction action = palette.CreateDefault(kind) ?? throw new AssertFailedException(kind);
            Assert.AreEqual(kind, action.Kind);
            Assert.IsTrue(Guid.TryParse(action.Id, out _), kind);
            MacroCatalog catalog = MacroTestRig.Catalog(new MacroDefinition { Id = "m", Actions = [action] });
            Assert.IsTrue(validator.Validate("m", catalog).IsValid, kind);
        }

        Assert.IsNull(palette.CreateDefault("no-such-kind"));
    }

    private static string[] KnownKinds() =>
        typeof(MacroActionKinds).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).Where(k => k != MacroActionKinds.AudioInput).ToArray();

    [TestMethod]
    public void Every_default_action_round_trips_through_MacroJson_and_saves_with_only_warnings()
    {
        var registry = new MacroActionHandlerRegistry([]);
        IActionPalette palette = new ActionPalette(registry);
        var options = new System.Text.Json.JsonSerializerOptions { Converters = { new MacroDefinitionJsonConverter() } };

        foreach (string kind in KnownKinds())
        {
            MacroDefinition macro = new() { Id = "m", Name = "m", Actions = [palette.CreateDefault(kind)!] };

            MacroDefinition? read = System.Text.Json.JsonSerializer.Deserialize<MacroDefinition>(System.Text.Json.JsonSerializer.Serialize(macro, options), options);

            Assert.IsNotNull(read, kind);
            Assert.AreEqual(kind, read.Actions.Single().Kind, kind);
            Assert.AreEqual(macro.Actions.Single().Id, read.Actions.Single().Id, kind);
            Assert.AreEqual(System.Text.Json.JsonSerializer.Serialize(macro, options), System.Text.Json.JsonSerializer.Serialize(read, options), kind);
        }
    }

    [TestMethod]
    public void Defaults_follow_the_documented_values()
    {
        IActionPalette palette = new ActionPalette(new MacroActionHandlerRegistry([]));

        Assert.AreEqual("slide", Assert.ContainsSingle(((ClearLayersAction)palette.CreateDefault(MacroActionKinds.ClearLayers)!).LayerIds));
        Assert.AreEqual("slide", Assert.ContainsSingle(((ReleaseClearAction)palette.CreateDefault(MacroActionKinds.ReleaseClear)!).LayerIds));
        Assert.AreEqual(TimeSpan.FromSeconds(1), ((WaitAction)palette.CreateDefault(MacroActionKinds.Wait)!).Duration);
        WaitUntilAction until = (WaitUntilAction)palette.CreateDefault(MacroActionKinds.WaitUntil)!;
        Assert.AreEqual(TimeSpan.FromSeconds(30), until.Timeout);
        Assert.AreEqual(MacroTimeoutBehavior.Continue, until.OnTimeout);
        MidiOutAction midi = (MidiOutAction)palette.CreateDefault(MacroActionKinds.MidiOut)!;
        Assert.AreEqual((MidiMessageType.NoteOn, 1, 60, 100), (midi.Message, midi.Channel, midi.Data1, midi.Data2));
        Assert.IsNull(((StopMacroAction)palette.CreateDefault(MacroActionKinds.StopMacro)!).MacroId);
        Assert.IsEmpty(((ClearGroupAction)palette.CreateDefault(MacroActionKinds.ClearGroup)!).ClearGroupId);
        Assert.AreNotEqual(palette.CreateDefault(MacroActionKinds.Wait)!.Id, palette.CreateDefault(MacroActionKinds.Wait)!.Id);
    }

    [TestMethod]
    public void A_registered_capture_handler_makes_capture_available_and_audioInput_never_is()
    {
        IActionPalette palette = new ActionPalette(new MacroActionHandlerRegistry([new FakeCommandHandler(typeof(CaptureAction))]));

        string[] kinds = palette.Available.Select(descriptor => descriptor.Kind).ToArray();

        CollectionAssert.Contains(kinds, MacroActionKinds.Capture);
        CollectionAssert.DoesNotContain(kinds, MacroActionKinds.AudioInput);
        Assert.IsNotNull(new ActionPalette(new MacroActionHandlerRegistry([])).Describe(MacroActionKinds.Capture), "a kind without a handler still has a descriptor");
    }

    [TestMethod]
    public void An_empty_registry_offers_only_the_engine_native_kinds_and_the_glyph_table_is_fixed()
    {
        IActionPalette palette = new ActionPalette(new MacroActionHandlerRegistry([]));

        CollectionAssert.AreEquivalent(
            new[] { MacroActionKinds.RunMacro, MacroActionKinds.StopMacro, MacroActionKinds.Wait, MacroActionKinds.WaitUntil, MacroActionKinds.If },
            palette.Available.Select(descriptor => descriptor.Kind).ToArray());
        string[] glyphs = KnownKinds().Select(kind => palette.Describe(kind)!.Glyph).ToArray();
        Assert.HasCount(glyphs.Length, glyphs.Distinct(), "one glyph key per kind");
    }

    [TestMethod]
    public void The_palette_defaults_sample_matches_CreateDefault_for_every_kind_ignoring_ids()
    {
        IActionPalette palette = new ActionPalette(new MacroActionHandlerRegistry([]));
        var options = new System.Text.Json.JsonSerializerOptions { Converters = { new MacroDefinitionJsonConverter() } };
        string path = Path.Combine(RepoLocator.Root, "tests", "ChurchPresenter.App.Tests", "Schemas", "Samples", "Macros", "good.palette-defaults.json");
        var sample = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!["macros"]![0]!["actions"]!.AsArray();

        CollectionAssert.AreEquivalent(KnownKinds(), sample.Select(node => (string)node!["kind"]!).ToArray(), "the sample holds one action per kind");
        foreach (var node in sample)
        {
            string kind = (string)node!["kind"]!;
            MacroAction fromSample = System.Text.Json.JsonSerializer.Deserialize<MacroAction>(node.ToJsonString())!;
            MacroAction fromPalette = palette.CreateDefault(kind)!;

            Assert.AreEqual(Normalize(fromPalette), Normalize(fromSample), kind);
        }

        static string Normalize(MacroAction action) =>
            System.Text.Json.JsonSerializer.Serialize(action with { Id = "x" });
    }
}
