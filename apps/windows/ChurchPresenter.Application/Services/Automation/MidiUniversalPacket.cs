using ChurchPresenter.Services.Automation.Macros;

namespace ChurchPresenter.Services.Automation;

/// <summary>
/// Pure Universal MIDI Packet (UMP) conversion for the Windows MIDI Services backend (C819). The host passes raw 32-bit words; no WinRT type is here.
/// Word layout (most significant bits first): message type (4 bits), group (4), status opcode (4), channel 0 to 15 (4), then the data.
/// </summary>
public static class MidiUniversalPacket
{
    /// <summary>UMP message type of a MIDI 1.0 channel voice message (one 32-bit word).</summary>
    public const uint Midi1ChannelVoiceType = 0x2;

    /// <summary>UMP message type of a MIDI 2.0 channel voice message (two 32-bit words).</summary>
    public const uint Midi2ChannelVoiceType = 0x4;

    private const uint NoteOffOpcode = 0x8;
    private const uint NoteOnOpcode = 0x9;
    private const uint ControlChangeOpcode = 0xB;
    private const uint ProgramChangeOpcode = 0xC;
    private const uint SevenBits = 0x7F;

    /// <summary>
    /// Reads one received packet. Ensures: a MIDI 1.0 or MIDI 2.0 channel voice Program Change gives the program number as the number and value 0
    /// (a MIDI 2.0 bank select in the same packet is ignored).
    /// Ensures: a MIDI 1.0 or MIDI 2.0 channel voice Note On or Control Change gives a message with channel 1 to 16 and
    /// number and value 0 to 127 (MIDI 2.0 values scale down to 7 bits; a MIDI 2.0 Note On never scales to velocity 0, because MIDI 2.0 has no
    /// velocity-0 note off); every other packet gives null. The group is not kept: every group of an endpoint maps to the same device id.
    /// </summary>
    public static MidiInputMessage? ToInputMessage(string deviceId, uint word0, uint word1)
    {
        (MidiInputKind Kind, int Number, int Value)? body = (word0 >> 28) switch
        {
            Midi1ChannelVoiceType => ReadMidi1(word0),
            Midi2ChannelVoiceType => ReadMidi2(word0, word1),
            _ => null,
        };

        return body is { } read ? new MidiInputMessage(deviceId, read.Kind, (int)((word0 >> 16) & 0xF) + 1, read.Number, read.Value) : null;
    }

    /// <summary>
    /// Builds the one-word MIDI 1.0 channel voice packet for a send, on group 0. Requires: channel 1 to 16; data 0 to 127
    /// (else <see cref="ArgumentOutOfRangeException"/>). Ensures: ProgramChange carries <paramref name="data1"/> only.
    /// </summary>
    public static uint FromOutputMessage(MidiMessageType message, int channel, int data1, int data2)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(channel, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(channel, 16);
        uint opcode = message switch
        {
            MidiMessageType.NoteOn => NoteOnOpcode,
            MidiMessageType.NoteOff => NoteOffOpcode,
            MidiMessageType.ControlChange => ControlChangeOpcode,
            MidiMessageType.ProgramChange => ProgramChangeOpcode,
            _ => throw new ArgumentOutOfRangeException(nameof(message), message, "Unknown MIDI message type."),
        };

        uint second = message == MidiMessageType.ProgramChange ? 0 : Data(data2, nameof(data2));
        return (Midi1ChannelVoiceType << 28) | (opcode << 20) | ((uint)(channel - 1) << 16) | (Data(data1, nameof(data1)) << 8) | second;
    }

    private static (MidiInputKind, int, int)? ReadMidi1(uint word0) => ((word0 >> 20) & 0xF) switch
    {
        NoteOnOpcode => (MidiInputKind.NoteOn, (int)((word0 >> 8) & SevenBits), (int)(word0 & SevenBits)),
        ControlChangeOpcode => (MidiInputKind.ControlChange, (int)((word0 >> 8) & SevenBits), (int)(word0 & SevenBits)),
        ProgramChangeOpcode => (MidiInputKind.ProgramChange, (int)((word0 >> 8) & SevenBits), 0),
        _ => null,
    };

    private static (MidiInputKind, int, int)? ReadMidi2(uint word0, uint word1) => ((word0 >> 20) & 0xF) switch
    {
        NoteOnOpcode => (MidiInputKind.NoteOn, (int)((word0 >> 8) & SevenBits), Math.Max(1, (int)(word1 >> 25))),
        ControlChangeOpcode => (MidiInputKind.ControlChange, (int)((word0 >> 8) & SevenBits), (int)(word1 >> 25)),
        ProgramChangeOpcode => (MidiInputKind.ProgramChange, (int)((word1 >> 24) & SevenBits), 0),
        _ => null,
    };

    private static uint Data(int value, string name)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, 0, name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, (int)SevenBits, name);
        return (uint)value;
    }
}
