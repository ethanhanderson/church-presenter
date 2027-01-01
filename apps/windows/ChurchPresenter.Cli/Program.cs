using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using ChurchPresenter.Commands;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Cli;

/// <summary>
/// cpres.exe sends one command to ChurchPresenter and prints the answer. It knows nothing about the content: the app checks and
/// does everything. When the app is closed, this starts it with no window. The result goes to standard output and an error to
/// standard error.
/// </summary>
static class Program
{
    const int Failed = 1, BadUsage = 2, Conflict = 3, Denied = 4, NoApp = 5;
    static readonly UTF8Encoding Utf8 = new(false);
    static readonly JsonSerializerOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static readonly JsonSerializerOptions Indented = new(Compact) { WriteIndented = true };

    /// <summary>This one needs no app, so the app does not know it.</summary>
    static readonly CommandInfo ListWorkspaces = new("workspaces", "", "The workspaces of this computer. Each has its own songs, services, themes and media. \"last\" is the one that the app opens");
    static IEnumerable<CommandInfo> Commands => AgentProtocol.Commands.Append(ListWorkspaces);

    sealed class Stop(int code, string message) : Exception(message) { public int Code { get; } = code; }

    static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Utf8;
        try { return await Run(args); }
        catch (Stop s) { Console.Error.WriteLine($"error: {s.Message}"); return s.Code; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.Error.WriteLine($"error: {e.Message}"); return Failed; }
    }

    static async Task<int> Run(string[] args)
    {
        var (words, flags) = Parse(args);
        if (words.Count == 0 || words[0] == "help" || flags.ContainsKey("help")) return Help(words.Where(w => w != "help").FirstOrDefault());
        var command = words[0];
        words.RemoveAt(0);
        if (Commands.All(c => c.Name != command)) throw new Stop(BadUsage, $"There is no command \"{command}\". See cpres help.");
        flags.Remove("out", out var file);
        flags.Remove("data", out var data);
        flags.Remove("workspace", out var workspace);
        if (command == ListWorkspaces.Name) { Print(command, Listed(), file); return 0; }
        if (command == "render" && file is null) throw new Stop(BadUsage, "render needs --out file.png.");
        // The app writes a package itself, because it can be larger than an answer. The app runs in another folder than this command.
        if (command == "export") (flags["out"], file) = (Path.GetFullPath(file ?? throw new Stop(BadUsage, "export needs --out file.cppackage.")), null);

        var paths = Choose(data, workspace, AgentProtocol.Changes(command, words, flags));
        var inputs = Inputs(command, words);
        // Beside the answer and not in it, so that a script can read the answer.
        Console.Error.WriteLine(paths.IsListed ? $"workspace: {Workspaces.At(paths.Root).Name}" : $"library: {paths.Root}");
        var answer = await Send(paths, command, AgentProtocol.Request(command, words, flags, inputs));

        if (answer["ok"]?.GetValue<bool>() != true)
        {
            var code = answer["error"]?["code"]?.ToString();
            throw new Stop(code switch { "usage" => BadUsage, "conflict" => Conflict, "denied" => Denied, _ => Failed }, $"{answer["error"]?["message"]} ({code})");
        }
        Print(command, answer["result"], file);
        return 0;
    }

    /// <summary>
    /// The library that a command works on. Ensures: with several workspaces, a command that changes something goes only to one that the user
    /// named. The one that was open last can be the real one, and an agent that tests something does not know that.
    /// </summary>
    static LibraryPaths Choose(string? data, string? workspace, bool changes)
    {
        if (data is not null && workspace is not null) throw new Stop(BadUsage, "Use --data or --workspace, and not both.");
        if (data is not null) return LibraryPaths.Resolve(["--data", data]);
        if (workspace is not null)
            return Workspaces.Find(workspace) switch
            {
                [var one] => LibraryPaths.Resolve(["--workspace", one.Folder]),
                [] => throw new Stop(BadUsage, $"There is no workspace \"{workspace}\". The workspaces are {Names(w => w.Name)}."),
                _ => throw new Stop(BadUsage, $"Two workspaces have the name \"{workspace}\". Give the folder: {Names(w => w.Folder)}."),
            };
        var paths = LibraryPaths.Resolve([]);
        if (changes && paths.IsListed && Workspaces.All().Count > 1) throw new Stop(BadUsage, $"There is more than one workspace, so nothing was done. Say which one this changes, with --workspace: {Names(w => w.Name)}.");
        return paths;
        static string Names(Func<Workspace, string> name) => string.Join(", ", Workspaces.All().Select(w => $"\"{name(w)}\""));
    }

    static JsonArray Listed()
    {
        var last = LibraryPaths.Resolve([]).Root;
        return new([.. Workspaces.All().Select(w => (JsonNode)new JsonObject { ["name"] = w.Name, ["isDemo"] = w.IsDemo, ["last"] = Workspaces.Same(w.Folder, last), ["isHere"] = w.IsHere, ["folder"] = w.Folder })]);
    }

    static (List<string> Words, Dictionary<string, string> Flags) Parse(string[] args)
    {
        var words = new List<string>();
        var flags = new Dictionary<string, string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--") { words.AddRange(args[(i + 1)..]); break; }
            if (args[i] is "-h" or "-?" or "--help") { flags["help"] = "true"; continue; }
            if (!args[i].StartsWith("--", StringComparison.Ordinal)) { words.Add(args[i]); continue; }
            var (name, value) = args[i][2..].Split('=', 2) is [var a, var b] ? (a, b) : (args[i][2..], null);
            if (AgentProtocol.Switches.Contains(name)) flags[name] = value ?? "true";
            else if (!AgentProtocol.ValueFlags.Contains(name)) throw new Stop(BadUsage, $"There is no option --{name}. The options are {string.Join(", ", AgentProtocol.ValueFlags.Concat(AgentProtocol.Switches).Select(f => $"--{f}"))}. Put -- before a word that starts with --.");
            else flags[name] = value ?? (i + 1 < args.Length ? args[++i] : throw new Stop(BadUsage, $"--{name} needs a value."));
        }
        return (words, flags);
    }

    /// <summary>The texts for a command that takes files. A file name is taken out of the words, because the app does not read it.</summary>
    static List<(string, string)> Inputs(string command, List<string> words)
    {
        var texts = new List<(string, string)>();
        switch (command)
        {
            case "apply":
                if (words.Count == 0) words.Add("-");
                foreach (var f in words) texts.Add(f == "-" ? ("input", FromInput(command)) : (Path.GetFileName(f), FromFile(f)));
                words.Clear();
                break;
            case "set-text":
                if (words.Count > 1 && words[^1] == "-") words.RemoveAt(words.Count - 1);
                else if (words.Count > 1 && File.Exists(words[^1])) { texts.Add((Path.GetFileName(words[^1]), FromFile(words[^1]))); words.RemoveAt(words.Count - 1); break; }
                // A name that looks like a file is most often a file that is not there, and not the last word of a title.
                else if (words.Count > 1 && Path.HasExtension(words[^1])) throw new Stop(Failed, $"There is no file {words[^1]}.");
                texts.Add(("input", FromInput(command)));
                break;
            case "live" when words.Count == 0 || words is ["-"]:
                words.Clear();
                texts.Add(("input", FromInput(command)));
                break;
            case "import":
                // The app runs in another folder than this command.
                for (int i = 0; i < words.Count; i++) words[i] = Path.GetFullPath(words[i]);
                break;
        }
        return texts;
    }

    static string FromFile(string path)
    {
        if (!File.Exists(path)) throw new Stop(Failed, $"There is no file {path}.");
        using var stream = File.OpenRead(path);
        return Decode(stream, path);
    }

    static string FromInput(string command)
    {
        if (!Console.IsInputRedirected) throw new Stop(BadUsage, $"{command} needs a file, or text on standard input.");
        using var stream = Console.OpenStandardInput();
        return Decode(stream, "the input");
    }

    /// <summary>UTF-8, or what the mark at the start says: Windows PowerShell writes UTF-16. Other text is an error, not wrong letters.</summary>
    static string Decode(Stream stream, string name)
    {
        using var reader = new StreamReader(stream, new UTF8Encoding(false, throwOnInvalidBytes: true), detectEncodingFromByteOrderMarks: true);
        try { return reader.ReadToEnd(); }
        catch (DecoderFallbackException) { throw new Stop(Failed, $"{name} is not UTF-8 text. Save it as UTF-8."); }
    }

    // ---- The connection ----

    static async Task<JsonNode> Send(LibraryPaths paths, string command, string request)
    {
        await using var pipe = await Connect(paths, command);
        await pipe.WriteAsync(Utf8.GetBytes(request + "\n"));
        await pipe.FlushAsync();
        using var reader = new StreamReader(pipe, Utf8);
        var line = await reader.ReadLineAsync() ?? throw new Stop(NoApp, "The app closed before it answered. Use status and get to see what it did.");
        return JsonNode.Parse(line)!;
    }

    static async Task<NamedPipeClientStream> Connect(LibraryPaths paths, string command)
    {
        var root = paths.Root;
        if (await Try(root, 300) is { } open) return open;
        if (command == "stop") { Console.WriteLine("The app is not running."); Environment.Exit(0); }
        var exe = Path.Combine(AppContext.BaseDirectory, "ChurchPresenter.exe");
        if (!File.Exists(exe)) throw new Stop(NoApp, $"The app is not running, and {exe} is not there to start.");
        var until = DateTime.UtcNow.AddSeconds(40);
        while (DateTime.UtcNow < until)
        {
            // Through the shell, so that the app does not keep this command's output open after this command ends.
            var start = new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = AppContext.BaseDirectory };
            start.ArgumentList.Add("--background");
            // The first start of all makes the first workspace, so it cannot name one.
            if (!paths.IsListed || paths.MustExist) { start.ArgumentList.Add(paths.IsListed ? "--workspace" : "--data"); start.ArgumentList.Add(root); }
            using var app = Process.Start(start);
            // It ends at once when another one runs. That one can be starting, or be on its way out; then a new start helps.
            var again = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < until && (app is { HasExited: false } || DateTime.UtcNow < again))
                if (await Try(root, 250) is { } pipe) return pipe;
        }
        throw new Stop(NoApp, "The app did not answer in 40 seconds. If its window is open, it can be an older version: close it and try again.");
    }

    static async Task<NamedPipeClientStream?> Try(string root, int milliseconds)
    {
        var pipe = new NamedPipeClientStream(".", AgentProtocol.PipeOf(root), PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try { await pipe.ConnectAsync(milliseconds); return pipe; }
        catch (Exception e)
        {
            await pipe.DisposeAsync();
            if (e is UnauthorizedAccessException) throw new Stop(NoApp, "The app runs as another user, or as administrator while this command does not. Run both the same way.");
            if (e is TimeoutException or IOException) return null;
            throw;
        }
    }

    // ---- The answer ----

    static void Print(string command, JsonNode? result, string? file)
    {
        if (result is JsonObject { } picture && picture["file"] is { } bytes)
        {
            File.WriteAllBytes(file!, Convert.FromBase64String(bytes.ToString()));
            Console.WriteLine($"{Path.GetFullPath(file!)} ({picture["width"]}×{picture["height"]})");
            return;
        }
        var text = command == "text" ? result!["text"]!.ToString() : Format(command, result);
        if (file is null) Console.Write(text);
        else
        {
            File.WriteAllText(file, text, Utf8);
            Console.WriteLine(Path.GetFullPath(file));
        }
        // Beside the words and not in them, so that the file is only words.
        if (command == "text") Console.Error.WriteLine($"revision: {result!["revision"]}");
    }

    /// <summary>A list has one item on each line, which is short to read and still JSON. Everything else is indented.</summary>
    static string Format(string command, JsonNode? result)
    {
        if (command == "get" || result is not JsonArray list) return (result?.ToJsonString(Indented) ?? "null").ReplaceLineEndings("\n") + "\n";
        return list.Count == 0 ? "[]\n" : $"[\n{string.Join(",\n", list.Select(i => $"  {i?.ToJsonString(Compact) ?? "null"}"))}\n]\n";
    }

    static int Help(string? command)
    {
        if (command is not null)
        {
            var c = Commands.FirstOrDefault(c => c.Name == command) ?? throw new Stop(BadUsage, $"There is no command \"{command}\".");
            Console.WriteLine($"cpres {c.Name} {c.Usage}\n\n{c.Help}.");
            return 0;
        }
        Console.WriteLine("""
            cpres works on the content and settings of ChurchPresenter. The app does not have to be open.

            To change an item:
              cpres describe theme                   what a theme can have
              cpres get theme Sunday --out a.json    the theme as JSON
              cpres apply a.json --dry-run           what would change
              cpres apply a.json                     changes it, as one undo step in the app
              cpres render theme Sunday --out a.png  how it looks

            Commands:
            """);
        int width = Commands.Max(c => c.Name.Length) + 2;
        foreach (var c in Commands) Console.WriteLine($"  {c.Name.PadRight(width)}{c.Help}");
        Console.WriteLine("""

            cpres help <command> shows how to use one. --workspace <name> says which workspace a command works on.
            With several workspaces, a command that changes something needs it. Without it, a command that only reads uses
            the workspace that was open last. --data <folder> uses a library that is no workspace, for a test.
            --out <file> writes the answer of any command to a file.
            Exit codes: 0 done, 1 failed, 2 wrong use, 3 someone changed the item first, 4 not allowed, 5 no app.
            """);
        return 0;
    }
}
