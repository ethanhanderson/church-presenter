namespace ChurchPresenter.App.Tests.Services.Documents;

/// <summary>Deck text cards read <see cref="PresentationModelUtilities.ReadSlideText"/>; lyric slides keep words in text blocks.</summary>
[TestClass]
public sealed class SlideTextPreviewTests
{
    [TestMethod]
    public void Lyric_slide_text_comes_from_text_blocks()
    {
        var slide = new PresentationSlide
        {
            Id = "verse1",
            TextBlocks =
            [
                new SlideTextBlock { Id = "a", Text = "  The night is long\nI cannot see  " },
                new SlideTextBlock { Id = "b", Text = "   " },
                new SlideTextBlock { Id = "c", Text = "You are my lantern" },
            ],
        };

        Assert.AreEqual("The night is long\nI cannot see\nYou are my lantern", PresentationModelUtilities.ReadSlideText(slide));
    }

    [TestMethod]
    public void Slide_without_block_text_falls_back_to_visible_text_layers()
    {
        TextLayer shown = PresentationModelUtilities.CreateTextLayer(" Welcome ");
        TextLayer hidden = PresentationModelUtilities.CreateTextLayer("Hidden");
        hidden.Visible = false;
        var slide = new PresentationSlide { Id = "s", Layers = [shown, hidden], TextBlocks = [new SlideTextBlock { Id = "e", Text = "" }] };

        Assert.AreEqual("Welcome", PresentationModelUtilities.ReadSlideText(slide));
    }

    [TestMethod]
    public void Reading_text_does_not_change_the_slide()
    {
        TextLayer layer = PresentationModelUtilities.CreateTextLayer("Only a layer");
        var slide = new PresentationSlide { Id = "s", Layers = [layer], TextBlocks = [] };
        ThemeTextBinding? bindingBefore = layer.TextBinding;

        Assert.AreEqual("Only a layer", PresentationModelUtilities.ReadSlideText(slide));
        Assert.AreEqual(0, slide.TextBlocks.Count);
        Assert.AreSame(bindingBefore, layer.TextBinding);
    }
}
