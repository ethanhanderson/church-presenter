using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Services.Automation;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>Input matching by name when a stored device id is absent (C819: device ids differ between MIDI backends).</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MidiDeviceMatcherTests
{
    [TestMethod]
    public void A_present_stored_id_opens_as_is_even_when_another_input_has_its_name()
    {
        ControlSettings settings = new() { MidiInputDeviceIds = ["a"], MidiInputDeviceNames = new Dictionary<string, string> { ["a"] = "Pad" } };

        MidiDeviceMatch match = MidiDeviceMatcher.Match(settings, [("A", "Pad", true), ("b", "Pad", true)]);

        CollectionAssert.AreEqual(new[] { "a" }, match.OpenIds.ToArray());
        Assert.IsEmpty(match.Aliases);
    }

    [TestMethod]
    public void An_absent_id_with_a_stored_name_opens_the_first_present_input_with_that_name()
    {
        ControlSettings settings = new() { MidiInputDeviceIds = ["old"], MidiInputDeviceNames = new Dictionary<string, string> { ["OLD"] = "pad" } };

        MidiDeviceMatch match = MidiDeviceMatcher.Match(settings, [("out", "Pad", false), ("new-1", "Pad", true), ("new-2", "Pad", true)]);

        CollectionAssert.AreEqual(new[] { "new-1" }, match.OpenIds.ToArray(), "inputs only; names compare case-insensitively");
        Assert.AreEqual("old", match.Aliases["new-1"]);
    }

    [TestMethod]
    public void A_binding_device_name_names_an_absent_input_when_the_settings_have_no_name()
    {
        ControlSettings settings = new()
        {
            MidiInputDeviceIds = ["old"],
            MidiBindings = [new MidiMacroBinding("old", 1, MidiInputKind.NoteOn, 60, "m", "Pad")],
        };

        Assert.AreEqual("old", MidiDeviceMatcher.Match(settings, [("new", "Pad", true)]).Aliases["new"]);
    }

    [TestMethod]
    public void A_present_input_stands_in_once_and_never_for_another_stored_id()
    {
        ControlSettings settings = new()
        {
            MidiInputDeviceIds = ["x", "y", "kept", "x"],
            MidiInputDeviceNames = new Dictionary<string, string> { ["x"] = "Pad", ["y"] = "Pad" },
        };

        MidiDeviceMatch match = MidiDeviceMatcher.Match(settings, [("kept", "Pad", true), ("new", "Pad", true)]);

        CollectionAssert.AreEqual(new[] { "new", "y", "kept" }, match.OpenIds.ToArray(), "y has no free stand-in, so it passes through; repeats drop");
        Assert.HasCount(1, match.Aliases);
    }

    [TestMethod]
    public void An_absent_id_without_a_name_passes_through()
    {
        MidiDeviceMatch match = MidiDeviceMatcher.Match(new ControlSettings { MidiInputDeviceIds = ["gone", " "] }, [("new", "Pad", true)]);

        CollectionAssert.AreEqual(new[] { "gone" }, match.OpenIds.ToArray());
        Assert.IsEmpty(match.Aliases);
    }

    [TestMethod]
    public void Same_name_inputs_resolve_to_the_lowest_id_whatever_the_enumeration_order_and_report_ambiguity()
    {
        ControlSettings settings = new() { MidiInputDeviceIds = ["old"], MidiInputDeviceNames = new Dictionary<string, string> { ["old"] = "Pad" } };

        MidiDeviceMatch forward = MidiDeviceMatcher.Match(settings, [("pad-b", "Pad", true), ("pad-a", "Pad", true)]);
        MidiDeviceMatch reverse = MidiDeviceMatcher.Match(settings, [("pad-a", "Pad", true), ("pad-b", "Pad", true)]);
        MidiDeviceMatch single = MidiDeviceMatcher.Match(settings, [("pad-b", "Pad", true), ("pad-a", "Pad", false)]);

        CollectionAssert.AreEqual(new[] { "pad-a" }, forward.OpenIds.ToArray());
        CollectionAssert.AreEqual(new[] { "pad-a" }, reverse.OpenIds.ToArray());
        CollectionAssert.AreEqual(new[] { "old" }, forward.Ambiguous.ToArray());
        CollectionAssert.AreEqual(new[] { "pad-b" }, single.OpenIds.ToArray(), "an output with the name is not a candidate");
        Assert.IsEmpty(single.Ambiguous);
    }

    [TestMethod]
    public void The_default_output_resolves_by_id_then_by_the_lowest_same_name_id_and_reports_ambiguity()
    {
        ControlSettings settings = new() { MidiOutDefaultDeviceId = "old", MidiOutDefaultDeviceName = "Synth" };

        MidiOutputMatch present = MidiDeviceMatcher.MatchOutput(settings, [("old", "Other", false), ("s-a", "Synth", false)]);
        MidiOutputMatch twoNamed = MidiDeviceMatcher.MatchOutput(settings, [("s-b", "Synth", false), ("s-a", "SYNTH", false), ("s-0", "Synth", true)]);
        MidiOutputMatch none = MidiDeviceMatcher.MatchOutput(settings, [("s-a", "Pad", false)]);
        MidiOutputMatch unset = MidiDeviceMatcher.MatchOutput(new ControlSettings(), [("s-a", "Synth", false)]);

        Assert.AreEqual(new MidiOutputMatch("old", false), present);
        Assert.AreEqual(new MidiOutputMatch("s-a", true), twoNamed, "inputs are not candidates; names compare case-insensitively");
        Assert.AreEqual(new MidiOutputMatch("old", false), none, "no match passes the stored id through, so the port reports it absent");
        Assert.AreEqual(new MidiOutputMatch(null, false), unset);
    }
}
