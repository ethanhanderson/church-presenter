namespace ChurchPresenter.Data;

/// <summary>
/// How the Show page shares the window between its parts, in device-independent pixels. A large window gives each part more room, and a small
/// one keeps the slides first. The live column has the share of the window that the user gave it, so it fits on a laptop and on a large
/// display with one choice.
/// </summary>
public static class ShowSpace
{
    /// <summary>The smallest live column: each clear button has its word, and the name of the open tab stands beside the tabs.</summary>
    public const double LiveLeast = 320;
    /// <summary>The slides always keep this much: two cards in a row, and the bar under them.</summary>
    public const double SlidesLeast = 480;
    const double UsualShare = 0.21, LiveMargins = 24;

    /// <summary>The part of the window that the user gave the live column, or null for the usual one. It belongs to this computer.</summary>
    public static double? LiveShare { get; set; }
    public static event Action? Restored;

    /// <summary>Takes the stored share. A value that is no part of a window counts as none.</summary>
    public static void Restore(double? share)
    {
        LiveShare = share is > 0 and < 1 ? share : null;
        Restored?.Invoke();
    }

    /// <summary>The service outline, and the list of media sources under it.</summary>
    public static double Sidebar(double window) => Math.Clamp(Math.Floor(window * 0.165), 216, 300);

    /// <summary>The tallest preview. What is under it, such as the timers, keeps its place also in a low window.</summary>
    public static double PreviewMost(double height) => Math.Max(140, Math.Floor(height * 0.42));

    /// <summary>The widest live column: the slides keep their room, and a 16:9 preview as wide as the column is not too tall.</summary>
    public static double LiveMost(double window, double height, double sidebar) =>
        Math.Max(LiveLeast, Math.Floor(Math.Min(window - sidebar - SlidesLeast, PreviewMost(height) * 16 / 9 + LiveMargins)));

    public static double Live(double window, double height, double sidebar) =>
        Math.Clamp(Math.Round(LiveShare is { } share ? window * share : Math.Min(window * UsualShare, 480)), LiveLeast, LiveMost(window, height, sidebar));

    /// <summary>The media pane until the user gives it another height: a third of the page, and at least one whole row of cards.</summary>
    public static double Media(double height) => Math.Min(Math.Max(260, Math.Floor(height / 3)), Math.Max(0, height - 240));

    /// <summary>The width that a card should have in a pane, from the one that its size slider asks for. A narrow pane has smaller cards, so that more of them show.</summary>
    public static double Wish(double size, double pane) => size * Math.Clamp(pane / 1000, 0.8, 1.1);

    /// <summary>
    /// Cards that fill a row, each as near to the wish as the room allows. Ensures: at least one column, and the cards with their gaps are not
    /// wider than the room.
    /// </summary>
    public static (int Columns, double Width) Cards(double room, double wish, double gap)
    {
        int columns = Math.Max(1, (int)((room + gap) / (wish + gap) + 0.5));
        return (columns, Math.Max(0, Math.Floor((room + gap) / columns - gap)));
    }
}
