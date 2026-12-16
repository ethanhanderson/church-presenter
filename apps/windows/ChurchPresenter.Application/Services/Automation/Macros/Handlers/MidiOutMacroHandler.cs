namespace ChurchPresenter.Services.Automation.Macros.Handlers;

/// <summary>
/// Handles <see cref="MidiOutAction"/>: sends one MIDI message through <see cref="IMidiPortService"/>. An EFFECT handler (it ends the command batch).
/// Registered by the host (<c>MacroServiceRegistration</c>), with the host <see cref="IMidiPortService"/>.
/// Ensures (ValidateShape): a null device id is valid (the default output); an empty or white-space id is InvalidParameter; channel outside 1 to 16,
/// or Data1 or Data2 outside 0 to 127 (Data2 is not checked for ProgramChange) is InvalidParameter.
/// Ensures (ExecuteAsync): the device is <c>DeviceId</c>, or for null the default output from <see cref="IControlSettingsStore.Current"/>
/// (<see cref="MidiDeviceMatcher.MatchOutput"/> after <see cref="IMidiPortService.WhenReadyAsync"/>, so the port's first listing is in; by stored
/// name when the stored id is absent, C819; an ambiguous name is traced as a warning); null with no default set is Failed with
/// DeviceAbsent ("no default MIDI output is set"), sending nothing. Then awaits <c>SendAsync(device, Message, Channel, Data1, ProgramChange ? 0 : Data2,
/// run token)</c>; false is Failed with DeviceAbsent; a port exception is DispatchFailed; a cancelled run token is Cancelled; never throws (the shared
/// guard). Dispatches no live command.
/// </summary>
public sealed class MidiOutMacroHandler(IMidiPortService ports, IControlSettingsStore settings) : IMacroEffectHandler
{
    private const int MinChannel = 1;
    private const int MaxChannel = 16;
    private const int MaxData = 127;

    private readonly IMidiPortService _ports = ports ?? throw new ArgumentNullException(nameof(ports));
    private readonly IControlSettingsStore _settings = settings ?? throw new ArgumentNullException(nameof(settings));

    /// <inheritdoc />
    public Type ActionType => typeof(MidiOutAction);

    /// <inheritdoc />
    public MacroValidationResult ValidateShape(MacroAction action)
    {
        if (action is not MidiOutAction midi)
            return MacroHandlerSupport.Invalid("kind", "This is not a MIDI output action.");

        if (midi.DeviceId is not null && string.IsNullOrWhiteSpace(midi.DeviceId))
            return MacroHandlerSupport.Invalid("deviceId", "Choose a MIDI output device, or leave it empty to use the default output.");

        return Enum.IsDefined(midi.Message)
            ? CheckRanges(midi)
            : MacroHandlerSupport.Invalid("message", $"Unknown MIDI message type {midi.Message}.");
    }

    /// <inheritdoc />
    public Task<MacroStepResult> ExecuteAsync(MacroAction action, MacroRunContext context, IMacroRunScope scope) =>
        MacroHandlerSupport.GuardAsync(this, action, context, () => SendAsync((MidiOutAction)action, context));

    private async Task<MacroStepResult> SendAsync(MidiOutAction midi, MacroRunContext context)
    {
        string? device = midi.DeviceId ?? await DefaultOutputAsync(context.CancellationToken).ConfigureAwait(false);
        if (device is null)
            return MacroHandlerSupport.Failed(midi, context, MacroStepError.DeviceAbsent, "no default MIDI output is set (Settings, Control)");

        int data2 = midi.Message == MidiMessageType.ProgramChange ? 0 : midi.Data2;
        bool sent = await _ports.SendAsync(device, midi.Message, midi.Channel, midi.Data1, data2, context.CancellationToken).ConfigureAwait(false);
        return sent
            ? MacroHandlerSupport.Succeeded(midi, context)
            : MacroHandlerSupport.Failed(midi, context, MacroStepError.DeviceAbsent, $"MIDI output '{device}' is absent");
    }

    private async Task<string?> DefaultOutputAsync(CancellationToken cancellationToken)
    {
        await _ports.WhenReadyAsync(cancellationToken).ConfigureAwait(false);
        MidiOutputMatch match = MidiDeviceMatcher.MatchOutput(_settings.Current ?? ControlSettings.Default, _ports.Devices ?? []);
        if (match.Ambiguous)
            System.Diagnostics.Trace.TraceWarning($"More than one MIDI output has the default output's name; '{match.DeviceId}' was chosen (C819).");

        return match.DeviceId;
    }

    private static MacroValidationResult CheckRanges(MidiOutAction midi)
    {
        if (midi.Channel is < MinChannel or > MaxChannel)
            return MacroHandlerSupport.Invalid("channel", "The MIDI channel must be 1 to 16.");

        if (!IsData(midi.Data1))
            return MacroHandlerSupport.Invalid("data1", "The first data value must be 0 to 127.");

        return midi.Message == MidiMessageType.ProgramChange || IsData(midi.Data2)
            ? MacroValidationResult.Valid
            : MacroHandlerSupport.Invalid("data2", "The second data value must be 0 to 127.");
    }

    private static bool IsData(int value) => value is >= 0 and <= MaxData;
}
