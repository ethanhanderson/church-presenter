using ChurchPresenter.Data;
using ChurchPresenter.Pages;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Tests;

/// <summary>What the Settings page finds wrong before a service, and how the search finds a setting.</summary>
[TestClass, DoNotParallelize]
public sealed class SetupTests
{
    static LiveState Live => LiveState.Current;
    string _root = "";

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Displays.Set([]);
        AppLibrary.Open(new LibraryPaths(_root));
        Assert.AreEqual("", AppLibrary.Problem);
    }

    [TestCleanup]
    public void Stop()
    {
        Displays.Set([]);
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    static List<SetupProblem> Of(SetupArea area) => SetupChecks.Find([], []).Where(p => p.Area == area).ToList();

    [TestMethod]
    public void ANewLibraryNeedsNoAttention()
    {
        var found = SetupChecks.Find([], []);
        Assert.IsEmpty(found, string.Join("|", found.Select(p => $"{p.Text}: {p.Detail}")));
    }

    [TestMethod]
    public void AMissingFileSaysWhetherTheServiceNeedsIt()
    {
        var files = MediaBin.Items.Where(i => i is { Kind: MediaKind.Video or MediaKind.Image, IsMissing: false }).Take(2).ToList();
        foreach (var i in Live.Items.ToList()) Live.RemoveItem(i);
        files[0].IsMissing = true;
        var one = Of(SetupArea.Library).Single();
        Assert.AreEqual($"The file of {files[0].Name} is missing", one.Text);
        StringAssert.Contains(one.Detail, "does not play it");
        Live.AddItem(LiveState.CueItem("Cue", [new CueStep { Source = files[1].Name }]), Live.Service[0]);
        files[1].IsMissing = true;
        var two = Of(SetupArea.Library).Single();
        Assert.AreEqual(("2 media files are missing", $"{Live.ServiceName} plays {files[1].Name}."), (two.Text, two.Detail));
    }

    [TestMethod]
    public void ADisplayACameraAndAStreamThatAreNotThere()
    {
        var camera = new VideoInput { Name = "Left camera", DeviceName = "Cam Link" };
        var sound = new AudioInput { Name = "Pulpit" };
        VideoInputs.All.Add(camera);
        AudioInputs.All.Add(sound);
        Captures.All.Add(new CapturePreset { Name = "Sunday stream", To = CaptureTo.Stream });
        Assert.IsEmpty(SetupChecks.Find(null, null).Where(p => p.Area is SetupArea.Inputs or SetupArea.Audio), "the devices are not listed yet");
        var left = Of(SetupArea.Inputs).Single();
        Assert.AreEqual(("Cam Link is not connected", "The video input Left camera needs it.", (object)camera), (left.Text, left.Detail, left.Item));
        Assert.AreEqual("Pulpit has no device", Of(SetupArea.Audio).Single().Text);
        Assert.AreEqual("Sunday stream cannot start", Of(SetupArea.Captures).Single().Text);
        Assert.IsEmpty(SetupChecks.Find([new VideoDevice("x", "Cam Link 4K")], null).Where(p => p.Area == SetupArea.Inputs));
        Assert.IsEmpty(Of(SetupArea.Screens));
    }

    [TestMethod]
    public void AMacroThatCannotRunAndAKeyWithTwoUses()
    {
        var m = new Macro { Name = "Broken" };
        m.Steps.Add(new StageMessageStep { Text = "x" });
        m.Steps.Add(new IfStep { Condition = "on(" });
        m.Steps.Add(new EndStep());
        Live.Macros.Add(m);
        var found = Of(SetupArea.Macros).Single();
        Assert.AreEqual(("Broken has a step that cannot run", (object)m), (found.Text, found.Item));
        StringAssert.StartsWith(found.Detail, "Step 2: ");
        m.Steps[1].IsEnabled = false;
        Assert.IsEmpty(Of(SetupArea.Macros), "a step that is off does not run");
        m.Steps.Clear();
        m.Steps.Add(new RunMacroStep { Macro = "Nobody" });
        StringAssert.Contains(Of(SetupArea.Macros).Single().Detail, "there is no macro Nobody");
        m.Steps[0] = new CueStep { Source = "Nothing" };
        StringAssert.Contains(Of(SetupArea.Macros).Single().Detail, "Nothing has no file");
        m.Steps.Clear();
        m.Steps.Add(new RepeatStep());
        Assert.AreEqual("Broken cannot run as a whole", Of(SetupArea.Macros).Single().Text);
        m.Steps.Clear();

        var other = new Macro { Name = "Other", Shortcut = "Ctrl+Shift+F11" };
        m.Shortcut = "Ctrl+Shift+F11";
        Live.Macros.Add(other);
        var key = Of(SetupArea.Shortcuts).Single();
        Assert.AreEqual("Ctrl+Shift+F11 has two uses", key.Text);
        StringAssert.Contains(key.Detail, "Other");
    }

    [TestMethod]
    public async Task TheListTellsOnlyOfAChange()
    {
        int told = 0;
        void Told() => told++;
        await SetupChecks.LookAsync();
        SetupChecks.Changed += Told;
        try
        {
            await SetupChecks.LookAsync();
            Assert.AreEqual(0, told);
            Live.Macros.Add(new Macro { Name = "Broken", Steps = { new RunMacroStep { Macro = "Nobody" } } });
            await SetupChecks.LookAsync();
            await SetupChecks.LookAsync();
            Assert.AreEqual((1, 1), (told, SetupChecks.Found.Count));
            Live.Macros.RemoveAt(Live.Macros.Count - 1);
            await SetupChecks.LookAsync();
            Assert.AreEqual((2, 0), (told, SetupChecks.Found.Count));
        }
        finally { SetupChecks.Changed -= Told; }
    }

    [TestMethod]
    public void TheSearchFindsASettingByItsNameAndByOtherWords()
    {
        static string[] Hits(string text) => SettingsNav.Places.Where(p => p.Fits(text) is not null).OrderBy(p => p.Fits(text)).Select(p => p.Name).ToArray();
        CollectionAssert.AreEqual(new[] { "Audio" }, Hits("micro"));
        CollectionAssert.AreEqual(new[] { "Library" }, Hits("Backup"));
        Assert.AreEqual("Video inputs", Hits("cam")[0]);
        Assert.AreEqual("Stage layouts", Hits("stage")[0]);
        Assert.IsEmpty(Hits("zz"));
        Assert.IsNull(SettingsNav.Places[0].Fits("di"), "two letters find names only");
        foreach (var page in SettingsNav.Places.Select(p => p.Page).Distinct()) Assert.IsTrue(SettingsNav.RelatedTo(page).All(r => r.Page != page), page.Name);
    }
}
