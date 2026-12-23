using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace ChurchPresenter;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
        // Writes every unhandled exception to crash.log next to the exe, so a crash leaves its stack behind.
        UnhandledException += (_, e) => LogCrash("UI", e.Exception);
        System.AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash("Domain", e.ExceptionObject as System.Exception);
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) => LogCrash("Task", e.Exception);
    }

    internal static void LogCrash(string source, System.Exception? ex)
    {
        try
        {
            System.IO.File.AppendAllText(System.IO.Path.Combine(System.AppContext.BaseDirectory, "crash.log"),
                $"[{System.DateTime.Now:HH:mm:ss}] {source}: {ex}\n\n");
        }
        catch { }
    }
    public static MainWindow? Window { get; private set; }

    /// <summary>True after the window closed, while the app ends.</summary>
    internal static bool IsClosed { get; private set; }

    /// <summary>The app theme chosen in Settings. Default follows the Windows app mode.</summary>
    public static ElementTheme Theme { get; set { field = value; if (Window is { } w) ShowTheme(w); } } = ElementTheme.Default;

    /// <summary>Gives a window the chosen theme. The minimize, maximize and close buttons are not XAML, so they need it apart.</summary>
    internal static void ShowTheme(Window window)
    {
        if (window.Content is FrameworkElement root) root.RequestedTheme = Theme;
        window.AppWindow.TitleBar.PreferredTheme = Theme switch
        {
            ElementTheme.Light => TitleBarTheme.Light,
            ElementTheme.Dark => TitleBarTheme.Dark,
            _ => TitleBarTheme.UseDefaultAppMode,
        };
    }

    /// <summary>Brings the window to the front, also when it is minimized. Returns false when the window is closed.</summary>
    internal static bool ShowWindow()
    {
        if (Window is null) return false;
        if (Window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p) p.Restore();
        Window.Activate();
        Program.SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(Window));
        return true;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        AppLibrary.Open(LibraryPaths.Resolve(Environment.GetCommandLineArgs()));
        Window = new MainWindow();
        Window.Closed += (_, _) => (Window, IsClosed) = (null, true);
        Window.Activate();
    }
}
