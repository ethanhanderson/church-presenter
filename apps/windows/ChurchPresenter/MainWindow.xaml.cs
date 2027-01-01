using ChurchPresenter.Controls;
using ChurchPresenter.Controls.Rendering;
using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using ChurchPresenter.Storage;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace ChurchPresenter;

public sealed partial class MainWindow : Window
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr hWnd);

    readonly LiveState _live = LiveState.Current;
    public LiveState Live => _live;

    readonly CommandKeys _keys;

    /// <summary>The one window, so a page can move to another page by its tag.</summary>
    public static new MainWindow? Current { get; private set; }

    /// <summary>Selects the page with this tag in the navigation: show or edit.</summary>
    public void GoTo(string tag)
    {
        if (Nav.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(i => (string)i.Tag == tag) is { } item) Nav.SelectedItem = item;
    }

    // The Settings sub-page that the next selection of Settings opens, so the frame goes there in one step.
    (Type Page, object? Parameter)? _pendingSettings;

    /// <summary>
    /// Opens a Settings sub-page (Screens, Looks, Stage layouts, Macros) from any page. Ensures: Settings is the selected
    /// navigation item and the frame shows <paramref name="page"/>, also when Settings was already selected and no
    /// selection change comes.
    /// </summary>
    public void OpenSettings(Type page, object? parameter = null)
    {
        if (Nav.SelectedItem == Nav.SettingsItem)
        {
            SettingsNav.Open(ContentFrame, page, parameter);
            return;
        }
        _pendingSettings = (page, parameter);
        Nav.SelectedItem = Nav.SettingsItem;
        // The selection change normally takes the pending page; this covers a NavigationView that raises no event.
        if (_pendingSettings is { } left) { _pendingSettings = null; SettingsNav.Open(ContentFrame, left.Page, left.Parameter); }
    }

    /// <summary>Makes the controls. The library can still be closed then, so nothing here reads it.</summary>
    public MainWindow()
    {
        Current = this;
        InitializeComponent();
        // Apply the Settings theme at startup; without this the app follows the Windows app mode until Settings opens.
        App.ShowTheme(this);
        // The page comes before the title bar: Windows needs a moment before it can change that, and the page fills the wait.
        Controls.Rendering.Performance.Follow(ContentFrame);
        ContentFrame.Navigate(typeof(ShowPage));
        // WinUI asks for a garbage collection when it wants to, and that stops the outputs. With several old pages to clean up, a video
        // then has a gap that a person sees. So each old page goes away by itself, soon after the new one shows.
        var clean = Ui.Pause(400, Controls.Rendering.OutputWindows.CleanUp);
        ContentFrame.Navigated += (_, _) => { clean.Stop(); clean.Start(); };
        ContentFrame.Navigating += (_, _) => Controls.Rendering.OutputWindows.PageChanges();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        _contrast = Microsoft.UI.System.ThemeSettings.CreateForWindowId(AppWindow.Id);
        bool contrast = _contrast.HighContrast;
        var reopen = Ui.Pause(400, ReopenEditor);
        _contrast.Changed += (_, _) => Errors.Guard(() =>
        {
            ShowButtons();
            if (contrast == _contrast.HighContrast) return;
            contrast = _contrast.HighContrast;
            reopen.Stop(); reopen.Start();
        });
        Root.ActualThemeChanged += (_, _) => ShowButtons();
        ShowButtons();
        Root.PreviewKeyDown += OnUndoInSearch;
        // AppWindow sizes are physical pixels: scale the DIP target and keep it inside the work area.
        double scale = GetDpiForWindow(Microsoft.UI.Win32Interop.GetWindowFromWindowId(AppWindow.Id)) / 96.0;
        var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int w = Math.Min((int)(1600 * scale), (int)(work.Width * 0.94));
        int h = Math.Min((int)(960 * scale), (int)(work.Height * 0.94));
        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(work.X + (work.Width - w) / 2, work.Y + (work.Height - h) / 2, w, h));
        if (AppWindow.Presenter is OverlappedPresenter p) { p.PreferredMinimumWidth = Math.Min((int)(1100 * scale), work.Width); p.PreferredMinimumHeight = Math.Min((int)(700 * scale), work.Height); }

        _keys = new(Root, Keys);
        _keys.Attach();
        Activated += (_, e) => { if (e.WindowActivationState != WindowActivationState.Deactivated) Controls.Rendering.VideoDeck.AskAgain(); };
        AppWindow.Closing += OnClosing;
        // A narrow window drops the app name first, so the search box keeps room beside the look and output controls.
        if (Content is FrameworkElement shell) shell.SizeChanged += (_, e) => AppTitleBar.Title = e.NewSize.Width < 1300 ? "" : "ChurchPresenter";
    }

    /// <summary>It tells of a change only while something holds it.</summary>
    readonly Microsoft.UI.System.ThemeSettings _contrast;

    /// <summary>
    /// Gives the minimize, maximize and close buttons the colors of the theme. They are not XAML. Do not set AppWindowTitleBar.PreferredTheme
    /// in a window that draws its own title bar: Windows App SDK 2.7.2 then draws these buttons on another thread at each change of
    /// a Windows color, also of the accent color, and that can end the app in a service (microsoft/WindowsAppSDK issue 7084).
    /// </summary>
    void ShowButtons()
    {
        // In a contrast theme, the buttons get the colors of Windows.
        bool own = !_contrast.HighContrast;
        byte ink = Root.ActualTheme == ElementTheme.Dark ? (byte)255 : (byte)0;
        Windows.UI.Color? Ink(byte alpha) => own ? Windows.UI.Color.FromArgb(alpha, ink, ink, ink) : null;
        var bar = AppWindow.TitleBar;
        (bar.ButtonBackgroundColor, bar.ButtonInactiveBackgroundColor) = (Ink(0), Ink(0));
        (bar.ButtonForegroundColor, bar.ButtonHoverForegroundColor, bar.ButtonPressedForegroundColor, bar.ButtonInactiveForegroundColor) = (Ink(255), Ink(255), Ink(158), Ink(93));
        // The fills that WinUI gives a subtle button.
        (bar.ButtonHoverBackgroundColor, bar.ButtonPressedBackgroundColor) = (Ink(15), Ink(10));
    }

    /// <summary>
    /// Makes the Edit page again after a contrast theme goes on or off. A text box that was made before the change and shows after it, as in
    /// the panel of an object, keeps the old text color in WinUI, whatever its Foreground says. The open documents stay.
    /// </summary>
    void ReopenEditor()
    {
        if (ContentFrame.Content is not EditPage) return;
        // What an open dialog gives back goes to the page that opened it.
        if (Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(Content.XamlRoot).Any(p => p.Child is ContentDialog)) return;
        ContentFrame.Navigate(typeof(EditPage), null, new Microsoft.UI.Xaml.Media.Animation.SuppressNavigationTransitionInfo());
    }

    /// <summary>The keys that work on every page. A key that a macro and a command both have runs the command.</summary>
    KeyAction[] Keys() =>
    [
        KeyAction.For("ClearAll", _live.ClearAll),
        .. _live.Layers.Where(l => l.Command.Length > 0).Select(l => KeyAction.For(l.Command, () => _live.Clear(l.Key))),
        KeyAction.For("ScreensAudience", () => OnGroupClick(AudienceButton, new())),
        KeyAction.For("ScreensStage", () => OnGroupClick(StageButton, new())),
        KeyAction.For("Search", () => Search.Focus(FocusState.Keyboard)),
        KeyAction.For("SampleNext", ShowNextSample),
        .. _live.Macros.Select(m => new KeyAction(m.Shortcut, () => _live.RunShortcut(m.Shortcut))),
    ];

    // ---- Messages ----
    DispatcherTimer? _noteEnds;
    readonly Windows.UI.ViewManagement.UISettings _windows = new();

    void OnNoted(string text) => DispatcherQueue.Post(() => ShowNote(text));

    /// <summary>Shows one line over the page for as long as a person needs to read it, and gives it to a screen reader.</summary>
    void ShowNote(string text)
    {
        NoteText.Text = text;
        NoteBox.OpacityTransition = _windows.AnimationsEnabled ? new ScalarTransition { Duration = TimeSpan.FromMilliseconds(150) } : null;
        NoteBox.Opacity = 1;
        _noteEnds ??= Ui.Pause(2000, () => NoteBox.Opacity = 0);
        _noteEnds.Stop();
        _noteEnds.Interval = TimeSpan.FromMilliseconds(Math.Min(9000, 1800 + 65 * text.Length));
        _noteEnds.Start();
        Speak(text);
    }

    void Speak(string text) => Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(Nav)?.RaiseNotificationEvent(
        Microsoft.UI.Xaml.Automation.Peers.AutomationNotificationKind.Other, Microsoft.UI.Xaml.Automation.Peers.AutomationNotificationProcessing.MostRecent, text, "ChurchPresenterNote");

    readonly Dictionary<InfoBar, string> _barSaid = [];
    /// <summary>A bar speaks for itself when it opens. When its text changes while it is open, this says the new text.</summary>
    void SpeakBar(InfoBar bar, bool wasOpen)
    {
        var text = $"{bar.Title}. {bar.Message}";
        if (wasOpen && _barSaid.GetValueOrDefault(bar) != text) Speak(text);
        _barSaid[bar] = text;
    }

    readonly HashSet<Data.Macro> _watched = [];
    void WatchMacros()
    {
        foreach (var m in _live.Macros.Where(_watched.Add)) m.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(Data.Macro.Shortcut)) _keys.Fill(); };
        _keys.Fill();
    }

    /// <summary>Shows the state of the library and the screens, and follows it. Requires: the library was opened, or cannot be.</summary>
    public void ShowLibrary()
    {
        _live.Macros.CollectionChanged += (_, _) => WatchMacros();
        Shortcuts.Changed += () => { foreach (var l in _live.Layers) l.KeyChanged(); };
        WatchMacros();
        _live.Noted += OnNoted;
        void ShowSearchTip() => ToolTipService.SetToolTip(Search, Shortcuts.Tip("Search songs, verses, media, and commands", "Search"));
        ShowSearchTip();
        Shortcuts.Changed += ShowSearchTip;
        Closed += (_, _) => { _live.Noted -= OnNoted; Shortcuts.Changed -= ShowSearchTip; };
        _live.OutputChanged += UpdateGroupTips;
        _live.OutputChanged += ShowScreensState;
        OutputWindows.Changed += ShowScreensState;
        ShaderSpeed.LeftOut += OnShaderLeftOut;
        _live.CapturesChanged += ShowCaptureState;
        CaptureMenu.Edits += () => OpenSettings(typeof(CapturesSettingsPage));
        Closed += (_, _) => { _live.OutputChanged -= UpdateGroupTips; _live.OutputChanged -= ShowScreensState; OutputWindows.Changed -= ShowScreensState; ShaderSpeed.LeftOut -= OnShaderLeftOut; _live.CapturesChanged -= ShowCaptureState; };
        UpdateGroupTips();
        AppLibrary.StatusChanged += () => DispatcherQueue.Post(ShowLibraryState);
        ShowLibraryState();
        ShowScreensState();
        FollowWorkspace();
        FollowSetup();
        AskSetup();
    }

    /// <summary>Opens the setup, when the library waits for it.</summary>
    void AskSetup()
    {
        if (!Setup.IsWaiting || Content is not FrameworkElement root) return;
        void Ask(object sender, RoutedEventArgs e) { root.Loaded -= Ask; SetupDialog.ShowAsync(root.XamlRoot).Watch(); }
        if (root.IsLoaded) SetupDialog.ShowAsync(root.XamlRoot).Watch(); else root.Loaded += Ask;
    }

    /// <summary>
    /// Shows a badge on the Settings icon while a setup check finds something. It looks again soon after a change that can matter, when a page
    /// closes, and when this window comes back to the front, because a person who plugs in a camera does that somewhere else.
    /// </summary>
    void FollowSetup()
    {
        var look = Ui.Pause(1500, () => SetupChecks.LookAsync().Watch());
        void Soon() { look.Stop(); look.Start(); }
        void Show()
        {
            if (Nav.SettingsItem is not NavigationViewItem item) return;
            int found = SetupChecks.Found.Count;
            item.InfoBadge = found == 0 ? null : new InfoBadge { Style = (Style)Application.Current.Resources["CautionDotInfoBadgeStyle"] };
            var tip = found == 0 ? "Settings" : $"Settings. {found switch { 1 => "1 thing needs", _ => $"{found} things need" }} attention: {string.Join(". ", SetupChecks.Found.Take(4).Select(f => f.Text))}{(found > 4 ? ", and more" : "")}.";
            ToolTipService.SetToolTip(item, tip);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(item, tip);
        }
        SetupChecks.Changed += Show;
        MediaBin.Changed += Soon;
        Shortcuts.Changed += Soon;
        Midi.Changed += Soon;
        Remote.Changed += Soon;
        AppLibrary.StatusChanged += () => DispatcherQueue.Post(Soon);
        _live.PropertyChanged += (_, e) => { if (e.PropertyName is nameof(LiveState.Scenario) or nameof(LiveState.ServiceName)) Soon(); };
        AudioSetup.Current.SoundChanged += Soon;
        OutputWindows.Changed += Soon;
        ContentFrame.Navigated += (_, _) => Soon();
        Activated += (_, e) => { if (e.WindowActivationState != WindowActivationState.Deactivated) Soon(); };
        Closed += (_, _) => { look.Stop(); SetupChecks.Changed -= Show; MediaBin.Changed -= Soon; Shortcuts.Changed -= Soon; Midi.Changed -= Soon; Remote.Changed -= Soon; AudioSetup.Current.SoundChanged -= Soon; OutputWindows.Changed -= Soon; };
        Show();
        Soon();
    }

    // ---- Close ----
    bool _closing, _askingClose;

    /// <summary>
    /// Saves before the window closes. When the disk refuses that, the window stays and asks, or the last changes would be lost
    /// with no word.
    /// </summary>
    async void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_closing) return;
        args.Cancel = true;
        if (_askingClose) return;
        _askingClose = true;
        try
        {
            if (!await LeaveAsync(null)) return;
            _closing = true;
            Close();
        }
        finally { _askingClose = false; }
    }

    /// <summary>
    /// Makes the window ready to close: for good, or for another workspace. Ensures: everything is saved, or the user gave it up. False when the user
    /// wants to stay, and then nothing ended.
    /// </summary>
    async Task<bool> LeaveAsync(Workspace? to)
    {
        // A close of the window asks nothing about the screens. In a switch, the user can think that they go on.
        var (when, verb) = to is null ? ("when you close ChurchPresenter", "close") : ($"when you open “{to.Name}”", "switch");
        await LeaveBox();
        if (LongJobs.Now is { Count: > 0 } jobs)
        {
            var dialog = new ContentDialog
            {
                XamlRoot = Content.XamlRoot, Title = $"{jobs[0]} is not finished", Content = Words($"It stops {when} now, and you must start it again."),
                PrimaryButtonText = $"Stop and {verb}", CloseButtonText = to is null ? "Keep open" : "Stay here", DefaultButton = ContentDialogButton.Close, Style = DialogStyle, RequestedTheme = App.Theme,
            };
            if (await dialog.AskAsync(now: true) != ContentDialogResult.Primary) return false;
            if (!await LongJobs.StopAsync() && to is not null) { await Tell("It still works", $"{LongJobs.Now.FirstOrDefault()} did not stop yet. Try again in a moment."); return false; }
        }
        while (!AppLibrary.SaveNow())
        {
            var dialog = new ContentDialog
            {
                XamlRoot = Content.XamlRoot, Title = "Your last changes are not saved", Content = Words($"{AppLibrary.SaveError}\n\nThose changes are lost {when} now."),
                PrimaryButtonText = "Try again", SecondaryButtonText = $"{Ui.Sentence(verb)} without saving", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Primary, Style = DialogStyle, RequestedTheme = App.Theme,
            };
            var answer = await dialog.AskAsync(now: true);
            if (answer == ContentDialogResult.None) return false;
            if (answer == ContentDialogResult.Secondary) break;
        }
        if (to is not null && _live.IsAnythingOn && !_live.CaptureRuns.Any(r => r.IsRunning))
        {
            var dialog = new ContentDialog
            {
                XamlRoot = Content.XamlRoot, Title = "Something is on the screens", Content = Words($"The screens go blank {when}, and nothing of this workspace plays on."),
                PrimaryButtonText = "Clear and switch", CloseButtonText = "Stay here", DefaultButton = ContentDialogButton.Close, Style = DialogStyle, RequestedTheme = App.Theme,
            };
            if (await dialog.AskAsync(now: true) != ContentDialogResult.Primary) return false;
        }
        if (!await EndCaptures(when, verb, to is not null && _live.IsAnythingOn)) return false;
        if (to is not null) _live.ClearAll();
        return true;
    }

    /// <summary>Asks before the app ends a recording or a stream, and waits until its file is complete. False when the operator wants to stay.</summary>
    async Task<bool> EndCaptures(string when, string verb, bool blanks)
    {
        var runs = _live.CaptureRuns.Where(r => r.IsRunning).ToList();
        if (runs.Count == 0) return true;
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot, Title = runs.Exists(r => r.Settings.IsStream) ? "A stream is live" : "A recording runs",
            Content = Words($"{string.Join(" and ", runs.Select(r => r.Preset.Name))} {(runs.Count == 1 ? "stops" : "stop")} {when}.{(blanks ? " The screens go blank too." : "")}"),
            PrimaryButtonText = $"Stop and {verb}", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close, Style = DialogStyle, RequestedTheme = App.Theme,
        };
        if (await dialog.AskAsync(now: true) != ContentDialogResult.Primary) return false;
        foreach (var r in _live.CaptureRuns.Where(r => r.IsRunning).ToList()) _live.StopCapture(r.Preset);
        for (int i = 0; i < 100 && _live.CaptureRuns.Any(r => r.IsRunning); i++) await Task.Delay(100);
        return true;
    }

    // ---- Recordings and streams ----
    CaptureRun? _badCapture;
    string _troubleRead = "";

    /// <summary>Says on every page that a recording or a stream stopped or has a problem, because nobody in the room can see that.</summary>
    void ShowCaptureState()
    {
        var bad = _live.CaptureRuns.FirstOrDefault(r => r.State == CaptureState.Failed) ?? _live.CaptureRuns.FirstOrDefault(r => r.Trouble.Length > 0);
        if (bad is null) _troubleRead = "";
        bool show = bad is not null && (!bad.IsRunning || bad.Preset.Name + bad.Trouble != _troubleRead);
        _badCapture = bad;
        if (show)
        {
            (CaptureBar.Severity, CaptureBar.Title) = bad!.IsRunning ? (InfoBarSeverity.Warning, $"{bad.Preset.Name} has a problem") : (InfoBarSeverity.Error, $"{bad.Preset.Name} stopped");
            CaptureBar.Message = $"{Ui.Sentence(bad.Trouble)}.{(bad.IsRunning ? bad.Settings.IsStream ? " The app keeps trying." : "" : bad.Settings.IsStream || bad.Place.Length == 0 ? "" : $" The file is in {bad.Settings.Place}.")}";
            CaptureBarButton.Visibility = Ui.Vis(!bad.IsRunning && Captures.All.Contains(bad.Preset));
        }
        if (show) SpeakBar(CaptureBar, CaptureBar.IsOpen);
        if (CaptureBar.IsOpen != show) CaptureBar.IsOpen = show;
        CaptureBar.Visibility = Ui.Vis(show);
    }

    void OnCaptureBarClosed(InfoBar sender, object args)
    {
        if (_badCapture is not { } bad) return;
        _troubleRead = bad.Preset.Name + bad.Trouble;
        _live.ForgetCapture(bad);
        ShowCaptureState();
    }

    void OnCaptureBarAction(object sender, RoutedEventArgs e) { if (_badCapture is { IsRunning: false } bad) _live.StartCapture(bad.Preset); }

    /// <summary>
    /// A name box stores its text when it loses the focus. Ensures: the box that had the focus did that. WinUI raises LostFocus
    /// after the focus moved, so this waits until the waiting events ran.
    /// </summary>
    async Task LeaveBox()
    {
        (Nav.SelectedItem as Control)?.Focus(FocusState.Programmatic);
        var idle = new TaskCompletionSource();
        if (DispatcherQueue.Post(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, idle.SetResult)) await idle.Task;
    }

    // ---- Library state ----
    bool _reportRead;
    string _backupErrorRead = "";

    /// <summary>
    /// Shows the worst library problem there is. One that lasts cannot be closed: a library that is not open, or a save that
    /// fails. What happened at the start can be closed once it is read.
    /// </summary>
    void ShowLibraryState()
    {
        void Say(InfoBarSeverity severity, string title, string message, string? action, bool canClose)
        {
            (LibraryBar.Severity, LibraryBar.Title, LibraryBar.Message, LibraryBar.IsClosable) = (severity, title, message, canClose);
            LibraryBarButton.Content = action;
            LibraryBarButton.Visibility = action is null ? Visibility.Collapsed : Visibility.Visible;
            LibraryBar.Visibility = Visibility.Visible;
            SpeakBar(LibraryBar, LibraryBar.IsOpen);
            LibraryBar.IsOpen = true;
        }
        LibraryBarFolder.Visibility = Ui.Vis(AppLibrary.Store is null && Directory.Exists(AppLibrary.Folder));
        LibraryBarOther.Visibility = Ui.Vis(AppLibrary.Store is null && AppLibrary.Workspace is not null);
        LibraryBarLinks.Visibility = Ui.Vis(AppLibrary.Store is null);
        if (AppLibrary.Store is not { } store) { Say(InfoBarSeverity.Error, AppLibrary.Workspace is { } w ? $"“{w.Name}” did not open" : "Your library did not open", $"{AppLibrary.Problem} The app stays empty until it opens, and saves nothing.", "Try again", false); return; }
        if (AppLibrary.SaveError.Length > 0) { Say(InfoBarSeverity.Error, "Your changes are not saved", $"{AppLibrary.SaveError} The app tries again every few seconds. Do not close it until this message goes away.", "Library settings", false); return; }
        if (AppLibrary.BackupError.Length > 0 && AppLibrary.BackupError != _backupErrorRead) { Say(InfoBarSeverity.Warning, AppLibrary.BackupErrorTitle, $"{AppLibrary.BackupError} The library itself is saved. The app tries again in an hour.", "Library settings", true); return; }
        if (!_reportRead)
        {
            var from = store.Report.RestoredFrom is { } at ? $"The app went back to the backup of {at:MMM d, h:mm tt}. Changes made after that are not in it." : "The app found no backup, so it started a new library.";
            if (store.Report.DamagedCopy is { } copy) { Say(InfoBarSeverity.Warning, "Your library was damaged", $"{from} The damaged file is in {copy}.", "Library settings", true); return; }
            if (store.Report.RestoredFrom is not null) { Say(InfoBarSeverity.Warning, "The library file was gone", from, "Library settings", true); return; }
            if (AppLibrary.Unreadable.Count is > 0 and var n) { Say(InfoBarSeverity.Warning, n == 1 ? "1 item cannot be read" : $"{n} items cannot be read", "They stay in the library, but the app does not show them.", "Library settings", true); return; }
        }
        LibraryBar.IsOpen = false;
        LibraryBar.Visibility = Visibility.Collapsed; // A closed bar still keeps its margin.
    }

    void OnLibraryBarClosed(InfoBar sender, object args) 
    {
        if (AppLibrary.BackupError != _backupErrorRead) _backupErrorRead = AppLibrary.BackupError; else _reportRead = true;
        ShowLibraryState();
    }

    void OnLibraryBarOther(object sender, RoutedEventArgs e) => OpenSettings(typeof(LibrarySettingsPage));
    void OnLibraryBarFolder(object sender, RoutedEventArgs e) => Ask.ShowInExplorer(AppLibrary.Folder);

    void OnLibraryBarAction(object sender, RoutedEventArgs e)
    {
        if (AppLibrary.Store is not null) { OpenSettings(typeof(LibrarySettingsPage)); return; }
        AppLibrary.Retry();
        ShowLibraryState();
    }

    // ---- Screens state ----
    string _screensRead = "";
    string _screensNow = "";

    /// <summary>
    /// Says at once that a screen lost its display, on every page: the operator cannot see that from this window. It goes away when
    /// the display is back. Once closed, it comes again only when another display is gone.
    /// </summary>
    void ShowScreensState()
    {
        var lost = _live.ScreensWithoutDisplay.ToList();
        _screensNow = OutputWindows.Pattern is not null ? "pattern" : string.Join("|", lost.Select(s => s.Key + s.MissingDisplays));
        if (_screensNow.Length == 0) _screensRead = "";
        bool show = _screensNow.Length > 0 && _screensNow != _screensRead;
        if (show && OutputWindows.Pattern is { } p)
        {
            (ScreensBar.Severity, ScreensBar.Title, ScreensBar.IsClosable) = (InfoBarSeverity.Warning, "A test pattern is on", false);
            ScreensBar.Message = $"It covers {(_live.Screens.FirstOrDefault(s => s.Key == p.Screen)?.Name ?? "every screen")}.";
            ScreensBarButton.Content = "Turn off";
        }
        else if (show)
        {
            (ScreensBar.Severity, ScreensBar.Title, ScreensBar.IsClosable) = (InfoBarSeverity.Error, $"{string.Join(" and ", lost.Select(s => s.Name))} lost {(lost.Count == 1 ? "its" : "their")} display", true);
            var gone = lost.SelectMany(s => s.Outputs.Where(o => o.IsMissing).Select(o => o.DisplayName)).Distinct().ToList();
            ScreensBar.Message = $"{string.Join(" and ", gone)} {(gone.Count == 1 ? "is" : "are")} not connected. The picture comes back when the display does.";
            ScreensBarButton.Content = "Screens";
        }
        if (show) SpeakBar(ScreensBar, ScreensBar.IsOpen);
        if (ScreensBar.IsOpen != show) ScreensBar.IsOpen = show;
        ScreensBar.Visibility = Ui.Vis(show);
    }

    void OnScreensBarClosed(InfoBar sender, object args) { _screensRead = _screensNow; ShowScreensState(); }

    void OnScreensBarAction(object sender, RoutedEventArgs e)
    {
        if (OutputWindows.Pattern is not null) OutputWindows.Pattern = null; else OpenSettings(typeof(ScreensSettingsPage));
    }

    // ---- Shaders that are too slow ----
    /// <summary>The code that the bar is about, and those that the operator read about.</summary>
    string _slowCode = "";
    readonly HashSet<string> _slowRead = [];

    /// <summary>An output shows its picture without a shader. The operator must know why, because the preview has no other sign.</summary>
    void OnShaderLeftOut(string code) => DispatcherQueue.Post(() =>
    {
        if (_slowCode == code || _slowRead.Contains(code)) return;
        _slowCode = code;
        var name = ShaderCatalog.NameOf(code);
        ShaderBar.Title = $"{(name.Length > 0 ? name : "A shader")} is too slow for this graphics card";
        ShaderBar.Message = "The screens show everything else. Windows can restart a graphics card that works too long on one picture, and then all screens go dark.";
        ShaderBarButton.Visibility = Ui.Has(name);
        ShaderBar.Visibility = Visibility.Visible;
        ShaderBar.IsOpen = true;
        _live.Announce(ShaderBar.Title);
    });

    void OnShaderBarClosed(InfoBar sender, object args) => CloseShaderBar();

    void OnShaderBarAction(object sender, RoutedEventArgs e)
    {
        var name = ShaderCatalog.NameOf(_slowCode);
        CloseShaderBar();
        if (ShaderCatalog.All.Find(s => s.Name == name) is { } shader) EditPage.Open(shader);
    }

    void CloseShaderBar()
    {
        _slowRead.Add(_slowCode);
        _slowCode = "";
        ShaderBar.IsOpen = false;
        ShaderBar.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// Shows the live look by name and each group's power as a dot: filled when every screen is on, amber with a count
    /// when only some are, a red ring when none are. The text and the automation name carry the same state.
    /// </summary>
    void UpdateGroupTips()
    {
        var look = _live.LiveLookName;
        LookText.Text = look;
        ToolTipService.SetToolTip(LookButton, _live.LiveLook is { } live
            ? $"Look: {live.Name}\n{live.Describe(_live.ScreensIn(ScreenGroup.Audience))}"
            : "Look: Custom\nThe audience screens match no saved look.");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(LookButton, $"Look: {look}");
        var res = Application.Current.Resources;
        foreach (var (b, dot, count, g) in new[] { (AudienceButton, AudienceDot, AudienceCount, ScreenGroup.Audience), (StageButton, StageDot, StageCount, ScreenGroup.Stage) })
        {
            var power = _live.PowerOf(g);
            var all = _live.ScreensIn(g).ToList();
            var lost = _live.ScreensWithoutDisplay.Where(x => x.Group == g).ToList();
            int on = all.Count(x => x.IsEnabled) - lost.Count;
            // A screen with no display sends nothing, so the dot must not say that all is well.
            if (power != GroupPower.Off && lost.Count > 0) power = GroupPower.Some;
            b.IsChecked = power != GroupPower.Off;
            dot.Style = (Style)res[power switch { GroupPower.All => "SignalAllStyle", GroupPower.Some => "SignalSomeStyle", _ => "SignalOffStyle" }];
            count.Text = power == GroupPower.Off ? "Off" : $"{on}/{all.Count}";
            count.Visibility = power == GroupPower.All ? Visibility.Collapsed : Visibility.Visible;
            string state = power switch { GroupPower.All => "every screen on", GroupPower.Some => $"{on} of {all.Count} screens on{string.Concat(lost.Select(x => $", {x.Name}: {x.MissingDisplays} is not connected"))}", _ => "off" };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, $"{g}: {state}");
            ToolTipService.SetToolTip(b, $"{g}: {state}\nClick to turn every {g.ToString().ToLowerInvariant()} screen {(_live.PowerOf(g) == GroupPower.All ? "off" : "on")}.");
        }
    }

    void OnGroupClick(object sender, RoutedEventArgs e)
    {
        if (!Controls.Ui.IsTwice(sender)) _live.Toggle(ReferenceEquals(sender, AudienceButton) ? ScreenGroup.Audience : ScreenGroup.Stage);
        UpdateGroupTips();
    }

    /// <summary>
    /// The looks, the live one checked, then Edit looks. Choosing one switches every audience screen at once. When the
    /// screens match no saved look, a disabled "Custom" line says so, as ProPresenter shows its live look.
    /// </summary>
    void OnLookMenuOpening(object? sender, object e)
    {
        LookMenu.Items.Clear();
        var live = _live.LiveLook;
        if (live is null) LookMenu.Items.Add(new RadioMenuFlyoutItem { Text = "Custom", GroupName = "LiveLook", IsChecked = true, IsEnabled = false });
        foreach (var look in LookPresets.All)
        {
            var item = new RadioMenuFlyoutItem { Text = look.Name, GroupName = "LiveLook", IsChecked = look == live };
            ToolTipService.SetToolTip(item, look.Describe(_live.ScreensIn(ScreenGroup.Audience)));
            var name = look.Name;
            item.Click += (_, _) => _live.ApplyLook(name);
            LookMenu.Items.Add(item);
        }
        LookMenu.Items.Add(new MenuFlyoutSeparator());
        var save = new MenuFlyoutItem { Text = "Save as new look…" };
        save.Click += (_, _) => Ask.Name(LookButton, "Name of the look", "", "Save", name => _live.SaveLook(Library.FreeName(name, LookPresets.All.Select(l => l.Name))));
        LookMenu.Items.Add(save);
        var edit = new MenuFlyoutItem { Text = "Edit looks…" };
        edit.Click += (_, _) => OpenSettings(typeof(LooksSettingsPage));
        LookMenu.Items.Add(edit);
    }

    void OnPaneToggle(TitleBar sender, object args) => Nav.IsPaneOpen = !Nav.IsPaneOpen;

    /// <summary>Settings is already selected on its sub-pages, so a click on it raises no selection change: go back to its first page here.</summary>
    void OnNavItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.IsSettingsInvoked && ContentFrame.CurrentSourcePageType != typeof(SettingsPage))
            ContentFrame.Navigate(typeof(SettingsPage), null, new Microsoft.UI.Xaml.Media.Animation.EntranceNavigationTransitionInfo());
    }

    void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        object? parameter = null;
        Type page = args.IsSettingsSelected ? typeof(SettingsPage) : (args.SelectedItemContainer?.Tag as string) switch
        {
            "edit" => typeof(EditPage),
            _ => typeof(ShowPage),
        };
        if (args.IsSettingsSelected && _pendingSettings is { } pending) { page = pending.Page; parameter = pending.Parameter; }
        _pendingSettings = null;
        if (page == typeof(EditPage) && ContentFrame.CurrentSourcePageType == typeof(ShowPage)) EditPage.OpenShowSelection();
        if (ContentFrame.CurrentSourcePageType != page)
            ContentFrame.Navigate(page, parameter, new Microsoft.UI.Xaml.Media.Animation.EntranceNavigationTransitionInfo());
    }



    void OnUndoKey(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a) 
    {
        if (InTextBox()) return;
        a.Handled = true;
        _live.UndoLast();
    }
    void OnRedoKey(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a)
    {
        if (InTextBox()) return;
        a.Handled = true;
        _live.RedoLast();
    }
    void OnPageKey(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a) { if (Search.Text.Length > 0) CloseSearch(); Nav.SelectedItem = Nav.MenuItems[s.Key - VirtualKey.Number1]; a.Handled = true; }
    void ShowNextSample()
    {
        if (_live.IsAnythingOn) { _live.Announce("The samples replace what is on the screens. Clear all first."); return; }
        int i = Array.IndexOf(LiveState.Scenarios, _live.Scenario);
        _live.Load(LiveState.Scenarios[(i + 1) % LiveState.Scenarios.Length]);
    }

    bool InTextBox() => FocusManager.GetFocusedElement(Content.XamlRoot) is TextBox;

    /// <summary>
    /// Undoes and redoes from an empty search box, as the one that has the focus in a new tab. A text box takes Ctrl+Z and Ctrl+Y before an
    /// accelerator gets them, also when it has nothing to undo. With typing of its own it keeps them.
    /// </summary>
    void OnUndoInSearch(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is not (VirtualKey.Z or VirtualKey.Y) || Ui.HeldModifiers() is not (VirtualKeyModifiers.Control or (VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift))) return;
        if (FocusManager.GetFocusedElement(Content.XamlRoot) is not TextBox { Text.Length: 0, CanUndo: false, CanRedo: false } box || !IsSearch(box)) return;
        e.Handled = true;
        if (e.Key == VirtualKey.Z && Ui.HeldModifiers() == VirtualKeyModifiers.Control) _live.UndoLast(); else _live.RedoLast();
    }

    static bool IsSearch(DependencyObject? o)
    {
        while (o is not (null or AutoSuggestBox)) o = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(o);
        return o is not null;
    }

    void OnSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
        var q = sender.Text.Trim();
        if (q.Length == 0) { sender.ItemsSource = null; return; }
        // The folder tells the songs apart that have the same title, and the line says why a song is here that has another title.
        var found = LibrarySearch.FindSongs(q).Take(30).Select(h => (Hit: new SearchHit(h.Entry.Title)
        {
            Detail = string.Join(" · ", new[] { h.Line.Length > 0 ? $"“{h.Line}”" : "", h.Entry.KindName, SongVersions.Of(h.Entry).Count > 1 ? SongVersions.Label(h.Entry) : h.Entry.Folder, $"add to {_live.ServiceName}" }.Where(t => t.Length > 0)),
            Run = () => { _live.AddToService(h.Entry); _live.Announce($"Added {SongVersions.NameOf(h.Entry)} to the end of the service"); },
        }, h.Rank));
        var all = MediaBin.Items.Select(i => i.IsMissing ? new SearchHit(i.Name) { Detail = "File missing" }
                : new SearchHit(i.Name) { Detail = $"{(i.IsAudio ? "Audio" : "Media")} · play", Run = () => _live.Cue(i.Layer, i.ToCue()) })
            .Concat(new SearchHit[]
            {
                new("Clear all") { Detail = string.Join(" · ", new[] { "Command", Shortcuts.KeyOf("ClearAll") }.Where(t => t.Length > 0)), Run = _live.ClearAll },
                new("Audience output") { Detail = "Command · turn every audience screen on or off", Run = () => OnGroupClick(AudienceButton, new()) },
                new("Stage output") { Detail = "Command · turn every stage screen on or off", Run = () => OnGroupClick(StageButton, new()) },
            })
            .Concat(Captures.All.Select(c => _live.IsCapturing(c) ? new SearchHit($"Stop {c.Name}") { Detail = "Command", Run = () => _live.StopCapture(c) } : new SearchHit($"Start {c.Name}") { Detail = $"Command · {(c.IsStream ? "stream" : "record to a file")}", Run = () => _live.StartCapture(c) }));
        // Enter takes the first result, so a title that starts with the words comes before one that only has them. Settings come after content
        // that fits as well, and a setting that only another word finds comes last.
        var hits = found.Concat(all.Where(x => x.Title.Contains(q, StringComparison.OrdinalIgnoreCase)).Select(x => (Hit: x, Rank: x.Title.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1)))
            .Concat(SettingsNav.Places.Select(p => (Place: p, Rank: p.Fits(q))).Where(x => x.Rank is not null).Select(x => (Hit: new SearchHit(x.Place.Name) { Detail = "Settings", Run = () => OpenSettings(x.Place.Page, x.Place.Part) }, Rank: x.Rank!.Value)))
            .OrderBy(x => x.Rank).Select(x => x.Hit).Take(30).ToList();
        // A typed reference ("jn 3:16", "psalm 23") comes first, with its text, so the operator can check it is the right passage.
        if (Scripture.Match(q, out var verses) is { } passage) hits.Insert(0, SearchHit.ForPassage(passage, verses, _live.PassageAction));
        sender.ItemsSource = hits.Count > 0 ? hits : new List<SearchHit> { new("No results") };
    }

    /// <summary>Enter adds the passage: the highlighted one, or the one the query names. Live, that is type and Enter.</summary>
    void OnSearchSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var hit = args.ChosenSuggestion as SearchHit
            ?? (Scripture.Match(args.QueryText, out var verses) is { } p ? SearchHit.ForPassage(p, verses, _live.PassageAction) : (sender.ItemsSource as List<SearchHit>)?.FirstOrDefault());
        if (hit?.Passage is not null) AddPassage(hit);
        else if (hit?.Run is { } run) { CloseSearch(); run(); }
    }

    /// <summary>Escape gives up the search, so old words do not stay in the box.</summary>
    void OnSearchKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Escape || Search.Text.Length == 0) return;
        e.Handled = true;
        CloseSearch();
    }

    void OnPassageAdd(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is SearchHit hit) AddPassage(hit);
    }

    void OnPassageShow(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is SearchHit hit) AddPassage(hit, showNow: true);
    }

    void AddPassage(SearchHit hit, bool showNow = false)
    {
        _live.AddPassage(hit.Passage!, hit.Verses, showNow);
        CloseSearch();
    }

    /// <summary>What had the focus before the search box. It gets it back, so Ctrl+Z after a search is an undo in the service and the arrows change slides.</summary>
    WeakReference<Control>? _beforeSearch;
    void OnSearchGettingFocus(UIElement sender, GettingFocusEventArgs e)
    {
        for (var d = e.OldFocusedElement; d is not null; d = VisualTreeHelper.GetParent(d)) if (ReferenceEquals(d, Search)) return;
        _beforeSearch = e.OldFocusedElement is Control c ? new(c) : null;
    }

    /// <summary>
    /// The user went on to something else, so the words of the search go. A click on a result, or on a button in it, still belongs to the
    /// search. When another app comes to the front, nothing here gets the focus, and the words stay.
    /// </summary>
    void OnGotFocus(object sender, RoutedEventArgs e)
    {
        if (Search.Text.Length == 0) return;
        for (var d = e.OriginalSource as DependencyObject; d is not null; d = VisualTreeHelper.GetParent(d))
            if (ReferenceEquals(d, Search) || d is ContentControl { Content: SearchHit } or FrameworkElement { Tag: SearchHit }) return;
        ClearSearch();
    }

    void CloseSearch()
    {
        if (_beforeSearch?.TryGetTarget(out var before) == true && before.IsLoaded) before.Focus(FocusState.Programmatic);
        else (ContentFrame.Content as Control)?.Focus(FocusState.Programmatic);
        ClearSearch();
    }

    void ClearSearch()
    {
        Search.Text = "";
        Search.ItemsSource = null;
        Search.IsSuggestionListOpen = false;
    }
}

/// <summary>
/// One search result. A passage result carries its verses and the action that adds them. Another result does what its detail
/// line says when it is chosen.
/// </summary>
public sealed class SearchHit(string title)
{
    public string Title { get; } = title;
    public string Detail { get; init; } = "";
    public Action? Run { get; init; }
    /// <summary>The button text: "Add to Sermon: Grace Upon Grace". Empty when the result has no action.</summary>
    public string Action { get; private init; } = "";
    public string ActionName => $"{Action}: {Title}";
    public string ShowName => $"Show now: {Title}";
    public Passage? Passage { get; private init; }
    public List<Verse> Verses { get; private init; } = [];

    public static SearchHit ForPassage(Passage p, List<Verse> verses, string action) => new($"{Scripture.Reference(p, verses)} · KJV")
    {
        Detail = string.Join(" ", verses.Select(v => v.Text)),
        Action = action,
        Passage = p,
        Verses = verses,
    };

    public override string ToString() => Title;
}
