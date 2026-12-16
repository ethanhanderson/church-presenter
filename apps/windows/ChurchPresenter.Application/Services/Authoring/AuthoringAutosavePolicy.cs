using ChurchPresenter.Models.Settings;

namespace ChurchPresenter.Services.Authoring;

/// <summary>
/// Shared autosave gate and delay rules for authoring workspaces (AUTH-003, REQ-EDT-011, REQ-EDT-014).
/// Settings come from <c>Configurations/Editor.json</c>: <c>autoSaveEnabled</c> (true), <c>autosaveInterval</c> (30 s),
/// <c>autoSaveOnCreate</c> (true).
/// Gap: C401 (target is an injectable <c>IAuthoringAutosavePolicy</c>).
/// </summary>
public static class AuthoringAutosavePolicy
{
    public const int MinimumIntervalSeconds = 5;

    /// <summary>
    /// Returns whether a debounced autosave timer should be scheduled.
    /// Requires: settings not null.
    /// Ensures: false when <c>AutoSaveEnabled</c> is false.
    /// Ensures (target, REQ-EDT-014, AC-EDT-015): with <c>AutoSaveOnCreate</c> true, a created change for a document that has
    /// no save path yet returns false until Save As gives one. Theme Library callers pass <c>respectCreateGate</c> false
    /// and always schedule when enabled.
    /// Gap: C400 (code suppresses created changes only when <c>AutoSaveOnCreate</c> is false and has no save-path input).
    /// </summary>
    public static bool ShouldSchedule(EditorSettingsDto settings, bool createdChange, bool respectCreateGate = true)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.AutoSaveEnabled)
            return false;
        if (respectCreateGate && createdChange && !settings.AutoSaveOnCreate)
            return false;

        return true;
    }

    /// <summary>
    /// Effective debounce delay from editor settings.
    /// Requires: settings not null.
    /// Ensures: result = max(5 s, interval &gt; 0 ? interval : 30 s).
    /// </summary>
    public static TimeSpan GetDelay(EditorSettingsDto settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var seconds = settings.AutosaveInterval > 0 ? settings.AutosaveInterval : 30;
        return TimeSpan.FromSeconds(Math.Max(MinimumIntervalSeconds, seconds));
    }
}
