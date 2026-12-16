using ChurchPresenter.Hosting;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Cloud.Status;

/// <summary>
/// Sync status button for the main shell toolbar, with a flyout. Hidden while the content root is local only, or while the
/// view model is not registered. See <see cref="CloudStatusViewModel"/>.
/// </summary>
public sealed partial class CloudStatusButton : UserControl
{
    private readonly DispatcherQueue _dispatcher;

    public CloudStatusButton()
    {
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        var vm = App.Services.GetService<CloudStatusViewModel>();
        if (vm is null)
        {
            Visibility = Visibility.Collapsed;
            Vm = null!;
            return;
        }

        Vm = vm;
        InitializeComponent();
        Vm.EngineChanged += OnEngineChanged;
        Unloaded += (_, _) => Vm.EngineChanged -= OnEngineChanged;
    }

    /// <summary>The view model. Null only when none is registered; the control then stays collapsed and never binds.</summary>
    internal CloudStatusViewModel Vm { get; }

    internal static Visibility BoolToVisibility(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    internal static bool Not(bool value) => !value;

    internal static Visibility HasText(string value) => string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;

    private void OnEngineChanged(object? sender, EventArgs e) => _dispatcher.TryEnqueue(Vm.Refresh);

    private void DismissConflict_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ConflictRow row })
            Vm.DismissConflictCommand.Execute(row);
    }

    private void SettingsLink_Click(object sender, RoutedEventArgs e)
    {
        StatusButton.Flyout?.Hide();
        SettingsPage.PendingDetailPage = typeof(Settings.CloudWorkspacesPage);
        App.Services.GetService<IShellNavigationCoordinator>()?.TryNavigateTo(ShellNavigation.Route.Settings.Tag);
    }
}
