using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ChurchPresenter.Commands;

/// <summary>One command that an agent can give. Usage is what follows the name. It must name every option, because the app refuses the others.</summary>
public sealed record CommandInfo(string Name, string Usage, string Help)
{
    /// <summary>The options in Usage, without the two lines.</summary>
    public string[] Options { get; } = Regex.Matches(Usage, "--([a-z-]+)").Select(m => m.Groups[1].Value).ToArray();
}

/// <summary>
/// What the app and cpres.exe agree on. Both compile this file. A request is one line of JSON:
/// {"v":1, "command":"get", "args":["theme","Sunday"], "flags":{"dry-run":true}, "inputs":[{"name":"a.json","text":"…"}]}.
/// The answer is one line: {"ok":true, "result":…} or {"ok":false, "error":{"code":"conflict", "message":"…"}}.
/// A result with a "file" property holds a picture as base64, which cpres writes to --out.
/// </summary>
public static class AgentProtocol
{
    public const int Version = 1;

    /// <summary>The longest line, in characters. A request with more is refused, so a mistake cannot fill the memory.</summary>
    public const int MaxLine = 64 * 1024 * 1024;

    /// <summary>One value for each library folder, so that a test library never answers for the user's own.</summary>
    public static string KeyOf(string libraryRoot) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(libraryRoot.ToUpperInvariant())));

    public static string PipeOf(string libraryRoot) => $"ChurchPresenter.{KeyOf(libraryRoot)}";

    public static readonly CommandInfo[] Commands =
    [
        new("status", "", "What is open, what is on the screens, and what you are allowed to do"),
        new("kinds", "", "The kinds of content and settings, with how many there are"),
        new("describe", "<kind>", "The format of a kind: its rules and its JSON schema"),
        new("list", "<kind> [--folder F] [--find text] [--unused]", "The items of a kind: name, id, folder and a short line. --find looks in the name, and for a presentation also in its words, folder, author and CCLI number, best first. list media --unused has only the files that nothing uses"),
        new("get", "<kind> <name or id>... [--all] [--out file]", "Items as JSON. Edit that and give it to apply. All items of a kind: get <kind> --all"),
        new("apply", "[file...] [--dry-run] [--force]", "Makes the app have these items: updates and new ones, as one undo step. Reads standard input when there is no file"),
        new("set", "<kind> <name> <path=value>... [--dry-run] [--force]", "Changes single values: set theme Sunday Slides[0].Objects[0].FontSize=80. Items[+]=… adds to a list"),
        new("delete", "<kind> <name or id>... [--dry-run] [--force]", "Deletes items. They stay in Recently deleted for 30 days. --force deletes also what something uses"),
        new("restore", "[name or id]", "Brings a deleted item back. With no name: lists the deleted items"),
        new("undo", "", "Undoes your last change, if nobody changed anything after it"),
        new("text", "<presentation> [--out file]", "The words of a presentation as plain text: [Verse 1] starts a group, an empty line starts a slide"),
        new("set-text", "<presentation> [file] [--kind song|presentation] [--theme T/S] [--folder F] [--headings] [--revision R] [--dry-run] [--force]", "Writes the words from that text form. Makes the presentation when it is new. With --headings, a new song can have lines such as Verse 1 or Chorus: in place of [Verse 1]"),
        new("apply-theme", "<theme[/slide]> <presentation>... [--folder F] [--dry-run]", "Gives presentations the style of a theme, as one undo step: of one theme slide, or of the one that is for each slide"),
        new("versions", "[join|split|new] [presentation]... [--folder F] [--all] [--dry-run]", "Songs with more than one version, such as one for each music group. With no name: those songs, and the pairs that may be one song. join <id> <id>... makes one song of several, and the first gives the title. join --all [folder]... joins those that have one title and nearly the same words, in all folders or in these. split <id> makes a version a song of its own. new <id> --folder F makes another version from one"),
        new("resize", "<width>x<height> <presentation>... [--dry-run]", "Gives the slides of presentations another size, with their objects in the new proportions, as one undo step: resize 1440x1080 \"Sermon\" for 4:3. The usual size is 1920x1080"),
        new("import", "<file>... [--folder F] [--kind song|presentation] [--different keep|replace|both] [--apart] [--without \"item;item\"] [--name N] [--time hh:mm] [--dry-run]", "Copies media or audio files into the library. Or makes a presentation from one PowerPoint file (.pptx), with a list of what is not the same as there. Or brings in songs of ProPresenter 7 or later: .pro files, or a folder with them and with themes. Each folder becomes a library folder, a song that is there already stays as it is, and --kind presentation is for files that are no songs. Or makes services from one playlist file of ProPresenter (.proplaylist), with the songs, presentations, cues and media that the library does not have; --without leaves items out by their names, --name is for playlists that only have a date, and --time is the time of day of the services. Or brings in one package (.cppackage) of another library, as one undo step; --different says what to do with items that are here and differ, and without it the newer one wins"),
        new("export", "<kind> <name or id>... --out file.cppackage [--all] [--no-media] [--no-fonts]", "Writes items to a package for another PC, with all that they use: themes, media, fonts, macros and so on. A font goes along when its maker allows copies and the user did not leave it out before. export playlist \"Sunday worship 2026-12-27\" --out sunday.cppackage"),
        new("render", "<kind> <name> --out file.png [--slide n] [--width n]", "A picture of a presentation, theme, prop, stage-layout, shader or effect, or of a screen now: render screen Lobby --out a.png. It is what the displays show; a video shows its still"),
        new("live", "'<line>'... [--dry-run] [--force]", "Runs script lines on the live output: live 'goto(\"Doxology\")' 'look(\"Teaching\")'. describe live lists the functions"),
        new("pattern", "[grid|bars|steps|focus|words|solid|sync|off] [--screen S] [--text T] [--logo image] [--color #RRGGBB]", "Covers the screens with a test pattern, or takes it away with off. With no name: which one is on"),
        new("performance", "[--reset]", "How fast the app is: the time until it shows the service, from a click to the display, and which pictures of each output came late. --reset counts from now on"),
        new("open", "<service>", "Opens a service on the Show page"),
        new("show", "", "Opens the window, or brings it to the front"),
        new("stop", "", "Ends the app when it has no window open"),
    ];

    /// <summary>The options that take a value. Every other option is a switch.</summary>
    public static readonly string[] ValueFlags = ["folder", "find", "out", "slide", "width", "kind", "theme", "revision", "data", "workspace", "screen", "text", "logo", "color", "different", "without", "name", "time"];
    public static readonly string[] Switches = ["dry-run", "force", "all", "headings", "reset", "unused", "no-media", "no-fonts", "apart"];

    /// <summary>
    /// True for a command that can change the content, the screens or what is open. cpres then wants to know which workspace, when there are several.
    /// </summary>
    public static bool Changes(string command, IReadOnlyCollection<string> args, IReadOnlyDictionary<string, string> flags) =>
        flags.GetValueOrDefault("dry-run") != "true" && command switch
        {
            "apply" or "set" or "delete" or "undo" or "set-text" or "apply-theme" or "resize" or "import" or "live" or "open" => true,
            "restore" or "versions" or "pattern" => args.Count > 0,
            _ => false,
        };

    public static string Request(string command, IEnumerable<string> args, IReadOnlyDictionary<string, string> flags, IEnumerable<(string Name, string Text)> inputs) => new JsonObject
    {
        ["v"] = Version, ["command"] = command, ["args"] = new JsonArray([.. args.Select(a => (JsonNode)a)]),
        ["flags"] = new JsonObject(flags.Select(f => KeyValuePair.Create(f.Key, (JsonNode?)f.Value))),
        ["inputs"] = new JsonArray([.. inputs.Select(i => new JsonObject { ["name"] = i.Name, ["text"] = i.Text })]),
    }.ToJsonString();
}
