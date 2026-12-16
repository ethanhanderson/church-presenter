using ChurchPresenter.Models.Settings;

namespace ChurchPresenter.Services.Settings;

/// <summary>
/// Fixed values for settings that no longer have a Settings UI (I145).
/// </summary>
public static class HiddenSettingDefaults
{
    /// <summary>
    /// Requires: <paramref name="settings"/> is not null.
    /// Ensures: sets exactly these values and no others:
    /// Show.DefaultCenterView = "slides"; Editor.AutosaveInterval = 30; Editor.AutoSaveOnCreate = true;
    /// Reflow.PreviewDensity = "comfortable"; MaxRecentFiles = 10.
    /// Ensures: these settings have no UI, so a value saved by an older build does not change behavior.
    /// Ensures: a field that is still changed elsewhere is not forced: Show.MediaSeekSeconds, Editor.ShowGrid, Editor.SnapToGrid,
    /// Editor.GridSize, Reflow.TextSize, Editor.AutoSaveEnabled, Theme.
    /// Ensures: calling it twice gives the same result.
    /// </summary>
    public static void Apply(AppSettingsDto settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        settings.Show.DefaultCenterView = "slides";
        settings.Editor.AutosaveInterval = 30;
        settings.Editor.AutoSaveOnCreate = true;
        settings.Reflow.PreviewDensity = "comfortable";
        settings.MaxRecentFiles = 10;
    }
}
