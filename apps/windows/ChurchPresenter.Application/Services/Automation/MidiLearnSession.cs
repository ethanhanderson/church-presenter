namespace ChurchPresenter.Services.Automation;

/// <summary>What MIDI learn captured.</summary>
/// <param name="Message">The message as received (the device id is the present input's own id).</param>
/// <param name="DeviceName">The device name from <see cref="IMidiPortService.Devices"/>, or null when the port does not list it.</param>
public sealed record MidiLearnResult(MidiInputMessage Message, string? DeviceName);

/// <summary>
/// One MIDI learn session from <see cref="IControlInputService.BeginLearn"/>. While it is active, MIDI input starts no macro.
/// Ensures: <see cref="Result"/> completes with the first learnable message, or is cancelled when the session is disposed or replaced; either way
/// the session ends once. Thread-safe.
/// </summary>
public sealed class MidiLearnSession : IDisposable
{
    private readonly TaskCompletionSource<MidiLearnResult> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Action<MidiLearnSession> _ended;

    /// <summary>Creates a session that calls <paramref name="ended"/> once, when it ends.</summary>
    public MidiLearnSession(Action<MidiLearnSession> ended) =>
        _ended = ended ?? throw new ArgumentNullException(nameof(ended));

    /// <summary>The captured message. Cancelled when the session ends without one.</summary>
    public Task<MidiLearnResult> Result => _result.Task;

    /// <summary>True until the session captures a message or ends.</summary>
    public bool IsActive => !_result.Task.IsCompleted;

    /// <summary>
    /// Ensures: true for a message in range (channel 1 to 16, number and value 0 to 127) that is a Note On with velocity above 0, a Control Change
    /// (any value), or a Program Change; false for anything else (a note off never ends learn).
    /// </summary>
    public static bool IsLearnable(MidiInputMessage? message) =>
        message is { Channel: >= 1 and <= 16, Number: >= 0 and <= 127, Value: >= 0 and <= 127 }
        && (message.Kind != MidiInputKind.NoteOn || message.Value > 0)
        && Enum.IsDefined(message.Kind);

    /// <summary>Ensures: completes the session with <paramref name="result"/> and ends it, when it is still active; else does nothing.</summary>
    public bool TryCapture(MidiLearnResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!_result.TrySetResult(result))
            return false;

        _ended(this);
        return true;
    }

    /// <summary>Ends the session; <see cref="Result"/> is cancelled when nothing was captured.</summary>
    public void Dispose()
    {
        if (_result.TrySetCanceled())
            _ended(this);
    }
}
