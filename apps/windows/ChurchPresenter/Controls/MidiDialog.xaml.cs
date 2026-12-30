using ChurchPresenter.Data;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Controls;

/// <summary>
/// Asks for a MIDI signal, by a press on the device or by hand, and for what it does. While it is open, the devices do nothing to the show.
/// </summary>
public sealed partial class MidiDialog : ContentDialog
{
    readonly Midi.Use? _old;
    readonly bool _asksDoes;
    object? _does;
    bool _filling;

    MidiDialog(XamlRoot root, string title, string action, MidiSignal? signal, Midi.Use? old, bool asksDoes)
    {
        InitializeComponent();
        XamlRoot = root;
        // A dialog sits in the popup layer, so it does not inherit the theme that Settings puts on the window content.
        RequestedTheme = (root.Content as FrameworkElement)?.ActualTheme ?? ElementTheme.Default;
        (Title, PrimaryButtonText, _old, _asksDoes) = (title, action, old, asksDoes);
        DoesPart.Visibility = Ui.Vis(asksDoes);
        _does = (object?)old?.Macro ?? old?.Control?.Does;
        foreach (var text in Enumerable.Range(1, 16).Select(c => $"Channel {c}").Prepend("Every channel")) ChannelBox.Items.Add(text);
        foreach (var name in Midi.Inputs.Append(signal?.Device ?? "").Where(n => n.Length > 0).Distinct().Prepend("Every device")) DeviceBox.Items.Add(name);
        if (signal is not null) Fill(signal);
        else { _filling = true; (KindBox.SelectedIndex, ChannelBox.SelectedIndex, DeviceBox.SelectedIndex, NumberField.Value) = (0, 0, 0, double.NaN); _filling = false; }
        if (Midi.Inputs.Count == 0) (AskText.Text, HeardText.Text) = ("Set the signal here", "To learn it by a press, first turn a device on in Settings > MIDI.");
        else HeardText.Text = "The fields below take what the app hears.";
        Check();
    }

    /// <summary>Asks for a signal and for what it does, and makes the change as one step of undo.</summary>
    public static async Task EditAsync(XamlRoot root, Midi.Use? old)
    {
        var dialog = new MidiDialog(root, old is null ? "Add a MIDI control" : "Change the MIDI control", old is null ? "Add" : "Save", old?.Signal, old, asksDoes: true);
        if (await dialog.LearnAsync() is { } signal) Midi.Change(old is null ? "Add MIDI control" : "Change MIDI control", old, signal, dialog._does);
    }

    /// <summary>Asks only for a signal. Returns null when the user cancels.</summary>
    public static Task<MidiSignal?> AskSignalAsync(XamlRoot root, string now) => new MidiDialog(root, "Choose a MIDI signal", "Use it", MidiSignal.Parse(now), null, asksDoes: false).LearnAsync();

    async Task<MidiSignal?> LearnAsync()
    {
        if (Midi.Learn is not null) return null; // A double click asks once; WinUI allows one open dialog in a window.
        Midi.Learn = Hear;
        try { return await this.AskAsync() == ContentDialogResult.Primary ? Now : null; }
        finally { Midi.Learn = null; }
    }

    void Hear(MidiEvent e)
    {
        HeardText.Text = $"Heard {e.Text}";
        // The release of a key is no new signal.
        if (e.Kind == MidiKind.Note && e.Value == 0) return;
        // With one device its name says nothing, and the control then works with another one in its place.
        Fill(e.Signal with { Device = Midi.Inputs.Count > 1 ? e.Device : "" });
        Check();
    }

    void Fill(MidiSignal s)
    {
        _filling = true;
        if (s.Device.Length > 0 && !DeviceBox.Items.Contains(s.Device)) DeviceBox.Items.Add(s.Device);
        (KindBox.SelectedIndex, NumberField.Value, ChannelBox.SelectedIndex) = ((int)s.Kind, s.Number, s.Channel);
        DeviceBox.SelectedIndex = s.Device.Length == 0 ? 0 : DeviceBox.Items.IndexOf(s.Device);
        _filling = false;
    }

    /// <summary>The signal of the fields; null while the number is empty.</summary>
    MidiSignal? Now => NumberField.Value is >= 0 and <= 127 and var number
        ? new((MidiKind)KindBox.SelectedIndex, (int)number, ChannelBox.SelectedIndex, DeviceBox.SelectedIndex > 0 ? (string)DeviceBox.SelectedItem : "") : null;

    void OnPicked(object sender, SelectionChangedEventArgs e) { if (!_filling) Check(); }
    void OnNumber(NumberBox sender, NumberBoxValueChangedEventArgs e) { if (!_filling) Check(); }

    /// <summary>Shows what stops the control, or what else the signal does. More than one thing for a signal is allowed.</summary>
    void Check()
    {
        DoesButton.Content = _does switch { Macro m => $"Run {m.Name}", string s => Midi.NameOf(s) ?? "Something that is gone", _ => "Choose what it does" };
        AutomationProperties.SetName(DoesButton, $"What it does: {DoesButton.Content}");
        var signal = Now;
        bool noLevel = _does is string level && Midi.IsLevel(level) && signal is { Kind: not MidiKind.Control };
        bool gone = _does is string text && Midi.NameOf(text) is null;
        IsPrimaryButtonEnabled = signal is not null && !noLevel && (!_asksDoes || _does is not null && !gone);
        var others = signal is null ? [] : Midi.Uses().Where(u => u.Signal.Meets(signal) && u.Control != _old?.Control | u.Trigger != _old?.Trigger).Select(u => u.Name).Distinct().ToList();
        if (noLevel) Show(InfoBarSeverity.Warning, "This needs a knob, a fader, or a pedal. A key and a program change have no place between low and high.");
        else if (others.Count > 0) Show(InfoBarSeverity.Informational, _asksDoes ? $"The signal also does this: {Shortcuts.Some(others)}. All of it happens at one press." : $"The signal is in use: {Shortcuts.Some(others)}. All of it happens at one press.");
        else Notice.Visibility = Visibility.Collapsed;
    }

    void Show(InfoBarSeverity severity, string message) => (Notice.Severity, Notice.Message, Notice.Visibility) = (severity, message, Visibility.Visible);

    void OnDoesOpening(object? sender, object e)
    {
        var live = LiveState.Current;
        DoesMenu.Items.Clear();
        MenuFlyoutItem Item(string name, object does)
        {
            var item = new MenuFlyoutItem { Text = name };
            item.Click += (_, _) => { _does = does; Check(); };
            return item;
        }
        void Sub(string name, string glyph, IEnumerable<MenuFlyoutItem> items, bool enabled = true)
        {
            var sub = new MenuFlyoutSubItem { Text = name, Icon = new FontIcon { Glyph = glyph }, IsEnabled = enabled };
            foreach (var item in items) sub.Items.Add(item);
            if (sub.Items.Count > 0) DoesMenu.Items.Add(sub);
        }
        IEnumerable<MenuFlyoutItem> Of(string start) => Midi.Commands.Where(c => c.StartsWith(start, StringComparison.Ordinal)).Select(c => Item(Midi.NameOf(c)!, c));
        foreach (var item in Of("Slide")) DoesMenu.Items.Add(item);
        Sub("Run a macro", "\uE945", live.Macros.Select(m => Item(m.Name, m)));
        Sub("Clear", "\uE894", Of("Clear"));
        Sub("Screens", "\uE7F4", Of("Screens"));
        // A level follows a place, so it is there for a knob or a fader. The menu says so in place of leaving it out.
        bool places = KindBox.SelectedIndex == (int)MidiKind.Control;
        Sub(places ? "Opacity of a layer" : "Opacity of a layer (needs a knob or a fader)", "\uE81E", live.Layers.Where(l => l.IsVisual).Select(l => Item(l.Name, Midi.OpacityOf(l))), places);
        Sub(places ? "Volume" : "Volume (needs a knob or a fader)", "\uE767", AudioSetup.Current.Outputs.Where(o => o.IsOn).Select(o => Item(o.Title, Midi.VolumeOf(o))), places);
    }
}
