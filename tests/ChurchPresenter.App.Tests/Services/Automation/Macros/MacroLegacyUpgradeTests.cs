using System.Text.Json;
using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>Legacy (schema version 1) macro upgrade rules: ids, kinds, prefixes, and the unknown-kind placeholder.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroLegacyUpgradeTests
{
    [TestMethod]
    public void Action_ids_are_legacy_index_and_defaults_are_restart_no_startup_no_triggers()
    {
        MacroDefinition macro = MacroLegacyUpgrade.Upgrade(new ShowMacroDefinition
        {
            Id = "m",
            Commands = [new() { Id = "x", Kind = "clearGroup", TargetId = "g" }],
            CommandIds = ["bare"],
        });

        CollectionAssert.AreEqual(new[] { "legacy-0", "legacy-1" }, macro.Actions.Select(a => a.Id).ToArray());
        Assert.AreEqual(MacroRetriggerPolicy.Restart, macro.Retrigger);
        Assert.IsFalse(macro.RunOnStartup);
        Assert.IsEmpty(macro.EventTriggers);
        Assert.IsEmpty(macro.CollectionIds, "a null collection id gives no collection");
        Assert.IsNull(macro.Color);
        Assert.IsNull(macro.Icon);
    }

    [TestMethod]
    public void The_old_default_clear_group_clear_all_upgrades_to_Clear_All_and_other_groups_stay_groups()
    {
        MacroDefinition macro = MacroLegacyUpgrade.Upgrade(new ShowMacroDefinition
        {
            Id = "m",
            Commands = [new() { Id = "clear-all", Kind = "clearGroup", TargetId = "clear-all" }],
            CommandIds = ["Clear-All", "clearGroup:clear-all", "clearGroup:slides", "worship"],
        });

        Assert.IsInstanceOfType<ClearAllAction>(macro.Actions[0]);
        Assert.IsInstanceOfType<ClearAllAction>(macro.Actions[1]);
        Assert.IsInstanceOfType<ClearAllAction>(macro.Actions[2]);
        Assert.AreEqual("slides", ((ClearGroupAction)macro.Actions[3]).ClearGroupId);
        Assert.AreEqual("worship", ((ClearGroupAction)macro.Actions[4]).ClearGroupId);
        CollectionAssert.AreEqual(new[] { "legacy-0", "legacy-1", "legacy-2", "legacy-3", "legacy-4" }, macro.Actions.Select(a => a.Id).ToArray());
    }

    [TestMethod]
    public void An_unknown_legacy_command_keeps_its_original_object_in_RawJson_and_reads_again_as_unsupported()
    {
        MacroDefinition macro = MacroLegacyUpgrade.Upgrade(new ShowMacroDefinition
        {
            Id = "m",
            Commands = [new() { Id = "k", Kind = "oldThing", TargetId = "t1" }],
        });

        UnsupportedMacroAction action = Assert.IsInstanceOfType<UnsupportedMacroAction>(Assert.ContainsSingle(macro.Actions));
        Assert.AreEqual("oldThing", action.UnknownKind);
        Assert.AreEqual("legacy-0", action.Id);
        Assert.AreEqual("{\"id\":\"legacy-0\",\"kind\":\"legacy.oldThing\",\"legacy\":{\"id\":\"k\",\"kind\":\"oldThing\",\"targetId\":\"t1\"}}", action.RawJson);

        MacroAction? again = JsonSerializer.Deserialize<MacroAction>(action.RawJson);
        Assert.AreEqual("legacy.oldThing", Assert.IsInstanceOfType<UnsupportedMacroAction>(again).UnknownKind);
        Assert.AreEqual("legacy-0", again!.Id);
    }

    [TestMethod]
    public void A_command_id_prefix_is_matched_exactly_and_anything_else_is_a_clear_group()
    {
        MacroDefinition macro = MacroLegacyUpgrade.Upgrade(new ShowMacroDefinition
        {
            Id = "m",
            CommandIds = ["clear:slide", "clearGroup:g", "Clear:x", "weird:id"],
        });

        CollectionAssert.AreEqual(new[] { "slide" }, Assert.IsInstanceOfType<ClearLayersAction>(macro.Actions[0]).LayerIds.ToArray());
        Assert.AreEqual("g", Assert.IsInstanceOfType<ClearGroupAction>(macro.Actions[1]).ClearGroupId);
        Assert.AreEqual("Clear:x", Assert.IsInstanceOfType<ClearGroupAction>(macro.Actions[2]).ClearGroupId);
        Assert.AreEqual("weird:id", Assert.IsInstanceOfType<ClearGroupAction>(macro.Actions[3]).ClearGroupId);
    }

    [TestMethod]
    public void A_legacy_element_without_a_schema_version_reads_through_the_converter_and_the_sample_upgrades()
    {
        const string legacy = "{\"id\":\"old\",\"name\":\"Old macro\",\"collectionId\":\"c1\",\"iconKey\":\"star\",\"accentColor\":\"#112233\","
            + "\"commandIds\":[\"clear:slide\",\"message:m1\",\"grp1\"],"
            + "\"commands\":[{\"id\":\"c1\",\"kind\":\"clearGroup\",\"targetId\":\"g1\"},{\"id\":\"c2\",\"kind\":\"stageLayout\",\"targetId\":\"layout-1\",\"screenId\":\"stage-1\"},{\"id\":\"c3\",\"kind\":\"somethingOld\"}]}";
        JsonSerializerOptions options = new() { Converters = { new MacroDefinitionJsonConverter() } };

        MacroDefinition macro = JsonSerializer.Deserialize<MacroDefinition>(legacy, options)!;

        Assert.HasCount(6, macro.Actions);
        Assert.AreEqual("g1", Assert.IsInstanceOfType<ClearGroupAction>(macro.Actions[0]).ClearGroupId);
        SetStageLayoutAction stage = Assert.IsInstanceOfType<SetStageLayoutAction>(macro.Actions[1]);
        Assert.AreEqual("stage-1", stage.ScreenId);
        Assert.AreEqual("layout-1", stage.LayoutId);
        Assert.AreEqual("somethingOld", Assert.IsInstanceOfType<UnsupportedMacroAction>(macro.Actions[2]).UnknownKind);
        Assert.AreEqual("grp1", Assert.IsInstanceOfType<ClearGroupAction>(macro.Actions[5]).ClearGroupId);
        Assert.AreEqual("star", macro.Icon);
        CollectionAssert.AreEqual(new[] { "c1" }, macro.CollectionIds.ToArray());
    }

    [TestMethod]
    public void An_element_with_schema_version_1_or_only_an_id_and_a_name_reads_as_expected()
    {
        JsonSerializerOptions options = new() { Converters = { new MacroDefinitionJsonConverter() } };

        MacroDefinition v1 = JsonSerializer.Deserialize<MacroDefinition>("{\"schemaVersion\":1,\"id\":\"a\"}", options)!;
        MacroDefinition bare = JsonSerializer.Deserialize<MacroDefinition>("{\"id\":\"b\",\"name\":\"Only\"}", options)!;
        MacroDefinition both = JsonSerializer.Deserialize<MacroDefinition>("{\"id\":\"c\",\"actions\":[{\"kind\":\"clearAll\",\"id\":\"a1\"}],\"commandIds\":[\"x\"]}", options)!;

        Assert.IsEmpty(v1.Actions);
        Assert.AreEqual("Only", bare.Name);
        Assert.IsEmpty(bare.Actions);
        Assert.IsInstanceOfType<ClearAllAction>(Assert.ContainsSingle(both.Actions), "an element with actions reads as version 2");
    }
}
