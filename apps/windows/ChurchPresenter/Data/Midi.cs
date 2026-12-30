using System.Text.RegularExpressions;

namespace ChurchPresenter.Data;

/// <summary>The MIDI messages that can start something: a key or a pad, a knob, a fader or a pedal, and a program change.</summary>
public enum MidiKind { Note, Control, Program }

/// <summary>
/// A message that can start something. Its text, such as "Note 36, channel 10, from Launchpad", is what the library stores and what the
/// app shows. Channel 0 is every channel, and an empty Device is every device.
/// </summary>
public sealed partial record MidiSignal(MidiKind Kind, int Number, int Channel = 0, string Device = "")
{
    public override string ToString() => $"{Kind} {Number}{(Channel > 0 ? $", channel {Channel}" : "")}{(Device.Length > 0 ? $", from {Device}" : "")}";

    [GeneratedRegex(@"^\s*(Note|Control|Program)\s+(\d{1,3})(?:\s*,\s*channel\s+(\d{1,2}))?(?:\s*,\s*from\s+(.+?))?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Form { get; }

    /// <summary>Reads the text; null when it names no signal.</summary>
    public static MidiSignal? Parse(string text)
    {
        if (Form.Match(text) is not { Success: true } m) return null;
        int number = int.Parse(m.Groups[2].Value), channel = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
        return number > 127 || m.Groups[3].Success && channel is < 1 or > 16 ? null : new(Enum.Parse<MidiKind>(m.Groups[1].Value, ignoreCase: true), number, channel, m.Groups[4].Value);
    }

    public bool Fits(MidiEvent e) => Kind == e.Kind && Number == e.Number && (Channel == 0 || Channel == e.Channel) && (Device.Length == 0 || Device == e.Device);

    /// <summary>Whether one message can fit both.</summary>
    public bool Meets(MidiSignal other) => Kind == other.Kind && Number == other.Number && (Channel == 0 || other.Channel == 0 || Channel == other.Channel)
        && (Device.Length == 0 || other.Device.Length == 0 || Device == other.Device);
}

/// <summary>A message that came in. Value goes from 0 to 127: how hard a key is hit, with 0 for its release, or where a knob is.</summary>
public readonly record struct MidiEvent(MidiKind Kind, int Number, int Value, int Channel, string Device = "")
{
    /// <summary>Reads the bytes of one message; null for one that starts nothing, such as a clock or the pressure on a key.</summary>
    public static MidiEvent? Read(ReadOnlySpan<byte> raw, string device)
    {
        if (raw.Length < 2 || raw[0] is < 0x80 or >= 0xF0) return null;
        int channel = (raw[0] & 0x0F) + 1;
        return (raw[0] & 0xF0) switch
        {
            0x80 => new(MidiKind.Note, raw[1], 0, channel, device),
            0x90 when raw.Length > 2 => new(MidiKind.Note, raw[1], raw[2], channel, device),
            0xB0 when raw.Length > 2 => new(MidiKind.Control, raw[1], raw[2], channel, device),
            0xC0 => new(MidiKind.Program, raw[1], 127, channel, device),
            _ => null,
        };
    }

    /// <summary>The signal of just this message.</summary>
    public MidiSignal Signal => new(Kind, Number, Channel, Device);
    /// <summary>A knob or a pedal is pressed in the upper half of its way.</summary>
    public bool IsPressed => Kind == MidiKind.Control ? Value >= 64 : Value > 0;
    public string Text => $"{Kind} {Number}{(Kind == MidiKind.Program ? "" : $", value {Value}")}, channel {Channel}{(Device.Length > 0 ? $", from {Device}" : "")}";
}

/// <summary>
/// What a signal does when that is no macro. Does is the id of a command in <see cref="Midi.Commands"/>, or "opacity:" with the key of a
/// layer, or "volume:" with the key of an audio output. A macro has its signals in its triggers.
/// </summary>
public sealed record MidiControl(string Signal, string Does);

/// <summary>What Windows says about a device. Problem says why the app cannot use one that is chosen.</summary>
public sealed record MidiDevice(string Name, bool IsInput, bool IsOpen = false, string Problem = "");

/// <summary>
/// The MIDI setup: the devices that this computer uses, and what each signal does. With no device chosen the app opens none. UI thread;
/// <see cref="Controls.MidiPorts"/> has the devices of Windows and brings their messages here.
/// </summary>
public static class Midi
{
    static LiveState Live => LiveState.Current;

    // ---- What is chosen ----
    /// <summary>The names of the devices that the app listens to and sends to. They are for this computer only.</summary>
    public static IReadOnlyList<string> Inputs { get; private set; } = [];
    public static IReadOnlyList<string> Outputs { get; private set; } = [];
    public static IReadOnlyList<MidiControl> Controls { get; private set; } = [];

    /// <summary>The choices or the devices changed.</summary>
    public static event Action? Changed;

    public static void SetDevices(IEnumerable<string> inputs, IEnumerable<string> outputs)
    {
        (Inputs, Outputs) = (inputs.Distinct().ToArray(), outputs.Distinct().ToArray());
        Changed?.Invoke();
    }

    public static void SetControls(IEnumerable<MidiControl> controls) { Controls = controls.ToArray(); Changed?.Invoke(); }

    public static bool IsChosen(string name, bool input) => (input ? Inputs : Outputs).Contains(name);

    public static void Choose(string name, bool input, bool on)
    {
        IReadOnlyList<string> Next(IReadOnlyList<string> now, bool mine) => !mine ? now : on ? now.Append(name).ToArray() : now.Where(n => n != name).ToArray();
        SetDevices(Next(Inputs, input), Next(Outputs, !input));
    }

    // ---- The devices of Windows ----
    /// <summary>The devices that are connected; null until Windows has listed them.</summary>
    public static IReadOnlyList<MidiDevice>? Devices { get; private set; }
    /// <summary>The devices that are chosen and not connected.</summary>
    public static IEnumerable<MidiDevice> Missing => Devices is not { } there ? []
        : Inputs.Select(n => new MidiDevice(n, true)).Concat(Outputs.Select(n => new MidiDevice(n, false))).Where(d => !there.Any(t => t.Name == d.Name && t.IsInput == d.IsInput));

    internal static void SetHardware(IReadOnlyList<MidiDevice>? devices)
    {
        if (Devices is { } now && devices is not null && now.SequenceEqual(devices)) return;
        Devices = devices;
        Changed?.Invoke();
    }

    // ---- What comes in ----
    /// <summary>Gets each message in place of the show, while a dialog asks for a signal.</summary>
    public static Action<MidiEvent>? Learn { get; set; }
    public static MidiEvent? Last { get; private set; }
    /// <summary>What the last message did, or empty.</summary>
    public static string LastDid { get; private set; } = "";
    /// <summary>A message came in, and the show did what it asks for.</summary>
    public static event Action? Heard;

    /// <summary>A message that comes back this soon after the app sent it is its echo: a device that sends on what it gets would start a loop that never ends.</summary>
    const long Echo = 250;
    static readonly List<(byte[] Bytes, long At)> _sent = [];

    /// <summary>Takes one message of a device. At is the time when it came, in ticks of the system.</summary>
    internal static void Take(byte[] raw, string device, long at)
    {
        lock (_sent)
        {
            _sent.RemoveAll(s => at - s.At > 10 * Echo);
            if (_sent.Exists(s => at - s.At <= Echo && s.Bytes.AsSpan().SequenceEqual(raw))) return;
        }
        if (MidiEvent.Read(raw, device) is not { } e) return;
        Last = e;
        LastDid = "";
        if (Learn is { } learn) learn(e); else LastDid = string.Join(", ", Live.OnMidi(e));
        Heard?.Invoke();
    }

    /// <summary>A fader sends more places than the screen can show. Only the last one of a run counts, but none is left out that is a press or a release.</summary>
    internal static List<(byte[] Raw, string Device, long At)> Thin(List<(byte[] Raw, string Device, long At)> all)
    {
        static bool IsControl(byte[] raw) => raw.Length > 2 && (raw[0] & 0xF0) == 0xB0;
        var kept = new List<(byte[] Raw, string Device, long At)>();
        foreach (var m in all)
        {
            if (kept.Count > 0 && kept[^1] is var last && IsControl(m.Raw) && IsControl(last.Raw) && last.Device == m.Device && last.Raw[0] == m.Raw[0] && last.Raw[1] == m.Raw[1]
                && last.Raw[2] != m.Raw[2] && last.Raw[2] >= 64 == m.Raw[2] >= 64) kept.RemoveAt(kept.Count - 1);
            kept.Add(m);
        }
        return kept;
    }

    // ---- What goes out ----
    /// <summary>Sends to one device; false when it does not take the message.</summary>
    internal static Func<string, byte[], bool>? Out { get; set; }
    /// <summary>How long a key that the app presses stays down, in milliseconds.</summary>
    const int KeyTime = 100;

    /// <summary>Sends what a step says. Returns why nothing went out, or null.</summary>
    public static string? Send(MidiStep step)
    {
        if (step.ToBytes() is not { } bytes) return $"MIDI: {step.Problem}";
        if (WhyNot(step.Output) is { } why) return why;
        var to = step.Output.Length > 0 ? new[] { step.Output } : Outputs;
        bool Go(byte[] raw)
        {
            int went = 0;
            lock (_sent) _sent.Add((raw, Environment.TickCount64));
            foreach (var name in to) if (Out?.Invoke(name, raw) == true) went++;
            return went > 0;
        }
        if (!Go(bytes)) return $"{Shortcuts.Some(to)} {(to.Count == 1 ? "is" : "are")} not connected: MIDI not sent";
        if (step.Message == MidiSend.Press) _ = Task.Delay(KeyTime).ContinueWith(_ => Go([(byte)(0x80 | bytes[0] & 0x0F), bytes[1], 0]), TaskScheduler.Default);
        return null;
    }

    /// <summary>Why a step with this output cannot send; null when it can, or when its device is only not connected.</summary>
    public static string? WhyNot(string output) => output.Length > 0 && !Outputs.Contains(output) ? $"{output} is not on in Settings > MIDI" : Outputs.Count == 0 ? "no MIDI output is on in Settings > MIDI" : null;

    // ---- What a signal can do ----
    /// <summary>The commands that a signal can start. They have the ids and the names of the keyboard commands.</summary>
    public static IReadOnlyList<string> Commands { get; } = new[]
    {
        "SlideNext", "SlidePrevious", "ClearAll", "ClearSlide", "ClearMedia", "ClearProps", "ClearAudio", "ClearMessages", "ClearAnnouncements", "ClearStage", "ScreensAudience", "ScreensStage",
    };

    const string Opacity = "opacity:", Volume = "volume:";
    public static string OpacityOf(Layer l) => Opacity + l.Key;
    public static string VolumeOf(AudioOutput o) => Volume + o.Key;
    public static Layer? LayerOf(string does) => does.StartsWith(Opacity, StringComparison.Ordinal) ? Live.Layers.FirstOrDefault(l => l.IsVisual && l.Key == does[Opacity.Length..]) : null;
    public static AudioOutput? OutputOf(string does) => does.StartsWith(Volume, StringComparison.Ordinal) ? AudioSetup.Current.Outputs.FirstOrDefault(o => o.Key == does[Volume.Length..]) : null;
    /// <summary>Whether it follows the place of a knob or a fader.</summary>
    public static bool IsLevel(string does) => does.StartsWith(Opacity, StringComparison.Ordinal) || does.StartsWith(Volume, StringComparison.Ordinal);

    /// <summary>What it does in words; null when there is no such thing.</summary>
    public static string? NameOf(string does) => LayerOf(does) is { } layer ? $"Opacity of {layer.Name}" : OutputOf(does) is { } output ? $"Volume of {output.Title}"
        : Commands.Contains(does) ? Shortcuts.Find(does)?.Name : null;

    /// <summary>What is wrong with a control as somebody wrote it; null when it is good.</summary>
    public static string? Problem(MidiControl c)
    {
        if (MidiSignal.Parse(c.Signal) is not { } signal) return ProblemOf(c.Signal);
        if (NameOf(c.Does) is null) return $"\"{c.Does}\" is nothing that a signal can do. Write {string.Join(", ", Commands)}, or opacity: with the key of a layer, or volume: with the key of an audio output";
        return IsLevel(c.Does) && signal.Kind != MidiKind.Control ? $"{NameOf(c.Does)} needs a Control, because a {signal.Kind} has no place between low and high" : null;
    }

    /// <summary>What is wrong with the text of a signal; null when it is good.</summary>
    public static string? ProblemOf(string signal) => MidiSignal.Parse(signal) is null ? $"\"{signal}\" is no signal. Write it as Note 36, channel 10 or Control 7, from Launchpad. The kinds are Note, Control and Program, and the numbers go from 0 to 127" : null;

    // ---- Everything that has a signal ----
    /// <summary>One signal and what it does: a control, or a trigger of a macro.</summary>
    public sealed record Use(MidiSignal Signal, string Name, MidiControl? Control = null, Macro? Macro = null, MacroTrigger? Trigger = null) { public bool IsOn => Trigger?.IsEnabled ?? true; }

    public static List<Use> Uses()
    {
        var all = new List<Use>();
        foreach (var c in Controls) if (MidiSignal.Parse(c.Signal) is { } s) all.Add(new(s, NameOf(c.Does) ?? "Something that is gone", c));
        foreach (var m in Live.Macros)
            foreach (var t in m.Triggers) if (t.Kind == TriggerKind.Midi && MidiSignal.Parse(t.Value) is { } s) all.Add(new(s, $"Run {m.Name}", null, m, t));
        return all;
    }

    /// <summary>
    /// Adds a signal, changes one or removes one, as one step of undo. Old is what goes, or null for a new one. The signal and what it does
    /// are null to remove. Does is a <see cref="Macro"/>, or a text as in <see cref="MidiControl"/>.
    /// </summary>
    public static void Change(string name, Use? old, MidiSignal? signal, object? does)
    {
        var macros = new[] { old?.Macro, does as Macro }.OfType<Macro>().Distinct().ToList();
        (IReadOnlyList<MidiControl> Controls, List<MacroState> Macros) Now() => (Controls, macros.ConvertAll(MacroState.Of));
        void Put((IReadOnlyList<MidiControl> Controls, List<MacroState> Macros) state)
        {
            for (int i = 0; i < macros.Count; i++) { state.Macros[i].Put(macros[i]); MacroEdits.Renew(macros[i]); }
            SetControls(state.Controls);
        }
        var before = Now();
        var controls = Controls.ToList();
        int at = old?.Control is { } gone ? controls.IndexOf(gone) : -1;
        if (at >= 0) controls.RemoveAt(at);
        if (signal is not null && does is string text) controls.Insert(at >= 0 ? at : controls.Count, new(signal.ToString(), text));
        // A trigger that stays with its macro only gets the new signal, so it keeps its place and stays off when it is off.
        if (old?.Trigger is { } trigger && signal is not null && does == old.Macro) trigger.Value = signal.ToString();
        else
        {
            if (old?.Trigger is { } leaves) old.Macro!.Triggers.Remove(leaves);
            if (signal is not null && does is Macro to) to.Triggers.Add(new() { Kind = TriggerKind.Midi, Value = signal.ToString() });
        }
        foreach (var m in macros) { m.Touch(); MacroEdits.Renew(m); }
        SetControls(controls);
        var after = Now();
        UndoStack.Edit.Record(name, () => Put(after), () => Put(before));
    }
}
