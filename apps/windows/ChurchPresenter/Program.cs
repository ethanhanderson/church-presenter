using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using ChurchPresenter.Storage;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace ChurchPresenter;

/// <summary>
/// The start of the app. It allows one window: a second start brings the open window to the front and ends. The check
/// comes before any XAML, as Microsoft's single-instance guide says, so the second start never shows a window.
/// </summary>
public static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        // The key names the library folder. Only a start with --data, for development, can thus open beside the user's window.
        var root = LibraryPaths.Resolve(Environment.GetCommandLineArgs()).Root.ToUpperInvariant();
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root)));
        using var shown = new Semaphore(0, int.MaxValue, $"ChurchPresenter shown {key}");
        AppInstance first;
        while (!(first = AppInstance.FindOrRegisterForKey(key)).IsCurrent)
            if (HandOver(first, shown)) return 0;
        first.Activated += (_, _) =>
        {
            if (App.IsClosed) return;
            if (App.Window is not { } window) shown.Release(); // This app is still starting, so its window comes.
            else window.DispatcherQueue.TryEnqueue(() => { if (App.ShowWindow()) shown.Release(); });
        };
        Application.Start(p =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App();
        });
        return 0;
    }

    /// <summary>
    /// Asks the open window to come to the front, and waits until it says it did. Returns false when that app ended
    /// instead: the user closed it and started it again at once, so this one opens the window.
    /// </summary>
    static bool HandOver(AppInstance first, Semaphore shown)
    {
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
