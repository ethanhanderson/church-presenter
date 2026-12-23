using Windows.UI;

namespace ChurchPresenter.Data;

public enum RegionKind { Current, Next, Clock, Timer, Message, Notes }

/// <summary>One element of a stage layout, in 1920×1080 output pixels.</summary>
public sealed record StageRegion(RegionKind Kind, double X, double Y, double W, double H)
{
    public string Label => Kind switch
    {
        RegionKind.Current => "Current slide",
        RegionKind.Next => "Next slide",
        RegionKind.Clock => "Clock",
        RegionKind.Timer => "Timer",
        RegionKind.Message => "Stage message",
        _ => "Slide notes",
    };
}

public sealed class StageLayout : IContent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public string Name { get; set; } = "";
    /// <summary>The stage screens that show this layout now.</summary>
    public string UsedBy => string.Join(", ", LiveState.Current.ScreensIn(ScreenGroup.Stage).Where(s => s.Look == Name).Select(s => s.Name));
    public List<StageRegion> Regions { get; init; } = [];
    public string Detail => $"{Regions.Count} element{(Regions.Count == 1 ? "" : "s")}{(UsedBy.Length > 0 ? " · " + UsedBy : "")}";

    /// <summary>A new layout with the current and next slides, named so it does not clash with a layout that exists.</summary>
    public static StageLayout Blank()
    {
        var name = "New layout";
        for (var n = 2; All.Any(l => l.Name == name); n++) name = $"New layout {n}";
        return new() { Name = name, Regions = [new(RegionKind.Current, 96, 96, 1728, 560), new(RegionKind.Next, 96, 700, 1728, 280)] };
    }

    public static List<StageLayout> All { get; } = [];

    /// <summary>The layouts a new library starts with.</summary>
    public static List<StageLayout> Samples() =>
    [
        new() { Name = "Band", Regions =
        [
            new(RegionKind.Current, 60, 60, 1800, 560),
            new(RegionKind.Next, 60, 660, 1180, 300),
            new(RegionKind.Clock, 1280, 660, 580, 140),
            new(RegionKind.Timer, 1280, 820, 580, 140),
            new(RegionKind.Message, 0, 990, 1920, 90),
        ] },
        new() { Name = "Pastor", Regions =
        [
            new(RegionKind.Notes, 60, 60, 1200, 900),
            new(RegionKind.Clock, 1320, 60, 540, 200),
            new(RegionKind.Timer, 1320, 300, 540, 260),
            new(RegionKind.Next, 1320, 600, 540, 360),
            new(RegionKind.Message, 0, 990, 1920, 90),
        ] },
        new() { Name = "Lyrics + next", Regions =
        [
            new(RegionKind.Current, 60, 60, 1800, 620),
            new(RegionKind.Next, 60, 720, 1800, 300),
        ] },
        new() { Name = "Clock only", Regions =
        [
            new(RegionKind.Clock, 360, 300, 1200, 480),
        ] },
        new() { Name = "Worship leader", Regions =
        [
            new(RegionKind.Current, 60, 60, 1180, 620),
            new(RegionKind.Notes, 1280, 60, 580, 620),
            new(RegionKind.Next, 60, 720, 1180, 240),
            new(RegionKind.Clock, 1280, 720, 580, 240),
            new(RegionKind.Message, 0, 990, 1920, 90),
        ] },
    ];

    public static Color RegionAccent(RegionKind k) => k switch
    {
        RegionKind.Current => Color.FromArgb(255, 0x60, 0xA5, 0xFA),
        RegionKind.Next => Color.FromArgb(255, 0x94, 0xA3, 0xB8),
        RegionKind.Clock => Color.FromArgb(255, 0x34, 0xD3, 0x99),
        RegionKind.Timer => Color.FromArgb(255, 0xFB, 0xBF, 0x24),
        RegionKind.Message => Color.FromArgb(255, 0xF8, 0x71, 0x71),
        _ => Color.FromArgb(255, 0xC0, 0x84, 0xFC),
    };
}
