using ChurchPresenter.Models.Settings;

namespace ChurchPresenter.Services.Authoring;

/// <summary>Shared autosave gate and delay rules for authoring workspaces.</summary>
public static class AuthoringAutosavePolicy
{
    public const int MinimumIntervalSeconds = 5;

    /// <summary>Returns whether a debounced autosave timer should be scheduled.</summary>
    public static bool ShouldSchedule(EditorSettingsDto settings, bool createdChange, bool respectCreateGate = true)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.AutoSaveEnabled)
            return false;
        if (respectCreateGate && createdChange && !settings.AutoSaveOnCreate)
            return false;

        return true;
    }

    /// <summary>Effective debounce delay from editor settings.</summary>
    public static TimeSpan GetDelay(EditorSettingsDto settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var seconds = settings.AutosaveInterval > 0 ? settings.AutosaveInterval : 30;
        return TimeSpan.FromSeconds(Math.Max(MinimumIntervalSeconds, seconds));
    }
}
