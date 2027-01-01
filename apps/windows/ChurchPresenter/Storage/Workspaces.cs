using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ChurchPresenter.Storage;

/// <summary>A library folder with a name. Nothing in one workspace is in another one.</summary>
/// <param name="IsDemo">True when it is for the samples and not for the services of a church.</param>
public sealed record Workspace(string Folder, string Name, bool IsDemo = false)
{
    /// <summary>False when the folder was moved or deleted, or when its disk is not connected.</summary>
    public bool IsHere => Workspaces.IsLibrary(Folder);
    public override string ToString() => Name;
}

/// <summary>
/// The workspaces of this computer. Each keeps its name in a file in its own folder, so the name goes along when the folder moves. The list is
/// in <see cref="Home"/>: which workspace was open last, and the folders that are somewhere else. The app and cpres.exe both compile this file.
///
/// Ensures: a list that is lost or damaged loses no workspace, because those in <see cref="Home"/> are found again; no method here deletes a
/// folder or changes a library.
/// </summary>
public static class Workspaces
{
    /// <summary>An environment variable that names another home, for a test of several workspaces.</summary>
    public const string Variable = "CHURCHPRESENTER_HOME";
    public const string FirstName = "Main";
    public const int LongestName = 60;
    const string ListFile = "workspaces.json", NameFile = "workspace.json";

    static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static string UsualHome => Path.Combine(Local, "ChurchPresenter Workspaces");

    /// <summary>The folder of the list, of the new workspaces and of the settings of this computer.</summary>
    public static string Home { get; internal set; } = FindHome(AppContext.BaseDirectory, Path.Combine(Local, "Programs", "ChurchPresenter"));

    /// <summary>
    /// Where the app is installed, only the installed app opens the workspaces of the user by itself. Another copy is a test build, and it gets a
    /// home of its own, so that a test cannot change the real content by mistake.
    /// </summary>
    internal static string FindHome(string app, string installed)
    {
        if (Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } home) return Path.GetFullPath(home);
        bool isCopy = File.Exists(Path.Combine(installed, "ChurchPresenter.exe")) && !Same(app, installed);
        return isCopy ? Path.Combine(Local, "ChurchPresenter Test Workspaces") : UsualHome;
    }

    /// <summary>The first workspace. In the usual home it is the one library that the app had before there were workspaces.</summary>
    static string FirstFolder => Same(Home, UsualHome) ? Path.Combine(Local, "ChurchPresenter Library") : Path.Combine(Home, FirstName);

    /// <summary>Raised on the thread that made the change, after a workspace got another name or the list changed.</summary>
    public static event Action? Changed;

    public static bool Same(string a, string b) => a.Length > 0 && b.Length > 0 && Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)).Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);

    /// <summary>True for a folder with a library, or with a new workspace that was not open yet.</summary>
    public static bool IsLibrary(string folder) =>
        File.Exists(Path.Combine(folder, NameFile)) || File.Exists(Path.Combine(folder, "library.db")) || Directory.Exists(Path.Combine(folder, "Backups"));

    /// <summary>True when another window, or another computer, has the library open.</summary>
    public static bool IsInUse(string folder)
    {
        try { using var _ = new FileStream(Path.Combine(folder, "library.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None); return false; }
        catch (FileNotFoundException) { return false; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e is IOException && (e.HResult & 0xFFFF) is 32 or 33; }
    }

    // ---- The list ----

    /// <summary>All workspaces by name, those with the samples last. One that is not there now is in the list too.</summary>
    public static IReadOnlyList<Workspace> All()
    {
        var all = new List<Workspace>();
        void Take(string folder, string name) { if (all.TrueForAll(w => !Same(w.Folder, folder))) all.Add(Read(folder, name)); }
        foreach (var w in ReadList().Known) Take(w.Folder, w.Name);
        if (IsLibrary(FirstFolder)) Take(FirstFolder, FirstName);
        try { if (Directory.Exists(Home)) foreach (var folder in Directory.GetDirectories(Home)) if (IsLibrary(folder)) Take(folder, Path.GetFileName(folder)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return all.OrderBy(w => w.IsDemo).ThenBy(w => w.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>The workspace in a folder, as the file in it says.</summary>
    public static Workspace Read(string folder, string? name = null)
    {
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var file = ReadObject(Path.Combine(folder, NameFile));
        var own = Text(file, "Name");
        return new(folder, own.Length > 0 ? own : name ?? (Same(folder, FirstFolder) ? FirstName : Path.GetFileName(folder)), file?["Demo"] is JsonValue v && v.TryGetValue(out bool demo) && demo);
    }

    /// <summary>The workspace in a folder. One that is not there now has the name that the list knows.</summary>
    public static Workspace At(string folder) => All().FirstOrDefault(w => Same(w.Folder, folder)) ?? Read(folder);

    /// <summary>
    /// What the folder of the second backups has after the name of the PC, so that each workspace has its own. It is empty for the first workspace,
    /// whose copies were there before the others.
    /// </summary>
    internal static string Mark(string folder) =>
        Same(folder, FirstFolder) ? "" : $", {LibraryPaths.FileName(Path.GetFileName(folder))} {Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder.ToUpperInvariant())))[..6]}";

    /// <summary>The workspaces with this name or folder. More than one when a folder from another computer has a name that is here.</summary>
    public static IReadOnlyList<Workspace> Find(string nameOrFolder)
    {
        var all = All();
        var named = all.Where(w => w.Name.Equals(nameOrFolder, StringComparison.OrdinalIgnoreCase)).ToList();
        return named.Count > 0 || !Path.IsPathRooted(nameOrFolder) ? named : all.Where(w => Same(w.Folder, nameOrFolder)).ToList();
    }

    /// <summary>
    /// The library that a start opens: the workspace with this name or folder, else the one that was open last. Ensures: only the first
    /// workspace of a computer that has none can be a new folder. Any other one that is not there is an error to show, and not an empty library.
    /// </summary>
    internal static LibraryPaths Choose(string? nameOrFolder)
    {
        if (nameOrFolder is not null)
        {
            var folder = Find(nameOrFolder) is [var one, ..] ? one.Folder : Path.GetFullPath(nameOrFolder, Home);
            return new(folder) { IsListed = true, MustExist = true };
        }
        if (ReadList().Last is { Length: > 0 } last) return new(last) { IsListed = true, MustExist = true };
        if (All().OrderByDescending(w => w.IsHere).FirstOrDefault() is { } found) return new(found.Folder) { IsListed = true, MustExist = true };
        return new(FirstFolder) { IsListed = true };
    }

    /// <summary>Says that the window shows this workspace now, so the next start opens it again.</summary>
    public static void SetLast(string folder) => Edit(list => { Put(list, At(folder)); list["Last"] = folder; });

    // ---- Changes ----

    /// <summary>Why a workspace cannot have this name; empty when it can.</summary>
    public static string WhyNot(string name, Workspace? of = null) =>
        Clean(name).Length == 0 ? "Give the workspace a name." :
        All().Any(w => w.Name.Equals(Clean(name), StringComparison.CurrentCultureIgnoreCase) && (of is null || !Same(w.Folder, of.Folder))) ? "Another workspace has this name." : "";

    /// <summary>A name with one space between its words, and no line breaks.</summary>
    static string Clean(string name)
    {
        var clean = string.Join(' ', new string([.. name.Select(c => char.IsControl(c) ? ' ' : c)]).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return clean.Length <= LongestName ? clean : clean[..(char.IsHighSurrogate(clean[LongestName - 1]) ? LongestName - 1 : LongestName)].TrimEnd();
    }

    static string FreeName(string name)
    {
        var free = name;
        for (int n = 2; WhyNot(free).Length > 0; n++) free = $"{name} ({n})";
        return free;
    }

    /// <summary>Makes a workspace with no library yet. The app fills it when it opens it the first time. Throws an error of the disk, or one that says what is wrong with the name.</summary>
    /// <param name="demo">Whether it gets the samples.</param>
    public static Workspace Create(string name, bool demo = false)
    {
        if (WhyNot(name) is { Length: > 0 } why) throw new InvalidDataException(why);
        name = Clean(name);
        var file = LibraryPaths.FileName(name);
        var folder = Path.Combine(Home, file);
        for (int n = 2; Directory.Exists(folder) || File.Exists(folder); n++) folder = Path.Combine(Home, $"{file} ({n})");
        Directory.CreateDirectory(folder);
        var made = new Workspace(folder, name, demo);
        Write(made);
        Edit(list => Put(list, made));
        return made;
    }

    /// <summary>Gives a workspace another name. Its folder keeps its place, so nothing that points there breaks.</summary>
    public static Workspace Rename(Workspace of, string name)
    {
        if (WhyNot(name, of) is { Length: > 0 } why) throw new InvalidDataException(why);
        var now = of with { Name = Clean(name) };
        Write(now);
        Edit(list => Put(list, now));
        return now;
    }

    /// <summary>Marks the workspace that gets the samples. One that still has the name of the first workspace is then called Demo.</summary>
    public static Workspace MakeDemo(string folder)
    {
        var was = Read(folder);
        var now = was with { IsDemo = true, Name = was.Name == FirstName ? FreeName("Demo") : was.Name };
        Write(now);
        Edit(list => Put(list, now));
        return now;
    }

    /// <summary>Puts a library folder from another place in the list, such as one from another computer. It stays where it is.</summary>
    /// <param name="lost">The workspace that had this folder before it was moved. It leaves the list, and its name stays with the folder.</param>
    public static Workspace Add(string folder, Workspace? lost = null)
    {
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (!File.Exists(Path.Combine(folder, NameFile)) && !File.Exists(Path.Combine(folder, "library.db"))) throw new InvalidDataException($"There is no ChurchPresenter library in {folder}.");
        if (lost is not null && !Same(lost.Folder, folder)) Forget(lost);
        if (All().FirstOrDefault(w => Same(w.Folder, folder)) is { } known) return known;
        var added = Read(folder, lost?.Name);
        if (WhyNot(added.Name).Length > 0) added = added with { Name = FreeName(added.Name) };
        if (added != Read(folder)) Write(added);
        Edit(list => Put(list, added));
        return added;
    }

    /// <summary>True for a workspace that <see cref="Forget"/> can take out of the list. One in the home that is there would come back.</summary>
    public static bool CanForget(Workspace w) => !w.IsHere || !Same(w.Folder, FirstFolder) && !Same(Path.GetDirectoryName(w.Folder) ?? "", Home);

    /// <summary>Takes a workspace out of the list. Its folder stays as it is.</summary>
    public static void Forget(Workspace w) => Edit(list =>
    {
        if (list["Known"] is JsonArray known) foreach (var k in known.Where(k => IsOf(k, w.Folder)).ToList()) known.Remove(k);
        if (Text(list, "Last") is var last && IsFolderName(last) && Same(last, w.Folder)) list.Remove("Last");
    });

    // ---- The files ----

    static (string Last, List<Workspace> Known) ReadList()
    {
        var list = ReadObject(Path.Combine(Home, ListFile));
        var known = (list?["Known"] as JsonArray ?? []).Select(k => new Workspace(Text(k, "Folder"), Text(k, "Name"))).Where(w => IsFolderName(w.Folder)).ToList();
        var last = Text(list, "Last");
        return (IsFolderName(last) ? last : "", known);
    }

    static bool IsFolderName(string path) => Path.IsPathFullyQualified(path) && !path.Contains('\0');

    /// <summary>The line of a folder. A damaged one is no line of any.</summary>
    static bool IsOf(JsonNode? line, string folder) => Text(line, "Folder") is var f && IsFolderName(f) && Same(f, folder);

    static void Put(JsonObject list, Workspace w)
    {
        if (list["Known"] is not JsonArray known) list["Known"] = known = [];
        foreach (var k in known.Where(k => IsOf(k, w.Folder)).ToList()) known.Remove(k);
        // The name is here too, for a workspace whose disk is not connected.
        known.Add((JsonNode)new JsonObject { ["Folder"] = w.Folder, ["Name"] = w.Name });
    }

    /// <summary>Changes the list. Two apps can do that at one time, so each waits for the other.</summary>
    static void Edit(Action<JsonObject> change)
    {
        using var turn = new Mutex(false, "ChurchPresenter workspaces");
        try { turn.WaitOne(TimeSpan.FromSeconds(5)); } catch (AbandonedMutexException) { } // The other app ended in the middle. The file is whole all the same.
        try
        {
            var file = Path.Combine(Home, ListFile);
            var list = ReadObject(file) ?? [];
            change(list);
            Directory.CreateDirectory(Home);
            WriteWhole(file, list.ToJsonString(Indented));
        }
        finally { try { turn.ReleaseMutex(); } catch (ApplicationException) { } }
        Changed?.Invoke();
    }

    static void Write(Workspace w)
    {
        var file = Path.Combine(w.Folder, NameFile);
        var own = ReadObject(file) ?? [];
        (own["Name"], own["Demo"]) = (w.Name, w.IsDemo);
        WriteWhole(file, own.ToJsonString(Indented));
    }

    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Writes a small file so that it always has the old text or the new text.</summary>
    internal static void WriteWhole(string file, string text)
    {
        var part = $"{file}.{Environment.ProcessId}.part";
        File.WriteAllText(part, text);
        File.Move(part, file, overwrite: true);
    }

    /// <summary>The object in a file; null when the file is not there or is damaged.</summary>
    internal static JsonObject? ReadObject(string file)
    {
        try { return File.Exists(file) ? JsonNode.Parse(File.ReadAllText(file)) as JsonObject : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    static string Text(JsonNode? of, string key) => of is JsonObject o && o[key] is JsonValue v && v.TryGetValue(out string? text) ? text : "";
}
