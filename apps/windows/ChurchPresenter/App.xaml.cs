using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

using ChurchPresenter.Diagnostics;
using ChurchPresenter.Hosting;
using ChurchPresenter.Services.Output.Displays;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.AppLifecycle;

namespace ChurchPresenter;

/// <summary>
/// WinUI application entry. Dependency injection follows the WinUI MVVM tutorial pattern
/// (<see href="https://learn.microsoft.com/windows/apps/tutorials/winui-mvvm-toolkit/dependency-injection"/>):
/// build an <see cref="IServiceProvider"/> at launch and resolve services from it rather than constructing dependencies in views.
/// </summary>
public partial class App : Application
{
    private Window? _window;
    private AppInstance? _mainInstance;
    private ILogger<App>? _logger;
    private ControlSurfaceLifetime? _controlSurfaces;
    private volatile bool _shuttingDown;
    private int _unexpectedErrorDialogOpen;

    /// <summary>Strongly typed app singleton; use for <c>App.Current.Services</c>-style access from code-behind.</summary>
    public static new App Current => (App)Application.Current;

    /// <summary>Root dependency injection container for this process; assigned at the start of <see cref="OnLaunched"/>.</summary>
    public static IServiceProvider Services { get; private set; } = null!;

    /// <summary>Same provider as <see cref="Services"/>; use when you already hold the <see cref="App"/> instance.</summary>
    public IServiceProvider HostServices => Services;

    public static Window? MainWindow { get; set; }

    public App()
    {
        InitializeComponent();
        UnhandledException += App_UnhandledException;
        AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
        TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
    }

    /// <summary>
    /// Ensures: <see cref="MainWindow"/> is created and activated before long audits; content bootstrap, registries,
    /// and media warmup run async after the shell is shown (W §4.6 steps 1-6, REQ-WIN-015).
    /// Ensures: no display, camera, or media enumeration runs in the <see cref="MainWindow"/> constructor.
    /// Ensures: a second instance redirects activation to the main instance and exits.
    /// </summary>
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Hosting.ShowNavigationDiagnostics.Log("Startup", "OnLaunched");
        Services = AppServices.Build();
        _logger = Services.GetService<ILogger<App>>();
        Hosting.ShowNavigationDiagnostics.Log("Startup", "services built");

        _mainInstance = AppInstance.FindOrRegisterForKey("main");
        if (!_mainInstance.IsCurrent)
        {
            var activatedEventArgs = AppInstance.GetCurrent().GetActivatedEventArgs();
            _ = _mainInstance.RedirectActivationToAsync(activatedEventArgs);
            global::System.Diagnostics.Process.GetCurrentProcess().Kill();
            return;
        }

        BuildMacroHandlersOnce();
        StartRemoteRunLog();
        Services.GetRequiredService<IAppActivationService>()
            .SetPendingPresentationPath(TryGetActivatedPresentationPath(AppInstance.GetCurrent().GetActivatedEventArgs()));

        _mainInstance.Activated += (_, activation) =>
        {
            if (_window?.DispatcherQueue == null)
                return;

            _window.DispatcherQueue.TryEnqueue(() =>
            {
                string? path = TryGetActivatedPresentationPath(activation);
                if (!string.IsNullOrWhiteSpace(path))
                    Services.GetRequiredService<IAppActivationService>().SetPendingPresentationPath(path);

                if (_window is MainWindow mainWindow)
                    mainWindow.NavigateToShowPage();

                _window?.Activate();
                if (!string.IsNullOrWhiteSpace(path))
                    _ = Services.GetRequiredService<ShowViewModel>().OpenPresentationFromPathAsync(path);
            });
        };

        var mainWindow = Services.GetRequiredService<MainWindow>();
        Hosting.ShowNavigationDiagnostics.Log("Startup", "main window built");
        _window = mainWindow;
        MainWindow = mainWindow;
        string? theme = Services.GetService<ISettingsService>()?.Settings?.Theme;
        AppThemeHelper.ApplyToWindow(_window, theme);
        mainWindow.NavigateToShowPage();
        _window.Activate();
        Services.GetRequiredService<IDisplayTopologyWatcher>().Start();
        ScheduleOnboarding(mainWindow);
        _window.Closed += (_, _) => StopAutomationOnShutdown();
        _window.Closed += (_, _) => Services.GetRequiredService<IDisplayTopologyWatcher>().Stop();
        _window.Closed += (_, _) => Services.GetRequiredService<Features.Cloud.CloudLaunchService>().StopAsync().GetAwaiter().GetResult();

        InitializeAudioRouter();
        _ = StartLaunchAutomationAsync();
        _ = LoadDeviceSettingsAsync();
        _ = StartBackgroundContentMaintenanceAsync(mainWindow);
    }

    // The handler registry is deferred (Hosting/DeferredMacroActionHandlerRegistry). Build it once at launch, so a broken handler
    // registration shows in the log at startup and not at the first macro run. A failure never stops the launch; the next use retries.
    private void BuildMacroHandlersOnce()
    {
        try
        {
            _ = Services.GetRequiredService<ChurchPresenter.Services.Automation.Macros.IMacroActionHandlerRegistry>().All;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "The macro action handlers could not be built; macros will fail until this is fixed.");
        }
    }

    // Keeps ended macro runs for the remote API from the first run on (C634). Only the feed is built here, on the UI thread; the MIDI port
    // and the Kestrel host are built off it (StartControlSurfacesAsync). A failure never stops the launch.
    private void StartRemoteRunLog() => RunAutomationStep("remote run log start",
        () => Services.GetRequiredService<ChurchPresenter.Services.Automation.RemoteMacroRunLogFeed>().Start());

    // Stops MIDI input and the remote API, then the event triggers, then cancels running macros and pending prop auto-clears, before
    // other teardown (I163). The order lives in ControlSurfaceLifetime.Stop. When the control surfaces were never built (closed early, or
    // their construction failed), the triggers and the runs still stop here. A failure never blocks shutdown.
    private void StopAutomationOnShutdown()
    {
        _shuttingDown = true;
        ControlSurfaceLifetime? surfaces = Volatile.Read(ref _controlSurfaces);
        if (surfaces is not null)
        {
            surfaces.Stop();
        }
        else
        {
            RunAutomationStep("event trigger stop", () => Services.GetRequiredService<ChurchPresenter.Services.Automation.Macros.IMacroTriggerService>().Dispose());
            RunAutomationStep("macro run cancel", () => Services.GetRequiredService<ChurchPresenter.Services.Automation.Macros.IMacroAutomationService>().CancelAll());
        }

        RunAutomationStep("remote run log stop", () => Services.GetRequiredService<ChurchPresenter.Services.Automation.RemoteMacroRunLogFeed>().Dispose());
    }

    // Logs the exception type only: a message could hold request or file data.
    private void RunAutomationStep(string step, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _logger?.LogWarning("Macro automation step failed: {Step} ({ErrorType}).", step, ex.GetType().Name);
        }
    }

    /// <summary>
    /// Loads the screen configuration, then starts the run-on-startup macros once for this launch.
    /// Ensures: the macros start after settings and the layer stack load, never per navigation; a failure is logged and never stops the launch (C806).
    /// Ensures: the macro media id snapshot is refreshed before the macros start (C817); a refresh failure is logged and the macros still start.
    /// Ensures: MIDI input and the remote API start after the trigger service, off the UI thread (C634, C809); neither blocks or stops the launch.
    /// </summary>
    private async Task StartLaunchAutomationAsync()
    {
        await LoadScreenConfigurationAsync().ConfigureAwait(false);
        await RefreshMacroMediaReferencesAsync().ConfigureAwait(false);
        try
        {
            await Services.GetRequiredService<ChurchPresenter.Services.Automation.Macros.IMacroTriggerService>()
                .StartAsync(CancellationToken.None).ConfigureAwait(false);
            _logger?.LogInformation("Startup macros and event triggers started.");
            ControlSurfaceLifetime.Trace("event triggers started");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogWarning(ex, "Startup macros could not be started; the app continues without them.");
        }

        await StartControlSurfacesAsync().ConfigureAwait(false);
    }

    // MIDI input and the remote API are built and started after the macro engine is ready, off the UI thread (C634, C809). A close that
    // came first stops them at once. A failure never stops the launch.
    private async Task StartControlSurfacesAsync()
    {
        try
        {
            await Task.Run(() =>
            {
                ControlSurfaceLifetime surfaces = Services.GetRequiredService<ControlSurfaceLifetime>();
                Volatile.Write(ref _controlSurfaces, surfaces);
                if (!_shuttingDown)
                    return surfaces.StartAsync();

                surfaces.Stop();
                return Task.CompletedTask;
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning("Remote API and MIDI input could not be started ({ErrorType}); the app continues without them.", ex.GetType().Name);
            ControlSurfaceLifetime.Trace("control surfaces failed (" + ex.GetType().Name + ")");
        }
    }

    // Fills the media item ids that the macro validator checks against (C817). A failure leaves the snapshot empty (warnings only).
    private async Task RefreshMacroMediaReferencesAsync()
    {
        try
        {
            await Services.GetRequiredService<ChurchPresenter.Services.Automation.IMacroReferenceRefresh>()
                .RefreshMediaAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogWarning(ex, "Macro media references could not be refreshed; media checks warn until the next refresh.");
        }
    }

    /// <summary>
    /// Loads settings, then seeds or loads the configured output screens.
    /// Ensures: a failure is logged and the screens load lazily on first read; it never stops the launch (I147).
    /// </summary>
    private async Task LoadScreenConfigurationAsync()
    {
        try
        {
            await Services.GetRequiredService<ISettingsService>().LoadAsync().ConfigureAwait(false);

            // The layer stack service reads only what is loaded when it is built, so reload it once after the shared config loads (C742).
            await Services.GetRequiredService<ChurchPresenter.Backend.Layers.ILayerStackService>()
                .ReloadAsync(CancellationToken.None).ConfigureAwait(false);
            await LoadAudioRoutingAsync().ConfigureAwait(false);
            await Services.GetRequiredService<ChurchPresenter.Services.Output.Screens.IScreenConfigurationService>()
                .LoadAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogWarning(ex, "Screen configuration could not be loaded; screens load on first use.");
        }
    }

    /// <summary>
    /// Hooks the audio router to the routing and device services before either loads (I180).
    /// Ensures: a failure is logged and playback keeps the default routing; it never stops the launch.
    /// </summary>
    private void InitializeAudioRouter()
    {
        try
        {
            ChurchPresenter.Adapters.Media.Pipeline.AudioOutputRouter.Initialize(
                Services.GetRequiredService<ChurchPresenter.Services.Audio.IAudioRoutingService>(),
                Services.GetRequiredService<ChurchPresenter.Services.Media.IAudioOutputSettingsService>(),
                (ILogger?)_logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogWarning(ex, "Audio routing could not be hooked to the media players; playback uses the default routing.");
        }
    }

    /// <summary>
    /// Loads the audio routing once the shared config has loaded, then applies it to the live players.
    /// Ensures: a failure is logged and the default routing runs; it never stops the launch.
    /// </summary>
    private async Task LoadAudioRoutingAsync()
    {
        try
        {
            await Services.GetRequiredService<ChurchPresenter.Services.Audio.IAudioRoutingService>()
                .LoadAsync(CancellationToken.None).ConfigureAwait(false);
            ChurchPresenter.Adapters.Media.Pipeline.AudioOutputRouter.ApplyToAll();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogWarning(ex, "Audio routing could not be loaded; the default routing runs.");
        }
    }

    /// <summary>
    /// Loads the machine-local audio and video input choices.
    /// Ensures: a failure is logged and playback keeps the Windows default device; it never stops the launch (I144).
    /// </summary>
    private async Task LoadDeviceSettingsAsync()
    {
        try
        {
            await Services.GetRequiredService<ChurchPresenter.Services.Media.IAudioOutputSettingsService>()
                .LoadAsync(CancellationToken.None).ConfigureAwait(false);
            ChurchPresenter.Adapters.Media.Pipeline.AudioOutputRouter.ApplyToAll();
            await Services.GetRequiredService<ChurchPresenter.Services.Media.IVideoInputSettingsService>()
                .LoadAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogWarning(ex, "Device settings could not be loaded; using the Windows default devices.");
        }
    }

    /// <summary>
    /// Opens the setup dialog when the first-run rule says so, once the window content has a <see cref="XamlRoot"/>.
    /// Ensures: window activation and content maintenance do not wait for the dialog (I142).
    /// </summary>
    private void ScheduleOnboarding(Window window)
    {
        if (window.Content is not FrameworkElement root)
            return;

        void ShowWhenReady()
        {
            if (root.XamlRoot is { } xamlRoot)
                _ = Services.GetRequiredService<Features.Onboarding.OnboardingLauncher>().ShowIfNeededAsync(xamlRoot);
        }

        if (root.IsLoaded)
        {
            ShowWhenReady();
            return;
        }

        void OnRootLoaded(object sender, RoutedEventArgs e)
        {
            root.Loaded -= OnRootLoaded;
            ShowWhenReady();
        }

        root.Loaded += OnRootLoaded;
    }

    private async Task StartBackgroundContentMaintenanceAsync(MainWindow mainWindow)
    {
        try
        {
            var maintenance = Services.GetRequiredService<IContentStartupMaintenanceService>();
            maintenance.Changed += (_, _) =>
            {
                if (mainWindow.DispatcherQueue == null)
                    return;

                mainWindow.DispatcherQueue.TryEnqueue(() =>
                {
                    string? updatedTheme = Services.GetService<ISettingsService>()?.Settings?.Theme;
                    AppThemeHelper.ApplyToWindow(mainWindow, updatedTheme);
                });
            };

            await maintenance.StartAsync().ConfigureAwait(false);

            // Catalog + workspace selection are now loaded, so warm slide-action media for the selected
            // presentation/playlist first, then the rest of the media-drawer library in the background.
            Services.GetRequiredService<IMediaStartupWarmupService>().QueueStartupWarmup();

            // Cloud sync starts last, off the critical path; a failure leaves the app on local files.
            _ = Services.GetRequiredService<Features.Cloud.CloudLaunchService>().StartAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogWarning(ex, "Startup content maintenance could not complete; continuing with the current content state.");
        }
    }

    /// <summary>
    /// When env <c>CHURCH_PRESENTER_DEBUG_THROW=1</c> is set, the exception is left unhandled
    /// (<see cref="Microsoft.UI.Xaml.UnhandledExceptionEventArgs.Handled"/> false) after logging so Visual Studio
    /// can break according to its exception settings. The default Debug experience keeps recoverable UI-thread
    /// exceptions handled so the app does not stop at this method for every reported error.
    /// </summary>
    private void App_UnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        ReportUnexpectedException("UI thread", e.Exception, canRecover: true);

        e.Handled = !ShouldLeaveUnhandledUiExceptionUnhandledForDebugging();
    }

    private static bool ShouldLeaveUnhandledUiExceptionUnhandledForDebugging()
    {
        if (string.Equals(Environment.GetEnvironmentVariable("CHURCH_PRESENTER_DEBUG_THROW"), "1", StringComparison.OrdinalIgnoreCase))
            return true;

#if DEBUG
        // In Debug builds, always leave UI-thread exceptions unhandled so Visual Studio
        // can break on them via Exception Settings → Common Language Runtime Exceptions.
        // Run with F5 (not Ctrl+F5) to take advantage of this.
        return true;
#else
        return false;
#endif
    }

    private void CurrentDomain_UnhandledException(object? sender, System.UnhandledExceptionEventArgs e)
    {
        var exception = e.ExceptionObject as Exception
            ?? new InvalidOperationException(e.ExceptionObject?.ToString() ?? "Unknown unhandled exception.");
        ReportUnexpectedException("AppDomain", exception, canRecover: false);
    }

    private void TaskScheduler_UnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        ReportUnexpectedException("TaskScheduler", e.Exception, canRecover: true);
        e.SetObserved();
    }

    private void ReportUnexpectedException(string source, Exception exception, bool canRecover)
    {
        try
        {
            Hosting.ShowNavigationDiagnostics.LogCrash(source, exception);
        }
        catch
        {
            // Best effort only.
        }

        try
        {
            _logger?.LogError(exception, "Unhandled exception from {Source}. Recoverable: {CanRecover}", source, canRecover);
            if (exception is COMException com)
                _logger?.LogError("COM HRESULT=0x{HResult:X8}", unchecked((uint)com.HResult));
        }
        catch
        {
            // Best effort only.
        }

        try
        {
            Debug.WriteLine($"Unhandled exception from {source}:{Environment.NewLine}{exception}");
        }
        catch
        {
            // Best effort only.
        }

        TryReportStatusMessage(exception, canRecover);
        _ = ShowUnexpectedErrorDialogAsync(source, exception, canRecover);
    }

    private void TryReportStatusMessage(Exception exception, bool canRecover)
    {
        var dispatcher = _window?.DispatcherQueue;
        if (dispatcher == null)
            return;

        dispatcher.TryEnqueue(() =>
        {
            try
            {
                if (Services.GetService<IShellNavigationCoordinator>() is { IsOnShow: false })
                    return;

                if (Services.GetService<ShowViewModel>() is not ShowViewModel show)
                    return;

                // Quiet status only: ShowUnexpectedErrorDialogAsync already asks the operator to act, so no status icon (I175).
                show.StatusMessage = UnexpectedExceptionFormatting.FormatStatusMessage(exception, canRecover);
            }
            catch
            {
                // Show deck may be tearing down during shell navigation.
            }
        });
    }

    private Task ShowUnexpectedErrorDialogAsync(string source, Exception exception, bool canRecover)
    {
        var dispatcher = _window?.DispatcherQueue ?? DispatcherQueue.GetForCurrentThread();
        if (dispatcher == null)
            return Task.CompletedTask;

        var dialogText = BuildUnexpectedErrorMessage(source, exception, canRecover);
        var tcs = new TaskCompletionSource();
        if (!dispatcher.TryEnqueue(async () =>
            {
                if (Interlocked.Exchange(ref _unexpectedErrorDialogOpen, 1) == 1)
                {
                    tcs.TrySetResult();
                    return;
                }

                try
                {
                    if (_window?.Content is not FrameworkElement root || root.XamlRoot == null)
                    {
                        tcs.TrySetResult();
                        return;
                    }

                    var dialog = new ContentDialog
                    {
                        Title = canRecover ? "Unexpected error handled" : "Unexpected error",
                        Content = dialogText,
                        CloseButtonText = "Close",
                        DefaultButton = ContentDialogButton.Close,
                        XamlRoot = root.XamlRoot,
                    };

                    await dialog.ShowAsync();
                }
                catch (Exception dialogException)
                {
                    try
                    {
                        _logger?.LogError(dialogException, "Failed to show unexpected error dialog.");
                    }
                    catch
                    {
                        // Best effort only.
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref _unexpectedErrorDialogOpen, 0);
                    tcs.TrySetResult();
                }
            }))
        {
            tcs.TrySetResult();
        }

        return tcs.Task;
    }

    private static string BuildUnexpectedErrorMessage(string source, Exception exception, bool canRecover)
    {
        var builder = new StringBuilder();
        builder.AppendLine(canRecover
            ? "The last action hit an unexpected error, but the app kept running."
            : "The app hit an unexpected error and may need to be restarted.");
        builder.AppendLine();
        builder.Append("Source: ").AppendLine(source);
        builder.Append("Type: ").AppendLine(exception.GetType().FullName);
        builder.Append("Message: ").AppendLine(UnexpectedExceptionFormatting.GetDisplayMessage(exception));

        if (exception is AggregateException aggregate)
        {
            foreach (Exception inner in aggregate.Flatten().InnerExceptions)
            {
                if (!string.IsNullOrWhiteSpace(inner.Message))
                    builder.Append("Inner: ").AppendLine($"{inner.GetType().Name}: {inner.Message}");
            }
        }
        else if (exception.InnerException?.Message is { Length: > 0 } innerMessage)
        {
            builder.Append("Inner: ").AppendLine(innerMessage);
        }

        var stack = exception.StackTrace;
        if (!string.IsNullOrWhiteSpace(stack))
        {
            var lines = stack.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
            var take = Math.Min(lines.Length, 12);
            builder.AppendLine();
            builder.AppendLine("Stack (first lines):");
            for (var i = 0; i < take; i++)
                builder.AppendLine(lines[i].TrimEnd());
        }

        return builder.ToString();
    }

    private static string? TryGetActivatedPresentationPath(AppActivationArguments? activation)
    {
        if (activation?.Kind != ExtendedActivationKind.File)
            return null;

        if (activation.Data is not Windows.ApplicationModel.Activation.IFileActivatedEventArgs fileActivation)
            return null;

        return fileActivation.Files
            .OfType<Windows.Storage.IStorageFile>()
            .Select(static file => file.Path)
            .FirstOrDefault(static path =>
                !string.IsNullOrWhiteSpace(path)
                && string.Equals(Path.GetExtension(path), ".cpres", StringComparison.OrdinalIgnoreCase));
    }
}