using ChurchPresenter.Cloud.SetLists;

namespace ChurchPresenter.App.Tests.Cloud.SetLists;

[TestClass]
public sealed class LyricsSlideParserTests
{
    [TestMethod]
    public void Blank_lines_split_slides_and_lines_stay_together()
    {
        var slides = LyricsSlideParser.Parse("Line one\nLine two\n\n\nLine three\r\n");

        Assert.HasCount(2, slides);
        CollectionAssert.AreEqual(new[] { "Line one", "Line two" }, slides[0].Lines.ToArray());
        CollectionAssert.AreEqual(new[] { "Line three" }, slides[1].Lines.ToArray());
        Assert.IsNull(slides[0].Section);
    }

    [TestMethod]
    public void Label_lines_set_the_section_and_are_never_lyrics()
    {
        var slides = LyricsSlideParser.Parse("[Verse 1]\nA\nB\n\nChorus:\nC\n\nV2\nD");

        Assert.HasCount(3, slides);
        Assert.AreEqual(("verse", (int?)0), (slides[0].Section, slides[0].SectionIndex));
        Assert.AreEqual(("chorus", (int?)null), (slides[1].Section, slides[1].SectionIndex));
        Assert.AreEqual(("verse", (int?)1), (slides[2].Section, slides[2].SectionIndex));
        Assert.IsFalse(slides.SelectMany(s => s.Lines).Any(l => l.Contains("Verse") || l.Contains("Chorus")));
    }

    [TestMethod]
    public void A_label_applies_to_every_stanza_until_the_next_label()
    {
        var slides = LyricsSlideParser.Parse("Bridge:\nA\n\nB\n\nTag\nC");

        CollectionAssert.AreEqual(new[] { "bridge", "bridge", "tag" }, slides.Select(s => s.Section).ToArray());
    }

    [TestMethod]
    public void Chord_tokens_are_removed_and_a_lone_letter_line_is_a_lyric()
    {
        var slides = LyricsSlideParser.Parse("[G]Amazing [C/E]grace\nC");

        Assert.HasCount(1, slides);
        CollectionAssert.AreEqual(new[] { "Amazing grace", "C" }, slides[0].Lines.ToArray());
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("  \n \r\n")]
    public void Empty_lyrics_give_no_slides(string? lyrics) => Assert.IsEmpty(LyricsSlideParser.Parse(lyrics));
}
