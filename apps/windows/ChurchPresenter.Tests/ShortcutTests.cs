using ChurchPresenter.Commands;
using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Tests;

/// <summary>Each key has one use, and what the user changed is in the library.</summary>
[TestClass, DoNotParallelize]
public sealed class ShortcutTests
{
    string _root = "";
    static LiveState Live => LiveState.Current;
    static AppCommand Command(string id) => Shortcuts.Find(id)!;
    static SlideGroup Group(string name) => GroupCatalog.Find(name)!;

    [TestMethod]
    public void ANewKeyOfAMacroUndoes()
    {
        Macro a = new() { Name = "One", Shortcut = "Ctrl+Shift+F9" }, b = new() { Name = "Two" };
        Live.Macros.Add(a);
        Live.Macros.Add(b);
        Shortcuts.Assign(b, "Ctrl+Shift+F9");
        Assert.AreEqual(("", "Ctrl+Shift+F9"), (a.Shortcut, b.Shortcut));
        UndoStack.Edit.Undo();
        Assert.AreEqual(("Ctrl+Shift+F9", ""), (a.Shortcut, b.Shortcut));
        var command = Shortcuts.Commands.First(c => !c.IsFixed);
        var was = Shortcuts.KeyOf(command);
        Shortcuts.Assign(command, "Ctrl+Shift+F9");
        Assert.AreEqual("", a.Shortcut);
        UndoStack.Edit.Undo();
        Assert.AreEqual(("Ctrl+Shift+F9", was), (a.Shortcut, Shortcuts.KeyOf(command)));
    }

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Editor.Forget();
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("", AppLibrary.Problem);
    }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        Shortcuts.Changes = new Dictionary<string, string>();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    static async Task<string> Set(string setting) => (await AgentCommands.Run(new("set", ["setting", "shortcuts", setting], [], []))).ToJsonString();
    static async Task<string> Refused(string setting) => (await Assert.ThrowsExactlyAsync<CommandException>(() => Set(setting))).Message;

    [TestMethod]
    public void TheKeysThatTheAppStartsWithAreGoodAndMeetNoOther()
    {
        foreach (var c in Shortcuts.Commands.Where(c => c.Default.Length > 0))
        {
            if (!c.IsFixed) Assert.IsNull(Shortcuts.Problem(c.Default, c), c.Id);
            foreach (var key in c.Default.Split(", "))
            {
                Assert.AreEqual(key, KeyChord.Parse(key)?.ToString(), c.Id);
                Assert.AreEqual("", string.Join(", ", Shortcuts.Users(key, c).Select(u => u.Name)), c.Id);
            }
        }
    }

    [TestMethod]
    [DataRow("K", "needs Ctrl or Alt")]
    [DataRow("Shift+K", "needs Ctrl or Alt")]
    [DataRow("Space", "needs Ctrl or Alt")]
    [DataRow("Alt+F4", "Windows uses")]
    [DataRow("Ctrl+C", "edits text")]
    [DataRow("Ctrl+Shift+Left", "edits text")]
    [DataRow("Ctrl+Z", "Undo a clear")]
    [DataRow("Ctrl+1", "Show page has")]
    [DataRow("Ctrl+Alt+1", "has Ctrl+Alt+1")]
    [DataRow("Ctrl+Ctl", "is no key")]
    [DataRow("shift+ctrl+f8", "write \"shift+ctrl+f8\" as Ctrl+Shift+F8")]
    public void ACommandRefusesAKeyThatIsNotFree(string key, string why) => Assert.Contains(why, Shortcuts.Problem(key, Command("ClearAll")) ?? "nothing");

    /// <summary>Two pages can use one key, because only one of them is open.</summary>
    [TestMethod]
    [DataRow("Ctrl+K", "Ctrl+Shift+C", "Ctrl+Tab", "Ctrl+Shift+Z", "F12", "Shift+F1", "PageUp", "Ctrl+Num5", "Ctrl+`")]
    public void AFreeKeyIsGood(params string[] keys)
    {
        Shortcuts.Assign(Command("Search"), "");
        foreach (var key in keys.Where(k => k != "Ctrl+Tab")) Assert.IsNull(Shortcuts.Problem(key, Command("TabNew")), key);
        Assert.IsNull(Shortcuts.Problem("Ctrl+Tab", Command("SlideNext")));
    }

    [TestMethod]
    public void AKeyThatIsReplacedLeavesItsOldOwner()
    {
        var macro = Live.Macros.First(m => m.Shortcut == "Ctrl+Alt+1");
        Shortcuts.Assign(Command("ClearAll"), "Ctrl+Alt+1");
        Assert.AreEqual("", macro.Shortcut);
        Shortcuts.Assign(macro, "F2");
        Assert.AreEqual("", Shortcuts.KeyOf("ClearSlide"));
        Assert.AreEqual("", Live.L("slide").Shortcut);

        // A macro that comes back does not take a key that has another use now.
        MacroCommands.Delete(macro);
        Shortcuts.Assign(Command("ClearSlide"), "F2");
        Trash.Undo();
        Assert.AreEqual("", Live.Macros.Single(m => m.Id == macro.Id).Shortcut);
        Assert.AreEqual("F2", Shortcuts.KeyOf("ClearSlide"));
        CollectionAssert.AreEqual(new[] { "ClearAll" }, Shortcuts.Changes.Keys.ToArray(), "a command with its first key is not customized");
    }

    [TestMethod]
    public void AGroupKeyGoesFirstAndUndoGivesItBack()
    {
        var item = LiveState.Make("Keys", ItemKind.Song, Library.SectionName, "", [("Chorus", "a"), ("Coda", "b"), ("Verse 2", "c"), ("Bridge", "d")]);
        Assert.AreEqual("Chorus=C Coda=O Verse 2=2 Bridge=B", Keys());
        Shortcuts.Assign(Group("Bridge"), "C");
        Assert.AreEqual("Bridge=C Chorus=H Coda=O Verse 2=2", Keys());
        Shortcuts.Assign(Group("Verse 2"), "C");
        Assert.AreEqual("", Group("Bridge").Shortcut);
        UndoStack.Edit.Undo();
        Assert.AreEqual(("C", ""), (Group("Bridge").Shortcut, Group("Verse 2").Shortcut));
        UndoStack.Edit.Undo();
        Assert.AreEqual("Chorus=C Coda=O Verse 2=2 Bridge=B", Keys());
        string Keys() => string.Join(" ", item.GroupKeys().Select(k => $"{k.Key}={k.Value}"));
    }

    [TestMethod]
    public async Task AgentsChangeTheKeys()
    {
        Assert.Contains("Search", await Refused("ClearAll=Ctrl+K"));
        Assert.Contains("cannot change", await Refused("PageShow=F9"));
        Assert.Contains("ClearAll", await Refused("ClearEverything=F9"));
        await Set("clearall=F9");
        await Set("Search=");
        Assert.AreEqual(("F9", ""), (Shortcuts.KeyOf("ClearAll"), Shortcuts.KeyOf("Search")));

        AppLibrary.Close();
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual(("F9", "", "F2"), (Shortcuts.KeyOf("ClearAll"), Shortcuts.KeyOf("Search"), Shortcuts.KeyOf("ClearSlide")));
        await Set("ClearAll=null");
        Assert.AreEqual("F1", Shortcuts.KeyOf("ClearAll"));
    }

    // ---- The hot key of a slide ----

    static ServiceItem Keyed(params (string Group, string Key)[] slides)
    {
        var item = LiveState.Make("Keyed", ItemKind.Song, Library.SectionName, "", [.. slides.Select((s, n) => (s.Group, $"words {n}"))]);
        for (int i = 0; i < slides.Length; i++) item.Slides[i].HotKey = slides[i].Key;
        SongEdit.EnsureArrangements(item);
        item.UseDefaultArrangement();
        Library.Add(item);
        Live.Service[0].Add(item);
        Live.RebuildSlides();
        return item;
    }

    /// <summary>The number in the show of the slide that a key takes, and then takes it. 0 when the key goes nowhere.</summary>
    static int Press(ServiceItem item, char key)
    {
        if (Shortcuts.SlideFor(Live, item, key) is not { } at) return 0;
        Live.TakeSlide(at);
        return Live.NumberOf(at);
    }

    [TestMethod]
    public void TheKeyOfASlideGoesBeforeTheKeyOfAGroup()
    {
        Shortcuts.Assign(Group("Chorus"), "C");
        var item = Keyed(("Verse 1", ""), ("Verse 1", "c"), ("Chorus", ""), ("Bridge", "7"), ("Bridge", "-"));
        item.Slides[3].IsEnabled = false;
        Assert.AreEqual(2, Press(item, 'C'), "the slide, also with a small letter from an old library");
        Assert.AreEqual(4, Press(item, '7'), "a slide that Next skips");
        Assert.AreEqual(0, Press(item, '-'));
        Assert.AreEqual("Verse 1=1 Chorus=H Bridge=B", Keys(item), "a card never shows a key that goes to another place");
        Assert.AreEqual(3, Press(item, 'H'));
        Assert.AreEqual("C is the key of the group Chorus. In this presentation it goes to this slide and not to Chorus.", Shortcuts.SlideNote(item.Slides[1]));

        // Another song has the key of the group as before.
        var other = Keyed(("Verse 1", ""), ("Chorus", ""));
        Assert.AreEqual(2, Press(other, 'C'));

        item.Slides[1].HotKey = "";
        item.Slides[2].HotKey = "C";
        Assert.AreEqual("Verse 1=1 Chorus=C Bridge=B", Keys(item), "the slide and the group are one place");
        Assert.IsNull(Shortcuts.SlideNote(item.Slides[2]));
        static string Keys(ServiceItem item) => string.Join(" ", item.GroupKeys().OrderBy(k => item.Slides.FindIndex(s => s.Group == k.Key)).Select(k => $"{k.Key}={k.Value}"));
    }

    [TestMethod]
    public void AKeyThatPlaysInMorePlacesGoesToTheNextOne()
    {
        var item = Keyed(("Verse 1", ""), ("Chorus", "K"), ("Verse 2", "K"));
        SongEdit.PlayingArrangement(item).Order.Clear();
        foreach (var g in new[] { "Verse 1", "Chorus", "Verse 2", "Chorus" }) SongEdit.PlayingArrangement(item).Order.Add(g);
        Live.RebuildSlides();
        CollectionAssert.AreEqual(new[] { 2, 3, 4, 2 }, Enumerable.Range(0, 4).Select(_ => Press(item, 'K')).ToArray());
        Assert.AreEqual("Slide 3 has the key K too. Each press goes to the next one.", Shortcuts.SlideNote(item.Slides[1]));
    }

    [TestMethod]
    public async Task AgentsSetTheKeyOfASlide()
    {
        var item = Keyed(("Verse 1", ""), ("Verse 1", ""), ("Chorus", ""));
        async Task<string> SetKey(string key) => (await AgentCommands.Run(new("set", ["presentation", "Keyed", $"Slides[1].HotKey={key}"], [], []))).ToJsonString();
        await SetKey("k");
        Assert.AreEqual("K", item.Slides[1].HotKey);
        Assert.Contains("\"HotKey\":\"K\"", (await AgentCommands.Run(new("get", ["presentation", "Keyed"], [], []))).ToJsonString());
        foreach (var bad in new[] { "F5", "?", "Ctrl+K" }) Assert.Contains("is not one letter", (await Assert.ThrowsExactlyAsync<CommandException>(() => SetKey(bad))).Message);
        Shortcuts.Assign(Group("Chorus"), "C");
        Assert.Contains("the key of the group Chorus", await SetKey("C"));

        // The settings page reads the same from the library.
        CollectionAssert.AreEqual(new[] { "Keyed" }, AppLibrary.SlidesWithKey([(Group("Chorus"), 'C'), (Group("Verse 1"), 'C'), (Group("Bridge"), 'C')])[Group("Chorus").Id].ToArray());
        CollectionAssert.AreEqual(new[] { Group("Chorus").Id, Group("Verse 1").Id }, AppLibrary.SlidesWithKey([(Group("Chorus"), 'C'), (Group("Verse 1"), 'C'), (Group("Bridge"), 'C')]).Select(g => g.Key).ToArray());
    }
}
