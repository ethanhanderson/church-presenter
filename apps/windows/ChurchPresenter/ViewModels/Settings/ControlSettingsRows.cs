using System.Collections.ObjectModel;

using ChurchPresenter.Services.Automation;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ChurchPresenter.ViewModels;

/// <summary>A MIDI channel choice; null is any channel. <see cref="ToString"/> is the label, so a ComboBox needs no reflection binding.</summary>
public sealed record MidiChannelChoice(int? Channel)
{
    /// <inheritdoc />
    public override string ToString() => Channel is int channel ? "Channel " + channel.ToString(System.Globalization.CultureInfo.CurrentCulture) : "Any channel";
}

/// <summary>A MIDI message kind choice.</summary>
public sealed record MidiKindChoice(MidiInputKind Kind)
{
    /// <inheritdoc />
    public override string ToString() => Kind switch
    {
        MidiInputKind.ControlChange => "Control change",
        MidiInputKind.ProgramChange => "Program change",
        _ => "Note",
    };
}

/// <summary>A MIDI input choice for a binding; a null id is any open input. <paramref name="DeviceName"/> is the name saved with the binding.</summary>
public sealed record MidiInputChoice(string? DeviceId, string Name, string? DeviceName)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>A default MIDI output choice; an empty id is None. <paramref name="DeviceName"/> is the name saved with the choice.</summary>
public sealed record MidiOutputChoice(string DeviceId, string Name, string? DeviceName)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>A macro collection choice for an index map.</summary>
public sealed record MacroCollectionChoice(string CollectionId, string Name)
{
    /// <inheritdoc />
    public override string ToString() => Name;
}

/// <summary>An index-map order choice.</summary>
public sealed record MidiOrderChoice(ControlIndexOrder Order)
{
    /// <inheritdoc />
    public override string ToString() => Order == ControlIndexOrder.SnapshotAtEdit ? "Order when saved" : "Live order";
}

/// <summary>One MIDI device on Settings › Control. An input row has an Enabled switch; the page saves through the owner.</summary>
public sealed partial class MidiDeviceRowViewModel : ObservableObject
{
    private readonly Func<MidiDeviceRowViewModel, bool, Task>? _setEnabled;
    private bool _applying;

    /// <summary>Requires: <paramref name="row"/> not null; <paramref name="setEnabled"/> is null for an output.</summary>
    public MidiDeviceRowViewModel(MidiDeviceRow row, int position, Func<MidiDeviceRowViewModel, bool, Task>? setEnabled)
    {
        Row = row ?? throw new ArgumentNullException(nameof(row));
        _setEnabled = setEnabled;
        _applying = true;
        IsEnabled = row.IsEnabled;
        _applying = false;
        AutomationId = (row.IsInput ? "SettingsControlMidiInput" : "SettingsControlMidiOutput") + position.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The device.</summary>
    public MidiDeviceRow Row { get; }

    /// <summary>The device name.</summary>
    public string Name => Row.Name;

    /// <summary>"Not connected" for a saved input that is not present; else null, so the card shows no description line.</summary>
    public string? Note => Row.IsPresent ? null : "Not connected. It opens when it comes back.";

    /// <summary>A stable AutomationId for the row's switch.</summary>
    public string AutomationId { get; }

    /// <summary>True when the settings open this input.</summary>
    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    partial void OnIsEnabledChanged(bool value)
    {
        if (!_applying && _setEnabled is not null)
            _ = _setEnabled(this, value);
    }
}

/// <summary>
/// One direct MIDI binding row. Each change builds the binding and hands it to the owner, which saves it through
/// <see cref="ControlSettingsEditing.ReplaceBinding"/>. Ensures: setting the row from settings saves nothing.
/// </summary>
public sealed partial class MidiBindingRowViewModel : ObservableObject
{
    private readonly ControlSettingsViewModel _owner;
    private bool _applying;

    /// <summary>Requires: arguments not null; <paramref name="index"/> is the binding's place in the settings list.</summary>
    public MidiBindingRowViewModel(ControlSettingsViewModel owner, int index, MidiMacroBinding binding)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        Index = index;
        Apply(binding);
    }

    /// <summary>The binding's place in <see cref="ControlSettings.MidiBindings"/>.</summary>
    public int Index { get; }

    /// <summary>A stable AutomationId prefix, for example <c>SettingsControlBinding0</c>.</summary>
    public string AutomationId => "SettingsControlBinding" + Index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The shared kind choices.</summary>
    public IReadOnlyList<MidiKindChoice> Kinds => _owner.KindChoices;

    /// <summary>The shared channel choices.</summary>
    public IReadOnlyList<MidiChannelChoice> Channels => _owner.ChannelChoices;

    /// <summary>The shared input choices.</summary>
    public ObservableCollection<MidiInputChoice> Inputs => _owner.InputChoices;

    /// <summary>The shared macro choices.</summary>
    public ObservableCollection<ControlMacroChoice> Macros => _owner.MacroChoices;

    [ObservableProperty]
    public partial MidiKindChoice? Kind { get; set; }

    [ObservableProperty]
    public partial MidiChannelChoice? Channel { get; set; }

    [ObservableProperty]
    public partial MidiInputChoice? Input { get; set; }

    [ObservableProperty]
    public partial ControlMacroChoice? Macro { get; set; }

    /// <summary>The note, controller, or program number, 0 to 127.</summary>
    [ObservableProperty]
    public partial double Number { get; set; }

    /// <summary>The note name for a Note binding, for example "C4 (60)"; empty for a controller or a program.</summary>
    public string NumberName => Kind?.Kind == MidiInputKind.NoteOn ? ControlSettingsEditing.NoteName((int)Number) : string.Empty;

    /// <summary>True while Learn waits for a message for this row.</summary>
    [ObservableProperty]
    public partial bool IsLearning { get; set; }

    /// <summary>The Learn button label.</summary>
    public string LearnLabel => IsLearning ? "Cancel learn" : "Learn";

    /// <summary>Sets the row from a saved binding; saves nothing. Choices that are not in the lists are added, so nothing is lost.</summary>
    public void Apply(MidiMacroBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        _applying = true;
        try
        {
            Kind = Kinds.First(k => k.Kind == binding.Kind);
            Channel = Channels.FirstOrDefault(c => c.Channel == binding.Channel) ?? Channels[0];
            Input = _owner.InputChoiceFor(binding.DeviceId, binding.DeviceName);
            Macro = _owner.MacroChoiceFor(binding.MacroId);
            Number = binding.Number;
        }
        finally
        {
            _applying = false;
        }

        OnPropertyChanged(nameof(NumberName));
    }

    /// <summary>
    /// The binding the row shows now; null when a choice is not set. A cleared input choice (a list refresh) is null, never "any input",
    /// so a refresh never widens a binding. The input's device name is kept with it.
    /// </summary>
    public MidiMacroBinding? Build() =>
        Kind is null || Channel is null || Input is null || Macro is null || double.IsNaN(Number)
            ? null
            : ControlSettingsEditing.WithInput(
                new MidiMacroBinding(null, Channel.Channel, Kind.Kind, (int)Math.Round(Number), Macro.MacroId), Input.DeviceId, Input.DeviceName);

    [RelayCommand]
    private void Learn() => _owner.ToggleLearn(this);

    [RelayCommand]
    private Task Remove() => _owner.RemoveBindingAsync(Index);

    partial void OnKindChanged(MidiKindChoice? value) => Changed();

    partial void OnChannelChanged(MidiChannelChoice? value) => Changed();

    partial void OnInputChanged(MidiInputChoice? value) => Changed();

    partial void OnMacroChanged(ControlMacroChoice? value) => Changed();

    partial void OnNumberChanged(double value) => Changed();

    partial void OnIsLearningChanged(bool value) => OnPropertyChanged(nameof(LearnLabel));

    private void Changed()
    {
        OnPropertyChanged(nameof(NumberName));
        if (_applying || Build() is not { } binding)
            return;

        _ = _owner.ReplaceBindingAsync(Index, binding);
    }
}

/// <summary>
/// One MIDI index-map row: a start note over a macro collection. Changes save through <see cref="ControlSettingsEditing.ReplaceIndexMap"/>,
/// which captures the members for <see cref="ControlIndexOrder.SnapshotAtEdit"/>. The Hardware switch saves the collection's
/// <c>HardwareEnabled</c> through the macro library.
/// </summary>
public sealed partial class MidiIndexMapRowViewModel : ObservableObject
{
    private readonly ControlSettingsViewModel _owner;
    private bool _applying;

    /// <summary>Requires: arguments not null.</summary>
    public MidiIndexMapRowViewModel(ControlSettingsViewModel owner, int index, MidiIndexMap map, string? hardwareNote, bool hardwareEnabled)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        Index = index;
        Apply(map, hardwareNote, hardwareEnabled);
    }

    /// <summary>The map's place in <see cref="ControlSettings.MidiIndexMaps"/>.</summary>
    public int Index { get; }

    /// <summary>A stable AutomationId prefix, for example <c>SettingsControlIndexMap0</c>.</summary>
    public string AutomationId => "SettingsControlIndexMap" + Index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The shared collection choices.</summary>
    public ObservableCollection<MacroCollectionChoice> Collections => _owner.CollectionChoices;

    /// <summary>The shared order choices.</summary>
    public IReadOnlyList<MidiOrderChoice> Orders => _owner.OrderChoices;

    [ObservableProperty]
    public partial MacroCollectionChoice? Collection { get; set; }

    [ObservableProperty]
    public partial MidiOrderChoice? Order { get; set; }

    /// <summary>The first note, 0 to 127.</summary>
    [ObservableProperty]
    public partial double StartNote { get; set; }

    /// <summary>The note name of <see cref="StartNote"/>.</summary>
    public string StartNoteName => ControlSettingsEditing.NoteName((int)StartNote);

    /// <summary>True when the collection is on for hardware (<c>MacroCollection.HardwareEnabled</c>). A change saves the collection.</summary>
    [ObservableProperty]
    public partial bool HardwareEnabled { get; set; }

    /// <summary>A plain note when the collection is off for hardware or missing; else empty.</summary>
    [ObservableProperty]
    public partial string HardwareNote { get; set; } = string.Empty;

    /// <summary>What the saved order holds, for example "3 macros, in the order when saved".</summary>
    [ObservableProperty]
    public partial string OrderSummary { get; set; } = string.Empty;

    /// <summary>True for <see cref="ControlIndexOrder.SnapshotAtEdit"/>: the page shows Capture again.</summary>
    public bool IsSnapshot => Order?.Order == ControlIndexOrder.SnapshotAtEdit;

    /// <summary>Sets the row from a saved map; saves nothing.</summary>
    public void Apply(MidiIndexMap map, string? hardwareNote, bool hardwareEnabled)
    {
        ArgumentNullException.ThrowIfNull(map);
        _applying = true;
        try
        {
            Collection = _owner.CollectionChoiceFor(map.CollectionId);
            Order = Orders.First(o => o.Order == map.Order);
            StartNote = map.StartNote;
            HardwareNote = hardwareNote ?? string.Empty;
            HardwareEnabled = hardwareEnabled;
            OrderSummary = map.Order == ControlIndexOrder.SnapshotAtEdit
                ? map.SnapshotTargetIds.Count.ToString(System.Globalization.CultureInfo.CurrentCulture) + " macros, in the order when saved"
                : "Follows the collection's order now";
        }
        finally
        {
            _applying = false;
        }

        OnPropertyChanged(nameof(StartNoteName));
        OnPropertyChanged(nameof(IsSnapshot));
    }

    /// <summary>The map the row shows now; null when a choice is not set.</summary>
    public MidiIndexMap? Build() =>
        Collection is null || Order is null || double.IsNaN(StartNote)
            ? null
            : new MidiIndexMap((int)Math.Round(StartNote), Collection.CollectionId, Order.Order, []);

    [RelayCommand]
    private Task Recapture() => Build() is { } map ? _owner.ReplaceIndexMapAsync(Index, map) : Task.CompletedTask;

    [RelayCommand]
    private Task Remove() => _owner.RemoveIndexMapAsync(Index);

    partial void OnCollectionChanged(MacroCollectionChoice? value) => Changed();

    partial void OnOrderChanged(MidiOrderChoice? value) => Changed();

    partial void OnStartNoteChanged(double value) => Changed();

    partial void OnHardwareEnabledChanged(bool value)
    {
        if (!_applying && !_owner.IsRebuilding && Collection is { } collection)
            _ = _owner.SetHardwareEnabledAsync(collection.CollectionId, value);
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(StartNoteName));
        OnPropertyChanged(nameof(IsSnapshot));
        if (_applying || Build() is not { } map)
            return;

        _ = _owner.ReplaceIndexMapAsync(Index, map);
    }
}
