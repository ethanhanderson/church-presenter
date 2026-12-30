using ChurchPresenter.Data;
using Microsoft.UI.Dispatching;

namespace ChurchPresenter.Controls.Rendering;

/// <summary>
/// Runs the captures of the live state: a <see cref="CaptureWorker"/> for each one, with a new plan at each change of the show. The picture is
/// the one of the screen, also when the screen is off or has no display, and never a test pattern. The UI thread uses it.
/// </summary>
static class CaptureDeck
{
    sealed class Work(CaptureWorker worker, PlanBuilder builder) { public readonly CaptureWorker Worker = worker; public readonly PlanBuilder Builder = builder; public required CapturedSound? Direct; public required CapturedSound? App; public required string Screen; public double Shape; }

    static readonly Dictionary<CaptureRun, Work> _works = [];
    static LiveState Live => LiveState.Current;
    static bool _waiting;

    public static void Start()
    {
        Live.CapturesChanged += Sync;
        Live.OutputChanged += Later;
        Live.Ticked += OnTick;
        SourceCatalog.Changed += Later;
        Sync();
    }

    /// <summary>Ends all captures and waits until their files are complete.</summary>
    public static void Stop()
    {
        Live.CapturesChanged -= Sync;
        Live.OutputChanged -= Later;
        Live.Ticked -= OnTick;
        SourceCatalog.Changed -= Later;
        foreach (var w in _works.Values) w.Worker.Stop();
        foreach (var w in _works.Values) w.Worker.Join(8000);
        _works.Clear();
    }

    static void OnTick() { if (_works.Values.Any(w => Live.FindScreen(w.Screen)?.Group == ScreenGroup.Stage)) Later(); }

    static void Later()
    {
        if (_waiting || _works.Count == 0 || App.Queue is not { } queue) return;
        _waiting = queue.TryEnqueue(DispatcherQueuePriority.Normal, () => { _waiting = false; Draw(); });
    }

    static void Sync()
    {
        bool added = false;
        foreach (var run in Live.CaptureRuns.ToList())
        {
            if (run.State == CaptureState.Stopping && _works.TryGetValue(run, out var work)) work.Worker.Stop();
            if (run.State == CaptureState.Starting && !_works.ContainsKey(run)) { Begin(run); added = true; }
        }
        if (added) Draw();
    }

    static void Begin(CaptureRun run)
    {
        var s = run.Settings;
        // Without a screen there is still a sound, so it shows black.
        var screen = (s.Screen.Length > 0 ? Live.FindScreen(s.Screen) : null) ?? Live.ScreensIn(ScreenGroup.Audience).FirstOrDefault() ?? Live.Screens[0];
        var (width, height) = s.SizeFor(screen.Shape);
        var format = new CaptureFormat(width, height, s.Rate, (int)(s.VideoMbit * 1e6), s.IsHevc, s.SoundKbit * 1000);
        // The threads get values that the UI thread does not change.
        var (server, folder, name) = (s.Server, s.Place, FileTarget.NameOf($"{run.Preset.Name} {DateTime.Now:yyyy-MM-dd HH.mm}"));
        var key = s.IsStream ? StreamKeys.Of(run.Preset) : "";
        CapturedSound? app = s.AppSound ? new("The app", null) : null, direct = null;
        if (AudioInputs.Find(s.Input) is { } input)
        {
            var from = new AudioInput { Source = input.Source, Device = input.Device, DeviceName = input.DeviceName, Channel = input.Channel, Mono = input.Mono };
            direct = new(input.Name, () => from.Source == SoundSource.TestSound ? new TestBeep() : new MicrophoneFeed(from));
        }
        var queue = App.Queue ?? DispatcherQueue.GetForCurrentThread();
        var worker = new CaptureWorker(run.Preset.Name, format, () => s.IsStream ? new StreamTarget(server, key, format) : new FileTarget(folder, name, format), new[] { app, direct }.OfType<CapturedSound>().ToArray(),
            said => queue.TryEnqueue(() => { if (said.IsOver) _works.Remove(run); Live.CaptureSays(run, said); }));
        _works[run] = new(worker, new PlanBuilder(XamlFonts.Measure, VideoDeck.On, null, VideoDeck.Clip)) { App = app, Direct = direct, Screen = screen.Key, Shape = (double)width / height };
    }

    static void Draw()
    {
        if (_works.Count == 0) return;
        var now = Live.Snapshot();
        foreach (var (run, w) in _works)
        {
            Mix(run, w);
            // A screen that was deleted leaves its last picture.
            if (Live.FindScreen(w.Screen) is { } screen) w.Worker.Show(new(w.Builder.Build(now, screen, w.Shape), new(w.Shape), true, 0, null, null));
        }
    }

    static void Mix(CaptureRun run, Work w)
    {
        // The app plays its sound later for the room, and the picture here is not late.
        w.App?.Delay = -AudioSetup.Current.Output("main").DelayMs / 1000;
        if (w.Direct is not { } direct || AudioInputs.Find(run.Settings.Input) is not { } input) return;
        // An input that Main plays is in the sound of the app. Twice it would echo.
        direct.Level = run.Settings.AppSound && Live.IsHeard(input) && !input.IsMuted && input.Pair >= 0 && AudioSetup.Current.On(input.Outputs).Any(o => o.IsMain) ? 0 : input.Volume;
        direct.Delay = Math.Clamp(input.DelayMs, 0, AudioInput.MaxDelay) / 1000.0;
    }
}
