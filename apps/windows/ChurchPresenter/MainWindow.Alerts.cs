using ChurchPresenter.Controls;
using ChurchPresenter.Controls.Editor;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using ChurchPresenter.Storage;

namespace ChurchPresenter;

/// <summary>
/// The problems that are the same on every page. Each part says here what it has now, and the status button in the title bar shows it.
/// The operator cannot see most of them from this window: a display that is gone, a stream that stopped, or a save that failed.
/// </summary>
public sealed partial class MainWindow
{
    /// <summary>Opens the alerts.</summary>
    public void ShowStatus() => Status.OpenPanel();

    void FollowAlerts()
    {
        void Later() => DispatcherQueue.Post(ShowLibraryState);
        _live.OutputChanged += ShowScreensState;
        _live.OutputChanged += ShowPlayState;
        OutputWindows.Changed += ShowScreensState;
        ShaderSpeed.LeftOut += OnShaderLeftOut;
        _live.CapturesChanged += ShowCaptureState;
        VideoDeck.InputChanged += ShowInputState;
        InputSounds.Changed += ShowInputState;
        MediaImport.Changed += ShowImportState;
        AppLibrary.StatusChanged += Later;
        LibraryFonts.Changed += ShowFontState;
        Activated += OnBack;
        _live.OutputChanged += ShowRestart;
        _live.CapturesChanged += ShowRestart;
        Closed += (_, _) =>
        {
            _live.OutputChanged -= ShowScreensState;
            _live.OutputChanged -= ShowPlayState;
            OutputWindows.Changed -= ShowScreensState;
            ShaderSpeed.LeftOut -= OnShaderLeftOut;
            _live.CapturesChanged -= ShowCaptureState;
            VideoDeck.InputChanged -= ShowInputState;
            InputSounds.Changed -= ShowInputState;
            MediaImport.Changed -= ShowImportState;
            AppLibrary.StatusChanged -= Later;
            LibraryFonts.Changed -= ShowFontState;
            _live.OutputChanged -= ShowRestart;
            _live.CapturesChanged -= ShowRestart;
            Status.Stop();
            Notes.Stop();
        };
        ShowLibraryState();
        ShowScreensState();
        ShowCaptureState();
        ShowFontState();
    }

    /// <summary>Another workspace is open, so what the operator read is not about it.</summary>
    void ForgetAlerts()
    {
        (_reportRead, _backupErrorRead, _screensRead, _fontsRead) = (false, "", "", "");
        _troubleRead.Clear();
        _slow.Clear();
        _slowRead.Clear();
        ShowSlowShaders();
        ShowLibraryState();
        ShowScreensState();
        ShowCaptureState();
        ShowInputState();
        ShowPlayState();
        ShowFontState();
    }

    // ---- Recordings and streams ----
    readonly HashSet<string> _troubleRead = [];

    /// <summary>A recording or a stream that stopped or has a problem.</summary>
    void ShowCaptureState()
    {
        var bad = _live.CaptureRuns.Where(r => r.State == CaptureState.Failed || r.Trouble.Length > 0).ToList();
        static string Key(CaptureRun r) => $"{r.Preset.Id}{r.Trouble}";
        _troubleRead.RemoveWhere(k => !bad.Exists(r => Key(r) == k));
        Alerts.Set("captures", bad.Where(r => !r.IsRunning || !_troubleRead.Contains(Key(r))).Select(r => r.IsRunning
            ? new Alert($"capture-{r.Preset.Id}", AlertLevel.Warning, r.Settings.IsStream ? "Stream problem" : "Recording problem", $"{r.Preset.Name} has a problem",
                $"{Ui.Sentence(r.Trouble)}.{(r.Settings.IsStream ? " The app keeps trying." : "")}") { Close = () => { _troubleRead.Add(Key(r)); ShowCaptureState(); } }
            : new Alert($"capture-{r.Preset.Id}", AlertLevel.Error, $"{(r.Settings.IsStream ? "Stream" : "Recording")} {(r.NeverStarted ? "not started" : "stopped")}", $"{r.Preset.Name} {(r.NeverStarted ? "did not start" : "stopped")}",
                $"{Ui.Sentence(r.Trouble)}.{(r.Settings.IsStream || r.Place.Length == 0 ? "" : $" The file is in {r.Settings.Place}.")}")
            {
                Actions = Captures.All.Contains(r.Preset) ? [new("Start again", () => _live.StartCapture(r.Preset), Leaves: false), new("Its settings", () => OpenSettings(typeof(CapturePage), r.Preset))] : [],
                Close = () => _live.ForgetCapture(r),
            }).ToArray());
    }

    // ---- Library state ----
    bool _reportRead;
    string _backupErrorRead = "";

    /// <summary>
    /// The problems of the library. One that lasts cannot be closed: a library that is not open, or a save that fails. What happened at
    /// the start can be closed once it is read.
    /// </summary>
    void ShowLibraryState()
    {
        if (AppLibrary.Store is not { } store)
        {
            var actions = new List<AlertAction> { new("Try again", () => { AppLibrary.Retry(); ShowLibraryState(); }, Leaves: false) };
            if (AppLibrary.Workspace is not null) actions.Add(new("Open another workspace", () => OpenSettings(typeof(LibrarySettingsPage))));
            if (Directory.Exists(AppLibrary.Folder)) actions.Add(new("Open the library folder", () => Ask.ShowInExplorer(AppLibrary.Folder)));
            Alerts.Set("library", new Alert("library-closed", AlertLevel.Error, "Library not open", AppLibrary.Workspace is { } w ? $"“{w.Name}” did not open" : "Your library did not open",
                $"{AppLibrary.Problem} The app stays empty until it opens, and saves nothing.") { Actions = [.. actions] });
            return;
        }
        var now = new List<Alert>();
        AlertAction[] settings = [new("Library settings", () => OpenSettings(typeof(LibrarySettingsPage)))];
        if (AppLibrary.SaveError.Length > 0) now.Add(new("library-save", AlertLevel.Error, "Not saved", "Your changes are not saved",
            $"{AppLibrary.SaveError} The app tries again every few seconds. Do not close it until this message goes away.") { Actions = settings });
        if (AppLibrary.BackupError is { Length: > 0 } error && error != _backupErrorRead) now.Add(new("library-backup", AlertLevel.Warning, "No backup", AppLibrary.BackupErrorTitle,
            $"{error} The library itself is saved. The app tries again in an hour.") { Actions = settings, Close = () => { _backupErrorRead = error; ShowLibraryState(); } });
        void Report(string title, string message, string inShort) => now.Add(new("library-report", AlertLevel.Warning, inShort, title, message) { Actions = settings, Close = () => { _reportRead = true; ShowLibraryState(); } });
        if (!_reportRead)
        {
            var from = store.Report.RestoredFrom is { } at ? $"The app went back to the backup of {at:MMM d, h:mm tt}. Changes made after that are not in it." : "The app found no backup, so it started a new library.";
            if (store.Report.DamagedCopy is { } copy) Report("Your library was damaged", $"{from} The damaged file is in {copy}.", "Library damaged");
            else if (store.Report.RestoredFrom is not null) Report("The library file was gone", from, "Backup opened");
            else if (AppLibrary.Unreadable.Count is > 0 and var n) Report(n == 1 ? "1 item cannot be read" : $"{n} items cannot be read", "They stay in the library, but the app does not show them.", "Items not read");
        }
        Alerts.Set("library", [.. now]);
    }

    // ---- Screens state ----
    string _screensRead = "";

    /// <summary>
    /// A screen that lost its display, and a test pattern over the show. The first goes away when the display is back. Once closed, it
    /// comes again only when another display is gone.
    /// </summary>
    void ShowScreensState()
    {
        var now = new List<Alert>();
        var lost = _live.ScreensWithoutDisplay.ToList();
        var which = string.Join("|", lost.Select(s => s.Key + s.MissingDisplays));
        if (which.Length == 0) _screensRead = "";
        else if (which != _screensRead)
        {
            var gone = lost.SelectMany(s => s.Outputs.Where(o => o.IsMissing).Select(o => o.DisplayName)).Distinct().ToList();
            now.Add(new("screens-lost", AlertLevel.Error, "Display lost", $"{string.Join(" and ", lost.Select(s => s.Name))} lost {(lost.Count == 1 ? "its" : "their")} display",
                $"{string.Join(" and ", gone)} {(gone.Count == 1 ? "is" : "are")} not connected. The picture comes back when the display does.")
                { Actions = [new("Screens", () => OpenSettings(typeof(ScreensSettingsPage)))], Close = () => { _screensRead = which; ShowScreensState(); } });
        }
        if (OutputWindows.Pattern is { } p) now.Add(new("screens-pattern", AlertLevel.Warning, "Test pattern on", "A test pattern is on",
            $"It covers {(_live.Screens.FirstOrDefault(s => s.Key == p.Screen)?.Name ?? "every screen")}.") { Actions = [new("Turn off", () => OutputWindows.Pattern = null, Leaves: false)] });
        Alerts.Set("screens", [.. now]);
    }

    // ---- Shaders that are too slow ----
    readonly List<string> _slow = [];
    readonly HashSet<string> _slowRead = [];

    /// <summary>An output shows its picture without a shader. The operator must know why, because the preview has no other sign.</summary>
    void OnShaderLeftOut(string code) => DispatcherQueue.Post(() =>
    {
        if (_slow.Contains(code) || _slowRead.Contains(code)) return;
        _slow.Add(code);
        ShowSlowShaders();
    });

    void ShowSlowShaders() => Alerts.Set("shaders", _slow.Select(code =>
    {
        var name = ShaderCatalog.NameOf(code);
        void Read() { _slow.Remove(code); _slowRead.Add(code); ShowSlowShaders(); }
        return new Alert($"shader-{(name.Length > 0 ? name : code.GetHashCode().ToString())}", AlertLevel.Warning, "Slow shader", $"{(name.Length > 0 ? name : "A shader")} is too slow for this graphics card",
            "The screens show everything else. Windows can restart a graphics card that works too long on one picture, and then all screens go dark.")
        {
            Actions = name.Length == 0 ? [] : [new("Open the shader", () => { Read(); if (ShaderCatalog.All.Find(s => s.Name == name) is { } shader) EditPage.Open(shader); })],
            Close = Read,
        };
    }).ToArray());

    // ---- Cameras, microphones and files that do not play ----

    /// <summary>A live camera with no picture, and a live microphone with no sound. They go away when it comes back, or when nothing shows it.</summary>
    void ShowInputState() => Alerts.Set("inputs",
    [
        .. VideoDeck.Troubles.Select(t => new Alert($"input-{t.Input.Id}", AlertLevel.Error, "No picture", $"{t.Input.Name} has no picture", $"{Ui.Sentence(t.Why)}.")
            { Actions = [new("Input settings", () => OpenSettings(typeof(InputPage), t.Input))] }),
        .. InputSounds.Troubles.Select(t => new Alert($"sound-{t.Input.Id}", AlertLevel.Error, "No sound", $"{t.Input.Name} has no sound", $"{Ui.Sentence(t.Why)}.")
            { Actions = [new("Input settings", () => OpenSettings(typeof(AudioInputPage), t.Input))] }),
    ]);

    /// <summary>A video on the screens that Windows cannot play: its time goes on, but nothing shows.</summary>
    void ShowPlayState() => Alerts.Set("media", _live.NotPlaying.Select(n => new Alert($"media-{n.Source.LayerKey}", AlertLevel.Error, "Video not playing", "A video does not play", $"{n.Why}.")
        { Actions = [new("Clear the layer", () => _live.Clear(n.Source.LayerKey), Leaves: false)] }).ToArray());

    // ---- Fonts ----
    string _fontsRead = "";

    /// <summary>
    /// Fonts that the words need and that this PC does not have, and then the new start that installed fonts need. Once closed, the first one comes again only
    /// when another font is gone.
    /// </summary>
    void ShowFontState()
    {
        var now = new List<Alert>();
        var gone = LibraryFonts.Gone;
        var which = string.Join("|", gone.Select(f => $"{f.Family}{f.Place}"));
        if (gone.Count > 0 && which != _fontsRead)
        {
            var stored = gone.Where(f => f.Place == FontPlace.Stored).ToList();
            var names = Shortcuts.Some(gone.Select(f => f.Family).ToList());
            var settings = new AlertAction("Fonts of the library", () => OpenSettings(typeof(LibrarySettingsPage)));
            now.Add(new("fonts-gone", AlertLevel.Warning, gone.Count == 1 ? "Font missing" : "Fonts missing", gone.Count == 1 ? $"The font {names} is not on this PC" : $"{gone.Count} fonts are not on this PC",
                $"{(gone.Count == 1 ? "Its words" : $"{names}. Their words")} show in {FontFacts.StandIn}. " + (stored.Count == 0 ? $"The library has no copy, so install {(gone.Count == 1 ? "it" : "them")} yourself, or choose another font."
                    : stored.Count == gone.Count ? "The library has a copy." : $"The library has a copy of {Shortcuts.Some(stored.Select(f => f.Family).ToList())}."))
                { Actions = stored.Count > 0 ? [new("Install…", () => FontDialog.ShowAsync(Content.XamlRoot, LibraryFonts.Gone).Watch()), settings] : [settings], Close = () => { _fontsRead = which; ShowFontState(); } });
        }
        if (LibraryFonts.Waiting is { Count: > 0 } waiting)
            now.Add(new("fonts-wait", AlertLevel.Warning, "Restart needed", "Restart ChurchPresenter to use the new fonts",
                $"{Shortcuts.Some(waiting.Select(f => f.Family).ToList())} {(waiting.Count == 1 ? "is" : "are")} installed. Until then, the words show in {FontFacts.StandIn}. {(CanRestart ? "The screens are off for a few seconds." : "Something is live now, so do it after the service.")}")
                { Actions = CanRestart ? [new("Restart now", () => RestartAsync().Watch())] : [] });
        Alerts.Set("fonts", [.. now]);
    }

    /// <summary>The operator comes back to the window, perhaps from the folder where a font was just installed.</summary>
    void OnBack(object sender, Microsoft.UI.Xaml.WindowActivatedEventArgs e)
    {
        if (e.WindowActivationState != Microsoft.UI.Xaml.WindowActivationState.Deactivated && LibraryFonts.Gone.Count > 0) LibraryFonts.LookAsync().Watch();
    }

    /// <summary>The offer of a new start goes away as soon as something is live.</summary>
    void ShowRestart() { if (LibraryFonts.Waiting.Count > 0) ShowFontState(); }

    // ---- Import ----

    /// <summary>How far an import is, then the files that it could not add. That stays until the user closes it.</summary>
    void ShowImportState()
    {
        if (MediaImport.IsRunning)
            Notes.ShowWork(MediaImport.IsCancelling ? "Stopping the import" : MediaImport.Count == 0 ? "Looking for files" : $"Importing {MediaImport.Number} of {MediaImport.Count} · {MediaImport.File}",
                MediaImport.Count == 0 ? double.NaN : MediaImport.Progress, MediaImport.IsCancelling ? null : MediaImport.Cancel);
        else Notes.EndWork();
        if (!MediaImport.IsRunning && MediaImport.Failed is { Count: > 0 } failed)
            Alerts.Set("import", new Alert("import-failed", AlertLevel.Warning, "Files not imported", failed.Count == 1 ? "1 file was not imported" : $"{failed.Count} files were not imported",
                string.Join("\n", failed.Take(6)) + (failed.Count > 6 ? $"\nand {failed.Count - 6} more" : "")) { Close = MediaImport.Dismiss });
        else Alerts.Set("import");
    }
}
