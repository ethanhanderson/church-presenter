using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ChurchPresenter.Controls;
using ChurchPresenter.Data;

namespace ChurchPresenter.Tests;

/// <summary>The alerts of the title bar, the toasts, and the places for messages.</summary>
[TestClass, DoNotParallelize]
public sealed class AlertTests
{
    static LiveState Live => LiveState.Current;
    readonly List<NoteLine> _said = [];
    int _changes;

    [TestInitialize]
    public void Start() { Live.Noted += Hear; Alerts.Changed += Count; }

    [TestCleanup]
    public void Stop() { Alerts.Set("a"); Alerts.Set("b"); Live.Noted -= Hear; Alerts.Changed -= Count; }

    void Hear(NoteLine line) => _said.Add(line);
    void Count() => _changes++;
    static Alert Of(string key, AlertLevel level, string title = "Title", string message = "Message.") => new(key, level, "Short", title, message);

    [TestMethod]
    public void TheWorstAlertIsFirstAndEachPartKeepsItsOwn()
    {
        Alerts.Set("a", Of("1", AlertLevel.Warning), Of("2", AlertLevel.Warning));
        Alerts.Set("b", Of("3", AlertLevel.Warning), Of("4", AlertLevel.Error));
        Assert.AreEqual("4 1 2 3", string.Join(' ', Alerts.All.Select(a => a.Key)));
        Alerts.Set("a", Of("5", AlertLevel.Warning), Of("1", AlertLevel.Warning));
        Assert.AreEqual("4 1 3 5", string.Join(' ', Alerts.All.Select(a => a.Key)), "one that stays keeps its place");
        Alerts.Set("b");
        Assert.AreEqual("1 5", string.Join(' ', Alerts.All.Select(a => a.Key)));
    }

    [TestMethod]
    public void ANewProblemIsAToastOnce()
    {
        Alerts.Set("a", Of("1", AlertLevel.Error, "The stream stopped", "No network."));
        Alerts.Set("a", Of("1", AlertLevel.Error, "The stream stopped", "No network."));
        Assert.AreEqual(("The stream stopped. No network.", NoteKind.Error), (_said.Single().Text, _said[0].Kind));
        Assert.AreEqual(1, _changes, "the same alert again changes nothing");
        Alerts.Set("a", Of("1", AlertLevel.Error, "The stream stopped", "The server said no."));
        Assert.AreEqual((1, 2), (_said.Count, _changes), "other details are only in the list");
        Alerts.Set("a", Of("1", AlertLevel.Warning, "The stream is slow"));
        Assert.AreEqual(NoteKind.Warning, _said[^1].Kind);
        Alerts.Set("a");
        Alerts.Set("a", Of("1", AlertLevel.Warning, "The stream is slow"));
        Assert.HasCount(3, _said, "it came back");
    }

    [TestMethod]
    public void AnAlertHasTheNewestActions()
    {
        string did = "";
        Alerts.Set("a", Of("1", AlertLevel.Warning) with { Actions = [new("Do it", () => did = "old")] });
        Alerts.Set("a", Of("1", AlertLevel.Warning) with { Actions = [new("Do it", () => did = "new")] });
        Alerts.All.Single().Actions[0].Do();
        Assert.AreEqual(("new", 1), (did, _changes));
    }

    [TestMethod]
    public void TheUndoOfAToastIsOnlyForItsOwnStep()
    {
        int a = 0, b = 0;
        UndoStack.Edit.Do("A", () => a++, () => a--);
        Live.Announce("Changed A", NoteKind.Undo);
        var mark = _said[^1].Mark;
        Assert.AreEqual(Live.UndoMark, mark);
        UndoStack.Edit.Do("B", () => b++, () => b--);
        Assert.AreNotEqual(Live.UndoMark, mark, "Ctrl+Z takes back B now");
        Live.UndoLast();
        Assert.AreEqual((1, 0), (a, b));
        Assert.AreEqual(Live.UndoMark, mark);
        Trash.Push("test", "C", () => { });
        Assert.AreEqual(("Deleted C", NoteKind.Undo), (_said[^1].Text, _said[^1].Kind));
        Assert.AreNotEqual(Live.UndoMark, mark);
        Assert.AreEqual(Live.UndoMark, _said[^1].Mark);
        Live.UndoLast();
        Live.UndoLast();
        Assert.AreEqual(0, a);
        Assert.AreNotEqual(Live.UndoMark, mark, "it is taken back already");
    }

    [TestMethod]
    public void AToastStaysAsLongAsItTakesToReadAndToPress()
    {
        static int Time(string text, NoteKind kind) => Toast.Time(new(text) { Kind = kind });
        Assert.IsInRange(2000, 3000, Time("Cleared Slide", NoteKind.News));
        Assert.AreEqual(7000, Time("Deleted C", NoteKind.Undo));
        Assert.AreEqual(10_000, Time(new string('x', 400), NoteKind.Error));
    }

    static string App([CallerFilePath] string file = "") => Path.Combine(Path.GetDirectoryName(file)!, "..", "ChurchPresenter");

    /// <summary>The window and the Show page have no banner of their own, and a page of Settings has its alerts right below its title.</summary>
    [TestMethod]
    public void NoPageMakesAnotherPlaceForAlerts()
    {
        foreach (var f in new[] { "MainWindow.xaml", @"Pages\ShowPage.xaml" })
            Assert.IsFalse(File.ReadAllText(Path.Combine(App(), f)).Contains("<InfoBar"), $"{f}: use Alerts.Set or LiveState.Announce; see Data/Alerts.cs.");
        int seen = 0;
        foreach (var f in Directory.EnumerateFiles(Path.Combine(App(), "Pages"), "*.xaml"))
        {
            var text = Regex.Replace(File.ReadAllText(f), "<!--.*?-->", "", RegexOptions.Singleline);
            int title = text.IndexOf("</BreadcrumbBar>");
            // What a test run of a macro finds stands beside its result, and plain help stands beside its setting.
            if (title < 0 || f.EndsWith("MacrosSettingsPage.xaml")) continue;
            var rest = text[(title + "</BreadcrumbBar>".Length)..];
            var below = Regex.Match(rest, @"^(\s*<InfoBar\b(?:[^>]*/>|.*?</InfoBar>))*", RegexOptions.Singleline).Length;
            foreach (Match bar in Regex.Matches(rest, "<InfoBar [^>]*>"))
                if (!bar.Value.Contains("Severity=\"Informational\"")) { seen++; Assert.IsLessThan(below, bar.Index, $"{Path.GetFileName(f)}: an alert is right below the title. {bar.Value}"); }
        }
        Assert.IsGreaterThan(6, seen);
    }
}
