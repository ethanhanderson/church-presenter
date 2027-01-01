using System.Diagnostics;
using System.Text.Json.Nodes;
using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Tests;

/// <summary>No test may find the workspaces of the person who runs it, so each run has a home of its own.</summary>
[TestClass]
public static class TestHome
{
    public static string Folder { get; } = Path.Combine(Path.GetTempPath(), "cp-tests", "home " + Guid.NewGuid().ToString("N"));
    [AssemblyInitialize] public static void Start(TestContext _) => Workspaces.Home = Folder;
    [AssemblyCleanup] public static void End() { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); }
}

/// <summary>The workspaces of a computer: the list, the names, and what one library gets from another one, which is nothing but the settings of the computer.</summary>
[TestClass, DoNotParallelize]
public sealed class WorkspaceTests
{
    static LiveState Live => LiveState.Current;
    string _home = "", _usual = "";

    [TestInitialize]
    public void Start()
    {
        _usual = Workspaces.Home;
        Workspaces.Home = _home = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"), "home");
        Displays.Set([]);
    }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        Displays.Set([]);
        Workspaces.Home = _usual;
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(Path.GetDirectoryName(_home)!, true); } catch (IOException) { }
    }

    /// <summary>What the app does at a start with these arguments.</summary>
    static void Open(params string[] args)
    {
        AppLibrary.Close();
        AppLibrary.Open(LibraryPaths.Resolve(args), samples: false);
        if (AppLibrary.Store is { } s && s.Paths.IsListed) Workspaces.SetLast(s.Paths.Root);
    }

    static string[] Names() => [.. Workspaces.All().Select(w => w.Name)];

    // ---- The list ----

    [TestMethod]
    public void TheFirstStartMakesOneWorkspaceAndTheNextOneOpensIt()
    {
        Assert.IsEmpty(Workspaces.All());
        Open();
        Assert.AreEqual(("", Workspaces.FirstName, false), (AppLibrary.Problem, AppLibrary.Workspace!.Name, AppLibrary.Workspace.IsDemo));
        Assert.IsTrue(Setup.IsWaiting);
        Library.Folders.Add(new() { Kind = FolderKind.Presentations, Name = "Ours" });
        var folder = AppLibrary.Folder;
        Open();
        Assert.AreEqual(folder, AppLibrary.Folder);
        Assert.IsTrue(Library.Folders.Any(f => f.Name == "Ours"));
        CollectionAssert.AreEqual(new[] { Workspaces.FirstName }, Names());
    }

    /// <summary>A library from before there were workspaces has no file with a name, and no list knows it.</summary>
    [TestMethod]
    public void ALibraryFromBeforeIsTheFirstWorkspaceAndStaysAsItIs()
    {
        var folder = Path.Combine(_home, Workspaces.FirstName);
        new LibraryStore(new(folder)).Dispose();
        var before = Directory.GetFiles(folder).Order().ToList();
        Assert.IsTrue(LibraryPaths.Resolve([]) is { IsListed: true, MustExist: true } p && Workspaces.Same(p.Root, folder));
        Workspaces.SetLast(folder);
        CollectionAssert.AreEqual(new[] { Workspaces.FirstName }, Names());
        CollectionAssert.AreEqual(before, Directory.GetFiles(folder).Order().ToList());
        Workspaces.Rename(Workspaces.At(folder), "Our church");
        CollectionAssert.AreEqual(new[] { "Our church" }, Names());
        Assert.IsTrue(Workspaces.Same(folder, Workspaces.All()[0].Folder), "the folder keeps its place");
    }

    [TestMethod]
    [DataRow("  Sunday \r\n school  ", "Sunday school")]
    [DataRow("CON", "CON")]
    [DataRow("a/b\\c:*?\"<>|", "a/b\\c:*?\"<>|")]
    [DataRow("..", "..")]
    [DataRow("Jugend 🎸 Ünï", "Jugend 🎸 Ünï")]
    public void AnyNameIsGood(string typed, string name)
    {
        var made = Workspaces.Create(typed);
        Assert.AreEqual(name, made.Name);
        Assert.IsTrue(Workspaces.Same(Path.GetDirectoryName(made.Folder)!, _home) && made.IsHere, made.Folder);
        Assert.AreEqual(made, Workspaces.Find(name).Single());
        Open("--workspace", name);
        Assert.AreEqual(("", name), (AppLibrary.Problem, AppLibrary.Workspace!.Name));
    }

    [TestMethod]
    public void ANameThatIsEmptyOrTakenIsRefused()
    {
        var a = Workspaces.Create("Main hall");
        var b = Workspaces.Create("Chapel");
        foreach (var bad in new[] { "", " \t\n", "main HALL", " Main   hall " }) { Assert.ThrowsExactly<InvalidDataException>(() => Workspaces.Create(bad), bad); Assert.ThrowsExactly<InvalidDataException>(() => Workspaces.Rename(b, bad), bad); }
        Assert.AreEqual("MAIN HALL", Workspaces.Rename(a, "MAIN HALL").Name, "its own name in other letters");
        Assert.AreEqual(Workspaces.LongestName, Workspaces.Create(new string('x', 500)).Name.Length);
        // The folder keeps the old name, so a new workspace with that name needs another one.
        Workspaces.Rename(b, "Youth");
        Assert.AreNotEqual(b.Folder, Workspaces.Create("Chapel").Folder);
        Assert.HasCount(4, Workspaces.All());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("{ \"Last\":")]
    [DataRow("[1, 2]")]
    [DataRow("{\"Last\": 5, \"Known\": {\"a\": 1}}")]
    [DataRow("{\"Last\": \"not a folder\", \"Known\": [null, 3, {}, {\"Folder\": \"relative\"}]}")]
[DataRow("""{"Last": "C:\\a\u0000b", "Known": [{"Folder": "C:\\a\u0000b"}]}""")]
    public void ADamagedListLosesNoWorkspace(string damage)
    {
        Workspaces.Create("Main hall");
        Workspaces.Create("Chapel");
        File.WriteAllText(Path.Combine(_home, "workspaces.json"), damage);
        CollectionAssert.AreEqual(new[] { "Chapel", "Main hall" }, Names());
        Workspaces.Create("Youth");
        Assert.HasCount(3, Workspaces.All());
    }

    [TestMethod]
    public void AWorkspaceThatIsGoneIsNotMadeAgainAsAnEmptyOne()
    {
        var made = Workspaces.Create("Main hall");
        Open("--workspace", "Main hall");
        AppLibrary.Close();
        var away = Path.Combine(Path.GetDirectoryName(_home)!, "usb");
        Directory.Move(made.Folder, away);
        Open();
        Assert.Contains("moved or deleted", AppLibrary.Problem);
        Assert.IsFalse(Directory.Exists(made.Folder));
        Assert.AreEqual(("Main hall", false), (AppLibrary.Workspace!.Name, AppLibrary.Workspace.IsHere), "the list still has its name");
        // A folder with other things in it is no workspace either, such as the place where a disk was.
        Directory.CreateDirectory(made.Folder);
        Open();
        Assert.Contains("moved or deleted", AppLibrary.Problem);
        Assert.IsEmpty(Directory.GetFileSystemEntries(made.Folder));
        Assert.IsTrue(Library.All.Count == 0 && !Live.Items.Any() && Live.Layers.All(l => !l.IsOn), "no sample takes the place of the real content");
        // The user says where it is now. A folder that is no library changes nothing.
        var lost = Workspaces.At(made.Folder);
        Assert.ThrowsExactly<InvalidDataException>(() => Workspaces.Add(made.Folder, lost));
        File.Delete(Path.Combine(away, "workspace.json")); // As in a library from before there were workspaces.
        Assert.AreEqual(("Main hall", away), (Workspaces.Add(away, lost).Name, Workspaces.All().Single().Folder));
        Open("--workspace", "Main hall");
        Assert.AreEqual("", AppLibrary.Problem);
    }

    [TestMethod]
    public void AFolderFromElsewhereCanJoinAndLeaveTheList()
    {
        Workspaces.Create("Main hall");
        var other = Path.Combine(Path.GetDirectoryName(_home)!, "other");
        Assert.ThrowsExactly<InvalidDataException>(() => Workspaces.Add(other));
        Directory.CreateDirectory(other);
        Assert.ThrowsExactly<InvalidDataException>(() => Workspaces.Add(other));
        new LibraryStore(new(other)).Dispose();
        File.WriteAllText(Path.Combine(other, "workspace.json"), """{"Name":"main hall"}""");
        var added = Workspaces.Add(other);
        Assert.AreEqual("main hall (2)", added.Name);
        Assert.AreEqual(added, Workspaces.Add(other + "\\"));
        Assert.HasCount(2, Workspaces.All());
        Assert.IsTrue(Workspaces.CanForget(added) && !Workspaces.CanForget(Workspaces.Find("Main hall")[0]));
        Workspaces.Forget(added);
        Assert.HasCount(1, Workspaces.All());
        Assert.IsTrue(File.Exists(Path.Combine(other, "library.db")));
    }

    [TestMethod]
    public void ATestBuildHasAHomeOfItsOwn()
    {
        var installed = Path.Combine(Path.GetDirectoryName(_home)!, "app");
        Assert.AreEqual(Workspaces.FindHome("C:\\other", installed), Workspaces.FindHome(installed, installed), "with no installed app, each copy is the app of the user");
        Directory.CreateDirectory(installed);
        File.WriteAllText(Path.Combine(installed, "ChurchPresenter.exe"), "");
        Assert.AreNotEqual(Workspaces.FindHome("C:\\other", installed), Workspaces.FindHome(installed + "\\", installed));
    }

    // ---- The content ----

    [TestMethod]
    public void NothingOfOneWorkspaceIsInAnother()
    {
        Workspaces.Create("Church");
        Workspaces.Create("Try it", demo: true);
        Open("--workspace", "Church");
        Assert.IsEmpty(Library.All);
        Live.Timers.Add(new ShowTimer { Name = "Ours", Kind = TimerKind.Countdown, Duration = 60 });
        Live.AddLayer("Ours", LayerKind.Color);
        AppLibrary.SetBackupFolder("C:\\ours");
        Open("--workspace", "Try it");
        Assert.IsTrue(AppLibrary.Workspace!.IsDemo && Library.All.Count > 0 && !Setup.IsWaiting, "a demo gets the samples");
        Assert.IsFalse(Live.Timers.Any(t => t.Name == "Ours") || Live.Layers.Any(l => l.Name == "Ours"));
        Assert.AreEqual("", AppLibrary.BackupFolder);
        Assert.AreEqual("Try it", Workspaces.All()[^1].Name, "a demo comes last");
        Open("--workspace", "Church");
        Assert.IsEmpty(Library.All);
        Assert.IsTrue(Live.Timers.Single().Name == "Ours" && Live.Layers.Any(l => l.Name == "Ours"));
        Assert.AreEqual("C:\\ours", AppLibrary.BackupFolder);
    }

    [TestMethod]
    public async Task TheSamplesMakeTheFirstWorkspaceADemo()
    {
        Open();
        Assert.IsTrue(Setup.OffersSamples);
        await AppLibrary.AddSamplesAsync();
        Assert.AreEqual(("Demo", true), (AppLibrary.Workspace!.Name, AppLibrary.Workspace.IsDemo));
        Setup.IsWaiting = false;
        Workspaces.Create("Church");
        Open("--workspace", "Church");
        Assert.IsFalse(Setup.OffersSamples, "a workspace that the user made for the church takes no samples");
    }

    // ---- A switch ----

    /// <summary>What a switch does with the libraries, in the same process.</summary>
    static async Task SwitchTo(Workspace to)
    {
        var paths = LibraryPaths.Resolve(["--workspace", to.Folder]);
        await AppLibrary.ReadAheadAsync(paths);
        AppLibrary.Close();
        AppLibrary.Open(paths, samples: false);
    }

    [TestMethod]
    public async Task ASwitchKeepsTheChoicesOfEachWorkspace()
    {
        Open();
        var first = AppLibrary.Workspace!;
        Library.Folders.Add(new() { Kind = FolderKind.Presentations, Name = "Ours" });
        (Live.PlayThrough, AgentAccess.CanEdit) = (true, false);
        Scripture.Recent.Add("John 3:16");
        Live.AddLayer("Ours too", LayerKind.Color);
        UndoStack.Edit.Do("Something", () => { }, () => { });
        AppLibrary.SetBackupFolder(Path.Combine(_home, "second"));

        await SwitchTo(Workspaces.Create("Training"));
        Assert.AreEqual(("", "Training"), (AppLibrary.Problem, AppLibrary.Workspace!.Name));
        Assert.AreEqual((false, true, "", false), (Live.PlayThrough, AgentAccess.CanEdit, AppLibrary.BackupFolder, UndoStack.Edit.CanUndo));
        Assert.IsEmpty(Scripture.Recent);
        Assert.IsFalse(Library.Folders.Any(f => f.Name == "Ours") || Live.Layers.Any(l => l.Name == "Ours too"));
        Assert.IsTrue(AppLibrary.SaveNow());

        await SwitchTo(first);
        Assert.AreEqual((true, false, Path.Combine(_home, "second")), (Live.PlayThrough, AgentAccess.CanEdit, AppLibrary.BackupFolder));
        CollectionAssert.AreEqual(new[] { "John 3:16" }, Scripture.Recent.ToArray());
        Assert.IsTrue(Library.Folders.Any(f => f.Name == "Ours") && Live.Layers.Any(l => l.Name == "Ours too"));
    }

    /// <summary>The user stays in the workspace that is open, and it goes on saving.</summary>
    [TestMethod]
    public async Task AWorkspaceThatDoesNotOpenLeavesTheOpenOneAsItIs()
    {
        Open();
        var (first, other) = (AppLibrary.Folder, Workspaces.Create("Training"));
        var paths = LibraryPaths.Resolve(["--workspace", other.Folder]);
        Library.Folders.Add(new() { Kind = FolderKind.Presentations, Name = "Ours" });
        using (new LibraryStore(new(other.Folder))) await Assert.ThrowsExactlyAsync<LibraryInUseException>(() => AppLibrary.ReadAheadAsync(paths));
        Assert.AreEqual((first, true, ""), (AppLibrary.Folder, AppLibrary.IsOpen, AppLibrary.Problem));
        Assert.IsTrue(AppLibrary.SaveNow());

        // The user can also change their mind after it was read.
        await AppLibrary.ReadAheadAsync(paths);
        Assert.IsTrue(Workspaces.IsInUse(other.Folder));
        AppLibrary.DropAhead();
        Assert.IsFalse(Workspaces.IsInUse(other.Folder));
        Assert.IsTrue(AppLibrary.IsOpen && Library.Folders.Any(f => f.Name == "Ours"));
    }

    [TestMethod]
    public async Task ARequestForTheWorkspaceOfBeforeDoesNothingInTheNextOne()
    {
        Open();
        var late = new Request("status", [], [], []);
        await AgentCommands.Run(late);
        await SwitchTo(Workspaces.Create("Training"));
        Assert.AreEqual("not-open", (await Assert.ThrowsExactlyAsync<CommandException>(() => AgentCommands.Run(late))).Code);
        await AgentCommands.Run(new("status", [], [], []));
    }

    [TestMethod]
    public async Task ALongJobStopsBeforeAWorkspaceCloses()
    {
        bool stopped = false;
        async Task Work()
        {
            using var job = LongJobs.Begin("An import");
            try { await Task.Delay(Timeout.Infinite, job.Token); } catch (OperationCanceledException) { await Task.Delay(50); stopped = true; }
        }
        var work = Work();
        CollectionAssert.AreEqual(new[] { "An import" }, LongJobs.Now.ToArray());
        Assert.IsTrue(await LongJobs.StopAsync() && stopped);
        await work;
    }

    /// <summary>A church makes its own backgrounds. The ones of the app are a sample like the songs.</summary>
    [TestMethod]
    public void OnlyADemoStartsWithTheBackgroundsOfTheApp()
    {
        Open();
        Assert.IsEmpty(ShaderCatalog.All);
        Assert.IsFalse(MediaBin.Items.Any(i => i.Kind == MediaKind.Shader));
        Open("--workspace", Workspaces.Create("Demo", demo: true).Folder);
        CollectionAssert.AreEquivalent(ShaderCatalog.Samples().Select(s => s.Name).ToArray(), ShaderCatalog.All.Select(s => s.Name).ToArray());
        Assert.AreEqual(ShaderCatalog.Backgrounds.Count(), MediaBin.Items.Count(i => i.Kind == MediaKind.Shader));
    }

    /// <summary>Settings can be open while a new workspace fills. What it reads then starts a save, and a save of half a library deletes the rest.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void APageNeverSeesAnOpenLibraryThatIsHalfThere(bool demo)
    {
        Open();
        var to = Workspaces.Create("Next", demo);
        int calls = 0, half = 0;
        void Look() { calls++; if (AppLibrary.IsOpen && !Plans.All.Any(p => p.IsCurrent)) half++; }
        MediaBin.Changed += Look;
        try { Open("--workspace", to.Folder); }
        finally { MediaBin.Changed -= Look; }
        Assert.IsGreaterThan(0, calls);
        Assert.AreEqual(0, half);
    }

    [TestMethod]
    public void EachWorkspaceHasItsOwnSecondBackups()
    {
        var disk = Path.Combine(Path.GetDirectoryName(_home)!, "disk");
        Directory.CreateDirectory(disk);
        foreach (var name in new[] { "A", "B" })
        {
            using var store = new LibraryStore(new(Workspaces.Create(name).Folder));
            store.Backup();
            store.CopyBackup(disk);
            store.CopyBackup(disk);
        }
        Assert.HasCount(2, Directory.GetDirectories(disk));
        foreach (var d in Directory.GetDirectories(disk)) Assert.HasCount(1, Directory.GetFiles(d));
    }

    // ---- The settings of the computer ----

    [TestMethod]
    public void TheDisplaysAreOfTheComputer()
    {
        var output = new ScreenOutput(Guid.NewGuid(), OutputKind.Display, "panel", "Projector");
        Open();
        Live.SetOutputs(Live.FindScreen("main")!, [output]);
        AudioSetup.Current.TransitionSeconds = 7;
        ShowSpace.LiveShare = 0.3;
        var own = Live.AddScreen(ScreenGroup.Audience);
        var key = own.Key;
        Live.SetOutputs(own, [output with { Id = Guid.NewGuid(), Display = "wall" }]);
        var first = AppLibrary.Folder;
        Workspaces.Create("Second");
        Open("--workspace", "Second");
        Assert.IsFalse(Setup.IsWaiting, "the computer is set up");
        Assert.AreEqual(output, Live.FindScreen("main")!.Outputs.Single());
        Assert.AreEqual(7, AudioSetup.Current.TransitionSeconds);
        Assert.AreEqual(0.3, ShowSpace.LiveShare, "the width of the live column");
        Assert.IsNull(Live.FindScreen(key));
        // What changes here counts in the first one too, also that a display is taken away.
        Live.SetOutputs(Live.FindScreen("main")!, []);
        ShowSpace.LiveShare = null;
        Open("--workspace", first);
        Assert.IsNull(ShowSpace.LiveShare, "the usual width again");
        Assert.IsEmpty(Live.FindScreen("main")!.Outputs);
        Assert.AreEqual("wall", Live.FindScreen(key)!.Outputs.Single().Display, "a screen of one workspace keeps its display");
        // One display shows one screen. A workspace that takes it for its own screen takes it from a screen that only the other one has.
        Open("--workspace", "Second");
        Live.SetOutputs(Live.FindScreen("main")!, [output with { Display = "wall" }]);
        Open("--workspace", first);
        Assert.AreEqual(("wall", 0), (Live.FindScreen("main")!.Outputs.Single().Display, Live.FindScreen(key)!.Outputs.Count));
        // A library that is opened by its folder is no workspace: it neither takes nor gives.
        var file = File.ReadAllText(Path.Combine(_home, "computer.json"));
        AppLibrary.Close();
        AudioSetup.Current.TransitionSeconds = 1; // The app is a new process for each library.
        Open("--data", Path.Combine(Path.GetDirectoryName(_home)!, "test"));
        Assert.IsNull(AppLibrary.Workspace);
        Assert.AreEqual(1, AudioSetup.Current.TransitionSeconds);
        AudioSetup.Current.TransitionSeconds = 3;
        AppLibrary.Close();
        Assert.AreEqual(file, File.ReadAllText(Path.Combine(_home, "computer.json")));
        Assert.HasCount(2, Workspaces.All());
    }

    [TestMethod]
    [DataRow("{")]
    [DataRow("""{"outputs": 5, "audio": "x", "app": null}""")]
    public void ADamagedComputerFileLeavesTheSettingsOfTheLibrary(string damage)
    {
        Open();
        AudioSetup.Current.TransitionSeconds = 7;
        AppLibrary.Close();
        File.WriteAllText(Path.Combine(_home, "computer.json"), damage);
        Open();
        Assert.AreEqual("", AppLibrary.Problem);
        if (damage == "{") Assert.AreEqual(7, AudioSetup.Current.TransitionSeconds);
    }

    // ---- Agents ----

    [TestMethod]
    public void AChangeIsToldFromALook()
    {
        bool Changes(string command, string[] args, params string[] flags) => AgentProtocol.Changes(command, args, flags.ToDictionary(f => f, _ => "true"));
        Assert.IsTrue(Changes("apply", []) && Changes("live", ["clear()"]) && Changes("restore", ["Sermon"]) && Changes("versions", ["join"]));
        Assert.IsFalse(Changes("apply", [], "dry-run") || Changes("list", ["song"]) || Changes("restore", []) || Changes("versions", []) || Changes("status", []));
        // A new command must be sorted here too.
        string[] looks = ["status", "kinds", "describe", "list", "get", "restore", "text", "versions", "export", "render", "pattern", "performance", "show", "stop"];
        CollectionAssert.AreEquivalent(AgentProtocol.Commands.Select(c => c.Name).ToList(), AgentProtocol.Commands.Select(c => c.Name).Where(n => Changes(n, [])).Concat(looks).ToList());
    }
}
