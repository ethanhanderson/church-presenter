using ChurchPresenter.Features.Show.Sources;
using ChurchPresenter.ViewModels;

namespace ChurchPresenter.Features.Show.Deck.Navigation;

internal sealed class ShowDeckNavigationArgs
{
    public required ShowViewModel ViewModel { get; init; }

    /// <summary>Sidebar selection applied after the incoming page transition completes.</summary>
    public ShowSourceNavigationSelection? PendingSelection { get; init; }

    public Action? NavigationApplyCompleted { get; init; }
}
