using Microsoft.UI.Xaml;

namespace ChurchPresenter;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
        // Test builds only: write every unhandled exception next to the exe, so a crash leaves its stack behind.
        UnhandledException += (_, e) => LogCrash("UI", e.Exception);
        System.AppDomain.CurrentDomain.UnhandledException += (_, e) => LogCrash("Domain", e.ExceptionObject as System.Exception);
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) => LogCrash("Task", e.Exception);
    }

    static void LogCrash(string source, System.Exception? ex)
    {
        try
        {
            System.IO.File.AppendAllText(System.IO.Path.Combine(System.AppContext.BaseDirectory, "crash.log"),
                $"[{System.DateTime.Now:HH:mm:ss}] {source}: {ex}\n\n");
        }
        catch { }
    }
    public static MainWindow? Window { get; private set; }

    /// <summary>The app theme chosen in Settings. Dark is the default, whatever the Windows app mode is.</summary>
    public static ElementTheme Theme { get; set; } = ElementTheme.Default;

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Window = new MainWindow();
        Window.Activate();
    }
}
