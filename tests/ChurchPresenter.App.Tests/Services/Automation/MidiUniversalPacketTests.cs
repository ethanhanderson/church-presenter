using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.App.Tests.Services.Automation;

/// <summary>UMP conversion for the Windows MIDI Services backend (C819).</summary>
[ReferenceArea(ReferenceAreas.LivePipeline)]
[TestClass]
public sealed class MidiUniversalPacketTests
{
    [TestMethod]
    public void A_MIDI_1_note_on_reads_with_a_1_based_channel()
    {
        // Type 2, group 3, Note On channel 1 (0x90), note 60, velocity 100.
        MidiInputMessage? message = MidiUniversalPacket.ToInputMessage("dev", 0x2390_3C64, 0);

        Assert.AreEqual(new MidiInputMessage("dev", MidiInputKind.NoteOn, 1, 60, 100), message);
    }

    [TestMethod]
    public void A_MIDI_1_control_change_on_channel_16_reads_its_controller_and_value() =>
        Assert.AreEqual(new MidiInputMessage("dev", MidiInputKind.ControlChange, 16, 7, 127), MidiUniversalPacket.ToInputMessage("dev", 0x20BF_077F, 0));

    [TestMethod]
    public void A_MIDI_1_note_on_with_velocity_0_stays_a_note_on_with_value_0() =>
        Assert.AreEqual(0, MidiUniversalPacket.ToInputMessage("dev", 0x2090_3C00, 0)?.Value, "the resolver treats it as a note off (I171)");

    [TestMethod]
    [DataRow(0x2080_3C40u, DisplayName = "MIDI 1.0 note off")]
    [DataRow(0x10F8_0000u, DisplayName = "system real time")]
    [DataRow(0x3001_F07Eu, DisplayName = "SysEx7")]
    public void Other_packets_read_as_nothing(uint word0) =>
        Assert.IsNull(MidiUniversalPacket.ToInputMessage("dev", word0, 0));

    [TestMethod]
    public void A_program_change_reads_its_program_with_value_0()
    {
        Assert.AreEqual(new MidiInputMessage("dev", MidiInputKind.ProgramChange, 10, 5, 0), MidiUniversalPacket.ToInputMessage("dev", 0x20C9_0500, 0));
        Assert.AreEqual(new MidiInputMessage("dev", MidiInputKind.ProgramChange, 1, 42, 0), MidiUniversalPacket.ToInputMessage("dev", 0x40C0_0001, 0x2A00_1234), "MIDI 2.0; bank ignored");
    }

    [TestMethod]
    public void A_MIDI_2_note_on_scales_its_16_bit_velocity_and_never_reads_as_velocity_0()
    {
        Assert.AreEqual(new MidiInputMessage("dev", MidiInputKind.NoteOn, 2, 64, 127), MidiUniversalPacket.ToInputMessage("dev", 0x4091_4000, 0xFFFF_0000));
        Assert.AreEqual(1, MidiUniversalPacket.ToInputMessage("dev", 0x4091_4000, 0x0001_0000)?.Value, "a MIDI 2.0 note on is never a note off");
    }

    [TestMethod]
    public void A_MIDI_2_control_change_scales_its_32_bit_value()
    {
        Assert.AreEqual(new MidiInputMessage("dev", MidiInputKind.ControlChange, 1, 7, 64), MidiUniversalPacket.ToInputMessage("dev", 0x40B0_0700, 0x8000_0000));
        Assert.AreEqual(0, MidiUniversalPacket.ToInputMessage("dev", 0x40B0_0700, 0x01FF_FFFF)?.Value);
    }

    [TestMethod]
    [DataRow(MidiMessageType.NoteOn, 1, 60, 100, 0x2090_3C64u)]
    [DataRow(MidiMessageType.NoteOff, 2, 60, 0, 0x2081_3C00u)]
    [DataRow(MidiMessageType.ControlChange, 16, 7, 127, 0x20BF_077Fu)]
    [DataRow(MidiMessageType.ProgramChange, 10, 5, 99, 0x20C9_0500u)]
    public void A_send_builds_a_MIDI_1_packet_on_group_0(MidiMessageType type, int channel, int data1, int data2, uint expected) =>
        Assert.AreEqual(expected, MidiUniversalPacket.FromOutputMessage(type, channel, data1, data2));

    [TestMethod]
    public void A_sent_note_on_reads_back_unchanged() =>
        Assert.AreEqual(
            new MidiInputMessage("loop", MidiInputKind.NoteOn, 9, 36, 90),
            MidiUniversalPacket.ToInputMessage("loop", MidiUniversalPacket.FromOutputMessage(MidiMessageType.NoteOn, 9, 36, 90), 0));

    [TestMethod]
    [DataRow(0, 60, 100, DisplayName = "channel 0")]
    [DataRow(17, 60, 100, DisplayName = "channel 17")]
    [DataRow(1, 128, 100, DisplayName = "data1 128")]
    [DataRow(1, 60, -1, DisplayName = "data2 -1")]
    public void A_send_outside_the_MIDI_range_throws(int channel, int data1, int data2) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => MidiUniversalPacket.FromOutputMessage(MidiMessageType.NoteOn, channel, data1, data2));
}
