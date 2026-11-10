using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Show.Deck.Pages;

public sealed partial class ShowDeckPresentationPage : Page, IShowDeckContentPage
{
    public ShowDeckPresentationPage() => InitializeComponent();

    public ShowDeckContentPresenter? ContentPresenter => DeckContentPresenter;

    public void SetViewModel(ViewModels.ShowViewModel viewModel)
    {
        if (DeckContentPresenter != null)
            DeckContentPresenter.ViewModel = viewModel;
    }

    public void FreezeForNavigation() => DeckContentPresenter?.FreezeForNavigation();
}
