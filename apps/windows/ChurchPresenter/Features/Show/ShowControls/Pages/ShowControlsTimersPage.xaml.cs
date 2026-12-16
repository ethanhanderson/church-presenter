using ChurchPresenter.ViewModels;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Features.Show.ShowControls.Pages;

public sealed partial class ShowControlsTimersPage : Page, IShowControlsPage
{
    public ShowViewModel? ViewModel { get; private set; }

    public ShowControlsTimersPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private ShowViewModel? _attached;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _attached = ViewModel;
        _attached?.AttachTimersView();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _attached?.DetachTimersView();
        _attached = null;
    }

    public void SetViewModel(ShowViewModel viewModel)
    {
        ViewModel = viewModel;
        DataContext = viewModel;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ShowControlsPageNavigation.ApplyViewModel(this, e);
    }
}
