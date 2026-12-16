using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;

namespace ChurchPresenter.Views;

/// <summary>
/// Settings hub/detail <see cref="Frame"/> navigation using horizontal slide transitions (see Microsoft Learn: Page transitions).
/// </summary>
/// <remarks>
/// The Settings frame sits in a kept page (I178), so it navigates with a suppress and <see cref="Hosting.FrameSlideTransition"/>
/// slides the incoming page: a detail page enters from the right, and on Back the parent page enters from the left.
/// </remarks>
internal static class SettingsNavigation
{
    // Third-level pages and the second-level page their breadcrumb names. A deep link opens the parent first so the
    // middle breadcrumb segment and Back both land on it.
    private static readonly Dictionary<Type, Type> ParentPages = new()
    {
        [typeof(Features.Cloud.Settings.CloudWorkspacesPage)] = typeof(SettingsGeneralPage),
        [typeof(Features.Cloud.SetLists.SundayManagerSettingsPage)] = typeof(SettingsIntegrationsPage),
        [typeof(SettingsLooksPage)] = typeof(SettingsScreensPage),
        [typeof(SettingsClearGroupsPage)] = typeof(SettingsScreensPage),
        [typeof(SettingsLayersPage)] = typeof(SettingsScreensPage),
    };

    /// <summary>Ensures: opens <paramref name="pageType"/> from the hub, through its parent page when it is a third-level page.</summary>
    public static void NavigateFromHub(Frame? frame, Type pageType)
    {
        if (frame is null)
            return;

        if (ParentPages.TryGetValue(pageType, out Type? parent))
            frame.Navigate(parent, null, new SuppressNavigationTransitionInfo());

        NavigateToDetail(frame, pageType);
    }

    /// <summary>Hub → detail: incoming page enters from the right.</summary>
    public static void NavigateToDetail(Frame? frame, Type pageType)
    {
        if (frame is null)
            return;
        if (frame.Navigate(pageType, null, Hosting.FrameSlideTransition.FrameInfo))
            Hosting.FrameSlideTransition.Play(frame, NavigateForwardSlide());
    }

    /// <summary>Detail → hub: pop stack; the parent page enters from the left.</summary>
    public static void GoBack(Frame? frame)
    {
        if (frame is not { CanGoBack: true })
            return;

        frame.GoBack(Hosting.FrameSlideTransition.FrameInfo);
        Hosting.FrameSlideTransition.Play(frame, GoBackSlide());
    }

    /// <summary>Pops one page with no animation; used before a visible <see cref="GoBack"/> to skip a breadcrumb level.</summary>
    public static void GoBackWithoutTransition(Frame? frame)
    {
        if (frame is { CanGoBack: true })
            frame.GoBack(new SuppressNavigationTransitionInfo());
    }

    private static SlideNavigationTransitionInfo NavigateForwardSlide() =>
        new() { Effect = SlideNavigationTransitionEffect.FromRight };

    private static SlideNavigationTransitionInfo GoBackSlide() =>
        new() { Effect = SlideNavigationTransitionEffect.FromLeft };
}