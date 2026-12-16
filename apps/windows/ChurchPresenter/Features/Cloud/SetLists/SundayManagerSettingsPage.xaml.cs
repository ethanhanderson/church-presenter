using ChurchPresenter.Views;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Cloud.SetLists;

/// <summary>Settings detail page: the Sunday Manager sign-in.</summary>
/// <remarks>Ensures: code-behind only wires the shared sign-in card to <see cref="SundayManagerConnectionViewModel"/>; the password goes only to its sign-in.</remarks>
public sealed partial class SundayManagerSettingsPage : Page
{
    public SundayManagerConnectionViewModel ViewModel { get; }

    public SundayManagerSettingsPage()
        : this(App.Services)
    {
    }

    private SundayManagerSettingsPage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ViewModel = services.GetRequiredService<SundayManagerConnectionViewModel>();
        InitializeComponent();
        SignInCard.SignIn = ViewModel.SignInAsync;
        SignInCard.SignOut = ViewModel.SignOutAsync;
        Loaded += OnPageLoaded;
        Unloaded += OnPageUnloaded;
    }

    private async void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnPageLoaded;
        SettingsPageLayout.BindSettingsColumnWidth(this, SettingsColumnRoot);
        await ViewModel.LoadAsync();
    }

    private void OnPageUnloaded(object sender, RoutedEventArgs e) => ViewModel.Dispose();
}
