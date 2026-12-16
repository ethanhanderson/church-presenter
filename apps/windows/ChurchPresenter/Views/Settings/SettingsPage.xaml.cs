using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Views;

/// <summary>Root settings shell: navigates to the category hub (Windows 11–style list).</summary>
public sealed partial class SettingsPage : Page
{
    /// <summary>A detail page to open as soon as the hub loads (set by a deep link such as the cloud status flyout).</summary>
    internal static Type? PendingDetailPage { get; set; }

    public SettingsPage()
    {
        InitializeComponent();

        // First open after launch only (I176): the settings hub slides up. Later visits show it in place under the tab slide.
        Controls.Common.ContentEntrance.RunOnFirstOpen(
            ChurchPresenter.Services.Shell.FirstOpenKeys.Settings,
            new Controls.Common.EntranceRegion(SettingsScrollViewer, Controls.Common.EntranceEdge.Bottom));

        // Not unsubscribed: a cached page loads again on every visit, and each visit may carry a deep link.
        Loaded += OnLoaded;
        SettingsNavFrame.Navigated += OnNavigated;
    }

    /// <summary>
    /// Opens <paramref name="detailPage"/> from the hub while this page is already shown (title-bar deep links).
    /// Ensures: the back stack holds only the hub and, for a third-level page, its parent.
    /// </summary>
    internal void OpenDetail(Type detailPage)
    {
        ArgumentNullException.ThrowIfNull(detailPage);
        if (SettingsNavFrame.Content?.GetType() == detailPage)
            return;

        _ = SettingsNavFrame.Navigate(typeof(SettingsCategoryListPage), null, ChurchPresenter.Hosting.FrameSlideTransition.FrameInfo);
        SettingsNavFrame.BackStack.Clear();
        SettingsNavigation.NavigateFromHub(SettingsNavFrame, detailPage);
    }

    private void OnLoaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        // The hub is the page's own content, not a navigation: no frame entrance on top of the tab slide.
        if (SettingsNavFrame.Content == null)
            _ = SettingsNavFrame.Navigate(typeof(SettingsCategoryListPage), null, new Microsoft.UI.Xaml.Media.Animation.SuppressNavigationTransitionInfo());

        if (PendingDetailPage is { } detail)
        {
            PendingDetailPage = null;
            OpenDetail(detail);
        }
    }

    private void OnNavigated(object sender, Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        _ = SettingsScrollViewer.ChangeView(null, 0, null, true);
    }
}
