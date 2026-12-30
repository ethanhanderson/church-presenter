using ChurchPresenter.Data;
using ChurchPresenter.Storage;

namespace ChurchPresenter.Tests;

/// <summary>The edits of the Show page: words, groups, copies, the order of slides, and media on a slide.</summary>
[TestClass, DoNotParallelize]
public sealed class SlideEditTests
{
    static LiveState Live => LiveState.Current;
    string _root = "";

    [TestInitialize]
    public void Start()
    {
        _root = Path.Combine(Path.GetTempPath(), "cp-tests", Guid.NewGuid().ToString("N"));
        Displays.Set([]);
        Open();
    }

    void Open() { AppLibrary.Open(new LibraryPaths(_root)); Assert.AreEqual("", AppLibrary.Problem); }

    [TestCleanup]
    public void Stop()
    {
        AppLibrary.Close();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    /// <summary>An item of the service with slides from "Verse 1:a,b Chorus:c" (an underscore for a space).</summary>
    static ServiceItem Item(ItemKind kind, string slides, params string[] order)
    {
        var item = LiveState.Make("Test", kind, Library.SectionName, "", [.. slides.Split(' ').SelectMany(g => g.Split(':')[1].Split(',').Select(w => (g.Split(':')[0].Replace('_', ' '), w)))]);
        SongEdit.EnsureArrangements(item);
        if (order.Length > 0)
        {
            var playing = SongEdit.PlayingArrangement(item).Order;
            playing.Clear();
            foreach (var g in order) playing.Add(g);
        }
        Live.AddItem(item, Live.Service[0]);
        return item;
    }

    static ServiceItem Song() => Item(ItemKind.Song, "Verse_1:a,b Chorus:c,d Verse_2:e", "Verse 1", "Chorus", "Verse 2", "Chorus");
    static string Plays(ServiceItem item) => string.Concat(Live.Slides.Where(s => s.Item == item).Select(s => s.Text));
    static string Stored(ServiceItem item) => string.Join(" ", item.Slides.GroupBy(s => s.Group).Select(g => $"{g.Key}:{string.Concat(g.Select(s => s.Text))}"));
    static List<Slide> Of(ServiceItem item, string words) => item.Slides.Where(s => words.Contains(s.Text)).ToList();

    /// <summary>Does an edit, undoes it, does it again. Each time the item is as it was at that time.</summary>
    static void Steps(ServiceItem item, Action edit, string after)
    {
        string Now() => $"{Plays(item)} {Stored(item)}";
        var before = Now();
        edit();
        Assert.AreEqual(after, Now());
        UndoStack.Edit.Undo();
        Assert.AreEqual(before, Now(), "undo");
        UndoStack.Edit.Redo();
        Assert.AreEqual(after, Now(), "redo");
    }

    static void Drop(ServiceItem item, int[] cards, int beside, bool after, string text)
    {
        var move = SlideEdits.Move(item, cards, beside, after);
        Assert.IsNotNull(move);
        Assert.AreEqual(text, move.Text);
        move.Run();
    }

    [TestMethod]
    public void NewWordsReachTheScreensAndKeepTheRunningOrder()
    {
        var item = Song();
        var slide = item.Slides[0];
        slide.Objects.First(o => o.IsSlideText).Text = "Amazing grce";
        slide.Objects.First(o => o.IsSlideText).Marks = new[] { new TextMark(0, 7) { Italic = true } };
        Live.TakeSlide(Live.Slides.IndexOf(slide));
        int lists = 0, outputs = 0;
        void List() => lists++;
        void Output() => outputs++;
        Live.ServiceChanged += List;
        Live.OutputChanged += Output;
        try { SlideEdits.SetWords(slide, "Amazing grace\r\nhow sweet\r"); }
        finally { Live.ServiceChanged -= List; Live.OutputChanged -= Output; }
        Assert.AreEqual((0, 1), (lists, outputs));
        Assert.AreEqual("Amazing grace\nhow sweet", Live.LiveSlide!.Text);
        Assert.AreEqual((0, 7), (slide.Marks![0].Start, slide.Marks[0].Length));
        UndoStack.Edit.Undo();
        Assert.AreEqual("Amazing grce", slide.Text);
        Assert.AreEqual((0, 7), (slide.Marks![0].Start, slide.Marks[0].Length));
        SlideEdits.SetWords(slide, "Amazing grce");
        Assert.AreEqual("Edit words", UndoStack.Edit.RedoName, "the same words are no step");
    }

    [TestMethod]
    public void OneStepChangesAllSelectedSlides()
    {
        var item = Song();
        var other = Item(ItemKind.Presentation, "Slide:x,y");
        var slides = Of(item, "ac").Concat(Of(other, "x")).ToList();
        SlideEdits.SetEnabled(slides, false);
        SlideEdits.SetLabel(slides, " Hold ");
        Assert.IsTrue(slides.All(s => !s.IsEnabled && s.SlideLabel == "Hold"));
        Assert.HasCount(2, item.Slides.Where(s => !s.IsEnabled));
        UndoStack.Edit.Undo();
        UndoStack.Edit.Undo();
        Assert.IsTrue(slides.All(s => s.IsEnabled && s.SlideLabel.Length == 0));

        Steps(item, () => SlideEdits.SetGroup(Of(item, "be"), "Chorus"), "abcdebcde Verse 1:a Chorus:bcde");
        Assert.AreEqual(item.Slides[2].GroupColor, item.Slides[1].GroupColor);
    }

    [TestMethod]
    public void CopiesComeAfterTheirSlidesWithTheirActions()
    {
        var item = Song();
        item.Slides[0].Actions.Add(new StageMessageStep { Text = "Go" });
        IReadOnlyList<Slide> made = [];
        Steps(item, () => made = SlideEdits.Duplicate(Of(item, "abc")), "ababccdeccd Verse 1:abab Chorus:ccd Verse 2:e");
        Assert.HasCount(3, made);
        Assert.AreEqual("Go", ((StageMessageStep)made[0].Actions.Steps[0]).Text);
        Assert.AreNotSame(item.Slides[0].Actions.Steps[0], made[0].Actions.Steps[0]);
        Assert.HasCount(1, SongEdit.CopyOf(item).Slides[0].Actions.Steps, "a copy of the item has each action once");
    }

    [TestMethod]
    public void PastedSlidesJoinTheSongWhereTheyCome()
    {
        var item = Song();
        var text = SlideEdits.Copy(Of(item, "cd"));
        Steps(item, () => SlideEdits.Paste(text, Of(item, "e")[0]), "abcdecdcd Verse 1:ab Chorus:cd Verse 2:ecd");
        Assert.AreEqual(item.Slides.Count, item.Slides.Select(s => s.Id).Distinct().Count());

        var talk = Item(ItemKind.Presentation, "Title:t Point:p");
        ThemeCatalog.ApplyTo(talk, ThemeCatalog.All.First(t => t.Name == "Clean"), ThemeCatalog.All.First(t => t.Name == "Clean").Slides[1]);
        Steps(talk, () => SlideEdits.Paste(text, talk.Slides[0]), "tcdp Title:t Chorus:cd Point:p");
        CanvasObject Words(int i) => talk.Slides[i].Objects.First(o => o.IsSlideText);
        Assert.AreEqual((Words(0).Y, Words(0).FontSize), (Words(1).Y, Words(1).FontSize), "the look of the presentation");
        Assert.IsEmpty(SlideEdits.Paste("hello", talk.Slides[0]));
        Assert.IsEmpty(SlideEdits.Paste($"{item.Id}\nno slides", talk.Slides[0]));
    }

    [TestMethod]
    public void ASlideOnTheScreensAndTheLastOneStay()
    {
        var item = Song();
        Live.TakeSlide(Live.Slides.IndexOf(item.Slides[0]));
        Assert.AreEqual("on screen now", SlideEdits.WhyKeep(Of(item, "ab")));
        Assert.IsNull(SlideEdits.WhyKeep(Of(item, "bc")));
        Live.ClearAll();
        Assert.IsNull(SlideEdits.WhyKeep(Of(item, "ab")));
        Assert.AreEqual("a presentation keeps one slide", SlideEdits.WhyKeep(item.Slides));
        Steps(item, () => SlideEdits.Delete(Of(item, "bcd")), "ae Verse 1:a Verse 2:e");
    }

    [TestMethod]
    public void AWholeGroupMovesInTheArrangement()
    {
        // The song plays a b | c d | e | c d.
        var item = Song();
        Drop(item, [4], 0, false, "Move Verse 2");
        Assert.AreEqual("eabcdcd Verse 1:ab Chorus:cd Verse 2:e", $"{Plays(item)} {Stored(item)}");
        UndoStack.Edit.Undo();
        Assert.AreEqual("abcdecd", Plays(item));
        Drop(item, [2, 3], 6, true, "Move Chorus");
        Assert.AreEqual("abecdcd", Plays(item));
        UndoStack.Edit.Undo();
        Drop(item, [0, 1, 4], 6, true, "Move 2 groups");
        Assert.AreEqual("cdcdabe", Plays(item));
        UndoStack.Edit.Undo();
        Assert.IsNull(SlideEdits.Move(item, [2, 3], 1, true), "its own place");
        Assert.IsNull(SlideEdits.Move(item, [2, 3], 4, false));
    }

    [TestMethod]
    public void APartOfAGroupMovesInItOrJoinsAnother()
    {
        var item = Song();
        Drop(item, [1], 0, false, "Move here");
        Assert.AreEqual("bacdecd", Plays(item));
        UndoStack.Edit.Undo();
        Drop(item, [0], 2, true, "Move into Chorus");
        Assert.AreEqual("bcadecad Verse 1:b Chorus:cad Verse 2:e", $"{Plays(item)} {Stored(item)}");
        UndoStack.Edit.Undo();
        // Between Verse 1 and the chorus, a slide of the chorus stays in it, also beside the verse.
        Drop(item, [3], 1, true, "Move here");
        Assert.AreEqual("abdcedc", Plays(item));
        UndoStack.Edit.Undo();
        // A whole group inside another one joins it.
        Drop(item, [4], 0, true, "Move into Verse 1");
        Assert.AreEqual("aebcdcd Verse 1:aeb Chorus:cd", $"{Plays(item)} {Stored(item)}");
        UndoStack.Edit.Undo();
        Assert.AreEqual("abcdecd Verse 1:ab Chorus:cd Verse 2:e", $"{Plays(item)} {Stored(item)}");
    }

    [TestMethod]
    public void ThePlainOrderOfAPresentationChanges()
    {
        var talk = Item(ItemKind.Presentation, "Title:t Point:p,q Slide:r");
        Drop(talk, [0, 2], 3, true, "Move here");
        Assert.AreEqual("prtq", Plays(talk));
        Assert.AreEqual("Point Slide Title Point", string.Join(" ", talk.Slides.Select(s => s.Group)));
        UndoStack.Edit.Undo();
        Assert.AreEqual("tpqr", Plays(talk));
        Assert.IsNull(SlideEdits.Move(talk, [1, 2], 1, true), "its own place");
    }

    [TestMethod]
    public void AnArrangementWithNoGroupsMovesTheSlides()
    {
        var item = Song();
        SongEdit.PlayingArrangement(item).Order.Clear();
        Live.RebuildSlides();
        Assert.AreEqual("abcde", Plays(item));
        Drop(item, [2, 3], 0, false, "Move Chorus");
        Assert.AreEqual("cdabe", Plays(item));
        Assert.IsEmpty(SongEdit.PlayingArrangement(item).Order);
    }

    [TestMethod]
    public void MediaGoesOnASlide()
    {
        var item = Song();
        string Name(Func<SourceCatalog.Entry, bool> which) => SourceCatalog.All.First(e => !e.Missing && which(e)).Name;
        string picture = Name(e => e.Layer == "media" && e.Cue.Kind == MediaKind.Image), video = Name(e => e.Layer == "media" && e.Cue.Kind == MediaKind.Video), sound = Name(e => e.Layer == "audio");
        var slides = Of(item, "ab");
        slides[0].Media = new(MediaKind.Audio, sound);
        Assert.IsTrue(SlideEdits.CanPlay(slides, new[] { picture, sound }));
        Assert.IsFalse(SlideEdits.CanPlay(slides, new[] { picture, video }), "one picture at a time");
        Assert.IsFalse(SlideEdits.CanPlay(slides, new[] { "no such file" }));

        SlideEdits.Play(slides, new[] { picture });
        Assert.IsTrue(slides.All(s => s.Media == new SlideMedia(MediaKind.Image, picture)));
        Assert.AreEqual(sound, ((CueStep)slides[0].Actions.Steps.Single()).Source, "the sound of the slide goes on");
        Assert.AreEqual(0, slides[1].Actions.Count);
        SlideEdits.Play(slides, new[] { sound });
        Assert.IsTrue(slides.All(s => s.Actions.Count == 1 && s.Media!.Name == picture));
        UndoStack.Edit.Undo();
        UndoStack.Edit.Undo();
        Assert.AreEqual((sound, 0), (slides[0].Media!.Name, slides[0].Actions.Count));
        Assert.IsNull(slides[1].Media);

        SlideEdits.RemoveMedia(slides);
        Assert.IsNull(slides[0].Media);
        var cue = LiveState.CueItem("Cue", []);
        Live.AddItem(cue, Live.Service[0]);
        Assert.IsTrue(SlideEdits.CanPlay(cue.Slides, new[] { picture, video }));
        SlideEdits.Play(cue.Slides, new[] { picture, video });
        Assert.AreEqual($"{picture}, {video}", string.Join(", ", cue.Slides[0].Actions.Steps.OfType<CueStep>().Select(s => s.Source)));
        Assert.IsNull(cue.Slides[0].Media);
    }

    [TestMethod]
    public void AnActionComesOnEachSlide()
    {
        var item = Song();
        var made = SlideEdits.AddAction(Of(item, "ac"), new StageMessageStep());
        Assert.HasCount(2, made);
        Assert.AreNotSame(made[0], made[1]);
        Assert.AreEqual("ac", string.Concat(item.Slides.Where(s => s.Actions.Count == 1).Select(s => s.Text)));
        UndoStack.Edit.Undo();
        Assert.IsTrue(item.Slides.All(s => s.Actions.Count == 0));
    }
}
