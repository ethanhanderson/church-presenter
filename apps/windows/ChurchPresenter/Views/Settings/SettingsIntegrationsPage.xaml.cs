using System;

using ChurchPresenter.Features.Cloud.SetLists;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Views;

/// <summary>Settings › Integrations: one card for each outside service; Sunday Manager is the only one.</summary>
public sealed partial class SettingsIntegrationsPage : Page
{
    public SettingsIntegrationsPage()
    {
        InitializeComponent();
        Loaded += OnPageLoaded;
    }

    private async void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnPageLoaded;
        SettingsPageLayout.BindSettingsColumnWidth(this, SettingsColumnRoot);
        var auth = App.Services.GetService<SundayManagerAuth>();
        if (auth is null)
            return;

        SundayManagerStatusText.Text = SundayManagerConnectionViewModel.StatusOf(auth.Client.State);
        try
        {
            // A stored session may still be signed in; restoring it makes the status current.
            await auth.Client.RestoreSessionAsync();
            SundayManagerStatusText.Text = SundayManagerConnectionViewModel.StatusOf(auth.Client.State);
        }
        catch (Exception)
        {
            // The status stays as read; the Sunday Manager page shows the failure.
        }
    }

    private void SundayManager_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SundayManagerSettingsPage));
}
