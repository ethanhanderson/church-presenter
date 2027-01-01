using System.Diagnostics;
using System.Runtime.InteropServices;
using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace ChurchPresenter;

/// <summary>
/// The start of the app. It allows one window: a second start brings the open window to the front and ends. The check
/// comes before any XAML, as Microsoft's single-instance guide says, so the second start never shows a window. With
/// --background the app starts for an agent and shows no window until the user starts it.
/// </summary>
public static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        new Thread(OpenFiles) { IsBackground = true }.Start();
        WinRT.ComWrappersSupport.InitializeComWrappers();
        var paths = LibraryPaths.Resolve(Environment.GetCommandLineArgs());
        while (Claim(paths.Root) is { } first)
            // An agent needs only that the app runs, so its start must not bring the window to the front.
            if (args.Contains(App.Background) || HandOver(first, paths.Root)) return 0;
        AppLibrary.OpenEarly(paths);
        AppInstance.GetCurrent().Activated += (_, _) =>
        {
            if (App.IsClosed) return;
            App.WindowAsked = true;
            if (App.Queue is not { } queue) _shown!.Release(); // This app is still starting, so its window comes.
            else queue.TryEnqueue(() => { if (App.ShowWindow()) _shown!.Release(); });
        };
        Application.Start(p =>
        {
            SynchronizationContext.SetSynchronizationContext(new UiContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App();
        });
        return 0;
    }

    /// <summary>Tells a second start of this library that the window came. Each library has its own, as it has its own key.</summary>
    static Semaphore? _shown;
    static Semaphore ShownOf(string root) => new(0, int.MaxValue, $"ChurchPresenter shown {AgentProtocol.KeyOf(root)}");

    /// <summary>
    /// Makes this process the one that has a library folder, in place of the folder that it had before. Two workspaces, or a folder that --data names,
    /// can thus be open side by side. Returns null then. Else it returns the process that has the folder, and nothing changed.
    /// </summary>
    internal static AppInstance? Claim(string root)
    {
        var first = AppInstance.FindOrRegisterForKey(AgentProtocol.KeyOf(root));
        if (!first.IsCurrent) return first;
        var before = _shown;
        _shown = ShownOf(root);
        before?.Dispose();
        return null;
    }

    /// <summary>
    /// Runs the code after an await on the UI thread. An error there does not reach Application.UnhandledException: Windows ends the app
    /// at once, with the screens. This one gives it to the same place as every other error.
    /// </summary>
    sealed class UiContext(DispatcherQueue queue) : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => queue.TryEnqueue(() =>
        {
            try { d(state); }
            catch (Exception e) when (App.Outlives(e)) { }
        });
        public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();
        public override SynchronizationContext CreateCopy() => new UiContext(queue);
    }

    /// <summary>
    /// Opens the program files of the app together. A virus scanner checks a new file when a program opens it for the first time, about
    /// 20 ms for each file. The start needs about 100 of them one after the other, so the first start after an install took 2 seconds
    /// longer. The scanner can check many files at once. When it knows the files, this takes a few milliseconds.
    /// </summary>
    static void OpenFiles()
    {
        try
        {
            Parallel.ForEach(Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll"), new ParallelOptions { MaxDegreeOfParallelism = 16 }, file =>
            {
                try { using var _ = File.OpenHandle(file); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // The start then opens it by itself.
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Asks the open window to come to the front, and waits until it says it did. Returns false when that app ended
    /// instead: the user closed it and started it again at once, so this one opens the window.
    /// </summary>
    internal static bool HandOver(AppInstance first, string root)
    {
        using var shown = ShownOf(root);
        // Windows lets only the program the user started take the front, so this one passes that right on.
        AllowSetForegroundWindow(first.ProcessId);
        var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
        // Not on this thread: it is an STA thread, and must not wait for the call that it made itself.
        try { Task.Run(() => first.RedirectActivationToAsync(activation).AsTask()).Wait(TimeSpan.FromSeconds(5)); }
        catch (AggregateException) { } // The other app ends just now. The wait below sees that.
        try
        {
            using var app = Process.GetProcessById((int)first.ProcessId);
            using var ended = new ManualResetEvent(false) { SafeWaitHandle = new(app.SafeHandle.DangerousGetHandle(), ownsHandle: false) };
            // The app that closes can still be saving, so this wait is longer than a save can take.
            return WaitHandle.WaitAny([shown, ended], TimeSpan.FromSeconds(15)) != 1;
        }
        catch (ArgumentException) { return false; } // No process has this id any more.
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetForegroundWindow(IntPtr window);
}
