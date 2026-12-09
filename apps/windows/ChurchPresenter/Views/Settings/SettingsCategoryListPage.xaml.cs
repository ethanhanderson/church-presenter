using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using ChurchPresenter.Services.Media;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Views;

/// <summary>
/// Settings home: a row of quick tiles for the settings changed most, then every settings page as full-width rows in
/// sections in ProPresenter's order (General, Screens, Audio, Inputs, Media, Control, Integrations, App), then the About expander.
/// </summary>
public sealed partial class SettingsCategoryListPage : Page
{
    public SettingsViewModel ViewModel { get; }

    public SettingsCategoryListPage()
        : this(App.Services)
    {
    }

    private SettingsCategoryListPage(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        ViewModel = services.GetRequiredService<SettingsViewModel>();
        InitializeComponent();
        Loaded += OnPageLoaded;
    }

    private void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnPageLoaded;
        ViewModel.LoadAllFromSettings();
        SettingsPageLayout.BindSettingsColumnWidth(this, ContentRoot);
        ApplyAboutText();
        ApplyQuickTiles();
#if DEBUG
        // Setup cannot be opened again in release builds (I142).
        RunSetupCard.Visibility = Visibility.Visible;
#endif
    }

    private void ApplyAboutText()
    {
        string title = AppMetadata.GetDisplayName();
        if (string.IsNullOrWhiteSpace(title))
            title = "Church Presenter";

        string publisher = AppMetadata.GetPublisherDisplayName();
        int year = DateTime.UtcNow.Year;
        string subtitle = string.IsNullOrWhiteSpace(publisher)
            ? $"© {year}. All rights reserved."
            : $"© {year} {publisher}. All rights reserved.";
        string version = AppMetadata.GetVersionMajorMinor();

        AboutExpanderCard.Header = title;
        AboutExpanderCard.Description = subtitle;
        AboutExpanderVersionText.Text = version;
        AboutStaticCard.Header = title;
        AboutStaticCard.Description = subtitle;
        AboutStaticVersionText.Text = version;

        // Without dependency details there is nothing to expand, so a plain card shows the version instead.
        bool hasDetails = AboutExpandableDetails.HasExpandableDetails;
        AboutExpanderCard.Visibility = hasDetails ? Visibility.Visible : Visibility.Collapsed;
        AboutStaticCard.Visibility = hasDetails ? Visibility.Collapsed : Visibility.Visible;
        if (hasDetails)
            AboutDependencyItems.ItemsSource = AboutExpandableDetails.DependencyLines;
    }

    /// <summary>Points each quick tile at its settings page and shows the current state under its name.</summary>
    private void ApplyQuickTiles()
    {
        ScreensTile.Destination = typeof(SettingsScreensPage);
        ScreensTile.Status = ScreensStatus();
        LooksTile.Destination = typeof(SettingsLooksPage);
        LooksTile.Status = App.Services.GetService<IOutputRoutingService>()?.ActiveLook.Name ?? "Default";
        ClearGroupsTile.Destination = typeof(SettingsClearGroupsPage);
        ClearGroupsTile.Status = Count(ViewModel.ClearGroups.Count, "group");
        InputsTile.Destination = typeof(SettingsInputsPage);
        InputsTile.Status = Count(App.Services.GetService<IVideoInputSettingsService>()?.Inputs.Count ?? 0, "input");
        AudioTile.Destination = typeof(SettingsAudioPage);
        AudioTile.Status = DefaultAudioName;
        SundayManagerTile.Destination = typeof(Features.Cloud.SetLists.SundayManagerSettingsPage);
        SundayManagerTile.Status = SundayManagerSummary();
        _ = ApplyAudioTileAsync();
    }

    /// <summary>"2 screens" when more than one audience screen exists; else the monitor of the first audience screen.</summary>
    private static string ScreensStatus()
    {
        var screens = App.Services.GetService<ChurchPresenter.Services.Output.Screens.IScreenConfigurationService>()?.Screens
            .Where(screen => screen.Kind == ChurchPresenter.Backend.Output.OutputScreenKind.Audience)
            .ToList();
        if (screens is null || screens.Count == 0)
            return "Not set";

        if (screens.Count > 1)
            return $"{screens.Count} screens";

        string? name = screens[0].Slots.FirstOrDefault(slot => slot.DisplayKey is not null)?.DisplayName;
        return string.IsNullOrWhiteSpace(name) ? "Not set" : name;
    }

    private const string DefaultAudioName = "Windows default";

    /// <summary>Looks up the name of the main audio device; the tile keeps "Windows default" when it cannot.</summary>
    private async Task ApplyAudioTileAsync()
    {
        string? id = App.Services.GetService<IAudioOutputSettingsService>()?.Current.DeviceFor(ChurchPresenter.Backend.Audio.AudioOutputId.Main);
        var catalog = App.Services.GetService<IAudioOutputDeviceCatalog>();
        if (string.IsNullOrEmpty(id) || catalog is null)
            return;

        try
        {
            IReadOnlyList<DeviceOption> devices = await catalog.GetOutputDevicesAsync(CancellationToken.None);
            DeviceOption? main = devices.FirstOrDefault(d => d.Id == id);
            if (main is not null)
                AudioTile.Status = main.Name;
        }
        catch (Exception)
        {
            // The device catalog can be a stub or fail; the audio page shows the details.
        }
    }

    private static string Count(int count, string noun) =>
        count.ToString("N0", CultureInfo.CurrentCulture) + " " + (count == 1 ? noun : noun + "s");

    // Cached state only: the hub must open instantly, so it does not restore the Sunday Manager session.
    private static string SundayManagerSummary()
    {
        var auth = App.Services.GetService<Features.Cloud.SetLists.SundayManagerAuth>();
        return auth is null ? "Not connected" : Features.Cloud.SetLists.SundayManagerConnectionViewModel.StatusOf(auth.Client.State);
    }

    private void General_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SettingsGeneralPage));

    private void Screens_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SettingsScreensPage));

    private void Looks_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateFromHub(Frame, typeof(SettingsLooksPage));

    private void Layers_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateFromHub(Frame, typeof(SettingsLayersPage));

    private void ClearGroups_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateFromHub(Frame, typeof(SettingsClearGroupsPage));

    private void Audio_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SettingsAudioPage));

    private void Inputs_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SettingsInputsPage));

    private void Media_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SettingsMediaPage));

    private void Control_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SettingsControlPage));

    private void Integrations_Click(object sender, RoutedEventArgs e) =>
        SettingsNavigation.NavigateToDetail(Frame, typeof(SettingsIntegrationsPage));

    private async void Setup_Click(object sender, RoutedEventArgs e)
    {
        if (XamlRoot is { } root)
            // The launcher logs when setup could not open; the page has no message area, so the result is not shown.
            _ = await App.Services.GetRequiredService<Features.Onboarding.OnboardingLauncher>().ShowAsync(root);
    }

    private async void Privacy_Click(object sender, RoutedEventArgs e)
    {
        await Windows.System.Launcher.LaunchUriAsync(new Uri("https://privacy.microsoft.com/privacystatement"));
    }
}
