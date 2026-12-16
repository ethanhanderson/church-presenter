using System.Globalization;

namespace ChurchPresenter.Services.Administration;

/// <summary>
/// UI language, a UserUi preference (REQ-ADM-040, REQ-ADM-074). UI strings come from <c>.resw</c> resources through
/// <c>Windows.Globalization</c> in the host. Slide text is never translated. Gap: C653.
/// </summary>
public interface ILocalizationService
{
    /// <summary>Current UI language tag.</summary>
    string UiLanguage { get; }

    /// <summary>
    /// Sets the UI language.
    /// Ensures: returns true when a restart is needed to apply it; never changes slide text or content language metadata.
    /// </summary>
    bool SetUiLanguage(string languageTag);
}

/// <summary>Clock display mode (REQ-ADM-041).</summary>
public enum ClockHourMode
{
    /// <summary>Follow the culture.</summary>
    Culture,

    /// <summary>12-hour with AM/PM.</summary>
    TwelveHour,

    /// <summary>24-hour.</summary>
    TwentyFourHour,
}

/// <summary>
/// Formats system clock values for stage providers and message tokens (REQ-ADM-041, REQ-STG-002). Gap: C625.
/// </summary>
public static class ClockFormat
{
    /// <summary>
    /// Ensures: <see cref="ClockHourMode.TwentyFourHour"/> gives <c>HH:mm</c>; <see cref="ClockHourMode.TwelveHour"/> gives
    /// <c>h:mm tt</c>; <see cref="ClockHourMode.Culture"/> uses the culture short time pattern. Timer duration entry stays h:m:s.
    /// </summary>
    public static string Format(DateTimeOffset time, ClockHourMode mode, CultureInfo culture) =>
        throw new NotImplementedException("Skeleton stub: 12/24-hour clock format.");
}
