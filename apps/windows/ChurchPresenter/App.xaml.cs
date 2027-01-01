using ChurchPresenter.Commands;
using ChurchPresenter.Controls;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace ChurchPresenter;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
        // Writes every unhandled exception to crash.log next to the exe, so a crash leaves its stack behind.
        UnhandledException += (_, e) => e.Handled = Outlives(e.Exception);
        System.AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash("Domain", e.ExceptionObject as System.Exception);
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) => LogCrash("Task", e.Exception);
    }

    static readonly Queue<DateTime> _errors = new();

    /// <summary>
    /// Writes an error of the UI thread to crash.log. True when the app goes on: one command that did not work must not turn the screens
    /// off in a service. False when errors come one after the other, because the app is then broken and a new start is better.
    /// </summary>
    internal static bool Outlives(System.Exception error)
    {
        LogCrash("UI", error);
        while (_errors.TryPeek(out var old) && System.DateTime.Now - old > System.TimeSpan.FromSeconds(10)) _errors.Dequeue();
        _errors.Enqueue(System.DateTime.Now);
        if (_errors.Count > 10) return false;
        LiveState.Current.Announce("That did not work. The details are in crash.log.");
        return true;
    }

    /// <summary>The file that every error goes to. It is there only after an error.</summary>
    internal static string LogFile => System.IO.Path.Combine(System.AppContext.BaseDirectory, "crash.log");

    internal static void LogCrash(string source, System.Exception? ex)
    {
        try
        {
            System.IO.File.AppendAllText(LogFile,
                $"[{System.DateTime.Now:HH:mm:ss}] {source}: {ex}\n\n");
        }
        catch { }
    }
    public static MainWindow? Window { get; private set; }

    /// <summary>True after the window closed, while the app ends.</summary>
    internal static bool IsClosed { get; private set; }

    /// <summary>The start option for an app with no window. An agent uses it when the app is closed.</summary>
    public const string Background = "--background";
    /// <summary>The UI thread's queue; null until the app has started.</summary>
    internal static DispatcherQueue? Queue { get; private set; }
    /// <summary>True when the user started the app while it was still starting for an agent.</summary>
    internal static volatile bool WindowAsked;
    internal static bool EndAsked { get; private set; }
    static readonly TimeSpan IdleEnd = TimeSpan.FromMinutes(5);
    static DispatcherQueueTimer? _clock;

    /// <summary>The app theme chosen in Settings. Default follows the Windows app mode.</summary>
    public static ElementTheme Theme { get; set { field = value; if (Window is { } w) ShowTheme(w); } } = ElementTheme.Default;

    /// <summary>Gives a window the chosen theme.</summary>
    internal static void ShowTheme(Window window) { if (window.Content is FrameworkElement root) root.RequestedTheme = Theme; }

    /// <summary>
    /// Brings the window to the front, also when it is minimized. An app that runs without one gets its window now. Returns false
    /// when the app is closing.
    /// </summary>
    internal static bool ShowWindow()
    {
        if (IsClosed) return false;
        if (Window is null) OpenWindow();
        if (Window!.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p) p.Restore();
        Window.Activate();
        Program.SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(Window));
        return true;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // The app can run with no window, and it draws pictures in windows of their own. So the end is always a decision here.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        Queue = DispatcherQueue.GetForCurrentThread();
        bool background = Environment.GetCommandLineArgs().Contains(Background) && !WindowAsked;
        // Before the library opens: a macro for "when a service opens" waits for the window.
        LiveState.Current.IsAttended = !background;
        Displays.Start();
        Controls.Rendering.SoundDevices.Start();
        // The controls take as long as the disk, so the window is made while another thread reads the library.
        if (!background) Window = new MainWindow();
        var paths = LibraryPaths.Resolve(Environment.GetCommandLineArgs());
        AppLibrary.Open(paths, samples: false);
        // A DispatcherTimer of XAML does not tick in an app that never had a window. This one does.
        _clock = Queue.CreateTimer();
        _clock.Interval = TimeSpan.FromSeconds(1);
        _clock.Tick += (_, _) => Tick();
        _clock.Start();
        if (!background) OpenWindow();
        AgentServer.Start(paths.Root, Queue);
    }

    static void OpenWindow()
    {
        Window ??= new MainWindow();
        Window.ShowLibrary();
        Window.Closed += (_, _) => { PlanPanel.StopAll(); CaptureDeck.Stop(); MidiPorts.Stop(); RemoteServer.Stop(); OutputWindows.Stop(); Window = null; End(); };
        Window.Activate();
        OutputWindows.Start(Window);
        CaptureDeck.Start();
        MidiPorts.Start();
        RemoteServer.Start(Queue!);
        LiveState.Current.IsAttended = true;
        KeepLast();
    }

    /// <summary>Only a window counts as the last workspace that the user had open. An agent can work in another one meanwhile.</summary>
    static void KeepLast()
    {
        if (AppLibrary.Store is not null && AppLibrary.Workspace is { } w) Ask.Try("The app did not keep which workspace is open. That", () => Workspaces.SetLast(w.Folder));
    }

    /// <summary>
    /// Puts another library in place of the one that is open, in the same window. The screens, the sound and the MIDI devices stay as they are,
    /// because they belong to the computer. Phones and agents connect again, so a request that was on its way to the first library does nothing here.
    /// Requires: the library was read with <see cref="AppLibrary.ReadAheadAsync"/>, this process has its key, everything is saved, and no agent works.
    /// </summary>
    internal static void Switch(LibraryPaths paths)
    {
        AgentServer.Stop();
        RemoteServer.Stop();
        try
        {
            AppLibrary.Close();
            AppLibrary.Open(paths, samples: false);
            KeepLast();
            Window!.StartAgain();
        }
        finally
        {
            RemoteServer.Start(Queue!);
            AgentServer.Start(AppLibrary.Folder, Queue!);
        }
    }

    static readonly System.Diagnostics.Stopwatch _since = System.Diagnostics.Stopwatch.StartNew();
    static long _counted;

    /// <summary>The one clock of the app: timers, macros and the automatic save go on also with no window.</summary>
    static void Tick()
    {
        // A timer comes a little late each time, and not at all while the PC sleeps. So the seconds that passed count, not the ticks.
        var passed = _since.Elapsed;
        int seconds = (int)Math.Min((long)passed.TotalSeconds - _counted, int.MaxValue);
        _clock!.Interval = TimeSpan.FromMilliseconds(1005 - passed.Milliseconds);
        if (seconds <= 0) return;
        _counted += seconds;
        LiveState.Current.Tick(seconds);
        AppLibrary.Tick();
        // Nobody closes an app with no window, so it ends itself, but never with changes that are only in memory.
        if (Window is null && !AgentServer.IsBusy && DateTime.Now - AgentServer.LastUsed > IdleEnd && AppLibrary.SaveNow()) End();
    }

    /// <summary>Ends an app that has no window, after the answer to the command that asked for it.</summary>
    internal static void EndSoon() => EndAsked = true;

    /// <summary>Saves, closes the library and ends the process.</summary>
    internal static void End()
    {
        if (IsClosed || Window is not null) return;
        IsClosed = true;
        _clock?.Stop();
        AgentServer.Stop();
        AppLibrary.Close();
        Current.Exit();
    }
}
