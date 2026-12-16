using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.Services.Automation.Macros;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>MIDI input edge rules and bindings (C809). Enforces I171.</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class ControlInputResolverTests
{
    private static readonly ControlSettings Settings = new()
    {
        MidiBindings =
        [
            new MidiMacroBinding(null, null, MidiInputKind.NoteOn, 60, "first"),
            new MidiMacroBinding(null, 1, MidiInputKind.NoteOn, 60, "second"),
            new MidiMacroBinding("pad", 2, MidiInputKind.ControlChange, 7, "fader"),
        ],
    };

    [TestMethod]
    public void I171_every_note_on_press_fires_and_velocity_zero_never_fires()
    {
        IControlInputResolver resolver = new ControlInputResolver(new FakeMacroLibrary(MacroCatalog.Empty));

        Assert.AreEqual("first", resolver.ResolveMidiMessage(new MidiInputMessage("pad", MidiInputKind.NoteOn, 1, 60, 100), Settings)?.TargetId, "the first matching binding wins");
        Assert.AreEqual("first", resolver.ResolveMidiMessage(new MidiInputMessage("pad", MidiInputKind.NoteOn, 1, 60, 1), Settings)?.TargetId);
        Assert.IsNull(resolver.ResolveMidiMessage(new MidiInputMessage("pad", MidiInputKind.NoteOn, 1, 60, 0), Settings), "velocity 0 is a note off");
    }

    [TestMethod]
    public void I171_a_control_change_fires_only_on_the_rising_edge_across_the_threshold()
    {
        IControlInputResolver resolver = new ControlInputResolver(new FakeMacroLibrary(MacroCatalog.Empty));
        ControlInputTarget? Send(int value) => resolver.ResolveMidiMessage(new MidiInputMessage("pad", MidiInputKind.ControlChange, 2, 7, value), Settings);

        Assert.IsNull(Send(30));
        Assert.AreEqual("fader", Send(MidiInputRules.ControlChangeThreshold)?.TargetId);
        Assert.IsNull(Send(127), "still above: no new edge");
        Assert.IsNull(Send(10), "the fall re-arms and does not fire");
        Assert.AreEqual("fader", Send(90)?.TargetId);
        Assert.IsNull(resolver.ResolveMidiMessage(new MidiInputMessage("other", MidiInputKind.ControlChange, 2, 7, 127), Settings), "another device does not match");
    }

    [TestMethod]
    public void I171_control_change_edge_state_is_kept_per_device_channel_and_controller()
    {
        ControlSettings settings = new() { MidiBindings = [new MidiMacroBinding(null, null, MidiInputKind.ControlChange, 7, "any")] };
        IControlInputResolver resolver = new ControlInputResolver(new FakeMacroLibrary(MacroCatalog.Empty));
        ControlInputTarget? Send(string device, int channel, int controller, int value) =>
            resolver.ResolveMidiMessage(new MidiInputMessage(device, MidiInputKind.ControlChange, channel, controller, value), settings);

        Assert.AreEqual("any", Send("a", 1, 7, 100)?.TargetId);
        Assert.AreEqual("any", Send("b", 1, 7, 100)?.TargetId, "device b has its own last value");
        Assert.AreEqual("any", Send("a", 2, 7, 100)?.TargetId, "channel 2 has its own last value");
        Assert.IsNull(Send("a", 1, 7, 120), "device a channel 1 is still above the threshold");
        Assert.IsNull(Send("a", 1, 8, 100), "controller 8 has no binding");
        Assert.IsNull(Send("a", 1, 8, 110), "an unbound controller keeps its own state: no edge from 100");
    }

    [TestMethod]
    public void I171_a_value_held_at_the_threshold_from_the_start_fires_once()
    {
        IControlInputResolver resolver = new ControlInputResolver(new FakeMacroLibrary(MacroCatalog.Empty));
        ControlInputTarget? Send(int value) => resolver.ResolveMidiMessage(new MidiInputMessage("pad", MidiInputKind.ControlChange, 2, 7, value), Settings);

        Assert.AreEqual("fader", Send(127)?.TargetId, "the state starts at 0, so the first high value is an edge");
        Assert.IsNull(Send(127));
        Assert.IsNull(Send(MidiInputRules.ControlChangeThreshold));
        Assert.IsNull(Send(MidiInputRules.ControlChangeThreshold - 1), "falling below re-arms");
        Assert.AreEqual("fader", Send(MidiInputRules.ControlChangeThreshold)?.TargetId);
    }

    [TestMethod]
    public void A_message_with_no_binding_and_no_map_resolves_nothing()
    {
        IControlInputResolver resolver = new ControlInputResolver(new FakeMacroLibrary(MacroCatalog.Empty));

        Assert.IsNull(resolver.ResolveMidiMessage(new MidiInputMessage("pad", MidiInputKind.NoteOn, 1, 61, 100), Settings), "note 61 has no binding");
        Assert.IsNull(resolver.ResolveMidiMessage(new MidiInputMessage("pad", MidiInputKind.ControlChange, 1, 7, 100), Settings), "the fader binding is channel 2 only");
    }

    [TestMethod]
    public void A_binding_to_a_macro_that_is_not_in_the_library_still_resolves()
    {
        IControlInputResolver resolver = new ControlInputResolver(new FakeMacroLibrary(MacroCatalog.Empty));
        ControlSettings settings = new() { MidiBindings = [new MidiMacroBinding("pad", 3, MidiInputKind.NoteOn, 10, "gone")] };

        ControlInputTarget? target = resolver.ResolveMidiMessage(new MidiInputMessage("pad", MidiInputKind.NoteOn, 3, 10, 64), settings);

        Assert.AreEqual(new ControlInputTarget(ControlTargetKind.Macro, "gone"), target, "the engine rejects the unknown id, not the resolver");
    }

    [TestMethod]
    public void Without_a_binding_a_note_goes_to_the_index_map_in_collection_order()
    {
        MacroCatalog catalog = MacroTestRig.Catalog(new MacroDefinition { Id = "b", Name = "B", CollectionIds = ["c"] }, new MacroDefinition { Id = "a", Name = "A", CollectionIds = ["c"] }) with
        {
            Collections = [new MacroCollection { Id = "c", Name = "C" }],
        };
        IControlInputResolver resolver = new ControlInputResolver(new FakeMacroLibrary(catalog));
        ControlSettings settings = new() { MidiIndexMaps = [new MidiIndexMap(36, "c", ControlIndexOrder.LiveOrder, [])] };

        Assert.AreEqual("a", resolver.ResolveMidiMessage(new MidiInputMessage("pad", MidiInputKind.NoteOn, 1, 36, 1), settings)?.TargetId);
    }

    [TestMethod]
    public void An_index_map_reads_the_velocity_as_the_index_and_only_its_start_note()
    {
        IControlInputResolver resolver = new ControlInputResolver(new FakeMacroLibrary(TwoMemberCatalog(hardwareEnabled: true)));
        var map = new MidiIndexMap(36, "c", ControlIndexOrder.LiveOrder, []);

        Assert.AreEqual("b", resolver.ResolveMidi(map, 36, 2)?.TargetId, "intensity 2 is the second member");
        Assert.IsNull(resolver.ResolveMidi(map, 37, 1), "a note other than the start note is not an offset into the collection");
        Assert.IsNull(resolver.ResolveMidi(map, 36, 0), "intensity 0 addresses nothing");
        Assert.IsNull(resolver.ResolveMidi(map, 36, 3), "past the end");
    }

    [TestMethod]
    public void A_snapshot_map_uses_the_captured_ids_and_a_disabled_collection_resolves_nothing()
    {
        IControlInputResolver enabled = new ControlInputResolver(new FakeMacroLibrary(TwoMemberCatalog(hardwareEnabled: true)));
        IControlInputResolver disabled = new ControlInputResolver(new FakeMacroLibrary(TwoMemberCatalog(hardwareEnabled: false)));
        var snapshot = new MidiIndexMap(36, "c", ControlIndexOrder.SnapshotAtEdit, ["b", "a"]);

        Assert.AreEqual("b", enabled.ResolveMidi(snapshot, 36, 1)?.TargetId);
        Assert.IsNull(disabled.ResolveMidi(snapshot, 36, 1));
        Assert.IsNull(disabled.ResolveMidi(new MidiIndexMap(36, "c", ControlIndexOrder.LiveOrder, []), 36, 1));
    }

    [TestMethod]
    public void A_dmx_channel_fires_only_when_it_rises_from_zero()
    {
        IControlInputResolver resolver = new ControlInputResolver(new FakeMacroLibrary(TwoMemberCatalog(hardwareEnabled: true)));
        var map = new DmxChannelMap(1, 10, "c");

        Assert.AreEqual("a", resolver.ResolveDmx(map, 10, 255)?.TargetId);
        Assert.IsNull(resolver.ResolveDmx(map, 10, 128), "non-zero to non-zero is not an edge");
        Assert.IsNull(resolver.ResolveDmx(map, 10, 0));
        Assert.AreEqual("b", resolver.ResolveDmx(map, 11, 1)?.TargetId);
        Assert.IsNull(resolver.ResolveDmx(map, 12, 1), "past the end of the collection");
        Assert.IsNull(resolver.ResolveDmx(map, 9, 1), "below the base address");
    }

    [TestMethod]
    public void I171_reset_device_rearms_only_that_device()
    {
        ControlSettings settings = new() { MidiBindings = [new MidiMacroBinding(null, null, MidiInputKind.ControlChange, 7, "any")] };
        IControlInputResolver resolver = new ControlInputResolver(new FakeMacroLibrary(MacroCatalog.Empty));
        ControlInputTarget? Send(string device) => resolver.ResolveMidiMessage(new MidiInputMessage(device, MidiInputKind.ControlChange, 1, 7, 100), settings);

        Assert.IsNotNull(Send("a"));
        Assert.IsNotNull(Send("b"));
        resolver.ResetDevice("A");

        Assert.IsNotNull(Send("a"), "device ids compare case-insensitively, and the reset started a again from 0");
        Assert.IsNull(Send("b"), "b kept its state");
    }

    [TestMethod]
    public void A_binding_for_another_channel_or_device_does_not_match()
    {
        ControlSettings settings = new() { MidiBindings = [new MidiMacroBinding("pad", 5, MidiInputKind.NoteOn, 40, "only")] };
        IControlInputResolver resolver = new ControlInputResolver(new FakeMacroLibrary(MacroCatalog.Empty));

        Assert.IsNull(resolver.ResolveMidiMessage(new MidiInputMessage("pad", MidiInputKind.NoteOn, 6, 40, 100), settings), "channel 6");
        Assert.IsNull(resolver.ResolveMidiMessage(new MidiInputMessage("keys", MidiInputKind.NoteOn, 5, 40, 100), settings), "device keys");
        Assert.IsNull(resolver.ResolveMidiMessage(new MidiInputMessage("pad", MidiInputKind.ControlChange, 5, 40, 100), settings), "kind");
        Assert.AreEqual("only", resolver.ResolveMidiMessage(new MidiInputMessage("PAD", MidiInputKind.NoteOn, 5, 40, 100), settings)?.TargetId);
    }

    [TestMethod]
    public void Velocity_127_past_the_collection_size_resolves_nothing()
    {
        IControlInputResolver resolver = new ControlInputResolver(new FakeMacroLibrary(TwoMemberCatalog(hardwareEnabled: true)));
        ControlSettings settings = new() { MidiIndexMaps = [new MidiIndexMap(36, "c", ControlIndexOrder.LiveOrder, [])] };

        Assert.IsNull(resolver.ResolveMidiMessage(new MidiInputMessage("pad", MidiInputKind.NoteOn, 1, 36, 127), settings));
    }

    [TestMethod]
    [DataRow(MidiInputKind.NoteOn, 1, 60, 128, DisplayName = "velocity 128")]
    [DataRow(MidiInputKind.NoteOn, 1, 60, -1, DisplayName = "velocity -1")]
    [DataRow(MidiInputKind.NoteOn, 0, 60, 100, DisplayName = "channel 0")]
    [DataRow(MidiInputKind.NoteOn, 17, 60, 100, DisplayName = "channel 17")]
    [DataRow(MidiInputKind.ControlChange, 2, 7, 200, DisplayName = "controller value 200")]
    [DataRow(MidiInputKind.ControlChange, 2, 128, 100, DisplayName = "controller 128")]
    public void A_value_outside_the_MIDI_range_resolves_nothing(MidiInputKind kind, int channel, int number, int value)
    {
        IControlInputResolver resolver = new ControlInputResolver(new FakeMacroLibrary(MacroCatalog.Empty));
        ControlSettings settings = new()
        {
            MidiBindings = [new MidiMacroBinding(null, null, kind, number, "any"), new MidiMacroBinding(null, null, MidiInputKind.ControlChange, 7, "fader")],
        };

        Assert.IsNull(resolver.ResolveMidiMessage(new MidiInputMessage("pad", kind, channel, number, value), settings));
        Assert.IsNotNull(resolver.ResolveMidiMessage(new MidiInputMessage("pad", MidiInputKind.ControlChange, 2, 7, 100), settings), "the bad value left the edge state at 0");
    }
    [TestMethod]
    public void I171_every_program_change_fires_its_binding_and_never_an_index_map()
    {
        IControlInputResolver resolver = new ControlInputResolver(new FakeMacroLibrary(TwoMemberCatalog(hardwareEnabled: true)));
        ControlSettings settings = new()
        {
            MidiBindings = [new MidiMacroBinding("pad", 1, MidiInputKind.ProgramChange, 5, "scene-5")],
            MidiIndexMaps = [new MidiIndexMap(6, "c", ControlIndexOrder.LiveOrder, [])],
        };
        ControlInputTarget? Send(int program) => resolver.ResolveMidiMessage(new MidiInputMessage("pad", MidiInputKind.ProgramChange, 1, program, 0), settings);

        Assert.AreEqual("scene-5", Send(5)?.TargetId);
        Assert.AreEqual("scene-5", Send(5)?.TargetId, "the same program again fires again: no edge state");
        Assert.IsNull(Send(6), "a program change is never offered to an index map");
        Assert.IsNull(resolver.ResolveMidiMessage(new MidiInputMessage("pad", MidiInputKind.NoteOn, 1, 5, 100), settings), "kinds do not cross");
    }
    private static MacroCatalog TwoMemberCatalog(bool hardwareEnabled) =>
        MacroTestRig.Catalog(new MacroDefinition { Id = "a", Name = "A", CollectionIds = ["c"] }, new MacroDefinition { Id = "b", Name = "B", CollectionIds = ["c"] }) with
        {
            Collections = [new MacroCollection { Id = "c", Name = "C", HardwareEnabled = hardwareEnabled }],
        };
}
