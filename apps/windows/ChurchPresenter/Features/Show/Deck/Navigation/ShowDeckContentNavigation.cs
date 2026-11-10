using System;
using System.Threading.Tasks;

using ChurchPresenter.Features.Show.Deck.Pages;
using ChurchPresenter.Features.Show.Sources;
using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Features.Show.Deck.Navigation;

/// <summary>
/// Deck center-column Frame navigation: native Page types with slide/entrance transitions.
/// Selection commits run on the incoming page after the transition so the outgoing page keeps its state.
/// </summary>
internal static class ShowDeckContentNavigation
{
    private const int EntranceTransitionMilliseconds = 320;

    public static void NavigateForViewModelState(
        Frame frame,
        ShowViewModel viewModel,
        bool suppressTransition = false)
    {
        Navigate(
            frame,
            sourcePageType: frame.Content as Page is { } current ? current.GetType() : null,
            new ShowDeckNavigationArgs
            {
                ViewModel = viewModel,
            },
            suppressTransition,
            forceNavigate: false);
    }

    public static void NavigateForSourceSelection(
        Frame frame,
        ShowViewModel viewModel,
        ShowSourceNavigationSelection selection,
        Action<bool>? setSuppressNavigationSync = null,
        Action? onApplyCompleted = null)
    {
        Type targetPageType = ResolvePageTypeFromSelection(selection.Primary);
        Type? sourcePageType = frame.Content as Page is { } current ? current.GetType() : null;

        setSuppressNavigationSync?.Invoke(true);

        void Complete()
        {
            setSuppressNavigationSync?.Invoke(false);
            onApplyCompleted?.Invoke();
        }

        Navigate(
            frame,
            sourcePageType,
            new ShowDeckNavigationArgs
            {
                ViewModel = viewModel,
                PendingSelection = selection,
                NavigationApplyCompleted = Complete,
            },
            suppressTransition: false,
            forceNavigate: true,
            pageTypeOverride: targetPageType);
    }

    internal static async Task ApplyIncomingPageAsync(Page page, NavigationEventArgs e)
    {
        if (e.Parameter is not ShowDeckNavigationArgs args || page is not IShowDeckContentPage deckPage)
            return;

        try
        {
            if (args.PendingSelection is not null)
            {
                await WaitForIncomingTransitionAsync(page).ConfigureAwait(true);
                await args.ViewModel.CommitSourceSelectionAsync(args.PendingSelection).ConfigureAwait(true);
            }

            deckPage.SetViewModel(args.ViewModel);
        }
        finally
        {
            args.NavigationApplyCompleted?.Invoke();
        }
    }

    private static void Navigate(
        Frame frame,
        Type? sourcePageType,
        ShowDeckNavigationArgs args,
        bool suppressTransition,
        bool forceNavigate,
        Type? pageTypeOverride = null)
    {
        Type pageType = pageTypeOverride ?? ResolvePageTypeFromViewModel(args.ViewModel);

        if (!forceNavigate
            && frame.Content is Page current
            && current.GetType() == pageType)
        {
            args.NavigationApplyCompleted?.Invoke();
            return;
        }

        NavigationTransitionInfo transition = suppressTransition
            ? new SuppressNavigationTransitionInfo()
            : CreateDeckTransition(sourcePageType, pageType);

        var options = new FrameNavigationOptions
        {
            TransitionInfoOverride = transition,
            IsNavigationStackEnabled = false,
        };

        frame.NavigateToType(pageType, args, options);
    }

    private static NavigationTransitionInfo CreateDeckTransition(Type? sourcePageType, Type targetPageType)
    {
        if (sourcePageType is null)
            return new EntranceNavigationTransitionInfo();

        int fromIndex = ShowDeckContentRoute.RouteIndex(sourcePageType);
        int toIndex = ShowDeckContentRoute.RouteIndex(targetPageType);

        if (fromIndex == toIndex)
            return new EntranceNavigationTransitionInfo();

        return new SlideNavigationTransitionInfo
        {
            Effect = toIndex > fromIndex
                ? SlideNavigationTransitionEffect.FromRight
                : SlideNavigationTransitionEffect.FromLeft,
        };
    }

    private static async Task WaitForIncomingTransitionAsync(Page page)
    {
        if (!page.IsLoaded)
        {
            var loaded = new TaskCompletionSource();
            void OnLoaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
            {
                page.Loaded -= OnLoaded;
                loaded.TrySetResult();
            }

            page.Loaded += OnLoaded;
            await loaded.Task.ConfigureAwait(true);
        }

        await Task.Delay(EntranceTransitionMilliseconds).ConfigureAwait(true);
    }

    private static Type ResolvePageTypeFromSelection(ShowSourceNavigationTag selection) =>
        selection.Kind switch
        {
            ShowSourceNavigationKind.Library or ShowSourceNavigationKind.Playlist =>
                ShowDeckContentRoute.Browse.PageType,
            ShowSourceNavigationKind.Presentation
                when string.IsNullOrWhiteSpace(selection.LibraryId)
                    && string.IsNullOrWhiteSpace(selection.PlaylistId) =>
                ShowDeckContentRoute.Presentation.PageType,
            ShowSourceNavigationKind.Presentation =>
                ShowDeckContentRoute.Browse.PageType,
            _ => ShowDeckContentRoute.Home.PageType,
        };

    private static Type ResolvePageTypeFromViewModel(ShowViewModel viewModel) =>
        ShowDeckContentRoute.Resolve(viewModel).PageType;
}
