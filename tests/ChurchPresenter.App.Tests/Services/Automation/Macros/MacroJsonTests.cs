using System.Text.Json;
using System.Text.Json.Nodes;
using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.Schemas;
using ChurchPresenter.App.Tests.Structure;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Show.Take;

namespace ChurchPresenter.App.Tests.Services.Automation.Macros;

/// <summary>Macro JSON contract: unknown kinds round-trip, legacy records upgrade, writes are version 2. Enforces I164.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MacroJsonTests
{
    private static readonly JsonSerializerOptions Options = new() { Converters = { new MacroDefinitionJsonConverter() } };

    [TestMethod]
    public void I164_unknown_action_kind_round_trips_unchanged()
    {
        const string raw = "{\"id\":\"a9\",\"kind\":\"futureKind\",\"nested\":{\"k\":[1,2,3]},\"flag\":true}";

        MacroAction? action = JsonSerializer.Deserialize<MacroAction>(raw);

        UnsupportedMacroAction unsupported = Assert.IsInstanceOfType<UnsupportedMacroAction>(action);
        Assert.AreEqual("futureKind", unsupported.UnknownKind);
        Assert.AreEqual(raw, JsonSerializer.Serialize<MacroAction>(unsupported), "the stored object is written back byte for byte");
    }

    [TestMethod]
    public void A_missing_kind_or_a_known_kind_without_its_required_field_throws_JsonException()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MacroAction>("{\"id\":\"a1\"}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MacroAction>("{\"id\":\"a1\",\"kind\":\"clearGroup\"}"));
    }

    [TestMethod]
    public void Legacy_commands_upgrade_in_order_commands_first_then_command_ids()
    {
        var legacy = new ShowMacroDefinition
        {
            Id = "old",
            Name = "Old macro",
            CollectionId = "c1",
            IconKey = "bolt",
            AccentColor = "#112233",
            Commands =
            [
                new() { Id = "k1", Kind = "clearGroup", TargetId = "g1" },
                new() { Id = "k2", Kind = "clearLayer", TargetId = "slide" },
                new() { Id = "k3", Kind = "message", TargetId = "m1" },
                new() { Id = "k4", Kind = "prop", TargetId = "p1" },
                new() { Id = "k5", Kind = "stageLayout", ScreenId = "s1", TargetId = "l1" },
                new() { Id = "k6", Kind = "timer", TargetId = "t1" },
                new() { Id = "k7", Kind = "somethingNew" },
            ],
            CommandIds = ["clear:custom-lobby", "clearGroup:g2", "message:m2", "prop:p2", "timer:t2", "bareGroup"],
        };

        MacroDefinition macro = MacroLegacyUpgrade.Upgrade(legacy);

        Assert.AreEqual("old", macro.Id);
        Assert.AreEqual("Old macro", macro.Name);
        CollectionAssert.AreEqual(new[] { "c1" }, macro.CollectionIds.ToArray());
        Assert.AreEqual("#112233", macro.Color);
        Assert.AreEqual("bolt", macro.Icon);
        Assert.AreEqual(MacroDefinition.CurrentSchemaVersion, macro.SchemaVersion);
        Assert.HasCount(13, macro.Actions);
        Assert.AreEqual("g1", Assert.IsInstanceOfType<ClearGroupAction>(macro.Actions[0]).ClearGroupId);
        CollectionAssert.AreEqual(new[] { "slide" }, Assert.IsInstanceOfType<ClearLayersAction>(macro.Actions[1]).LayerIds.ToArray());
        MessageAction message = Assert.IsInstanceOfType<MessageAction>(macro.Actions[2]);
        Assert.AreEqual("m1", message.MessageId);
        Assert.IsTrue(message.Show);
        PropAction prop = Assert.IsInstanceOfType<PropAction>(macro.Actions[3]);
        Assert.AreEqual("p1", prop.PropId);
        Assert.IsTrue(prop.Show);
        SetStageLayoutAction stage = Assert.IsInstanceOfType<SetStageLayoutAction>(macro.Actions[4]);
        Assert.AreEqual("s1", stage.ScreenId);
        Assert.AreEqual("l1", stage.LayoutId);
        TimerAction timer = Assert.IsInstanceOfType<TimerAction>(macro.Actions[5]);
        Assert.AreEqual("t1", timer.TimerId);
        Assert.AreEqual(MacroTimerVerb.Start, timer.Verb);
        Assert.AreEqual("somethingNew", Assert.IsInstanceOfType<UnsupportedMacroAction>(macro.Actions[6]).UnknownKind);

        CollectionAssert.AreEqual(new[] { "custom-lobby" }, Assert.IsInstanceOfType<ClearLayersAction>(macro.Actions[7]).LayerIds.ToArray());
        Assert.AreEqual("g2", Assert.IsInstanceOfType<ClearGroupAction>(macro.Actions[8]).ClearGroupId);
        Assert.AreEqual("m2", Assert.IsInstanceOfType<MessageAction>(macro.Actions[9]).MessageId);
        Assert.AreEqual("p2", Assert.IsInstanceOfType<PropAction>(macro.Actions[10]).PropId);
        Assert.AreEqual("t2", Assert.IsInstanceOfType<TimerAction>(macro.Actions[11]).TimerId);
        Assert.AreEqual("bareGroup", Assert.IsInstanceOfType<ClearGroupAction>(macro.Actions[12]).ClearGroupId, "a bare id is a clear group");
    }

    [TestMethod]
    public void The_converter_reads_a_legacy_element_and_writes_schema_version_2()
    {
        const string legacy = "{\"id\":\"old\",\"name\":\"Old\",\"commandIds\":[\"bareGroup\"]}";

        MacroDefinition? macro = JsonSerializer.Deserialize<MacroDefinition>(legacy, Options);

        Assert.IsNotNull(macro);
        Assert.AreEqual("old", macro.Id);
        Assert.AreEqual("bareGroup", Assert.IsInstanceOfType<ClearGroupAction>(Assert.ContainsSingle(macro.Actions)).ClearGroupId);

        using JsonDocument written = JsonDocument.Parse(JsonSerializer.Serialize(macro, Options));
        Assert.AreEqual(2, written.RootElement.GetProperty("schemaVersion").GetInt32());
    }

    [TestMethod]
    public void The_converter_reads_a_version_2_element_as_written()
    {
        MacroDefinition macro = new()
        {
            Id = "m",
            Name = "Two",
            Actions = [new ClearAllAction { Id = "a1" }, new WaitAction(TimeSpan.FromSeconds(2)) { Id = "w1", Enabled = false }],
        };

        MacroDefinition? read = JsonSerializer.Deserialize<MacroDefinition>(JsonSerializer.Serialize(macro, Options), Options);

        Assert.IsNotNull(read);
        Assert.AreEqual(macro.Id, read.Id);
        Assert.HasCount(2, read.Actions);
        Assert.IsInstanceOfType<ClearAllAction>(read.Actions[0]);
        Assert.IsFalse(read.Actions[1].Enabled);
    }

    public static IEnumerable<string> GoodSamples =>
        Directory.GetFiles(SamplesDirectory, "good.*.json").Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)!;

    private static string SamplesDirectory =>
        Path.Combine(RepoLocator.Root, "tests", "ChurchPresenter.App.Tests", "Schemas", "Samples", "Macros");

    private static JsonElement[] SampleMacros(string name)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(SamplesDirectory, name)));
        return document.RootElement.GetProperty("macros").EnumerateArray().Select(e => e.Clone()).ToArray();
    }

    [TestMethod]
    [DynamicData(nameof(GoodSamples))]
    public void A_good_sample_reads_writes_valid_schema_version_2_and_reads_again_to_the_same_JSON(string name)
    {
        foreach (JsonElement element in SampleMacros(name))
        {
            MacroDefinition? read = JsonSerializer.Deserialize<MacroDefinition>(element.GetRawText(), Options);
            Assert.IsNotNull(read);

            string written = JsonSerializer.Serialize(read, Options);
            Assert.IsEmpty(SchemaSet.Validate("configurations.macros.schema.json", "{\"macros\":[" + written + "]}"), name + ": " + written);

            MacroDefinition? again = JsonSerializer.Deserialize<MacroDefinition>(written, Options);
            Assert.AreEqual(written, JsonSerializer.Serialize(again, Options), name);
        }
    }

    [TestMethod]
    public void The_every_kind_sample_reads_every_kind_as_its_record_not_as_unsupported()
    {
        MacroDefinition macro = JsonSerializer.Deserialize<MacroDefinition>(SampleMacros("good.every-kind.json")[0].GetRawText(), Options)!;

        Assert.AreEqual("everything", macro.Id);
        Assert.AreEqual(MacroRetriggerPolicy.Parallel, macro.Retrigger);
        Assert.IsTrue(macro.RunOnStartup);
        Assert.HasCount(7, macro.EventTriggers);
        Assert.AreEqual("futureThing", Assert.IsInstanceOfType<UnsupportedMacroAction>(macro.Actions[^1]).UnknownKind);
        Assert.AreEqual("a28", macro.Actions[^1].Id);
        Assert.IsFalse(macro.Actions[2].Enabled);
        Assert.AreEqual("kept but skipped", macro.Actions[2].Note);
        Assert.IsFalse(macro.Actions.Take(macro.Actions.Count - 1).Any(a => a is UnsupportedMacroAction));
        TimerAction timer = Assert.IsInstanceOfType<TimerAction>(macro.Actions[6]);
        Assert.AreEqual(MacroTimerVerb.ResetAndStart, timer.Verb);
        Assert.AreEqual(300, timer.Override?.DurationSeconds);
        TakeSlideAction take = Assert.IsInstanceOfType<TakeSlideAction>(macro.Actions[12]);
        Assert.AreEqual(new SlideRef.ById("s1", "2"), take.Slide);
        Assert.IsFalse(take.RunSlideActions);
        TimeSpan autoClear = Assert.IsInstanceOfType<PropAction>(macro.Actions[8]).AutoClearAfter!.Value;
        Assert.AreEqual(TimeSpan.FromSeconds(5), autoClear);
    }

    [TestMethod]
    public void A_timer_override_target_time_round_trips_and_a_missing_one_stays_null()
    {
        const string withTarget = "{\"kind\":\"timer\",\"id\":\"a1\",\"timerId\":\"t1\",\"verb\":\"reset\",\"override\":{\"kind\":\"countdownToTime\",\"targetTime\":\"10:30\"}}";
        const string withSeconds = "{\"kind\":\"timer\",\"id\":\"a1\",\"timerId\":\"t1\",\"verb\":\"reset\",\"override\":{\"kind\":\"countdownToTime\",\"targetTime\":\"09:15:30\"}}";
        const string without = "{\"kind\":\"timer\",\"id\":\"a1\",\"timerId\":\"t1\",\"verb\":\"reset\",\"override\":{\"kind\":\"countdown\",\"durationSeconds\":60}}";
        const string nullTarget = "{\"kind\":\"timer\",\"id\":\"a1\",\"timerId\":\"t1\",\"verb\":\"reset\",\"override\":{\"kind\":\"countdown\",\"targetTime\":null}}";

        TimerAction a = Assert.IsInstanceOfType<TimerAction>(JsonSerializer.Deserialize<MacroAction>(withTarget));
        Assert.AreEqual(new TimeOnly(10, 30), a.Override!.TargetTime);
        Assert.AreEqual(withTarget, JsonSerializer.Serialize<MacroAction>(a));
        TimerAction b = Assert.IsInstanceOfType<TimerAction>(JsonSerializer.Deserialize<MacroAction>(withSeconds));
        Assert.AreEqual(new TimeOnly(9, 15, 30), b.Override!.TargetTime);
        Assert.AreEqual(withSeconds, JsonSerializer.Serialize<MacroAction>(b));
        TimerAction c = Assert.IsInstanceOfType<TimerAction>(JsonSerializer.Deserialize<MacroAction>(without));
        Assert.IsNull(c.Override!.TargetTime);
        Assert.AreEqual(without, JsonSerializer.Serialize<MacroAction>(c));
        Assert.IsNull(Assert.IsInstanceOfType<TimerAction>(JsonSerializer.Deserialize<MacroAction>(nullTarget)).Override!.TargetTime);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MacroAction>(withTarget.Replace("10:30", "10:30 AM")));
    }

    [TestMethod]
    public void Enums_are_camelCase_and_times_use_the_schema_formats_with_default_options()
    {
        MacroDefinition macro = new()
        {
            Id = "m",
            Retrigger = MacroRetriggerPolicy.Ignore,
            Actions =
            [
                new WaitAction(new TimeSpan(0, 0, 0, 2, 500)) { Id = "w" },
                new WaitAction(new TimeSpan(1, 2, 3, 4)) { Id = "w2" },
                new TimerAction("t", MacroTimerVerb.ResetAndStart) { Id = "t" },
                new WaitUntilAction(new MacroCondition.TimeOfDay(new TimeOnly(9, 30), new TimeOnly(22, 0, 15), [DayOfWeek.Sunday]), TimeSpan.FromMinutes(1), MacroTimeoutBehavior.StopMacro) { Id = "u" },
            ],
            EventTriggers = [new MacroEventTrigger.AtTime(new TimeOnly(7, 5), [DayOfWeek.Monday]) { MinInterval = TimeSpan.FromSeconds(2) }],
        };

        JsonNode node = JsonNode.Parse(JsonSerializer.Serialize(macro, Options))!;

        Assert.AreEqual("ignore", (string?)node["retrigger"]);
        Assert.AreEqual("00:00:02.5000000", (string?)node["actions"]![0]!["duration"]);
        Assert.AreEqual("1.02:03:04", (string?)node["actions"]![1]!["duration"]);
        Assert.AreEqual("resetAndStart", (string?)node["actions"]![2]!["verb"]);
        Assert.AreEqual("09:30", (string?)node["actions"]![3]!["condition"]!["from"]);
        Assert.AreEqual("22:00:15", (string?)node["actions"]![3]!["condition"]!["to"]);
        Assert.AreEqual("sunday", (string?)node["actions"]![3]!["condition"]!["days"]![0]);
        Assert.AreEqual("stopMacro", (string?)node["actions"]![3]!["onTimeout"]);
        Assert.AreEqual("07:05", (string?)node["eventTriggers"]![0]!["time"]);
        Assert.AreEqual("00:00:02", (string?)node["eventTriggers"]![0]!["minInterval"]);
        Assert.AreEqual("atTime", (string?)node["eventTriggers"]![0]!["kind"]);

        MacroDefinition read = JsonSerializer.Deserialize<MacroDefinition>(node.ToJsonString(), Options)!;
        Assert.AreEqual(new TimeSpan(1, 2, 3, 4), Assert.IsInstanceOfType<WaitAction>(read.Actions[1]).Duration);
        Assert.AreEqual(TimeSpan.FromSeconds(2), read.EventTriggers[0].MinInterval);
    }

    [TestMethod]
    public void An_unknown_kind_without_an_id_gets_unsupported_index_in_depth_first_order_and_still_writes_its_raw_JSON()
    {
        const string json = "{\"id\":\"m\",\"actions\":[{\"kind\":\"clearAll\",\"id\":\"a\"},"
            + "{\"kind\":\"if\",\"id\":\"i\",\"condition\":{\"kind\":\"all\",\"conditions\":[]},\"then\":[{\"kind\":\"nope\",\"x\":1}],\"else\":[{\"kind\":\"audioInput\",\"id\":\"keep\",\"enabled\":false,\"note\":\"n\"}]},"
            + "{\"kind\":\"later\"}]}";

        MacroDefinition macro = JsonSerializer.Deserialize<MacroDefinition>(json, Options)!;

        IfAction branch = Assert.IsInstanceOfType<IfAction>(macro.Actions[1]);
        Assert.AreEqual("unsupported-2", branch.Then[0].Id);
        UnsupportedMacroAction audio = Assert.IsInstanceOfType<UnsupportedMacroAction>(branch.Else![0]);
        Assert.AreEqual("keep", audio.Id);
        Assert.IsFalse(audio.Enabled);
        Assert.AreEqual("n", audio.Note);
        Assert.AreEqual("unsupported-4", macro.Actions[2].Id);
        Assert.AreEqual("{\"kind\":\"nope\",\"x\":1}", Assert.IsInstanceOfType<UnsupportedMacroAction>(branch.Then[0]).RawJson);

        JsonNode written = JsonNode.Parse(JsonSerializer.Serialize(macro, Options))!;
        Assert.IsTrue(JsonNode.DeepEquals(JsonNode.Parse("{\"kind\":\"later\"}"), written["actions"]![2]));
    }

    [TestMethod]
    public void The_kind_match_is_case_sensitive()
    {
        MacroAction? action = JsonSerializer.Deserialize<MacroAction>("{\"id\":\"a\",\"kind\":\"ClearAll\"}");

        Assert.AreEqual("ClearAll", Assert.IsInstanceOfType<UnsupportedMacroAction>(action).UnknownKind);
    }

    [TestMethod]
    public void A_newer_schema_version_a_bad_enum_or_an_unknown_condition_or_trigger_kind_throws_JsonException()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MacroDefinition>("{\"schemaVersion\":3,\"id\":\"m\"}", Options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MacroAction>("{\"id\":\"a\",\"kind\":\"timer\",\"timerId\":\"t\",\"verb\":\"Start\"}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MacroCondition>("{\"kind\":\"sometimes\"}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MacroEventTrigger>("{\"kind\":\"tuesday\"}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MacroAction>("{\"id\":\"a\",\"kind\":\"midiOut\",\"deviceId\":\"d\",\"message\":\"noteOn\",\"channel\":1,\"data1\":60}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MacroAction>("{\"id\":\"a\",\"kind\":\"wait\",\"duration\":\"2 seconds\"}"));
    }

    [TestMethod]
    public void A_program_change_reads_without_data2_as_0()
    {
        MacroAction? action = JsonSerializer.Deserialize<MacroAction>("{\"id\":\"a\",\"kind\":\"midiOut\",\"deviceId\":\"d\",\"message\":\"programChange\",\"channel\":1,\"data1\":5}");

        Assert.AreEqual(0, Assert.IsInstanceOfType<MidiOutAction>(action).Data2);
    }

    [TestMethod]
    public void A_midi_out_without_a_device_reads_as_the_default_output_and_writes_no_device()
    {
        MacroAction? action = JsonSerializer.Deserialize<MacroAction>("{\"id\":\"a\",\"kind\":\"midiOut\",\"message\":\"noteOn\",\"channel\":1,\"data1\":60,\"data2\":100}");

        Assert.IsNull(Assert.IsInstanceOfType<MidiOutAction>(action).DeviceId);
        Assert.DoesNotContain("deviceId", JsonSerializer.Serialize(action));
    }
    [TestMethod]
    public void A_macro_value_reads_and_writes_a_plain_scalar()
    {
        Assert.AreEqual("null", JsonSerializer.Serialize(MacroValue.None));
        Assert.AreEqual("\"x\"", JsonSerializer.Serialize(MacroValue.Of("x")));
        Assert.AreEqual("1.5", JsonSerializer.Serialize(MacroValue.Of(1.5)));
        Assert.AreEqual("true", JsonSerializer.Serialize(MacroValue.Of(true)));
        Assert.AreEqual(MacroValue.Of(3), JsonSerializer.Deserialize<MacroValue>("3"));
        Assert.AreEqual(MacroValue.Of(false), JsonSerializer.Deserialize<MacroValue>("false"));
        Assert.AreEqual(MacroValue.None, JsonSerializer.Deserialize<MacroValue>("null"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MacroValue>("[1]"));
    }

    [TestMethod]
    public void A_condition_round_trips_nested_with_default_options()
    {
        MacroCondition condition = new MacroCondition.Not(new MacroCondition.All(
        [
            new MacroCondition.VariableCompare("n", MacroCompareOperator.GreaterOrEqual, MacroValue.Of(2)),
            new MacroCondition.TimerIs("t", MacroTimerState.Expired),
            new MacroCondition.LayerShows(null, "Presentations/A", "s1"),
        ]));

        string json = JsonSerializer.Serialize(condition);
        MacroCondition? read = JsonSerializer.Deserialize<MacroCondition>(json);

        Assert.AreEqual(json, JsonSerializer.Serialize(read));
        StringAssert.Contains(json, "\"operator\":\"greaterOrEqual\"");
        StringAssert.Contains(json, "\"state\":\"expired\"");
    }

    [TestMethod]
    public void An_absent_value_reads_as_null_and_an_explicit_null_reads_as_None_for_setVariable()
    {
        SetVariableAction absent = Assert.IsInstanceOfType<SetVariableAction>(JsonSerializer.Deserialize<MacroAction>("{\"id\":\"a\",\"kind\":\"setVariable\",\"name\":\"n\",\"operation\":\"clear\"}"));
        SetVariableAction none = Assert.IsInstanceOfType<SetVariableAction>(JsonSerializer.Deserialize<MacroAction>("{\"id\":\"a\",\"kind\":\"setVariable\",\"name\":\"n\",\"operation\":\"set\",\"value\":null}"));

        Assert.IsNull(absent.Value);
        Assert.AreEqual(MacroValue.None, none.Value);
        StringAssert.DoesNotMatch(JsonSerializer.Serialize<MacroAction>(absent), new System.Text.RegularExpressions.Regex("value"));
        StringAssert.Contains(JsonSerializer.Serialize<MacroAction>(none), "\"value\":null");
    }

    [TestMethod]
    public void A_variableCompare_needs_a_value_property_but_accepts_null()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MacroCondition>("{\"kind\":\"variableCompare\",\"name\":\"n\",\"operator\":\"equal\"}"));
        MacroCondition.VariableCompare compare = Assert.IsInstanceOfType<MacroCondition.VariableCompare>(JsonSerializer.Deserialize<MacroCondition>("{\"kind\":\"variableCompare\",\"name\":\"n\",\"operator\":\"equal\",\"value\":null}"));
        Assert.AreEqual(MacroValue.None, compare.Value);
    }

    [TestMethod]
    public void Fractional_seconds_round_trip_for_TimeOnly_and_TimeSpan_and_a_negative_span_writes_and_reads()
    {
        MacroDefinition macro = new()
        {
            Id = "m",
            Actions =
            [
                new WaitAction(TimeSpan.FromTicks(12345678)) { Id = "w" },
                new WaitAction(TimeSpan.FromSeconds(-1)) { Id = "neg" },
                new WaitUntilAction(new MacroCondition.TimeOfDay(new TimeOnly(1, 2, 3, 500), new TimeOnly(4, 5)), TimeSpan.FromSeconds(1)) { Id = "u" },
            ],
        };

        MacroDefinition read = JsonSerializer.Deserialize<MacroDefinition>(JsonSerializer.Serialize(macro, Options), Options)!;

        Assert.AreEqual(TimeSpan.FromTicks(12345678), Assert.IsInstanceOfType<WaitAction>(read.Actions[0]).Duration);
        Assert.AreEqual(TimeSpan.FromSeconds(-1), Assert.IsInstanceOfType<WaitAction>(read.Actions[1]).Duration, "a negative span is not valid by the schema, but the converter keeps it; the validator rejects it");
        MacroCondition.TimeOfDay time = Assert.IsInstanceOfType<MacroCondition.TimeOfDay>(Assert.IsInstanceOfType<WaitUntilAction>(read.Actions[2]).Condition);
        Assert.AreEqual(new TimeOnly(1, 2, 3, 500), time.From);
    }

    [TestMethod]
    public void An_unsupported_action_whose_id_is_not_a_string_gets_a_generated_id_and_keeps_its_raw_JSON()
    {
        MacroDefinition macro = JsonSerializer.Deserialize<MacroDefinition>("{\"id\":\"m\",\"actions\":[{\"kind\":\"x\",\"id\":5}]}", Options)!;

        Assert.AreEqual("unsupported-0", Assert.ContainsSingle(macro.Actions).Id);
        StringAssert.Contains(JsonSerializer.Serialize(macro, Options), "{\"kind\":\"x\",\"id\":5}");
    }

    [TestMethod]
    public void An_extra_property_on_a_known_kind_is_dropped_on_save_the_accepted_C801_limit()
    {
        // The schema sets additionalProperties false on every known action, condition, trigger, and reference, so a valid file never has extras.
        MacroAction? read = JsonSerializer.Deserialize<MacroAction>("{\"id\":\"a\",\"kind\":\"clearAll\",\"extra\":1}");

        Assert.AreEqual("{\"kind\":\"clearAll\",\"id\":\"a\"}", JsonSerializer.Serialize(read));
    }

    [TestMethod]
    public void A_version_1_element_with_actions_throws_JsonException()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MacroDefinition>("{\"schemaVersion\":1,\"id\":\"m\",\"actions\":[]}", Options));
    }

    [TestMethod]
    public void A_number_outside_the_double_range_is_a_JsonException_not_another_exception()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MacroValue>("1e999"));
    }
}
