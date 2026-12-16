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
/// Deck center-column Frame navigation: native Page types with a slide between page types (entrances play only on first open, I176).
/// A selection that keeps the page type commits in place; one that changes it commits on the incoming page once it loads,
/// and the frozen outgoing page keeps its state while it slides out.
/// </summary>
internal static class ShowDeckContentNavigation
{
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

    /// <summary>
    /// Applies a sidebar selection to the deck.
    /// Ensures: when the selection keeps the current deck page type, it commits in place with no frame navigation and no page
    /// transition, so the new content shows as soon as it loads. Otherwise it slides to the new page type and commits as soon as
    /// that page has loaded, while the slide plays (no fixed wait).
    /// </summary>
    public static void NavigateForSourceSelection(
        Frame frame,
        ShowViewModel viewModel,
        ShowSourceNavigationSelection selection,
        Action<bool>? setSuppressNavigationSync = null,
        Action? onApplyCompleted = null)
    {
        Type targetPageType = ResolvePageTypeFromSelection(selection.Primary);
        Type? sourcePageType = frame.Content as Page is { } current ? current.GetType() : null;
        Hosting.ShowNavigationDiagnostics.Log("DeckSelect", $"begin kind={selection.Primary.Kind} from={sourcePageType?.Name} to={targetPageType.Name}");

        setSuppressNavigationSync?.Invoke(true);

        void Complete()
        {
            setSuppressNavigationSync?.Invoke(false);
            onApplyCompleted?.Invoke();
        }

        if (sourcePageType == targetPageType && frame.Content is IShowDeckContentPage)
        {
            _ = CommitInPlaceAsync(frame, viewModel, selection, Complete);
            return;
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
                await WaitForLoadedAsync(page).ConfigureAwait(true);
                await args.ViewModel.CommitSourceSelectionAsync(args.PendingSelection).ConfigureAwait(true);
                Hosting.ShowNavigationDiagnostics.Log("DeckSelect", "commit done (navigated)");
            }

            deckPage.SetViewModel(args.ViewModel);
        }
        finally
        {
            args.NavigationApplyCompleted?.Invoke();
        }
    }

    // Same page type: the bound presenter follows the view model, so the deck needs no new page.
    private static async Task CommitInPlaceAsync(
        Frame frame,
        ShowViewModel viewModel,
        ShowSourceNavigationSelection selection,
        Action complete)
    {
        try
        {
            await viewModel.CommitSourceSelectionAsync(selection).ConfigureAwait(true);
            Hosting.ShowNavigationDiagnostics.Log("DeckSelect", "commit done (in place)");
        }
        finally
        {
            complete();
        }

        // The commit can still land on another page type (for example a presentation that failed to open): follow the view model.
        NavigateForViewModelState(frame, viewModel);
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

        // The deck frame sits in the kept Show page: navigate with a suppress and play the slide on the page (I178).
        var options = new FrameNavigationOptions
        {
            TransitionInfoOverride = ChurchPresenter.Hosting.FrameSlideTransition.FrameInfo,
            IsNavigationStackEnabled = false,
        };

        if (frame.NavigateToType(pageType, args, options))
            ChurchPresenter.Hosting.FrameSlideTransition.Play(frame, transition);
    }

    private static NavigationTransitionInfo CreateDeckTransition(Type? sourcePageType, Type targetPageType)
    {
        if (sourcePageType is null)
            return new SuppressNavigationTransitionInfo();

        int fromIndex = ShowDeckContentRoute.RouteIndex(sourcePageType);
        int toIndex = ShowDeckContentRoute.RouteIndex(targetPageType);

        if (fromIndex == toIndex)
            return new SuppressNavigationTransitionInfo();

        return new SlideNavigationTransitionInfo
        {
            Effect = toIndex > fromIndex
                ? SlideNavigationTransitionEffect.FromRight
                : SlideNavigationTransitionEffect.FromLeft,
        };
    }

    private static async Task WaitForLoadedAsync(Page page)
    {
        if (page.IsLoaded)
            return;

        var loaded = new TaskCompletionSource();
        void OnLoaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            page.Loaded -= OnLoaded;
            loaded.TrySetResult();
        }

        page.Loaded += OnLoaded;
        await loaded.Task.ConfigureAwait(true);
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
