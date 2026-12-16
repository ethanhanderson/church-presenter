using ChurchPresenter.ViewModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Views;

/// <summary>
/// Settings > Audio: audio outputs, the route of each audio source, and the Inspector preview device (I144, I180).
/// The page only reads and writes <see cref="AudioSettingsViewModel"/>; every routing edit reaches the service through it.
/// </summary>
public sealed partial class SettingsAudioPage : Page
{
    // Content width of the Rename dialog, inside the ContentDialog limits.
    private const double DialogContentWidth = 360;

    private bool _dialogOpen;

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
        Unloaded += OnUnloaded;
    }

    internal static Visibility ToVisibility(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    internal static string Id(string prefix, string id) => $"{prefix}_{id}";

    internal static string Label(string action, string name) => $"{action} {name}";

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        SettingsPageLayout.BindSettingsColumnWidth(this, SettingsColumnRoot);
        await ViewModel.LoadAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => ViewModel.Detach();

    private async void AddOutput_Click(object sender, RoutedEventArgs e) => await ViewModel.AddOutputAsync();

    private async void RenameOutput_Click(object sender, RoutedEventArgs e)
    {
        if (_dialogOpen || (sender as FrameworkElement)?.Tag is not AudioOutputItem item)
            return;

        var box = new TextBox
        {
            Header = "Name",
            Text = item.Name,
            SelectionStart = 0,
            SelectionLength = item.Name.Length,
            MaxLength = Backend.Audio.AudioRoutingDefinition.MaxNameLength,
            Width = DialogContentWidth,
        };
        AutomationProperties.SetAutomationId(box, "SettingsAudioRenameBox");
        ContentDialog dialog = NewDialog("SettingsAudioRenameDialog", "Rename output", box, "Rename");
        box.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = box.Text.Trim().Length > 0;
        bool confirmed = await ConfirmAsync(dialog, box);
        string name = box.Text.Trim();
        if (confirmed && name.Length > 0 && name != item.Name)
            await ViewModel.RenameAsync(item, name);
    }

    private async void RemoveOutput_Click(object sender, RoutedEventArgs e)
    {
        if (_dialogOpen || (sender as FrameworkElement)?.Tag is not AudioOutputItem { CanRemove: true } item)
            return;

        ContentDialog dialog = NewDialog(
            "SettingsAudioRemoveDialog",
            $"Remove “{item.Name}”?",
            "Audio that plays on this output moves to Main.",
            "Remove");
        dialog.DefaultButton = ContentDialogButton.Close;
        if (await ConfirmAsync(dialog))
            await ViewModel.RemoveAsync(item);
    }

    private ContentDialog NewDialog(string automationId, string title, object? content, string primary)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            PrimaryButtonText = primary,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        }.ConfigureForPage(this);
        AutomationProperties.SetAutomationId(dialog, automationId);
        return dialog;
    }

    // Shows the dialog. Returns true when the operator pressed the primary button, or pressed Enter in the box.
    private async Task<bool> ConfirmAsync(ContentDialog dialog, TextBox? box = null)
    {
        bool enter = false;
        if (box is not null)
        {
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Windows.System.VirtualKey.Enter && dialog.IsPrimaryButtonEnabled)
                {
                    enter = true;
                    e.Handled = true;
                    dialog.Hide();
                }
            };
        }

        _dialogOpen = true;
        try
        {
            return await dialog.ShowAsync() == ContentDialogResult.Primary || enter;
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    private void Inputs_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SettingsInputsPage));

    private void Layers_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateFromHub(Frame, typeof(SettingsLayersPage));
}
