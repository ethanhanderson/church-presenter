namespace ChurchPresenter.Data;

/// <summary>
/// The recordings and streams that run. The deck of the captures follows this list, as the outputs follow the layers. Ensures: a new service,
/// an undo and a change of the item leave a capture running; it ends by a click, a macro, the end of the app, or a problem that it tells.
/// </summary>
public partial class LiveState
{
    readonly List<CaptureRun> _captures = [];
    public IReadOnlyList<CaptureRun> CaptureRuns => _captures;
    /// <summary>Raised when a capture came, went or got other words, and twice a second while one runs.</summary>
    public event Action? CapturesChanged;

    public CaptureRun? RunOf(CapturePreset preset) => _captures.Find(r => r.Preset.Id == preset.Id);
    public bool IsCapturing(CapturePreset preset) => RunOf(preset) is { IsRunning: true };

    /// <summary>Starts a recording or a stream. One that runs goes on as it is.</summary>
    public void StartCapture(CapturePreset preset)
    {
        if (IsCapturing(preset)) { Log($"{preset.Name} runs already"); return; }
        if (_dry) { Log($"Start {preset.Name}"); return; }
        _captures.RemoveAll(r => r.Preset.Id == preset.Id);
        if (preset.Missing() is { Length: > 0 } missing)
        {
            // A cue or a macro can ask for it, so it is a failure with an alert and not only a line in the log.
            _captures.Add(new(preset, preset) { State = CaptureState.Failed, Trouble = $"it {missing}" });
            Log($"{preset.Name} did not start: it {missing}");
            CapturesChanged?.Invoke();
            return;
        }
        _captures.Add(new(preset, (CapturePreset)ContentLinks.Unpack(ContentLinks.Pack(preset).Json, typeof(CapturePreset))));
        Log($"Start {preset.Name}");
        CapturesChanged?.Invoke();
    }

    /// <summary>Ends it. What was recorded is complete a moment later.</summary>
    public void StopCapture(CapturePreset preset)
    {
        if (RunOf(preset) is not { IsRunning: true } run) { Log($"{preset.Name} does not run"); return; }
        Log($"Stop {preset.Name}");
        if (_dry || run.State == CaptureState.Stopping) return;
        run.State = CaptureState.Stopping;
        run.Said();
        CapturesChanged?.Invoke();
    }

    (Guid Preset, long At) _pressed;

    /// <summary>
    /// The one button that starts and stops a capture. The second click of a double click does nothing: it would stop the recording that
    /// the first one started, and the operator would believe that it runs.
    /// </summary>
    public void PressCapture(CapturePreset preset)
    {
        var last = _pressed;
        _pressed = (preset.Id, Environment.TickCount64);
        if (last.Preset == preset.Id && _pressed.At - last.At < 600) return;
        if (IsCapturing(preset)) StopCapture(preset); else StartCapture(preset);
    }

    /// <summary>The operator read why it failed.</summary>
    public void ForgetCapture(CaptureRun run) { if (!run.IsRunning && _captures.Remove(run)) CapturesChanged?.Invoke(); }

    /// <summary>The deck tells what a capture does now.</summary>
    internal void CaptureSays(CaptureRun run, Controls.Rendering.CaptureReport said)
    {
        if (!_captures.Contains(run)) return;
        (run.Seconds, run.Lost) = (said.Seconds, said.Lost);
        if (said.Place.Length > 0) run.Place = said.Place;
        if (said.IsOver)
        {
            // One that ended because it was asked to is no longer of interest, but for a problem at the end.
            if (said.Problem.Length == 0) _captures.Remove(run); else (run.State, run.Trouble) = (CaptureState.Failed, said.Problem);
        }
        else
        {
            if (run.State == CaptureState.Starting && said.IsRunning) run.State = CaptureState.On;
            run.Trouble = said.Trouble;
        }
        run.Said();
        CapturesChanged?.Invoke();
    }
}
