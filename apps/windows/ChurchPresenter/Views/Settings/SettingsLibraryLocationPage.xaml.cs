using System;
using System.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Views;

public sealed partial class SettingsLibraryLocationPage : Page
{
    public SettingsViewModel ViewModel { get; }

    public SettingsLibraryLocationPage()
        : this(App.Services)
    {
    }

    private SettingsLibraryLocationPage(IServiceProvider services)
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

    private async void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        string? path = await SettingsStoragePickers.PickFolderAsync("Select library", SettingsStoragePickers.ContentRootAccessToken);
        if (path is null)
            return;

        await ViewModel.ChangeContentLibraryLocationAsync(path);
    }

    private async void RunAudit_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.RunAuditAsync();
    }

    private async void ScanNow_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.ScanContentLibraryAsync();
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

    private async void BrowseCopyFolder_Click(object sender, RoutedEventArgs e)
    {
        string? path = await SettingsStoragePickers.PickFolderAsync("Select folder", SettingsStoragePickers.MailboxAccessToken);
        if (path is null)
            return;

        await ViewModel.SetFolderCopyPathAsync(path);
    }

    private void PreviewCopy_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.PreviewFolderCopy();
    }

    private async void ExecuteCopy_Click(object sender, RoutedEventArgs e)
    {
        var preview = ViewModel.PreviewFolderCopy();
        if (preview.IsBlocked)
            return;

        if (preview.DeleteCount > 0)
        {
            var dialog = new ContentDialog
            {
                Title = "Replace files",
                Content = $"This will delete {preview.DeleteCount} file(s) that are not in the other folder.",
                PrimaryButtonText = "Replace",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot,
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
                return;
        }

        ViewModel.ExecuteFolderCopy();
        await ViewModel.LoadLibraryManagementSectionAsync();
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

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = ViewModel.ContentFolderPath,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            ViewModel.ContentMaintenanceStatus = $"Could not open folder: {ex.Message}";
        }
    }
}
