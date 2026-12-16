using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

using Windows.System;

namespace ChurchPresenter.Views;

/// <summary>Settings > Inputs: the video inputs the operator configures, each bound to a capture device on this computer (I103, I144).</summary>
public sealed partial class SettingsInputsPage : Page
{
    public VideoInputsSettingsViewModel ViewModel { get; }

    public SettingsInputsPage()
        : this(App.Services)
    {
    }

    private SettingsInputsPage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ViewModel = services.GetRequiredService<VideoInputsSettingsViewModel>();
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        SettingsPageLayout.BindSettingsColumnWidth(this, SettingsColumnRoot);
        await ViewModel.RefreshAsync();
    }

    private async void AddInput_Click(object sender, RoutedEventArgs e) => await ViewModel.AddAsync();

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private async void RemoveInput_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: VideoInputItem item })
            await ViewModel.RemoveAsync(item);
    }

    private async void NameBox_LostFocus(object sender, RoutedEventArgs e) => await CommitNameAsync(sender);

    private async void NameBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            await CommitNameAsync(sender);
        }
    }

    // Both focus loss and Enter commit; the box is reset to the saved name because a blank name becomes "Input N".
    private async Task CommitNameAsync(object sender)
    {
        if (sender is not TextBox { Tag: VideoInputItem item } box)
            return;

        if (!string.Equals(box.Text.Trim(), item.Name, StringComparison.Ordinal))
            await ViewModel.RenameAsync(item, box.Text);

        box.Text = item.Name;
    }

    private async void DeviceBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox { Tag: VideoInputItem item } && e.AddedItems.FirstOrDefault() is VideoDeviceChoice choice
            && !Equals(choice, item.SelectedDevice))
        {
            await ViewModel.SetDeviceAsync(item, choice);
        }
    }

    private void Audio_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SettingsAudioPage));
}
