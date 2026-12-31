using ChurchPresenter.Data;

namespace ChurchPresenter.Commands;

/// <summary>The words of the interface for the kinds of a package, in the order that a person looks for them.</summary>
static class PackageText
{
    static readonly (string Key, string One, string Many)[] Words =
    [
        ("playlist", "Service", "Services"), ("presentation", "Presentation", "Presentations"), ("media", "Media", "Media"), ("audio-playlist", "Audio playlist", "Audio playlists"),
        ("theme", "Theme", "Themes"), ("shader", "Shader", "Shaders"), ("style", "Style", "Styles"), ("prop", "Prop", "Props"), ("mask", "Mask", "Masks"), ("stage-layout", "Stage layout", "Stage layouts"),
        ("timer", "Timer", "Timers"), ("message", "Message", "Messages"), ("macro", "Macro", "Macros"), ("group", "Group", "Groups"), ("label", "Label", "Labels"),
    ];

    public static string One(Kind kind) => Words.First(w => w.Key == kind.Key).One;
    public static string Many(Kind kind) => Words.First(w => w.Key == kind.Key).Many;
    public static int Place(Kind kind) => Array.FindIndex(Words, w => w.Key == kind.Key);
    public static IEnumerable<Kind> Kinds => Words.Select(w => Commands.Kinds.Of(w.Key));
    public static string Items(int n) => n == 1 ? "1 item" : $"{n} items";

    /// <summary>A service has a date beside its name, because most services have one name.</summary>
    public static string NameOf(Kind kind, string id, string name) => kind.Key == "playlist" && Plans.All.FirstOrDefault(p => p.Id.ToString() == id) is { } plan ? plan.IsTemplate ? $"{plan.Name} (template)" : plan.ShortName : name;
}
