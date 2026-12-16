namespace ChurchPresenter.Services.Settings;

/// <summary>
/// Recent choices of one picker, kept in <see cref="RecentFilesState.Pickers"/> (machine-local <c>MachineState/RecentFiles.json</c>).
/// A picker id names one dropdown, such as <c>look-theme:{feedId}</c> for the Slide theme of one audience screen in Looks.
/// </summary>
public static class RecentPicks
{
    /// <summary>Most recent choices kept per picker.</summary>
    public const int MaxPerPicker = 6;

    /// <summary>Picker id of the Slide theme dropdown of one audience screen in Looks.</summary>
    public static string LookThemePicker(string feedId) => $"look-theme:{feedId}";

    /// <summary>Recent choices of a picker, newest first.</summary>
    /// <remarks>Ensures: an unknown picker gives an empty list; the stored list is not changed.</remarks>
    public static IReadOnlyList<string> Get(RecentFilesState state, string pickerId)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Pickers.TryGetValue(pickerId, out List<string>? picks) ? [.. picks] : [];
    }

    /// <summary>Records a choice as the newest for a picker.</summary>
    /// <remarks>
    /// Ensures: the choice is first; an earlier copy of it (ordinal, case-insensitive) is removed;
    /// the list holds at most <see cref="MaxPerPicker"/> choices; other pickers do not change.
    /// </remarks>
    public static void Push(RecentFilesState state, string pickerId, string choice)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(choice);
        if (!state.Pickers.TryGetValue(pickerId, out List<string>? picks))
        {
            picks = [];
            state.Pickers[pickerId] = picks;
        }

        picks.RemoveAll(existing => string.Equals(existing, choice, StringComparison.OrdinalIgnoreCase));
        picks.Insert(0, choice);
        if (picks.Count > MaxPerPicker)
            picks.RemoveRange(MaxPerPicker, picks.Count - MaxPerPicker);
    }
}
