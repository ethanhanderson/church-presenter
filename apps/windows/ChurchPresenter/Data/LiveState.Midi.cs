namespace ChurchPresenter.Data;

/// <summary>What a MIDI message does to the show.</summary>
public sealed partial class LiveState
{
    /// <summary>The last place of each knob, fader and pedal, to see when it goes down.</summary>
    readonly Dictionary<(string Device, int Channel, int Number), int> _places = [];
    double _midiValue;

    /// <summary>
    /// Does what a message asks for: a knob that sets a level does it at each place, everything else happens at a press. Returns what it
    /// did, in words. An app with no window does nothing, because nobody watches it.
    /// </summary>
    internal List<string> OnMidi(MidiEvent e)
    {
        var did = new List<string>();
        bool press = Presses(e);
        if (!_attended) return did;
        if (press) _midiValue = e.Value;
        foreach (var c in Midi.Controls)
        {
            if (MidiSignal.Parse(c.Signal) is not { } signal || !signal.Fits(e) || Midi.NameOf(c.Does) is not { } name) continue;
            if (!Midi.IsLevel(c.Does)) { if (press && RunCommand(c.Does)) did.Add(name); continue; }
            if (e.Kind != MidiKind.Control) continue;
            if (Midi.LayerOf(c.Does) is { } layer) SetOpacity(layer.Key, e.Value / 127.0);
            else if (Midi.OutputOf(c.Does) is { } output) output.Volume = e.Value / 1.27;
            did.Add($"{name}: {Math.Round(e.Value / 1.27)}%");
        }
        if (!press) return did;
        did.AddRange(Macros.Where(m => m.Triggers.Any(t => t.IsEnabled && t.Kind == TriggerKind.Midi && Matches(TriggerKind.Midi, t.Value, e.Signal.ToString()))).Select(m => $"Run {m.Name}"));
        FireTriggers(TriggerKind.Midi, e.Signal.ToString(), $"MIDI {e.Text}");
        return did;
    }

    /// <summary>
    /// A press counts once, on the way up through the middle. Some pads send the same value at each press and never a release, so the same
    /// high value again is a press too.
    /// </summary>
    bool Presses(MidiEvent e)
    {
        if (e.Kind != MidiKind.Control) return e.IsPressed;
        var key = (e.Device, e.Channel, e.Number);
        int last = _places.GetValueOrDefault(key);
        _places[key] = e.Value;
        return e.IsPressed && (last < 64 || last == e.Value);
    }

    /// <summary>Does a command of the keyboard by its id, on every page. Returns false for one that needs its page.</summary>
    public bool RunCommand(string id)
    {
        if (Layers.FirstOrDefault(l => l.Command.Length > 0 && l.Command == id) is { } layer) { Clear(layer.Key); return true; }
        switch (id)
        {
            case "ClearAll": ClearAll(); return true;
            case "SlideNext": Step(1); return true;
            case "SlidePrevious": Step(-1); return true;
            case "ScreensAudience": Toggle(ScreenGroup.Audience); return true;
            case "ScreensStage": Toggle(ScreenGroup.Stage); return true;
            default: return false;
        }
    }

    /// <summary>sendmidi("Control", 7, 100, 2) sends one message; sendmidi("F0 7F F7") sends bytes.</summary>
    void SendMidi(string what, int[] numbers) => Execute(Enum.TryParse<MidiSend>(what, ignoreCase: true, out var message) && !char.IsAsciiDigit(what[0])
        ? new MidiStep { Message = message, Number = numbers.ElementAtOrDefault(0), Value = numbers.Length > 1 ? numbers[1] : 127, Channel = numbers.Length > 2 ? numbers[2] : 1 }
        : new MidiStep { Message = MidiSend.Bytes, Data = what });

    /// <summary>
    /// Every screen of the group on, unless every one is already on, then every one off. A partly-on group goes to all on, because the
    /// operator who asks wants the screens that are missing.
    /// </summary>
    public void Toggle(ScreenGroup g) => SetGroupPower(g, PowerOf(g) != GroupPower.All);
}
