using System;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Views;

/// <summary>
/// Settings > Screens > Clear groups: groups of layers that one clear button clears.
/// Every edit of a group control saves through <see cref="SettingsViewModel"/>; the view model serializes the saves.
/// </summary>
public sealed partial class SettingsClearGroupsPage : Page
{
    public SettingsViewModel ViewModel { get; }

    public SettingsClearGroupsPage()
        : this(App.Services)
    {
    }

    private SettingsClearGroupsPage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ViewModel = services.GetRequiredService<SettingsViewModel>();
        InitializeComponent();
        SettingsPageLayout.BindSettingsColumnWidth(this, SettingsColumnRoot);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    internal static string LayerChoiceId(ChurchPresenter.Backend.Layers.LayerId id) => $"ClearGroupLayer_{id.Value}";

    // Runs on every load, so a page shown again reloads the groups and the stack's layers.
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.LoadClearGroupsFromRouting(
            App.Services.GetRequiredService<ChurchPresenter.Backend.Layers.ILayerStackService>().Current);

        // The view model is a singleton, so the page unsubscribes on unload or it would stay alive.
        ViewModel.ClearGroups.CollectionChanged -= ClearGroups_CollectionChanged;
        ViewModel.ClearGroups.CollectionChanged += ClearGroups_CollectionChanged;
        UpdateEmptyState();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) =>
        ViewModel.ClearGroups.CollectionChanged -= ClearGroups_CollectionChanged;

    private void ClearGroups_CollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) =>
        UpdateEmptyState();

    private void UpdateEmptyState() =>
        EmptyStateText.Visibility = ViewModel.ClearGroups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void AddClearGroup_Click(object sender, RoutedEventArgs e)
    {
        _ = sender;
        _ = e;
        _ = ViewModel.AddClearGroupAsync();
    }

    // The view model deletes the selected group, so the group of the clicked button becomes the selection first.
    private void DeleteClearGroup_Click(object sender, RoutedEventArgs e)
    {
        _ = e;
        if (sender is FrameworkElement { Tag: ViewModels.ClearGroupSettingsItem group })
            ViewModel.SelectedClearGroup = group;

        _ = ViewModel.DeleteSelectedClearGroupAsync();
    }
}
