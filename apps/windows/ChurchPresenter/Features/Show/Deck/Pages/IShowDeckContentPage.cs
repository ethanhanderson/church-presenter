using ChurchPresenter.ViewModels;

namespace ChurchPresenter.Features.Show.Deck.Pages;

internal interface IShowDeckContentPage
{
    void SetViewModel(ShowViewModel viewModel);

    void FreezeForNavigation();

    ShowDeckContentPresenter? ContentPresenter { get; }
}
