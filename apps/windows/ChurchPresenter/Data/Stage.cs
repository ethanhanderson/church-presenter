using System.Collections.ObjectModel;
using Windows.UI;

namespace ChurchPresenter.Data;

/// <summary>
/// What a stage screen shows, for the people on the stage: a canvas of 1920×1080 with objects as a slide has them. Their words can have live
/// parts, such as {next} and {clock}; see <see cref="LiveParts"/>. On a screen of another shape the boxes stretch with the screen.
/// </summary>
public sealed class StageLayout : Observable, IContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    string _name = "";
    public string Name { get => _name; set => Set(ref _name, value); }
    /// <summary>The bottom one first.</summary>
    [Stored] public ObservableCollection<CanvasObject> Objects { get; } = [];
    /// <summary>The stage screens that show this layout now.</summary>
    public string UsedBy => string.Join(", ", LiveState.Current.ScreensIn(ScreenGroup.Stage).Where(s => s.Look == Name).Select(s => s.Name));
    public string Detail => $"{Objects.Count} object{(Objects.Count == 1 ? "" : "s")}{(UsedBy.Length > 0 ? " · " + UsedBy : "")}";
    public override string ToString() => Name;

    /// <summary>A new layout with the current and next slides, named so it does not clash with a layout that exists.</summary>
    public static StageLayout Blank() => new() { Name = Library.FreeName("New layout", All.Select(l => l.Name)), Objects = { LiveParts.Slide(96, 96, 1728, 560), LiveParts.Next(96, 700, 1728, 280) } };

    public static List<StageLayout> All { get; } = [];
    public static StageLayout? Find(string name) => All.Find(l => l.Name == name);

    /// <summary>The layouts a new library starts with.</summary>
    public static List<StageLayout> Samples() =>
    [
        new() { Name = "Band", Objects =
        {
            LiveParts.Slide(60, 60, 1800, 560), LiveParts.Next(60, 660, 1180, 300), LiveParts.Clock(1280, 660, 580, 140), LiveParts.Timer("", 1280, 810, 580, 110), LiveParts.TimerName(1280, 920, 580, 40), LiveParts.Message(0, 990, 1920, 90),
        } },
        new() { Name = "Pastor", Objects =
        {
            LiveParts.Notes(60, 60, 1200, 900), LiveParts.Clock(1320, 60, 540, 200), LiveParts.Timer("", 1320, 300, 540, 200), LiveParts.TimerName(1320, 500, 540, 50), LiveParts.Next(1320, 600, 540, 360), LiveParts.Message(0, 990, 1920, 90),
        } },
        new() { Name = "Lyrics + next", Objects = { LiveParts.Slide(60, 60, 1800, 620), LiveParts.Next(60, 720, 1800, 300) } },
        new() { Name = "Clock only", Objects = { LiveParts.Clock(360, 300, 1200, 480) } },
        new() { Name = "Worship leader", Objects =
        {
            LiveParts.Slide(60, 60, 1180, 620), LiveParts.Notes(1280, 60, 580, 620), LiveParts.Next(60, 720, 1180, 240), LiveParts.Clock(1280, 720, 580, 240), LiveParts.Message(0, 990, 1920, 90),
        } },
    ];
}
