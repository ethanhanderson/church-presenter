using System;

using ChurchPresenter.Services.SlideCard;
using ChurchPresenter.ViewModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace ChurchPresenter.Views;

public sealed partial class ThemesPage : Page
{
    public ThemesViewModel ViewModel { get; }

    public ThemesPage()
        : this(App.Services)
    {
    }

    private ThemesPage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ViewModel = services.GetRequiredService<ThemesViewModel>();
        InitializeComponent();
        DataContext = ViewModel;
        Loaded += ThemesPage_Loaded;
        ActualThemeChanged += ThemesPage_ActualThemeChanged;
    }

    private void ThemesPage_ActualThemeChanged(FrameworkElement sender, object args)
    {
        foreach (var slide in ViewModel.AllSlideCards)
            slide.NotifyThemeChromeChanged();
    }

    private async void ThemesPage_Loaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        await ViewModel.InitializeAsync();
        ThemesList.SelectedItem = ViewModel.SelectedTheme;
        ThemeSlidesList.SelectedItem = ViewModel.ThemeSlideCards.FirstOrDefault(card =>
            ViewModel.SelectedThemeSlide != null
            && string.Equals(card.Slide.Id, ViewModel.SelectedThemeSlide.Id, StringComparison.OrdinalIgnoreCase));
        LayersList.SelectedItem = ViewModel.SelectedLayer;
        SourceSlidesList.SelectedItem = ViewModel.SourceSlideCards.FirstOrDefault(card =>
            ViewModel.SelectedSourceSlide != null
            && string.Equals(card.Slide.Id, ViewModel.SelectedSourceSlide.Id, StringComparison.OrdinalIgnoreCase));
        await ViewModel.WarmSlideCardsAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        SlideCardPageLifecycle.OnNavigatedFrom(this, ViewModel.AllSlideCards);
        base.OnNavigatedFrom(e);
    }

    private void ThemesList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is ThemeTemplate theme)
        {
            ThemesList.SelectedItem = theme;
            ViewModel.SelectThemeById(theme.Id);
            ThemeSlidesList.SelectedItem = ViewModel.ThemeSlideCards.FirstOrDefault(card =>
                ViewModel.SelectedThemeSlide != null
                && string.Equals(card.Slide.Id, ViewModel.SelectedThemeSlide.Id, StringComparison.OrdinalIgnoreCase));
            LayersList.SelectedItem = ViewModel.SelectedLayer;
        }
    }

    private void ThemeSlidesList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is WorkspaceSlideCardItem card)
        {
            ThemeSlidesList.SelectedItem = card;
            ViewModel.SelectThemeSlideById(card.Slide.Id);
            LayersList.SelectedItem = ViewModel.SelectedLayer;
        }
    }

    private void LayersList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is SlideLayer layer)
        {
            LayersList.SelectedItem = layer;
            ViewModel.SelectLayerById(layer.Id);
        }
    }

    private void SourceSlidesList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is WorkspaceSlideCardItem card)
        {
            SourceSlidesList.SelectedItem = card;
            ViewModel.SelectSourceSlideById(card.Slide.Id);
        }
    }
}
