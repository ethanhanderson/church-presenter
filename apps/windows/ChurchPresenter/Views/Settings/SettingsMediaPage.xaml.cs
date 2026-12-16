using System;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Views;

/// <summary>Settings › Media: automatic media management, missing media with relink, and search folders.</summary>
public sealed partial class SettingsMediaPage : Page
{
    public SettingsViewModel ViewModel { get; }

    public SettingsMediaPage()
        : this(App.Services)
    {
    }

    private SettingsMediaPage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ViewModel = services.GetRequiredService<SettingsViewModel>();
        InitializeComponent();
        Loaded += OnPageLoaded;
    }

    private async void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnPageLoaded;
        SettingsPageLayout.BindSettingsColumnWidth(this, SettingsColumnRoot);
        await ViewModel.LoadLibraryManagementSectionAsync();
    }

    private async void RelinkMedia_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string assetId } || string.IsNullOrWhiteSpace(assetId))
            return;

        string? path = await SettingsStoragePickers.PickFileAsync();
        if (path is null)
            return;

        await ViewModel.RelinkMediaFileAsync(assetId, path);
    }

    private async void CopyReferenced_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.CopyReferencedMediaIntoLibraryAsync();
    }

    private async void RelinkAll_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.RelinkAllMissingMediaAsync();
    }

    private async void AddSearchFolder_Click(object sender, RoutedEventArgs e)
    {
        string? path = await SettingsStoragePickers.PickFolderAsync("Add search folder");
        if (path is null)
            return;

        await ViewModel.AddMediaSearchFolderAsync(path);
    }

    private async void RemoveSearchFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string folderPath } || string.IsNullOrWhiteSpace(folderPath))
            return;

        await ViewModel.RemoveMediaSearchFolderAsync(folderPath);
    }

    private void General_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SettingsGeneralPage));
}
