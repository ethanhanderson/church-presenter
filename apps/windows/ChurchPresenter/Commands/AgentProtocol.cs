using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace ChurchPresenter.Commands;

/// <summary>One command that an agent can give. Usage is what follows the name.</summary>
public sealed record CommandInfo(string Name, string Usage, string Help);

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
        new("list", "<kind> [--folder F] [--find text]", "The items of a kind: name, id, folder and a short line"),
        new("get", "<kind> <name or id>... [--out file]", "Items as JSON. Edit that and give it to apply. All items of a kind: get <kind> --all"),
        new("apply", "[file...] [--dry-run] [--force]", "Makes the app have these items: updates and new ones, as one undo step. Reads standard input when there is no file"),
        new("set", "<kind> <name> <path=value>... [--dry-run]", "Changes single values: set theme Sunday Slides[0].Objects[0].FontSize=80. Items[+]=… adds to a list"),
        new("delete", "<kind> <name or id>... [--force]", "Deletes items. They stay in Recently deleted for 30 days"),
        new("restore", "[name or id]", "Brings a deleted item back. With no name: lists the deleted items"),
        new("undo", "", "Undoes your last change, if nobody changed anything after it"),
        new("text", "<presentation> [--out file]", "The words of a presentation as plain text: [Verse 1] starts a group, an empty line starts a slide"),
        new("set-text", "<presentation> [file] [--kind song|presentation] [--theme T/S] [--folder F] [--headings] [--revision R] [--dry-run]", "Writes the words from that text form. Makes the presentation when it is new. With --headings, a new song can have lines such as Verse 1 or Chorus: in place of [Verse 1]"),
        new("apply-theme", "<theme/slide> <presentation>... [--folder F] [--dry-run]", "Gives presentations the style of a theme slide, as one undo step"),
        new("import", "<file>... [--folder F]", "Copies media or audio files into the library"),
        new("render", "<kind> <name> --out file.png [--slide n] [--width n] [--output]", "A picture of a presentation, theme, prop, stage-layout or shader, or of a screen now: render screen Lobby --out a.png. --output draws it as the displays do, not as the previews do"),
        new("live", "'<line>'... [--dry-run]", "Runs script lines on the live output: live 'goto(\"Doxology\")' 'look(\"Teaching\")'. describe live lists the functions"),
        new("open", "<service>", "Opens a service on the Show page"),
        new("show", "", "Opens the window, or brings it to the front"),
        new("stop", "", "Ends the app when it has no window open"),
    ];

    /// <summary>The options that take a value. Every other option is a switch.</summary>
    public static readonly string[] ValueFlags = ["folder", "find", "out", "slide", "width", "kind", "theme", "revision", "data"];
    public static readonly string[] Switches = ["dry-run", "force", "all", "output", "headings"];

    public static string Request(string command, IEnumerable<string> args, IReadOnlyDictionary<string, string> flags, IEnumerable<(string Name, string Text)> inputs) => new JsonObject
    {
        ["v"] = Version, ["command"] = command, ["args"] = new JsonArray([.. args.Select(a => (JsonNode)a)]),
        ["flags"] = new JsonObject(flags.Select(f => KeyValuePair.Create(f.Key, (JsonNode?)f.Value))),
        ["inputs"] = new JsonArray([.. inputs.Select(i => new JsonObject { ["name"] = i.Name, ["text"] = i.Text })]),
    }.ToJsonString();
}
