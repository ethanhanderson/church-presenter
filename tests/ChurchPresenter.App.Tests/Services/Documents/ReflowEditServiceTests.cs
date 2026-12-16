using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Services.Documents;

namespace ChurchPresenter.App.Tests.Services.Documents;

/// <summary>Reflow split and combine (AUTH-036, AC-010, I71, I78). Uses the real service on real project models.</summary>
[TestCategory("spec-design-authoring")]
[TestClass]
public sealed class ReflowEditServiceTests
{
    private const string BodyText = "Line one\nLine two";

    private static PresentationProject ProjectWithTwoSlides()
    {
        var first = new PresentationSlide { Id = "s1", Section = "verse", Notes = "first", NotesRtf = "{\\rtf1 first}" };
        first.TextBlocks.Add(PresentationModelUtilities.CreateTextBlock(BodyText, "body", "Text"));
        first.Actions.Add(new SlideActionDefinition { Id = "a1", Type = "clearLayer" });
        first.MediaCues.Add(new SlideMediaCue { Id = "m1", MediaId = "media-1" });
        first.Animations = new SlideAnimations { Transition = new SlideTransition { Type = "fade" } };

        var second = new PresentationSlide { Id = "s2", Section = "verse", Notes = "second" };
        second.TextBlocks.Add(PresentationModelUtilities.CreateTextBlock("Line three", "body", "Text"));
        second.Actions.Add(new SlideActionDefinition { Id = "a2", Type = "clearLayer" });

        var project = new PresentationProject { Slides = [first, second] };
        PresentationModelUtilities.ReconcileArrangement(project);
        return project;
    }

    private static string PrimaryText(PresentationSlide slide) => slide.TextBlocks[0].Text;

    [TestMethod]
    public void InsertSlideBreak_at_caret_zero_leaves_the_left_slide_empty_and_moves_all_text_right_AUTH_036()
    {
        ReflowEditResult result = new ReflowEditService().InsertSlideBreak(ProjectWithTwoSlides(), "s1", 0);

        Assert.AreSequenceEqual(new[] { "s1", result.Project.Slides[1].Id, "s2" }, result.Project.Slides.Select(slide => slide.Id));
        Assert.AreEqual(string.Empty, PrimaryText(result.Project.Slides[0]));
        Assert.AreEqual(BodyText, PrimaryText(result.Project.Slides[1]));
    }

    [TestMethod]
    public void InsertSlideBreak_at_text_end_adds_an_empty_right_slide_AUTH_036()
    {
        ReflowEditResult result = new ReflowEditService().InsertSlideBreak(ProjectWithTwoSlides(), "s1", BodyText.Length);

        Assert.HasCount(3, result.Project.Slides);
        Assert.AreEqual(BodyText, PrimaryText(result.Project.Slides[0]));
        Assert.AreEqual(string.Empty, PrimaryText(result.Project.Slides[1]));
    }

    [TestMethod]
    public void InsertSlideBreak_consumes_the_line_break_and_does_not_mutate_the_input_AUTH_036()
    {
        PresentationProject project = ProjectWithTwoSlides();

        ReflowEditResult result = new ReflowEditService().InsertSlideBreak(project, "s1", "Line one".Length);

        Assert.AreEqual("Line one", PrimaryText(result.Project.Slides[0]));
        Assert.AreEqual("Line two", PrimaryText(result.Project.Slides[1]));
        Assert.HasCount(2, project.Slides);
        Assert.AreEqual(BodyText, PrimaryText(project.Slides[0]));
    }

    [TestMethod]
    public void InsertSlideBreak_keeps_cues_on_the_left_and_adds_the_right_slide_to_every_group_occurrence_AUTH_036()
    {
        PresentationProject project = ProjectWithTwoSlides();
        string groupId = project.Arrangement.Sections[0].Id;
        project.Arrangement.Arrangements.Add(new NamedArrangement
        {
            Id = "repeat",
            Name = "Repeat",
            Groups = [new ArrangementGroupRef { SectionGroupId = groupId }, new ArrangementGroupRef { SectionGroupId = groupId }],
        });
        project.Arrangement.ActiveArrangementId = "repeat";

        ReflowEditResult result = new ReflowEditService().InsertSlideBreak(project, "s1", "Line one".Length);

        PresentationSlide left = result.Project.Slides[0];
        PresentationSlide right = result.Project.Slides[1];
        Assert.AreEqual("first", left.Notes);
        Assert.HasCount(1, left.Actions);
        Assert.HasCount(1, left.MediaCues);
        Assert.IsNotNull(left.Animations?.Transition);
        Assert.IsNull(right.Notes);
        Assert.IsNull(right.NotesRtf);
        Assert.IsEmpty(right.Actions);
        Assert.IsEmpty(right.MediaCues);
        Assert.IsNull(right.Animations?.Transition);
        Assert.AreEqual("verse", right.Section);
        Assert.AreSequenceEqual(new[] { "s1", right.Id, "s2" }, result.Project.Arrangement.Order);
        Assert.AreSequenceEqual(new[] { "s1", right.Id, "s2" }, result.Project.Arrangement.Sections[0].SlideIds);
        Assert.AreEqual(2, PresentationModelUtilities.BuildPlaybackSequence(result.Project).Instances.Count(instance => instance.SlideId == right.Id));
    }

    [TestMethod]
    public void CombineWithPrevious_joins_text_with_a_line_break_and_drops_the_removed_id_from_arrangements_AC_010()
    {
        PresentationProject project = ProjectWithTwoSlides();

        ReflowEditResult result = new ReflowEditService().CombineWithPrevious(project, "s2");

        Assert.AreEqual(BodyText + "\nLine three", PrimaryText(result.Project.Slides[0]));
        CollectionAssert.DoesNotContain(result.Project.Arrangement.Order, "s2");
        CollectionAssert.DoesNotContain(result.Project.Arrangement.Sections[0].SlideIds, "s2");
        Assert.HasCount(2, project.Slides);
    }

    [TestMethod]
    public void CombineWithPrevious_warns_once_per_dropped_kind_and_adopts_cues_that_do_not_collide_AC_010()
    {
        PresentationProject project = ProjectWithTwoSlides();
        project.Slides[1].Animations = new SlideAnimations { Transition = new SlideTransition { Type = "wipe" } };
        project.Slides[1].BuildSteps.Add(new SlideBuildStep { Id = "b1", LayerId = "l9" });
        project.Slides[0].Actions.Clear();
        project.Slides[0].Animations = null;

        ReflowEditResult result = new ReflowEditService().CombineWithPrevious(project, "s2");

        PresentationSlide merged = result.Project.Slides[0];
        Assert.AreEqual("first", merged.Notes);
        Assert.HasCount(1, merged.Actions, "the removed slide's action does not collide, so it moves over");
        Assert.AreEqual("wipe", merged.Animations?.Transition?.Type);
        Assert.HasCount(2, result.Warnings);
        Assert.IsTrue(result.Warnings.Any(warning => warning.Contains("notes")));
        Assert.IsTrue(result.Warnings.Any(warning => warning.Contains("builds")));
    }

    [TestMethod]
    public void Preconditions_throw_for_a_missing_slide_the_first_slide_and_a_caret_outside_the_text_AUTH_036()
    {
        PresentationProject project = ProjectWithTwoSlides();
        var service = new ReflowEditService();

        Assert.ThrowsExactly<InvalidOperationException>(() => service.CombineWithPrevious(project, "s1"));
        Assert.ThrowsExactly<InvalidOperationException>(() => service.CombineWithPrevious(project, "missing"));
        Assert.ThrowsExactly<InvalidOperationException>(() => service.InsertSlideBreak(project, "missing", 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => service.InsertSlideBreak(project, "s1", -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => service.InsertSlideBreak(project, "s1", BodyText.Length + 1));
    }
}
