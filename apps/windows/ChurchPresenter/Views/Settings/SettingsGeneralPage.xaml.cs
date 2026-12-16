using System;
using System.Diagnostics;

using ChurchPresenter.Features.Cloud;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Views;

/// <summary>Settings › General: the workspace and cloud account, and the library folder.</summary>
public sealed partial class SettingsGeneralPage : Page
{
    private readonly CloudWorkspacesViewModel? _workspaces;

    public SettingsViewModel ViewModel { get; }

    public SettingsGeneralPage()
        : this(App.Services)
    {
    }

    private SettingsGeneralPage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ViewModel = services.GetRequiredService<SettingsViewModel>();
        _workspaces = services.GetService<CloudWorkspacesViewModel>();
        InitializeComponent();
        Loaded += OnPageLoaded;
    }

    private async void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnPageLoaded;
        SettingsPageLayout.BindSettingsColumnWidth(this, SettingsColumnRoot);
        // Fills the library folder description before the card is first read.
        ViewModel.LoadAllFromSettings();
        ApplyWorkspaceStatus();
        if (_workspaces is null)
            return;

        try
        {
            await _workspaces.RefreshAsync();
        }
        catch (Exception)
        {
            // The workspaces page shows refresh failures; this card keeps the last known state.
        }

        ApplyWorkspaceStatus();
    }

    private void ApplyWorkspaceStatus() =>
        WorkspacesStatusText.Text = _workspaces?.IsSignedIn == true ? _workspaces.ActiveRootName : "Not signed in";

    private async void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        string? path = await SettingsStoragePickers.PickFolderAsync("Select library", SettingsStoragePickers.ContentRootAccessToken);
        if (path is null)
            return;

        await ViewModel.ChangeContentLibraryLocationAsync(path);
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

    private void Workspaces_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(Features.Cloud.Settings.CloudWorkspacesPage));

    private void Media_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SettingsMediaPage));
}
