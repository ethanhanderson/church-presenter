using System;
using System.Threading.Tasks;

using ChurchPresenter.Controls.Common;
using ChurchPresenter.Features.Show.Deck;
using ChurchPresenter.Features.Show.Output;
using ChurchPresenter.Features.Show.Shell;
using ChurchPresenter.Features.Show.Sidebar;
using ChurchPresenter.Services.Shell;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Views;

public sealed partial class ShowPage : Page, IShowNavigationLifecycleHost
{
    private readonly ISettingsService _settings;
    private readonly ILogger<ShowPage> _logger;
    private readonly ShowNavigationLifecycle _navigationLifecycle;
    private readonly ISidebarDialogService _sidebarDialogs;

    /// <summary>Limits of the open pane length for the edge sizer (LIB-057).</summary>
    public const double PaneMinLength = WorkspaceDto.ShowSidebarPaneMinLengthDpi;

    public const double PaneMaxLength = WorkspaceDto.ShowSidebarPaneMaxLengthDpi;

    public ShowViewModel ViewModel { get; }

    public ShowSidebarViewModel SidebarViewModel { get; }

    public ShowPage()
        : this(App.Services)
    {
    }

    private ShowPage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ViewModel = services.GetRequiredService<ShowViewModel>();
        SidebarViewModel = services.GetRequiredService<ShowSidebarViewModel>();
        _sidebarDialogs = services.GetRequiredService<ISidebarDialogService>();
        _navigationLifecycle = new ShowNavigationLifecycle(this);
        _settings = services.GetRequiredService<ISettingsService>();
        _logger = services.GetRequiredService<ILogger<ShowPage>>();
        InitializeComponent();
        WireShowSidebarHost();
        WireShowDeckHost();
        WireOutputColumnHost();
        WireMediaDrawerHost();
        DataContext = ViewModel;
        RunFirstOpenEntrance();
        Loaded += ShowPage_Loaded;
        Unloaded += ShowPage_Unloaded;
        PreviewKeyDown += ShowPage_KeyDown;
        PreviewKeyUp += ShowPage_KeyUp;
        ActualThemeChanged += ShowPage_ActualThemeChanged;
    }

    private void ShowPage_Unloaded(object sender, RoutedEventArgs e)
    {
        Unloaded -= ShowPage_Unloaded;
        PreviewKeyUp -= ShowPage_KeyUp;
        ViewModel.PropertyChanged -= ViewModel_MediaPanelPropertyChanged;
        ViewModel.CatalogRefreshed -= ViewModel_CatalogRefreshed;
        ViewModel.StopSlideSeek();
        _navigationLifecycle.OnUnloaded();
    }

    private void ShowPage_ActualThemeChanged(FrameworkElement sender, object args)
    {
        ShowDeck?.OnThemeChanged();
        ApplyPanelChromeStates();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _navigationLifecycle.OnNavigatedTo();
    }

    private void ShowPage_Loaded(object sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged += ViewModel_MediaPanelPropertyChanged;
        OutputColumn?.SyncOutputPanelColumnWidth();
        UpdateMediaPanelLayout();
        ViewModel.CatalogRefreshed += ViewModel_CatalogRefreshed;
        _sidebarDialogs.XamlRoot = XamlRoot;
        SidebarViewModel.RefreshFromCatalog();
        _ = RestoreSidebarAsync();
        _navigationLifecycle.OnLoaded();
    }

    // The saved layout and selection load after the workspace file does (LIB-057).
    private async Task RestoreSidebarAsync()
    {
        try
        {
            await ViewModel.InitializeAsync().ConfigureAwait(true);
            SidebarViewModel.RestoreFromWorkspace();
            SidebarViewModel.SyncRowToDeckPresentation(ViewModel.SelectedPresentationPath);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not restore the sidebar layout.");
        }
    }

    private async void ShowPage_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Handled || ShouldIgnoreShowPageKey(e.OriginalSource as DependencyObject))
            return;

        if (ShowDeck is not null && await ShowDeck.TryHandlePreviewKeyDownAsync(e))
        {
            e.Handled = true;
            return;
        }
    }

    private void ShowPage_KeyUp(object sender, KeyRoutedEventArgs e)
    {
        if (e.Handled || ShouldIgnoreShowPageKey(e.OriginalSource as DependencyObject))
            return;

        if (ShowDeck?.TryHandlePreviewKeyUp(e) == true)
            e.Handled = true;
    }

    private void LayoutRoot_PointerPressed(object sender, PointerRoutedEventArgs e) =>
        ShowDeck?.ClearSlideSelectionIfOutsideDeck(e);

    private bool ShouldIgnoreShowPageKey(DependencyObject? source)
    {
        // Keys typed in the sidebar belong to its lists and boxes (Up and Down move the selection), not to the deck.
        if (ShowSidebar.ContainsPaneElement(source))
            return true;

        while (source != null)
        {
            if (source is TextBox or AutoSuggestBox or RichEditBox)
                return true;

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    /// <summary>Places the edge sizer on the pane boundary. The sizer is 10 DIP wide, so half of it overlaps each side.</summary>
    public static Thickness PaneEdgeMargin(double paneLength) => new(Math.Max(0, paneLength - 5), 0, 0, 0);

    public void RestoreKeyboardFocus() =>
        KeyboardFocusTarget.Focus(FocusState.Programmatic);

    // Quick Search (LIB-026) is not rebuilt yet. Until it is, Ctrl+F focuses the items filter box (LIB-072).
    public void FocusSourcesSearch() => ShowSidebar.FocusItemsFilter();

    private void ApplyPanelChromeStates()
    {
        OutputColumn?.ApplyPanelChromeState();
        MediaDrawer?.ApplyPanelChromeState();
    }

    // The sidebar loads a presentation through the existing deck path (ShowDeckView -> ShowViewModel.CommitSourceSelectionAsync).
    private void WireShowSidebarHost()
    {
        SidebarViewModel.OpenPresentation = selection => ShowDeck?.NavigateForSourceSelection(selection);
        SidebarViewModel.Items.FocusDeckRequested = RestoreKeyboardFocus;
        SidebarViewModel.Items.PresentationsDeleted = paths => _ = ClearDeletedPresentationsAsync(paths);
    }

    private async Task ClearDeletedPresentationsAsync(IReadOnlyList<string> paths)
    {
        try
        {
            foreach (var path in paths)
                await ViewModel.ClearDeletedPresentationAsync(path).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not close a deleted presentation in the deck.");
        }
    }

    private void ViewModel_CatalogRefreshed(object? sender, EventArgs e) => SidebarViewModel.RefreshFromCatalog();

    private void WireShowDeckHost()
    {
        if (ShowDeck == null)
            return;

        if (ShowDeck.ViewModel == null)
            ShowDeck.ViewModel = ViewModel;

        if (ShowDeck.KeyboardFocusTarget == null)
            ShowDeck.KeyboardFocusTarget = KeyboardFocusTarget;
    }

    private void WireOutputColumnHost()
    {
        if (OutputColumn == null)
            return;

        OutputColumn.HostColumnDefinition = OutputPanelColumn;
        OutputColumn.LayoutCoordinateRoot = LayoutRoot;
        if (OutputColumn.ViewModel == null)
            OutputColumn.ViewModel = ViewModel;
    }

    private void WireMediaDrawerHost()
    {
        if (MediaDrawer == null)
            return;

        MediaDrawer.HostContentRow = MediaPanelContentRow;
        MediaDrawer.LayoutCoordinateRoot = LayoutRoot;
        if (MediaDrawer.ViewModel == null)
            MediaDrawer.ViewModel = ViewModel;
    }

    private void ViewModel_MediaPanelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ShowViewModel.MediaPanelOpen) or nameof(ShowViewModel.MediaPanelHeight))
            UpdateMediaPanelLayout();
        else if (e.PropertyName == nameof(ShowViewModel.SelectedPresentationPath))
            SidebarViewModel.SyncRowToDeckPresentation(ViewModel.SelectedPresentationPath);
    }

    private void UpdateMediaPanelLayout() => MediaDrawer?.UpdatePanelLayout();

    // First open after launch only (I176): the sources pane comes in from the left, the output column from the right, and the deck and
    // media drawer slide up once the workspace and the open presentation have loaded.
    private void RunFirstOpenEntrance()
    {
        Task contentReady = ViewModel.InitializeAsync();
        ContentEntrance.RunOnFirstOpen(
            FirstOpenKeys.Show,
            new EntranceRegion(ShowSidebar, EntranceEdge.Left, Target: ShowSidebar.FindPaneEntranceTarget),
            new EntranceRegion(ShowDeck, EntranceEdge.Bottom, contentReady),
            new EntranceRegion(MediaDrawer, EntranceEdge.Bottom, contentReady),
            new EntranceRegion(OutputColumn, EntranceEdge.Right));
    }
}
