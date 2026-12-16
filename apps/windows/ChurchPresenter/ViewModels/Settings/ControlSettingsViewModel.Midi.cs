using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;

using ChurchPresenter.Services.Automation;
using ChurchPresenter.Services.Automation.Macros;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;


namespace ChurchPresenter.ViewModels;

/// <summary>
/// The MIDI part of Settings › Control: inputs, the default output, direct bindings with Learn, and index maps. Learn uses
/// <see cref="IControlInputService.BeginLearn"/>, so no macro starts while it waits; it ends on a second click, on page leave, or on capture.
/// </summary>
public sealed partial class ControlSettingsViewModel
{
    private MidiLearnSession? _learn;

    /// <summary>The binding list when Learn started; a different list ends Learn.</summary>
    private IReadOnlyList<MidiMacroBinding>? _learnBindings;

    /// <summary>The binding that Learn fills, found again by value (<see cref="ControlSettingsEditing.ApplyLearned"/>).</summary>
    private MidiMacroBinding? _learnTarget;

    /// <summary>MIDI inputs, present and saved.</summary>
    public ObservableCollection<MidiDeviceRowViewModel> Inputs { get; } = [];

    /// <summary>MIDI outputs present now.</summary>
    public ObservableCollection<MidiDeviceRowViewModel> Outputs { get; } = [];

    /// <summary>Direct bindings in match order.</summary>
    public ObservableCollection<MidiBindingRowViewModel> Bindings { get; } = [];

    /// <summary>Index maps in match order.</summary>
    public ObservableCollection<MidiIndexMapRowViewModel> IndexMaps { get; } = [];

    /// <summary>None, then each output, then a saved default that is not connected.</summary>
    public ObservableCollection<MidiOutputChoice> OutputChoices { get; } = [];

    /// <summary>The default output for a midiOut action without a device. A change saves it.</summary>
    [ObservableProperty]
    public partial MidiOutputChoice? SelectedOutput { get; set; }

    /// <summary>True when there is no input; the page shows an empty note.</summary>
    public bool HasNoInputs => Inputs.Count == 0;

    /// <summary>True when there is no output.</summary>
    public bool HasNoOutputs => Outputs.Count == 0;

    /// <summary>What Learn is doing; empty when it is not learning.</summary>
    [ObservableProperty]
    public partial string LearnStatus { get; set; } = string.Empty;

    /// <summary>Note On, Control Change, and Program Change: the kinds the input path delivers.</summary>
    public IReadOnlyList<MidiKindChoice> KindChoices { get; } =
        [new(MidiInputKind.NoteOn), new(MidiInputKind.ControlChange), new(MidiInputKind.ProgramChange)];

    /// <summary>Any channel, then 1 to 16.</summary>
    public IReadOnlyList<MidiChannelChoice> ChannelChoices { get; } =
        [new(null), .. Enumerable.Range(1, 16).Select(channel => new MidiChannelChoice(channel))];

    /// <summary>Live order and order when saved.</summary>
    public IReadOnlyList<MidiOrderChoice> OrderChoices { get; } = [new(ControlIndexOrder.LiveOrder), new(ControlIndexOrder.SnapshotAtEdit)];

    /// <summary>Any input, then each input row.</summary>
    public ObservableCollection<MidiInputChoice> InputChoices { get; } = [];

    /// <summary>The library's macros, then missing saved ids.</summary>
    public ObservableCollection<ControlMacroChoice> MacroChoices { get; } = [];

    /// <summary>The library's collections, then missing saved ids.</summary>
    public ObservableCollection<MacroCollectionChoice> CollectionChoices { get; } = [];

    // ── Fill ─────────────────────────────────────────────────────────────────

    private void FillDevices(ControlSettings settings)
    {
        IReadOnlyList<MidiDeviceRow> rows = ControlSettingsEditing.DeviceRows(settings, _ports.Devices);
        Inputs.Clear();
        Outputs.Clear();
        foreach (MidiDeviceRow row in rows)
        {
            if (row.IsInput)
                Inputs.Add(new MidiDeviceRowViewModel(row, Inputs.Count, SetInputEnabledAsync));
            else
                Outputs.Add(new MidiDeviceRowViewModel(row, Outputs.Count, null));
        }

        OnPropertyChanged(nameof(HasNoInputs));
        OnPropertyChanged(nameof(HasNoOutputs));
    }

    private void FillChoices(ControlSettings settings)
    {
        MacroCatalog catalog = _macros.Current;
        InputChoices.Clear();
        InputChoices.Add(new MidiInputChoice(null, "Any enabled input", null));
        foreach (MidiDeviceRowViewModel input in Inputs)
            InputChoices.Add(new MidiInputChoice(input.Row.DeviceId, input.Name, input.Row.IsPresent ? input.Name : SavedInputName(settings, input.Row.DeviceId)));

        MacroChoices.Clear();
        foreach (ControlMacroChoice choice in ControlSettingsEditing.MacroChoices(catalog, settings.MidiBindings.Select(b => b.MacroId)))
            MacroChoices.Add(choice);

        CollectionChoices.Clear();
        foreach (MacroCollection collection in catalog.Collections)
            CollectionChoices.Add(new MacroCollectionChoice(collection.Id, string.IsNullOrWhiteSpace(collection.Name) ? collection.Id : collection.Name));

        ApplyOutputDefault(settings);
    }

    private static string? SavedInputName(ControlSettings settings, string deviceId) =>
        settings.MidiInputDeviceNames.FirstOrDefault(pair => string.Equals(pair.Key, deviceId, StringComparison.OrdinalIgnoreCase)).Value;

    private void FillRows(ControlSettings settings)
    {
        MacroCatalog catalog = _macros.Current;
        int learning = _learn is not null && _learnTarget is not null ? ControlSettingsEditing.IndexOfBinding(settings, _learnTarget) : -1;
        for (int i = 0; i < settings.MidiBindings.Count; i++)
            Bindings.Add(new MidiBindingRowViewModel(this, i, settings.MidiBindings[i]) { IsLearning = i == learning });

        for (int i = 0; i < settings.MidiIndexMaps.Count; i++)
        {
            MidiIndexMap map = settings.MidiIndexMaps[i];
            IndexMaps.Add(new MidiIndexMapRowViewModel(
                this, i, map, ControlSettingsEditing.HardwareNote(catalog, map.CollectionId), ControlSettingsEditing.IsHardwareEnabled(catalog, map.CollectionId)));
        }
    }

    /// <summary>Ensures: the output choices and the selected default follow the settings; saves nothing.</summary>
    private void ApplyOutputDefault(ControlSettings settings)
    {
        bool applying = _applying;
        _applying = true;
        try
        {
            OutputChoices.Clear();
            foreach (MidiDeviceRow row in ControlSettingsEditing.OutputChoices(settings, _ports.Devices))
                OutputChoices.Add(new MidiOutputChoice(row.DeviceId, row.Name, row.IsPresent ? row.Name : settings.MidiOutDefaultDeviceName));

            string saved = settings.MidiOutDefaultDeviceId ?? string.Empty;
            SelectedOutput = OutputChoices.FirstOrDefault(c => string.Equals(c.DeviceId, saved, StringComparison.OrdinalIgnoreCase))
                ?? OutputChoices.FirstOrDefault();
        }
        finally
        {
            _applying = applying;
        }
    }

    partial void OnSelectedOutputChanged(MidiOutputChoice? value)
    {
        if (_applying || IsRebuilding || value is null)
            return;

        _ = SaveAsync(current => ControlSettingsEditing.SetMidiOutDefault(current, value.DeviceId, value.DeviceName), rebuild: false);
    }

    /// <summary>Ensures: the choice for a saved device id; an id that is not listed gets a "not connected" choice, so it is kept.</summary>
    internal MidiInputChoice InputChoiceFor(string? deviceId, string? deviceName)
    {
        MidiInputChoice? found = InputChoices.FirstOrDefault(c => string.Equals(c.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));
        if (found is not null)
            return found;

        var added = new MidiInputChoice(deviceId, (deviceName ?? deviceId) + " (not connected)", deviceName);
        InputChoices.Add(added);
        return added;
    }

    /// <summary>Ensures: the choice for a saved macro id (<see cref="ControlSettingsEditing.MacroChoices"/> lists missing ids too).</summary>
    internal ControlMacroChoice MacroChoiceFor(string macroId) =>
        MacroChoices.FirstOrDefault(c => string.Equals(c.MacroId, macroId, StringComparison.OrdinalIgnoreCase))
        ?? AddChoice(MacroChoices, new ControlMacroChoice(macroId, "Missing macro (" + macroId + ")", true));

    /// <summary>Ensures: the choice for a saved collection id; a missing id gets a "missing" choice, so it is kept.</summary>
    internal MacroCollectionChoice CollectionChoiceFor(string collectionId) =>
        CollectionChoices.FirstOrDefault(c => string.Equals(c.CollectionId, collectionId, StringComparison.OrdinalIgnoreCase))
        ?? AddChoice(CollectionChoices, new MacroCollectionChoice(collectionId, "Missing collection (" + collectionId + ")"));

    private static T AddChoice<T>(ObservableCollection<T> list, T choice)
    {
        list.Add(choice);
        return choice;
    }

    // ── Edits ────────────────────────────────────────────────────────────────

    private Task SetInputEnabledAsync(MidiDeviceRowViewModel row, bool enabled) =>
        SaveAsync(current => ControlSettingsEditing.SetInputEnabled(current, row.Row.DeviceId, enabled, row.Row.IsPresent ? row.Name : null), rebuild: false);

    [RelayCommand]
    private Task AddBindingAsync()
    {
        string? macroId = MacroChoices.FirstOrDefault(c => !c.IsMissing)?.MacroId;
        if (macroId is null)
        {
            ErrorMessage = "Create a macro first. A binding starts a macro.";
            return Task.CompletedTask;
        }

        return SaveAsync(current => ControlSettingsEditing.AddBinding(current, macroId), rebuild: true);
    }

    [RelayCommand]
    private Task AddIndexMapAsync()
    {
        string? collectionId = _macros.Current.Collections.FirstOrDefault()?.Id;
        if (collectionId is null)
        {
            ErrorMessage = "Create a macro collection first. An index map plays the macros of one collection.";
            return Task.CompletedTask;
        }

        return SaveAsync(current => ControlSettingsEditing.AddIndexMap(current, collectionId), rebuild: true);
    }

    internal Task ReplaceBindingAsync(int index, MidiMacroBinding binding) =>
        IsRebuilding ? Task.CompletedTask : SaveAsync(current => ControlSettingsEditing.ReplaceBinding(current, index, binding), rebuild: false);

    internal Task RemoveBindingAsync(int index)
    {
        EndLearn(_learn is null ? LearnStatus : "Learn stopped: a binding was removed.");
        return SaveAsync(current => ControlSettingsEditing.RemoveBinding(current, index), rebuild: true);
    }

    internal Task ReplaceIndexMapAsync(int index, MidiIndexMap map) =>
        IsRebuilding ? Task.CompletedTask : SaveAsync(current => ControlSettingsEditing.ReplaceIndexMap(current, index, map, _macros.Current), rebuild: true);

    internal Task RemoveIndexMapAsync(int index) =>
        SaveAsync(current => ControlSettingsEditing.RemoveIndexMap(current, index), rebuild: true);

    /// <summary>
    /// Ensures: saves the collection's <c>HardwareEnabled</c> through <see cref="IMacroLibraryService.SaveCollectionAsync"/>; the library's
    /// <c>Changed</c> event rebuilds the rows. A refused save shows a message. Writes nothing while the control settings are read-failed.
    /// </summary>
    internal async Task SetHardwareEnabledAsync(string collectionId, bool enabled)
    {
        if (!IsEditable || ControlSettingsEditing.WithHardwareEnabled(_macros.Current, collectionId, enabled) is not { } collection)
            return;

        try
        {
            MacroLibraryResult result = await _macros.SaveCollectionAsync(collection);
            ErrorMessage = result.Succeeded ? string.Empty : "The collection was not saved (" + result.Error + ").";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The caller does not await this task, so nothing may leave it.
            ShowFailure("The collection was not saved", ex);
        }

        Rebuild();
    }

    // ── Learn ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Ensures: starts Learn for <paramref name="row"/>, or ends it when that row is learning. While learning, no MIDI message starts a macro;
    /// the first learnable message (<see cref="MidiLearnSession.IsLearnable"/>) fills the row and is saved. Messages come only from open inputs.
    /// </summary>
    internal void ToggleLearn(MidiBindingRowViewModel row)
    {
        bool same = _learn is not null && row.IsLearning;
        EndLearn(string.Empty);
        ControlSettings settings = _store.Current;
        if (same || !IsEditable || row.Index >= settings.MidiBindings.Count)
            return;

        MidiLearnSession session;
        try
        {
            session = _input.BeginLearn();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning("MIDI Learn did not start ({ErrorType}).", ex.GetType().Name);
            ErrorMessage = "Learn did not start (" + ex.GetType().Name + ").";
            return;
        }

        _learn = session;
        _learnBindings = settings.MidiBindings;
        _learnTarget = settings.MidiBindings[row.Index];
        row.IsLearning = true;
        LearnStatus = Inputs.Any(i => i.IsEnabled && i.Row.IsPresent)
            ? "Press a key, move a control, or change a program on an enabled MIDI input. No macro starts while Learn waits."
            : "Turn on a MIDI input above first. Learn hears enabled inputs only.";
        _ = AwaitLearnAsync(session);
    }

    /// <summary>Ensures: never throws (the task is not awaited); any failure ends Learn and shows a message.</summary>
    private async Task AwaitLearnAsync(MidiLearnSession session)
    {
        try
        {
            MidiLearnResult learned = await session.Result;

            // The await resumes on the UI thread (the page's context). A session that was replaced or ended saves nothing.
            if (!ReferenceEquals(session, _learn) || _learnTarget is not { } target)
                return;

            EndLearn("Learned " + Describe(learned) + ".");
            await SaveAsync(current => ControlSettingsEditing.ApplyLearned(current, target, learned), rebuild: true);
        }
        catch (OperationCanceledException)
        {
            // Learn ended or was replaced.
        }
        catch (Exception ex)
        {
            _logger.LogWarning("MIDI Learn failed ({ErrorType}).", ex.GetType().Name);
            if (ReferenceEquals(session, _learn))
                EndLearn("Learn failed (" + ex.GetType().Name + ").");
        }
    }

    /// <summary>Ensures: Learn ends when the binding list is not the one it started with (an edit, a reload, or a hand edit).</summary>
    private void EndLearnIfBindingsChanged(ControlSettings settings)
    {
        if (_learn is not null && _learnBindings is not null && !settings.MidiBindings.SequenceEqual(_learnBindings))
            EndLearn("Learn stopped: the bindings changed. Select Learn again.");
    }

    private void EndLearn(string status)
    {
        MidiLearnSession? session = _learn;
        _learn = null;
        _learnBindings = null;
        _learnTarget = null;
        session?.Dispose();
        foreach (MidiBindingRowViewModel row in Bindings)
            row.IsLearning = false;

        LearnStatus = status;
    }

    private static string Describe(MidiLearnResult learned)
    {
        MidiInputMessage message = learned.Message;
        string what = message.Kind switch
        {
            MidiInputKind.NoteOn => "note " + ControlSettingsEditing.NoteName(message.Number),
            MidiInputKind.ControlChange => "control change " + message.Number,
            _ => "program change " + message.Number,
        };
        return what + " on channel " + message.Channel + (learned.DeviceName is { } name ? " from " + name : string.Empty);
    }
}
