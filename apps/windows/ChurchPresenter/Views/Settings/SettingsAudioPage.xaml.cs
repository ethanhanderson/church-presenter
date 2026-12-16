using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Views;

/// <summary>Settings > Audio: the Main output device and the Inspector preview device (I144).</summary>
public sealed partial class SettingsAudioPage : Page
{
    public AudioSettingsViewModel ViewModel { get; }

    public SettingsAudioPage()
        : this(App.Services)
    {
    }

    private SettingsAudioPage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ViewModel = services.GetRequiredService<AudioSettingsViewModel>();
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        SettingsPageLayout.BindSettingsColumnWidth(this, SettingsColumnRoot);
        await ViewModel.LoadAsync();
    }

    private void Inputs_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SettingsInputsPage));
}
