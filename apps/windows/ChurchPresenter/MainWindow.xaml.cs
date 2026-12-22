using ChurchPresenter.Data;
using ChurchPresenter.Pages;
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
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    static readonly Dictionary<VirtualKey, string> LayerKeys = new()
    {
        [VirtualKey.F2] = "slide", [VirtualKey.F3] = "media", [VirtualKey.F4] = "props",
        [VirtualKey.F5] = "audio", [VirtualKey.F6] = "msg", [VirtualKey.F7] = "ann",
    };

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
    /// Opens a Settings sub-page (Screens, Layer sets, Stage layouts, Macros) from any page. Ensures: Settings is the selected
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

    public MainWindow()
    {
        Current = this;
        InitializeComponent();
        // Apply the Settings theme at startup; without this the app follows the Windows app mode until Settings opens.
        if (Content is FrameworkElement root) root.RequestedTheme = App.Theme;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        // AppWindow sizes are physical pixels: scale the DIP target and keep it inside the work area.
        double scale = GetDpiForWindow(Microsoft.UI.Win32Interop.GetWindowFromWindowId(AppWindow.Id)) / 96.0;
        var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int w = Math.Min((int)(1600 * scale), (int)(work.Width * 0.94));
        int h = Math.Min((int)(960 * scale), (int)(work.Height * 0.94));
        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(work.X + (work.Width - w) / 2, work.Y + (work.Height - h) / 2, w, h));
        if (AppWindow.Presenter is OverlappedPresenter p) { p.PreferredMinimumWidth = (int)(1100 * scale); p.PreferredMinimumHeight = (int)(700 * scale); }

        _live.OutputChanged += UpdateGroupTips;
        ShowPage.BuildSourceCatalog();
        // Macro shortcuts: Ctrl+Alt+1 to 9 run the macro that owns that shortcut, from any page.
        for (int i = 1; i <= 9; i++)
        {
            var name = $"Ctrl+Alt+{i}";
            var acc = new KeyboardAccelerator { Key = VirtualKey.Number0 + i, Modifiers = VirtualKeyModifiers.Control | VirtualKeyModifiers.Menu };
            acc.Invoked += (_, a) => a.Handled = _live.RunShortcut(name);
            if (Content is UIElement host) host.KeyboardAccelerators.Add(acc);
        }
        _timer.Tick += (_, _) => _live.Tick();
        _timer.Start();
        UpdateGroupTips();
        // A narrow window drops the app name first, so the search box keeps room beside the look and output controls.
        if (Content is FrameworkElement shell) shell.SizeChanged += (_, e) => AppTitleBar.Title = e.NewSize.Width < 1300 ? "" : "ChurchPresenter";
        ContentFrame.Navigate(typeof(ShowPage));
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
            int on = power == GroupPower.Off ? 0 : all.Count(x => x.IsEnabled);
            b.IsChecked = power != GroupPower.Off;
            dot.Style = (Style)res[power switch { GroupPower.All => "SignalAllStyle", GroupPower.Some => "SignalSomeStyle", _ => "SignalOffStyle" }];
            count.Text = power == GroupPower.Off ? "Off" : $"{on}/{all.Count}";
            count.Visibility = power == GroupPower.All ? Visibility.Collapsed : Visibility.Visible;
            string state = power switch { GroupPower.All => "every screen on", GroupPower.Some => $"{on} of {all.Count} screens on", _ => "off" };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, $"{g}: {state}");
            ToolTipService.SetToolTip(b, $"{g}: {state}\nClick to turn every {g.ToString().ToLowerInvariant()} screen {(power == GroupPower.All ? "off" : "on")}.");
        }
    }

    /// <summary>
    /// One click: every screen in the group on, unless every one is already on, then every one off. A partly-on group
    /// goes to all on, because the operator who clicks it wants the screens that are missing.
    /// </summary>
    void OnGroupClick(object sender, RoutedEventArgs e)
    {
        var g = ReferenceEquals(sender, AudienceButton) ? ScreenGroup.Audience : ScreenGroup.Stage;
        _live.SetGroupPower(g, _live.PowerOf(g) != GroupPower.All);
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
        var edit = new MenuFlyoutItem { Text = "Edit looks…" };
        edit.Click += (_, _) => OpenSettings(typeof(LayerSetsSettingsPage));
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



    void OnUndo(object sender, RoutedEventArgs e) => _live.Undo();

    void OnClearAllKey(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a) { if (!InTextBox()) { _live.ClearAll(); a.Handled = true; } }
    void OnLayerKey(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a) { _live.Clear(LayerKeys[s.Key]); a.Handled = true; }
    void OnUndoKey(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a) { if (!InTextBox()) { _live.UndoLast(); a.Handled = true; } }
    void OnSearchKey(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a) { Search.Focus(FocusState.Keyboard); a.Handled = true; }
    void OnPageKey(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a) { Nav.SelectedItem = Nav.MenuItems[s.Key - VirtualKey.Number1]; a.Handled = true; }
    void OnScenarioKey(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a)
    {
        int i = Array.IndexOf(LiveState.Scenarios, _live.Scenario);
        _live.Load(LiveState.Scenarios[(i + 1) % LiveState.Scenarios.Length]);
        a.Handled = true;
    }

    bool InTextBox() => FocusManager.GetFocusedElement(Content.XamlRoot) is TextBox;

    void OnSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
        var q = sender.Text.Trim();
        if (q.Length == 0) { sender.ItemsSource = null; return; }
        var all = Library.All.Select(e => $"{e.Title} · {e.KindName}").Concat((string[])["Worship loop (blue) · Media", "Clear all · Command (F1)", "Screen settings · Command", "Audience output · Command", "Stage output · Command"]);
        var hits = all.Where(x => x.Contains(q, StringComparison.OrdinalIgnoreCase)).Select(t => new SearchHit(t)).ToList();
        // A typed reference ("jn 3:16", "psalm 23") comes first, with its text, so the operator can check it is the right passage.
        if (Scripture.Match(q, out var verses) is { } passage) hits.Insert(0, SearchHit.ForPassage(passage, verses, _live.PassageAction));
        sender.ItemsSource = hits.Count > 0 ? hits : [new SearchHit("No results")];
    }

    /// <summary>Enter adds the passage: the highlighted one, or the one the query names. Live, that is type and Enter.</summary>
    void OnSearchSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var hit = args.ChosenSuggestion as SearchHit
            ?? (Scripture.Match(args.QueryText, out var verses) is { } p ? SearchHit.ForPassage(p, verses, _live.PassageAction) : null);
        if (hit?.Passage is not null) AddPassage(hit);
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
        Search.Text = "";
        Search.ItemsSource = null;
        Search.IsSuggestionListOpen = false;
    }
}

/// <summary>
/// One search result. A passage result carries its verses and the action that adds them; other results are text only.
/// </summary>
public sealed class SearchHit(string title)
{
    public string Title { get; } = title;
    public string Detail { get; private init; } = "";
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
