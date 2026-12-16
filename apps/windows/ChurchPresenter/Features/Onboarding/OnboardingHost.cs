using ChurchPresenter.Adapters.Display;
using ChurchPresenter.Models.Settings;
using ChurchPresenter.Onboarding.Apply;
using ChurchPresenter.Onboarding.Model;
using ChurchPresenter.Services.Settings;
using ChurchPresenter.ViewModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;

namespace ChurchPresenter.Features.Onboarding;

/// <summary>The WinUI side of setup: displays, identify labels, theme preview, and the app's own library and settings save paths.</summary>
/// <remarks>
/// Requires: every member runs on the UI thread.
/// Ensures: <see cref="PreviewTheme"/> writes no setting; <see cref="SaveSettingsAsync"/> saves, reloads the Settings page view model,
/// applies the saved theme, and refreshes the output windows, in that order.
/// </remarks>
internal sealed class OnboardingHost(
    IMonitorService monitors,
    IMonitorIdentifyService identify,
    ISettingsService settings,
    IServiceProvider services) : IOnboardingHost
{
    private ContentDialog? _dialog;

    /// <summary>Registers the open setup dialog so a theme preview also reaches it. Pass null when it closes.</summary>
    public void AttachDialog(ContentDialog? dialog) => _dialog = dialog;

    /// <inheritdoc />
    public IReadOnlyList<OnboardingDisplay> GetDisplays() =>
        monitors.GetMonitors().Select(static m => new OnboardingDisplay(m.Index, m.Name, m.Width, m.Height, m.X, m.Y, m.IsPrimary)).ToArray();

    /// <inheritdoc />
    public void ToggleIdentify(int displayIndex) => identify.ToggleIdentifier(displayIndex);

    /// <inheritdoc />
    public void HideIdentify() => identify.HideIdentifiers();

    /// <inheritdoc />
    public void PreviewTheme(OnboardingTheme theme) => ApplyTheme(ThemeLiteral(theme));

    /// <inheritdoc />
    public async Task ChangeLibraryRootAsync(string path, CancellationToken cancellationToken)
    {
        await services.GetRequiredService<SettingsViewModel>().ChangeContentLibraryLocationAsync(path, cancellationToken).ConfigureAwait(true);

        // The Settings path reports a failure as status text, not as an exception, so check the result here.
        var active = services.GetRequiredService<ChurchPresenter.Services.Content.IContentDirectoryService>().GetDocumentsDataDirectory();
        if (!string.Equals(Normalize(active), Normalize(path), StringComparison.OrdinalIgnoreCase))
            throw new IOException("The library folder did not change.");
    }

    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    /// <inheritdoc />
    public async Task SaveSettingsAsync(Action<AppSettingsDto> mutate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        cancellationToken.ThrowIfCancellationRequested();

        settings.Update(mutate);
        await settings.SaveAsync().ConfigureAwait(true);

        services.GetRequiredService<SettingsViewModel>().LoadAllFromSettings();
        ApplyTheme(settings.Settings.Theme);

        ShowViewModel show = services.GetRequiredService<ShowViewModel>();
        show.NotifyAudienceOutputChanged();
        show.NotifyStageOutputChanged();
        show.SyncOutputWindowsAfterSettingsSave();
    }

    private void ApplyTheme(string? literal)
    {
        AppThemeHelper.ApplyToWindow(App.MainWindow, literal);
        if (_dialog is not null)
            _dialog.RequestedTheme = AppThemeHelper.MapElementTheme(literal);
    }

    private static string ThemeLiteral(OnboardingTheme theme) => theme switch
    {
        OnboardingTheme.Light => "light",
        OnboardingTheme.Dark => "dark",
        _ => "system",
    };
}
