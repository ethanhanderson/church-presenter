namespace ChurchPresenter.Data;

/// <summary>
/// The first choices of a new library: samples or not, which display is for which screen, and the look. The dialog changes nothing before
/// its last button, and each choice is also in Settings. Requires: the UI thread.
/// </summary>
public static class Setup
{
    /// <summary>True until the user went through the setup of a new library, or skipped it. It stays with the library.</summary>
    public static bool IsWaiting { get; internal set; }

    /// <summary>The samples go into a library with no presentations, and into no workspace that the user made for something else. Reading them takes everything off the screens, so nothing may be live.</summary>
    public static bool OffersSamples => AppLibrary.IsOpen && Library.All.Count == 0 && (IsWaiting || AppLibrary.Workspace is null or { IsDemo: true }) && LiveState.Current.Layers.All(l => !l.IsOn);

    /// <summary>
    /// The screen that each display gets, by its identity; empty for none. A new library gets a proposal: the first display that does not
    /// show the app is for the audience, and the next one is for the stage. Later it is what is set, so a visit for something else opens no screen.
    /// </summary>
    /// <param name="here">The display with the app's window.</param>
    public static Dictionary<string, string> Suggest(IReadOnlyList<Display> displays, string? here)
    {
        var live = LiveState.Current;
        var chosen = displays.ToDictionary(d => d.Id, d => live.ScreenOn(d.Id)?.Key ?? "");
        if (!IsWaiting || live.Screens.Any(s => s.Outputs.Any(o => o.Kind == OutputKind.Display))) return chosen;
        var free = displays.Where(d => d.Id != here).Select(d => d.Id).ToList();
        foreach (var (id, group) in free.Zip(new[] { ScreenGroup.Audience, ScreenGroup.Stage })) chosen[id] = live.ScreensIn(group).FirstOrDefault()?.Key ?? "";
        return chosen;
    }

    /// <summary>
    /// Gives the displays to the screens, and turns those screens on. Ensures: an output that is no display in the list stays: a window, a
    /// card, or a display that is not connected now.
    /// </summary>
    public static void Connect(IReadOnlyDictionary<string, string> chosen)
    {
        var live = LiveState.Current;
        foreach (var s in live.Screens.ToList())
        {
            var want = chosen.Where(c => c.Value == s.Key).Select(c => c.Key).ToList();
            var had = s.Outputs.Where(o => o.Kind == OutputKind.Display).Select(o => o.Display).ToHashSet();
            var next = s.Outputs.Where(o => o.Kind != OutputKind.Display || !chosen.ContainsKey(o.Display) || want.Contains(o.Display))
                .Concat(want.Where(id => !had.Contains(id)).Select(Displays.Find).OfType<Display>().Select(d => new ScreenOutput(Guid.CreateVersion7(), OutputKind.Display, d.Id, d.Name))).ToList();
            if (next.SequenceEqual(s.Outputs)) continue;
            live.SetOutputs(s, next);
            if (want.Any(id => !had.Contains(id))) s.IsEnabled = true;
        }
    }
}
