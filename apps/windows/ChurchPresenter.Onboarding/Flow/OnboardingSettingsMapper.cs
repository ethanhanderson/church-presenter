using System.Globalization;

using ChurchPresenter.Models.Settings;
using ChurchPresenter.Onboarding.Model;

namespace ChurchPresenter.Onboarding.Flow;

/// <summary>Maps between the settings snapshot and the setup choices. Pure.</summary>
public static class OnboardingSettingsMapper
{
    /// <summary>The starting choices: the current settings, so a re-run shows what is set now.</summary>
    /// <remarks>
    /// Requires: <paramref name="settings"/> is not null; <paramref name="contentRoot"/> is the active library root.
    /// Ensures: Workspace = <see cref="WorkspaceChoice.Local"/>; LocalRoot = <paramref name="contentRoot"/>;
    /// AudienceDisplay and StageDisplay = the first parseable id of each list that is in <paramref name="displays"/>, else null (stage also null
    /// when equal to audience); Theme from the literal (unknown gives System); the other flags copied; CloudWorkspaceName = the root folder name.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static OnboardingChoices FromSettings(AppSettingsDto settings, string contentRoot, IReadOnlyList<OnboardingDisplay> displays)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(contentRoot);
        ArgumentNullException.ThrowIfNull(displays);

        var audience = FirstKnownDisplay(settings.Output.AudienceMonitorIds, displays);
        var stage = FirstKnownDisplay(settings.Output.StageMonitorIds, displays);
        if (stage == audience)
            stage = null;

        return new OnboardingChoices(
            WorkspaceChoice.Local,
            contentRoot,
            Path.GetFileName(Path.TrimEndingDirectorySeparator(contentRoot)),
            null,
            string.Empty,
            audience,
            stage,
            ThemeFromLiteral(settings.Theme),
            settings.ManageMediaAutomatically,
            settings.Editor.AutoSaveEnabled,
            settings.Updates.AutoCheck);
    }

    /// <summary>Writes the choices into a settings snapshot.</summary>
    /// <remarks>
    /// Requires: both arguments not null.
    /// Ensures: always writes the machine-local fields (audience and stage monitor ids as index strings, update checks).
    /// Writes the shared fields (theme, manage media, editor autosave) only when the choice is not <see cref="WorkspaceChoice.CloudJoin"/>,
    /// because a joined workspace brings its own shared settings (I142). <see cref="WorkspaceChoice.CurrentCloud"/> writes them: they are
    /// this library's own settings, and sync carries the change to the other PCs. Touches no other field.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static void Apply(AppSettingsDto settings, OnboardingChoices choices)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(choices);

        settings.Output.AudienceMonitorIds = MonitorIds(choices.AudienceDisplay);
        settings.Output.StageMonitorIds = MonitorIds(choices.StageDisplay);
        settings.Updates.AutoCheck = choices.AutoCheckUpdates;

        if (choices.Workspace == WorkspaceChoice.CloudJoin)
            return;

        settings.Theme = ThemeLiteral(choices.Theme);
        settings.ManageMediaAutomatically = choices.ManageMediaAutomatically;
        settings.Editor.AutoSaveEnabled = choices.AutoSave;
    }

    /// <summary>The settings literal for a theme: <c>system</c>, <c>light</c>, or <c>dark</c>.</summary>
    public static string ThemeLiteral(OnboardingTheme theme) => theme switch
    {
        OnboardingTheme.Light => "light",
        OnboardingTheme.Dark => "dark",
        _ => "system",
    };

    private static OnboardingTheme ThemeFromLiteral(string? literal) => literal?.Trim().ToLowerInvariant() switch
    {
        "light" => OnboardingTheme.Light,
        "dark" => OnboardingTheme.Dark,
        _ => OnboardingTheme.System,
    };

    private static List<string> MonitorIds(int? display) =>
        display is { } index ? [index.ToString(CultureInfo.InvariantCulture)] : [];

    private static int? FirstKnownDisplay(IEnumerable<string>? ids, IReadOnlyList<OnboardingDisplay> displays)
    {
        foreach (var id in ids ?? [])
        {
            if (int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) && displays.Any(d => d.Index == index))
                return index;
        }

        return null;
    }
}
