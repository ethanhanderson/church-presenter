using ChurchPresenter.ViewModels;

namespace ChurchPresenter.Features.Show.Deck.Navigation;

internal enum ShowDeckContentRouteKind
{
    Home,
    Browse,
    Presentation,
}

internal sealed class ShowDeckContentRoute
{
    private ShowDeckContentRoute(ShowDeckContentRouteKind kind, Type pageType)
    {
        Kind = kind;
        PageType = pageType;
    }

    public ShowDeckContentRouteKind Kind { get; }

    public Type PageType { get; }

    public static readonly ShowDeckContentRoute Home =
        new(ShowDeckContentRouteKind.Home, typeof(Pages.ShowDeckHomePage));

    public static readonly ShowDeckContentRoute Browse =
        new(ShowDeckContentRouteKind.Browse, typeof(Pages.ShowDeckBrowsePage));

    public static readonly ShowDeckContentRoute Presentation =
        new(ShowDeckContentRouteKind.Presentation, typeof(Pages.ShowDeckPresentationPage));

    public static ShowDeckContentRoute Resolve(ShowViewModel viewModel)
    {
        if (viewModel.SelectedLibrary != null || viewModel.SelectedPlaylist != null)
            return Browse;

        if (viewModel.OpenDocument != null)
            return Presentation;

        return Home;
    }

    public static int RouteIndex(Type pageType)
    {
        if (pageType == Browse.PageType)
            return 1;

        if (pageType == Presentation.PageType)
            return 2;

        return 0;
    }
}
