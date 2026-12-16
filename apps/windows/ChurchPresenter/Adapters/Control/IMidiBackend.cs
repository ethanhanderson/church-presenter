using ChurchPresenter.Services.Automation;

using MacroMidiMessageType = ChurchPresenter.Services.Automation.Macros.MidiMessageType;

namespace ChurchPresenter.Adapters.Control;

/// <summary>
/// One MIDI API behind <see cref="WindowsMidiPortService"/> (C819). <see cref="WindowsMidiPortService"/> picks exactly one at start with
/// <see cref="MidiBackendSelector"/> and checks the arguments before it calls a backend. A backend delivers each Note On, Control Change, and
/// Program Change (channel 1 to 16), and the id of each added or removed device, through the callbacks it got at construction, off the UI thread.
/// </summary>
internal interface IMidiBackend : IDisposable
{
    /// <summary>Which API this backend uses.</summary>
    MidiBackendKind Kind { get; }

    /// <summary>Input and output devices present now.</summary>
    IReadOnlyList<(string DeviceId, string Name, bool IsInput)> Devices { get; }

    /// <summary>Starts device discovery. Ensures: <see cref="Devices"/> holds the first enumeration when the task ends; throws when the API is not usable.</summary>
    Task StartAsync(CancellationToken cancellationToken);

    /// <summary>Same contract as <see cref="IMidiPortService.OpenInputsAsync"/>.</summary>
    Task OpenInputsAsync(IReadOnlyList<string> deviceIds, CancellationToken cancellationToken);

    /// <summary>Same contract as <see cref="IMidiPortService.SendAsync"/>, with the arguments already checked.</summary>
    Task<bool> SendAsync(string deviceId, MacroMidiMessageType message, int channel, int data1, int data2, CancellationToken cancellationToken);
}
