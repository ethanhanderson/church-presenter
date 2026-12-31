using System.Collections.ObjectModel;

namespace ChurchPresenter.Data;

/// <summary>
/// How macros run: the steps in order, the waits, the dry run and the triggers. A run that waits holds no thread and no timer of its
/// own: the tick of the show and a change of the show look if its wait is over.
/// </summary>
public sealed partial class LiveState
{
    // ---- Runs ----
    sealed class MacroRun
    {
        public Macro M = null!;
        /// <summary>The steps as they were at the start. An edit of the list while the macro waits must not skip a step or do one twice.</summary>
        public required IReadOnlyList<MacroStep> Steps;
        /// <summary>The place of the step that runs or waits; -1 before the first one.</summary>
        public int At = -1;
        public int Next;
        /// <summary>The seconds left of a Wait step, or of the longest wait of a Wait until step.</summary>
        public double WaitLeft;
        /// <summary>When a Wait step is over, by the clock. Null in a test, where the ticks count.</summary>
        public DateTime? Ends;
        public string? WaitLayer;
        public WaitUntilStep? Until;
        public MacroRun? Other;
        public string WaitText = "";
        public OutputSnapshot Before = null!;
        public string Reason = "";
        /// <summary>Open Repeat blocks: the Repeat step's index and the passes left.</summary>
        public Stack<(int Start, int Left)> Loops = new();
        public int Passes;
        /// <summary>See <see cref="_chain"/>.</summary>
        public int Chain;
        /// <summary>Its steps run now, or the steps of a macro that they started.</summary>
        public bool IsActive;
        /// <summary>Why the run must end, when that came while its steps ran.</summary>
        public string? Stopping;
        public bool IsOver;
        public bool Waiting => WaitLeft > 0 || WaitLayer is not null || Until is not null || Other is not null;
    }

    int _callDepth;
    readonly List<MacroRun> _runs = [];
    /// <summary>The most runs of one macro at one time.</summary>
    const int MostRuns = 8;

    /// <summary>
    /// Starts a macro. The reason shows in its status and the history. When the macro runs already, <see cref="Macro.WhenRunning"/> says
    /// what happens.
    /// </summary>
    public void RunMacro(Macro m, string reason = "") => Start(m, reason, _chain);

    /// <summary>Returns the run, which can be over already; null when the macro did not start.</summary>
    MacroRun? Start(Macro m, string reason, int chain)
    {
        var old = _runs.FindAll(r => r.M == m);
        bool both = old.Count > 0 && m.WhenRunning == RunAgain.Both;
        if (old.Count > 0 && m.WhenRunning == RunAgain.Ignore) { Note($"{m.Name} runs already, so it did not start again"); return null; }
        if (both && old.Count >= MostRuns) { Note($"{m.Name} runs {MostRuns} times already, so it did not start again"); return null; }
        var run = new MacroRun { M = m, Steps = m.Steps.ToList(), Before = Snapshot(), Reason = reason, Chain = chain };
        if (!both)
        {
            // One undo takes back the run that this one replaces too.
            if (old.Count > 0) run.Before = old[0].Before;
            foreach (var r in old) { _runs.Remove(r); r.IsOver = true; }
            // What waited for the end of the old run now waits for the new one.
            foreach (var r in _runs) if (r.Other is { } other && old.Contains(other)) r.Other = run;
            m.Log.Clear();
        }
        if (reason.Length > 0 || both) m.Log.Add($"Started{(both ? " again" : "")}{(reason.Length > 0 ? $": {reason}" : "")}");
        m.LastReason = reason;
        _runs.Add(run);
        Advance(run);
        return run;
    }

    /// <summary>Stops every run of a macro. What the steps did already stays.</summary>
    public void StopMacro(Macro m) => Stop(m, "Stopped by hand");

    /// <summary>Stops all macros that run. Nothing goes off the screens.</summary>
    public void StopMacros()
    {
        var all = _runs.Select(r => r.M).Distinct().ToList();
        foreach (var m in all) StopMacro(m);
        Announce(all.Count switch { 0 => "No macro runs", 1 => $"Stopped {all[0].Name}", var n => $"Stopped {n} macros" });
    }

    void Stop(Macro m, string why)
    {
        foreach (var r in _runs.FindAll(r => r.M == m))
        {
            // The steps of this run are on the way now. It ends after the present one.
            if (r.IsActive) { r.Stopping ??= why; continue; }
            m.Log.Add($"{why} before step {r.Next + 1}");
            Finish(r, stopped: true);
        }
    }

    void Finish(MacroRun r, bool stopped)
    {
        _runs.Remove(r);
        r.IsOver = true;
        var m = r.M;
        m.LastRun = DateTime.Now;
        Show(m);
        Commit($"Macro {m.Name}{(stopped ? " (stopped)" : "")}{(r.Reason.Length > 0 ? $" · {r.Reason}" : "")}", m.Glyph, r.Before);
        RaiseOutput();
    }

    /// <summary>Gives a macro the state of its newest run.</summary>
    void Show(Macro m)
    {
        var mine = _runs.FindAll(r => r.M == m);
        var newest = mine.LastOrDefault();
        m.IsRunning = newest is not null;
        m.CurrentStep = newest is { At: >= 0 } run ? m.Steps.IndexOf(run.Steps[run.At]) : -1;
        m.WaitText = newest is null ? "" : newest.WaitText + (mine.Count > 1 ? $"{(newest.WaitText.Length > 0 ? " · " : "")}runs {mine.Count} times" : "");
    }

    /// <summary>What to tell the operator when the steps that run now are through.</summary>
    string? _failed;

    void Advance(MacroRun r)
    {
        var m = r.M;
        (r.WaitLeft, r.Ends, r.WaitLayer, r.Until, r.Other, r.WaitText, r.Passes) = (0, null, null, null, null, "", 0);
        // A Run-a-macro step starts the other macro inside this one, so keep the outer log and put it back after.
        var (outer, chain) = (_runLog, _chain);
        _batch++; _inMacro++; _runLog = [.. m.Log]; _active.Push(m); _chain = r.Chain; r.IsActive = true;
        try
        {
            Interpret(r, dry: false);
            if (r.Stopping is { } why) Log($"{why} after step {r.At + 1}");
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // One step that does not work must not leave a macro that runs for ever, or keep the slide that started it off the screens.
            App.LogCrash($"Macro {m.Name}, step {r.At + 1}", e);
            r.Stopping = "Stopped by a mistake";
            Log($"Step {r.At + 1} did not work, so the macro stopped: {e.Message}");
            _failed = $"{m.Name}: step {r.At + 1} did not work, so the macro stopped";
        }
        finally
        {
            var log = _runLog!;
            _batch--; _inMacro--; _runLog = outer; _active.Pop(); _chain = chain; r.IsActive = false;
            m.Log.Clear();
            foreach (var line in log) m.Log.Add(line);
        }
        if (r.Stopping is not null) Finish(r, stopped: true);
        else if (!r.Waiting && r.Next >= r.Steps.Count) Finish(r, stopped: false);
        else Show(m);
        if (_inMacro == 0 && _failed is { } failed) { _failed = null; Announce(failed); }
        RaiseOutput();
        FireDue();
    }

    /// <summary>
    /// Runs steps from where the run stands until it ends or waits. If, Else, Repeat and End steer the order. A step that is off is passed.
    /// In a dry run waits are listed and skipped, and Run-a-macro plays the other macro's steps inline.
    /// </summary>
    void Interpret(MacroRun r, bool dry)
    {
        var m = r.M;
        var steps = r.Steps;
        while (r.Next < steps.Count && !r.Waiting && r.Stopping is null && !r.IsOver)
        {
            int at = r.Next;
            var step = steps[at];
            r.Next++;
            if (!step.IsEnabled && !step.IsStructural)
            {
                if (step is IfStep or RepeatStep) r.Next = Macro.BlockAt(steps, at).End + 1;
                continue;
            }
            r.At = at;
            if (!dry) { m.IsRunning = true; m.CurrentStep = m.Steps.IndexOf(step); }
            switch (step)
            {
                case WaitUntilStep wu when dry:
                    IsTrue(wu, at); // Only for a mistake in the condition.
                    Log(step.Summary);
                    break;
                case WaitStep or WaitMediaStep when dry:
                    Log(step.Summary);
                    break;
                case WaitStep w:
                    if (w.Seconds <= 0) break;
                    r.WaitLeft = Math.Max(1, Math.Round(w.Seconds));
                    r.WaitText = $"waiting {w.Seconds:0.#} s";
                    Log($"Waiting {w.Seconds:0.#} s");
                    WakeAfter(r, w.Seconds);
                    break;
                case WaitMediaStep wm when MediaPlaying(wm.Layer) is { } t:
                    r.WaitLayer = wm.Layer;
                    r.WaitText = $"waiting for {t.Title}";
                    Log($"Waiting for {t.Title} to end");
                    break;
                case WaitMediaStep wm:
                    Log($"Nothing ends on {MacroStep.LayerName(wm.Layer)}: went on");
                    break;
                case WaitUntilStep wu when IsTrue(wu, at):
                    Log($"{wu.Condition}: true, so it went on");
                    break;
                case WaitUntilStep wu:
                    r.Until = wu;
                    r.WaitLeft = wu.Limit > 0 ? Math.Max(1, Math.Round(wu.Limit)) : 0;
                    r.WaitText = UntilText(r);
                    Log(wu.Summary);
                    break;
                case IfStep i:
                    bool yes = Script.Truthy(Eval(i.Condition, at));
                    Log($"If {i.Condition}: {(yes ? "yes" : "no")}");
                    if (!yes) r.Next = (Macro.BlockAt(steps, at) is var block && block.Else is { } other ? other : block.End) + 1;
                    break;
                case ElseStep:
                    // Reached by finishing the true branch: skip the false branch.
                    r.Next = Macro.BlockAt(steps, at).End + 1;
                    break;
                case RepeatStep rp:
                    int times = (int)Math.Clamp(Math.Floor(Eval(rp.Times, at) is var asked && Script.Truthy(asked) ? ToNumber(asked) : 0), 0, int.MaxValue);
                    if (times <= 0) { r.Next = Macro.BlockAt(steps, at).End + 1; Log("Repeat 0 times: skipped"); }
                    else r.Loops.Push((at, times));
                    break;
                case EndStep:
                    if (r.Loops.Count > 0 && Macro.BlockAt(steps, r.Loops.Peek().Start).End == at)
                    {
                        var (start, left) = r.Loops.Pop();
                        if (left > 1)
                        {
                            // A loop that waits on each pass can go on all day. One that does not would stop the app.
                            if (++r.Passes > MostPasses)
                            {
                                Skip($"More than {MostPasses} repeats without a wait: stopped");
                                if (!dry) _failed = $"{m.Name} stopped: more than {MostPasses} repeats without a wait";
                                r.Next = steps.Count;
                                break;
                            }
                            r.Loops.Push((start, left - 1));
                            r.Next = start + 1;
                        }
                    }
                    break;
                case SetVariableStep sv:
                    var value = Eval(sv.Value, at);
                    SetVariable(sv.Name, value); // A dry run restores the variables afterwards.
                    Log($"{sv.Name} = {Script.Text(value)}");
                    break;
                case ScriptStep sc:
                    foreach (var line in Script.Run(sc.Code, this)) Log(line);
                    break;
                case RunMacroStep rm:
                    if (RunNested(m, rm.Macro, dry) is not { IsOver: false } started || !rm.Wait) break;
                    r.Other = started;
                    r.WaitText = $"waiting for {started.M.Name}";
                    Log($"Waiting for {started.M.Name} to end");
                    break;
                case StopMacroStep { Macro: var name } when name == m.Name:
                    Log("Stopped by its own step");
                    r.Next = steps.Count;
                    break;
                default:
                    Execute(step);
                    break;
            }
        }
    }

    /// <summary>The most repeats between two waits.</summary>
    const int MostPasses = 500;

    // ---- Waits ----
    /// <summary>
    /// The transport that will end on a layer, or null when the layer is off, still, looping, or at its end. One that the operator paused
    /// did not end, so a wait for it goes on.
    /// </summary>
    TransportSource? MediaPlaying(string key) =>
        Layers.Any(l => l.Key == key && l.IsOn) && Transport.FirstOrDefault(t => t.LayerKey == key) is { IsLooping: false, Duration: > 0 } t && (t.IsPlaying || t.Position < t.Duration) ? t : null;

    /// <summary>
    /// Goes on with a run after exactly these seconds; the tick would do it up to a second early or late. Without a message loop, as in a
    /// test, the tick counts.
    /// </summary>
    void WakeAfter(MacroRun r, double seconds)
    {
        if (SynchronizationContext.Current is not { } loop) return;
        var ends = DateTime.Now.AddSeconds(seconds);
        r.Ends = ends;
        _ = Task.Delay(TimeSpan.FromSeconds(seconds)).ContinueWith(_ => loop.Post(_ => { if (!r.IsOver && r.Ends == ends) Advance(r); }, null), TaskScheduler.Default);
    }

    /// <summary>A condition with a mistake can never become true, so the macro goes on and says why.</summary>
    bool IsTrue(WaitUntilStep s, int at)
    {
        try { return Script.Truthy(Script.Evaluate(s.Condition, this)); }
        catch (ScriptError e) { Skip($"Step {at + 1}: {e.Message}, so it does not wait"); return true; }
    }

    static string UntilText(MacroRun r) => $"waiting until {r.Until!.Condition}{(r.WaitLeft > 0 ? $", {r.WaitLeft:0} s left" : "")}";

    /// <summary>One second passed for a run that waits.</summary>
    void WaitTick(MacroRun r)
    {
        // Another run can have stopped it in this tick.
        if (r.IsOver || !r.Waiting) return;
        if (r.Until is { } until)
        {
            if (IsTrue(until, r.At)) { Advance(r); return; }
            if (r.WaitLeft > 0 && --r.WaitLeft <= 0)
            {
                bool stop = until.AtLimit == WaitEnd.StopMacro;
                r.M.Log.Add($"{until.Condition} was still false after {until.Limit:0.#} s: {(stop ? "stopped" : "went on")}");
                if (stop) Finish(r, stopped: true); else Advance(r);
                return;
            }
            r.WaitText = UntilText(r);
        }
        else if (r.Ends is { } ends)
        {
            if (ends - DateTime.Now is var left && left <= TimeSpan.Zero) { Advance(r); return; }
            r.WaitText = $"waiting {Math.Ceiling(left.TotalSeconds):0} s";
        }
        else if (r.WaitLeft > 0)
        {
            if (--r.WaitLeft <= 0) { Advance(r); return; }
            r.WaitText = $"waiting {r.WaitLeft:0} s";
        }
        else if (r.Other is { IsOver: true } || r.WaitLayer is { } key && MediaPlaying(key) is null) { Advance(r); return; }
        Show(r.M);
    }

    bool _looks;
    /// <summary>
    /// Looks soon if a wait is over, because the show or a variable changed. It comes after the change that called this, so a macro never
    /// goes on in the middle of a slide. Without a message loop, as in a test, the tick does it.
    /// </summary>
    void LookAtWaits()
    {
        if (_looks || !_runs.Exists(r => r.Until is not null || r.Other is not null) || SynchronizationContext.Current is not { } loop) return;
        _looks = true;
        loop.Post(_ => { _looks = false; CheckWaits(); }, null);
    }

    /// <summary>Goes on with each run whose condition is true now, or whose other macro is over.</summary>
    void CheckWaits()
    {
        if (_batch > 0 || _dry) return;
        foreach (var r in _runs.ToList())
            if (!r.IsOver && (r.Until is { } until && IsTrue(until, r.At) || r.Other is { IsOver: true })) Advance(r);
    }

    // The macros whose steps are running now, innermost on top; a macro may not start one of them again.
    readonly Stack<Macro> _active = new();

    /// <summary>Runs a macro from a step of another one. Returns its run; null when it did not start, and in a dry run.</summary>
    MacroRun? RunNested(Macro? caller, string name, bool dry)
    {
        if ((Macros.FirstOrDefault(x => x.Name == name) ?? Macros.FirstOrDefault(x => x.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))) is not { } other) { Skip($"No macro named {name}"); return null; }
        if (other == caller || _active.Contains(other) || _callDepth >= 4) { Skip($"Skipped {name}: a macro cannot run itself or nest more than 4 deep"); return null; }
        _callDepth++;
        try
        {
            if (!dry) { Log($"Started macro {name}"); return Start(other, $"run by {caller?.Name ?? "a macro"}", _chain); }
            Log($"Runs {name}:");
            _active.Push(other);
            try { Interpret(new MacroRun { M = other, Steps = other.Steps.ToList() }, dry: true); } finally { _active.Pop(); }
            return null;
        }
        finally { _callDepth--; }
    }

    /// <summary>What a Stop a macro step does. A step in a macro does not stop its own macro here: that one ends by itself.</summary>
    void StopFor(StopMacroStep s)
    {
        var by = _active.Count > 0 ? _active.Peek() : null;
        if (s.Macro.Length > 0 && Macros.All(m => m.Name != s.Macro)) { Skip($"No macro named {s.Macro}"); return; }
        var which = _runs.Select(r => r.M).Distinct().Where(m => s.Macro.Length == 0 ? m != by : m.Name == s.Macro).ToList();
        if (_dry && by is not null && by.Name == s.Macro) { Log("Stops itself after this step"); return; }
        if (which.Count == 0) { Log(s.Macro.Length == 0 ? "No other macro runs" : $"{s.Macro} does not run"); return; }
        Log($"Stopped {string.Join(", ", which.Select(m => m.Name))}");
        if (!_dry) foreach (var m in which) Stop(m, by is null ? "Stopped by a slide" : $"Stopped by {by.Name}");
    }

    /// <summary>
    /// Fires a slide's actions as it goes live, inside the slide's own history entry, so one undo takes back the slide
    /// and what its actions did.
    /// Requires: s is the slide that TakeSlide just took live.
    /// Ensures: each action runs once, in order, through the same code as a macro step; locked layers stay as they are;
    /// a step that cannot run (no such timer, prop, message, look or macro) is skipped with a note, and the actions
    /// after it still run.
    /// Returns the macros that the slide's Run-macro actions start. TakeSlide starts them after it commits the slide,
    /// because a macro run inside this batch could not write its own history entry. A macro whose steps are running
    /// now is left out with a note: a macro that goes to a slide that runs the same macro would never end.
    /// </summary>
    List<Macro> RunSlideActions(Slide s)
    {
        var start = new List<Macro>();
        if (s.Actions.Count == 0) return start;
        _batch++;
        try
        {
            foreach (var step in s.Actions.Steps.ToList())
            {
                if (!step.IsEnabled) continue;
                if (step is not RunMacroStep rm) { Execute(step); continue; }
                if (Macros.FirstOrDefault(x => x.Name == rm.Macro) is not { } m) Skip($"No macro named {rm.Macro}");
                else if (_active.Contains(m) || start.Contains(m)) Skip($"Skipped macro {m.Name}: it is running this slide");
                else if (_dry) Log($"Runs macro {m.Name}");
                else start.Add(m);
            }
        }
        finally { _batch--; }
        return start;
    }

    /// <summary>
    /// Plays a macro on a copy of the output and returns what the screens would show, what changes, and every note,
    /// without touching the live output. Waits are listed, not waited. ProPresenter has no way to see a macro before it fires.
    /// </summary>
    public (OutputSnapshot After, List<string> Changes, List<string> Notes) DryRun(Macro m)
    {
        var before = Snapshot();
        var locks = Layers.ToDictionary(l => l.Key, l => (l.IsLocked, l.Held));
        var messages = Messages.Select(x => (x, x.IsShowing, x.HideLeft)).ToList();
        var lastClear = _lastClear?.ToList();
        var lastLook = _lastLook;
        var variables = Variables.Select(v => (v.Name, v.Value)).ToList();
        // The slides that go on by themselves must not start their seconds again.
        var spots = Spots.Select(spot => (Spot: spot, spot.Index, spot.Carried, spot.Wanted, spot.Left, spot.Held, spot.After, spot.Steps, spot.Step, spot.StepAt)).ToList();
        _drySkips.Clear();
        var notes = new List<string>();
        OutputSnapshot after;
        _quiet = true; _dry = true; _batch++; _inMacro++; _dryNotes = notes;
        try
        {
            if (m.Reindent() is { } problem) notes.Add(problem);
            _active.Push(m);
            try { Interpret(new MacroRun { M = m, Steps = m.Steps.ToList() }, dry: true); } finally { _active.Pop(); }
            after = Snapshot();
        }
        finally
        {
            RestoreCore(before);
            foreach (var s in spots) (s.Spot.Index, s.Spot.Carried, s.Spot.Wanted, s.Spot.Left, s.Spot.Held, s.Spot.After, s.Spot.Steps, s.Spot.Step, s.Spot.StepAt) = (s.Index, s.Carried, s.Wanted, s.Left, s.Held, s.After, s.Steps, s.Step, s.StepAt);
            foreach (var l in Layers) (l.IsLocked, l.Held) = locks[l.Key];
            foreach (var (msg, showing, left) in messages) { msg.IsShowing = showing; msg.HideLeft = left; }
            (_lastClear, _lastLook) = (lastClear, lastLook);
            // Put the values back on the same objects, so lists bound to them stay put; drop variables the run made.
            foreach (var v in Variables.ToList())
            {
                var old = variables.FirstOrDefault(x => x.Name == v.Name);
                if (old.Name is null) Variables.Remove(v); else v.Value = old.Value;
            }
            _batch--; _inMacro--; _dry = false; _dryNotes = null;
            MarkLiveItem();
            _quiet = false;
            // The dry run may have changed these through their setters; tell the switches the real values again.
            Raise(nameof(AudienceOn)); Raise(nameof(StageOn)); Raise(nameof(StageMessage));
        }
        return (after, after.ChangesFrom(before, Layers), notes);
    }

    // ---- Triggers ----
    bool _attended = true;
    /// <summary>
    /// False while the app runs with no window, for an agent. Macros then do not start by themselves, because no operator sees
    /// what they do. The macros for "when a service opens" run when the window comes.
    /// </summary>
    public bool IsAttended
    {
        get => _attended;
        set
        {
            if (_attended == value) return;
            _attended = value;
            if (value) FireTriggers(TriggerKind.ShowOpens, "", $"the {ServiceName} service opened");
        }
    }

    string _lastClock = "";

    /// <summary>
    /// Starts every macro with a matching trigger. What a macro's own steps play, take or stop never starts other macros. A look and a
    /// variable do, because that is how one macro tells another one something: see <see cref="FireLater"/>.
    /// </summary>
    void FireTriggers(TriggerKind kind, string value, string why, int chain = 0, Macro? by = null)
    {
        if (_batch > 0 || _dry || !_attended) return;
        foreach (var m in Macros.ToList())
        {
            if (m == by || !m.Triggers.Any(t => t.IsEnabled && t.Kind == kind && Matches(kind, t.Value, value) && t.IsOnDay(DateTime.Now.DayOfWeek))) continue;
            if (chain >= LongestChain) { Skip($"{m.Name} did not start: {LongestChain} macros started each other in a row"); continue; }
            Start(m, why, chain);
        }
    }

    /// <summary>The most macros that can start each other, one after the other, through a look or a variable. More is a loop that never ends.</summary>
    const int LongestChain = 10;
    /// <summary>How many triggers are between the operator and the steps that run now.</summary>
    int _chain;
    readonly Queue<(TriggerKind Kind, string Value, string Why, int Chain, Macro? By)> _due = new();

    /// <summary>
    /// The same for a change that a macro or a slide can make in the middle of its steps. Ensures: the macros start after these steps, so
    /// each run has its own entry in the history; a macro does not start itself.
    /// </summary>
    void FireLater(TriggerKind kind, string value, string why)
    {
        if (_dry || !_attended) return;
        _due.Enqueue((kind, value, why, _chain, _active.Count > 0 ? _active.Peek() : null));
        FireDue();
    }

    bool _firing;
    void FireDue()
    {
        if (_batch > 0 || _dry || _firing) return;
        _firing = true;
        try { while (_due.TryDequeue(out var d)) FireTriggers(d.Kind, d.Value, d.Why, d.Chain + (d.By is null ? 0 : 1), d.By); }
        finally { _firing = false; }
    }

    static bool Matches(TriggerKind kind, string want, string got)
    {
        if (kind == TriggerKind.LookLive && want.Length == 0) return true;
        if (kind == TriggerKind.Midi) return MidiSignal.Parse(want) is { } signal && MidiSignal.Parse(got) is { } came && signal.Fits(new(came.Kind, came.Number, 127, came.Channel, came.Device));
        if (kind != TriggerKind.ClockTime) return string.Equals(want.Trim(), got, StringComparison.OrdinalIgnoreCase);
        return DateTime.TryParse(want, out var a) && DateTime.TryParse(got, out var b) && a.TimeOfDay == b.TimeOfDay;
    }
}
