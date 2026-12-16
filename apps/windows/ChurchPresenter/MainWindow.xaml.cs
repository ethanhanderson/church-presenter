using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using ChurchPresenter.Adapters.Rendering.Pipeline;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Hosting;
using ChurchPresenter.Interop;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter;

public sealed partial class MainWindow : Window
{
    /// <summary>App-lifetime canonical render anchor (for compositor resolution from preview mirrors).</summary>
    internal Panel RenderAnchorPanel => ProgramRenderAnchor;

    private readonly ShowViewModel _show;
    private readonly INavigationService _navigation;
    private readonly IShellNavigationCoordinator _shellNav;
    private bool _audienceTitleToggleSync;
    private bool _stageTitleToggleSync;
    private bool _mediaPanelToggleSync;
    private readonly List<Frame> _frameNavSubscribed = new();
    private readonly DispatcherQueueTimer _frameAttachDebounceTimer;

    /// <summary>Current top-level page in the content frame for diagnostics.</summary>
    internal string? CurrentContentPageTypeName => _navigation.CurrentPage?.GetType().Name;

    public MainWindow(
        ShowViewModel show,
        INavigationService navigation,
        IShellNavigationCoordinator shellNavigation,
        IProgramRenderService renderService)
    {
        InitializeComponent();

        _show = show ?? throw new ArgumentNullException(nameof(show));
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        _shellNav = shellNavigation ?? throw new ArgumentNullException(nameof(shellNavigation));
        // The title bar icon shows the Looks slot; each issue shows only where its action happened (I175).
        LooksAlert.Slot = _show.Alerts.Looks;
        ArgumentNullException.ThrowIfNull(renderService);
        ContentFrame.CacheSize = 8;
        _navigation.Initialize(ContentFrame);

        // Bind the app-lifetime render service to the always-composing shell anchor. Every logical output
        // screen's single canonical render lives here (never on a page); pages only host passive surface
        // mirrors of it.
        renderService.Initialize(ProgramRenderAnchor);

        _navigation.Navigated += NavigationService_Navigated;
        _show.PropertyChanged += ShowViewModel_PropertyChanged;

        if (AppWindowTitleBar.IsCustomizationSupported())
        {
            ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);
            // Match system caption button height to the tall title bar (see AppWindowTitleBar.PreferredHeightOption).
            AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        }

        if (AppWindow.Presenter is OverlappedPresenter overlapped)
            overlapped.Maximize();
        else
        {
            var created = OverlappedPresenter.Create();
            AppWindow.SetPresenter(created);
            created.Maximize();
        }

        AttachMinimumSize();

        Closed += MainWindow_Closed;
        AppWindow.Closing += AppWindow_Closing;
        ContentFrame.Navigated += ContentFrame_Navigated;
        ContentFrame.NavigationFailed += ContentFrame_NavigationFailed;
        ContentFrame.LayoutUpdated += ContentFrame_LayoutUpdated;

        var dq = DispatcherQueue.GetForCurrentThread()
            ?? throw new InvalidOperationException("DispatcherQueue is required for the main window.");
        _frameAttachDebounceTimer = dq.CreateTimer();
        _frameAttachDebounceTimer.Interval = TimeSpan.FromMilliseconds(120);
        _frameAttachDebounceTimer.IsRepeating = false;
        _frameAttachDebounceTimer.Tick += (_, _) =>
        {
            AttachFrameNavigatedHandlers();
            UpdateTitleBarBackButton();
        };

        _shellNav.AttachSelectorBar(AppPageSelectorBar);
        _shellNav.SyncSelectorBar();
        AttachLooksTitleButton();
        SyncAudienceTitleToggle();
        SyncStageTitleToggle();
        UpdatePresentationWorkspaceSelectorItems();
    }

    private bool _authoringFlushOnCloseCompleted;

    /// <summary>
    /// When set and it returns true, a close attempt is refused before the save-on-exit flush starts. The required setup dialog
    /// sets it while it is open (I142), so a refused close never marks the flush as done.
    /// </summary>
    internal Func<bool>? CloseGuard { get; set; }

    private void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (CloseGuard?.Invoke() == true)
        {
            args.Cancel = true;
            return;
        }

        if (_authoringFlushOnCloseCompleted)
            return;

        args.Cancel = true;
        _ = FlushAuthoringWorkspaceAndCloseAsync();
    }

    private async Task FlushAuthoringWorkspaceAndCloseAsync()
    {
        try
        {
            await FlushAuthoringWorkspaceAsync().ConfigureAwait(true);
        }
        catch
        {
            // Best-effort flush on app exit.
        }

        _authoringFlushOnCloseCompleted = true;
        AppWindow.Closing -= AppWindow_Closing;
        Close();
    }

    private async Task FlushAuthoringWorkspaceAsync()
    {
        switch (_navigation.CurrentPage)
        {
            case Features.Editor.Shells.IEditorShellPage shellPage:
                await shellPage.ViewModel.FlushPendingSaveAsync().ConfigureAwait(true);
                break;
            case ReflowPage reflowPage:
                await reflowPage.ViewModel.FlushPendingSaveAsync().ConfigureAwait(true);
                break;
        }
    }

    /// <summary>
    /// Ensures (W §4.6 step 7): host layout is persisted to <c>MachineState/</c>, dirty authoring is flushed
    /// (done earlier in <see cref="AppWindow_Closing"/>), native players are released, and the command-bus executor stops.
    /// Gap: C523 (only handlers are unhooked here; layout persist, player release, and bus stop are missing).
    /// </summary>
    private void MainWindow_Closed(object sender, Microsoft.UI.Xaml.WindowEventArgs args)
    {
        App.MainWindow = null;
        _show.PropertyChanged -= ShowViewModel_PropertyChanged;
        if (_looksRouting is not null)
            _looksRouting.Changed -= LooksRouting_Changed;
        _navigation.Navigated -= NavigationService_Navigated;
        ContentFrame.LayoutUpdated -= ContentFrame_LayoutUpdated;
        _frameAttachDebounceTimer.Stop();
        DetachFrameNavigatedHandlers();
    }

    private void ContentFrame_NavigationFailed(object sender, NavigationFailedEventArgs e)
    {
        e.Handled = true;
    }

    private void ContentFrame_Navigated(object sender, NavigationEventArgs e)
    {
        // Frame-specific wiring (nested-frame back handlers, back button). Chrome updates also run from
        // NavigationService_Navigated for pages that complete navigation through the service.
        AttachFrameNavigatedHandlers();
        ScheduleFrameAttachDebounced();
    }

    private void NavigationService_Navigated(object? sender, EventArgs e)
    {
        // The shared config loads after the window attaches and raises no Changed event, so the title text resyncs here.
        SyncLooksTitleButton();
        ApplyPostNavigationChromeUpdate();
    }

    private void ApplyPostNavigationChromeUpdate()
    {
        _show.NotifyAudienceOutputChanged();
        _show.NotifyStageOutputChanged();
        SyncAudienceTitleToggle();
        SyncStageTitleToggle();
        UpdateShowSpecificControls();
        UpdateTitleBarBackButton();
    }

    private void ContentFrame_LayoutUpdated(object? sender, object e) =>
        ScheduleFrameAttachDebounced();

    private void ScheduleFrameAttachDebounced()
    {
        _frameAttachDebounceTimer.Stop();
        _frameAttachDebounceTimer.Start();
    }

    private void FrameNavigatedHandler(object sender, NavigationEventArgs e)
    {
        UpdateTitleBarBackButton();
        ScheduleFrameAttachDebounced();
    }

    private void AttachFrameNavigatedHandlers()
    {
        DetachFrameNavigatedHandlers();
        foreach (var frame in ShellNavigation.FrameBack.EnumerateAllFrames(ContentFrame))
        {
            frame.Navigated += FrameNavigatedHandler;
            _frameNavSubscribed.Add(frame);
        }
    }

    private void DetachFrameNavigatedHandlers()
    {
        foreach (var f in _frameNavSubscribed)
            f.Navigated -= FrameNavigatedHandler;
        _frameNavSubscribed.Clear();
    }

    private void UpdateTitleBarBackButton() =>
        AppTitleBar.IsBackButtonEnabled = ShellNavigation.FrameBack.HasAnyFrameCanGoBack(ContentFrame);

    private void AppTitleBar_BackRequested(TitleBar sender, object args) =>
        ShellNavigation.FrameBack.TryGoBackDeepest(ContentFrame);

    private async void ShowViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShowViewModel.AudienceOutputEnabled))
            SyncAudienceTitleToggle();
        else if (e.PropertyName == nameof(ShowViewModel.StageOutputEnabled))
            SyncStageTitleToggle();
        else if (e.PropertyName == nameof(ShowViewModel.MediaPanelOpen))
            SyncMediaPanelToggleButton();
        else if (e.PropertyName == nameof(ShowViewModel.CanUsePresentationWorkspace))
        {
            UpdatePresentationWorkspaceSelectorItems();
            await _shellNav.LeavePresentationWorkspaceIfUnavailableAsync();
        }
    }

    private void SyncAudienceTitleToggle()
    {
        _audienceTitleToggleSync = true;
        try
        {
            AudienceTitleToggle.IsOn = _show.AudienceOutputEnabled;
        }
        finally
        {
            _audienceTitleToggleSync = false;
        }
    }

    private void SyncStageTitleToggle()
    {
        _stageTitleToggleSync = true;
        try
        {
            StageTitleToggle.IsOn = _show.StageOutputEnabled;
        }
        finally
        {
            _stageTitleToggleSync = false;
        }
    }

    /// <summary>Returns keyboard focus to the shell and, when showing the Show page, restores its keyboard surface focus.</summary>
    public void RestoreForegroundFocus()
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        NativeWindowInterop.SetForegroundWindow(hwnd);

        if (_navigation.CurrentPage is ShowPage showPage)
            showPage.RestoreKeyboardFocus();
        else
            ContentFrame.Focus(FocusState.Programmatic);
    }

    private async void AudienceTitleToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_audienceTitleToggleSync)
            return;
        if (sender is ToggleSwitch sw)
        {
            await _show.SetAudienceEnabledAsync(sw.IsOn);
            RestoreForegroundFocus();
        }
    }

    // ── Looks title-bar flyout ────────────────────────────────────────────────

    private IOutputRoutingService? _looksRouting;

    private void AttachLooksTitleButton()
    {
        _looksRouting = App.Services.GetService<IOutputRoutingService>();
        if (_looksRouting is null)
        {
            LooksTitleButton.IsEnabled = false;
            return;
        }

        _looksRouting.Changed += LooksRouting_Changed;
        SyncLooksTitleButton();
    }

    private void LooksRouting_Changed(object? sender, EventArgs e) =>
        _ = DispatcherQueue.TryEnqueue(SyncLooksTitleButton);

    private void SyncLooksTitleButton()
    {
        if (_looksRouting is null)
            return;

        LooksTitleText.Text = _looksRouting.ActiveLook.Name;
        AutomationProperties.SetName(LooksTitleButton, $"Looks, live: {_looksRouting.ActiveLook.Name}");
    }

    private void LooksFlyout_Opening(object? sender, object e)
    {
        LooksFlyout.Items.Clear();
        if (_looksRouting is null)
            return;

        SyncLooksTitleButton();

        foreach (OutputLookDefinition look in _looksRouting.Looks)
            LooksFlyout.Items.Add(CreateLookFlyoutItem(look, look.Id == _looksRouting.ActiveLookId));

        LooksFlyout.Items.Add(new MenuFlyoutSeparator());
        LooksFlyout.Items.Add(CreateLooksLinkItem("Edit looks…", "LooksFlyoutEdit", typeof(Views.SettingsLooksPage)));
        LooksFlyout.Items.Add(CreateLooksLinkItem("Configure screens…", "LooksFlyoutScreens", typeof(Views.SettingsScreensPage)));
    }

    private RadioMenuFlyoutItem CreateLookFlyoutItem(OutputLookDefinition look, bool isLive)
    {
        var item = new RadioMenuFlyoutItem
        {
            Text = look.Name,
            GroupName = "LooksFlyoutLooks",
            IsChecked = isLive,
            Tag = look.Id,
        };
        AutomationProperties.SetAutomationId(item, $"LooksFlyoutItem_{look.Id}");
        item.Click += LooksFlyoutItem_Click;
        return item;
    }

    // No icon: a menu that mixes radio items with icon items reserves both a check column and an icon column, which
    // pushes every Look name far to the right (WinUI Gallery's radio menus use text-only items).
    private MenuFlyoutItem CreateLooksLinkItem(string text, string automationId, Type detailPage)
    {
        var item = new MenuFlyoutItem { Text = text };
        AutomationProperties.SetAutomationId(item, automationId);
        item.Click += (_, _) => OpenSettingsAt(detailPage);
        return item;
    }

    private async void LooksFlyoutItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioMenuFlyoutItem { Tag: string lookId })
            return;

        try
        {
            ICueDispatcher? cues = App.Services.GetService<ICueDispatcher>();
            if (cues is not null)
                _ = await cues.SetLookAsync(lookId);

            _show.ClearAlert(OperatorAlertArea.Looks);
        }
        catch (Exception exception)
        {
            _show.ReportAlert(OperatorAlertArea.Looks, OperatorAlert.Failure($"Could not switch the Look: {exception.Message}"));
        }
    }

    private void OpenSettingsAt(Type detailPage)
    {
        if (_navigation.CurrentPage is Views.SettingsPage settings)
        {
            settings.OpenDetail(detailPage);
            return;
        }

        Views.SettingsPage.PendingDetailPage = detailPage;
        _ = _shellNav.TryNavigateTo(ShellNavigation.Route.Settings.Tag);
    }

    private void SearchTitleButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_shellNav.IsOnShow)
            _shellNav.TryNavigateTo(ShellNavigation.Route.Show.Tag);

        if (_navigation.CurrentPage is ShowPage showPage)
            showPage.FocusSourcesSearch();
    }

    private async void StageTitleToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_stageTitleToggleSync)
            return;
        if (sender is ToggleSwitch sw)
        {
            await _show.SetStageEnabledAsync(sw.IsOn);
            RestoreForegroundFocus();
        }
    }

    public void NavigateToShowPage() =>
        _shellNav.TryNavigateTo(ShellNavigation.Route.Show.Tag);

    public void NavigateToEditorPage()
    {
        if (!_shellNav.CanNavigateToPresentationWorkspace(ShellNavigation.Route.Editor.Tag))
            return;

        _shellNav.TryNavigateTo(ShellNavigation.Route.Editor.Tag);
    }

    public void NavigateToReflowPage()
    {
        if (!_shellNav.CanNavigateToPresentationWorkspace(ShellNavigation.Route.Reflow.Tag))
            return;

        _shellNav.TryNavigateTo(ShellNavigation.Route.Reflow.Tag);
    }

    public void NavigateToThemeLibraryPage() =>
        _shellNav.TryNavigateTo(ShellNavigation.Route.ThemeLibrary.Tag);

    private async void AppPageSelectorBar_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (!await _shellNav.HandleSelectorBarSelectionChangedAsync(sender))
            return;

        UpdateShowSpecificControls();
    }

    private void UpdateShowSpecificControls()
    {
        var isShow = _shellNav.IsOnShow;
        MediaPanelToggleButton.Visibility = isShow ? Visibility.Visible : Visibility.Collapsed;
        UpdatePresentationWorkspaceSelectorItems();
        if (isShow)
        {
            SyncMediaPanelToggleButton();
            SyncLooksTitleButton();
        }
    }

    private void UpdatePresentationWorkspaceSelectorItems()
    {
        var canUsePresentationWorkspace = _show.CanUsePresentationWorkspace;
        EditorSelectorItem.IsEnabled = canUsePresentationWorkspace;
        ReflowSelectorItem.IsEnabled = canUsePresentationWorkspace;

        var tooltip = canUsePresentationWorkspace
            ? "Open the selected Show presentation."
            : "Open a presentation from Show to enable this workspace.";
        ToolTipService.SetToolTip(EditorSelectorItem, tooltip);
        ToolTipService.SetToolTip(ReflowSelectorItem, tooltip);
    }

    private void SyncMediaPanelToggleButton()
    {
        if (MediaPanelToggleButton == null)
            return;

        _mediaPanelToggleSync = true;
        try
        {
            MediaPanelToggleButton.IsChecked = _show.MediaPanelOpen;
        }
        finally
        {
            _mediaPanelToggleSync = false;
        }
    }

    private void MediaPanelToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_mediaPanelToggleSync)
            return;

        _show.ToggleMediaPanel();
        SyncMediaPanelToggleButton();
        RestoreForegroundFocus();
    }

    private async Task ShowStartupErrorAsync(string message)
    {
        if (Content is not FrameworkElement root || root.XamlRoot == null)
            return;

        var dialog = new ContentDialog
        {
            Title = "Startup error",
            Content = message,
            CloseButtonText = "Close",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = root.XamlRoot,
        };

        await dialog.ShowAsync();
    }

}