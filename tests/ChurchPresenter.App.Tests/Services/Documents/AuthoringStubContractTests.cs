
namespace ChurchPresenter.App.Tests.Services.Documents;

/// <summary>
/// Target behavior of unbuilt document capabilities: undo (AUTH-067), Reflow split/combine (AUTH-036), slide hot keys
/// (AUTH-062), occurrence keys (AUTH-041), and persistence timing (AUTH-004). Each test is skipped until its stub is built.
/// </summary>
[TestCategory("spec-design-authoring")]
[TestClass]
public sealed class AuthoringStubContractTests
{
    private static PresentationProject TwoSlides()
    {
        var first = new PresentationSlide { Id = "s1", Section = "verse", Notes = "first" };
        first.TextBlocks.Add(PresentationModelUtilities.CreateTextBlock("Line one\nLine two", "body", "Text"));
        var second = new PresentationSlide { Id = "s2", Section = "verse", Notes = "second" };
        second.TextBlocks.Add(PresentationModelUtilities.CreateTextBlock("Line three", "body", "Text"));
        second.Actions.Add(new SlideActionDefinition { Id = "a2", Type = "clearLayer" });
        var project = new PresentationProject { Slides = [first, second] };
        PresentationModelUtilities.ReconcileArrangement(project);
        return project;
    }

    [TestMethod]
    [Ignore("Gap C419: undo stack is a stub")]
    public void Undo_returns_the_state_before_the_last_push_and_redo_inverts_it_AUTH_067()
    {
        IDocumentUndoStack stack = new DocumentUndoStack();
        stack.Reset("p1");
        PresentationProject before = TwoSlides();
        PresentationProject after = TwoSlides();
        after.Slides[0].Notes = "changed";

        stack.Push(before, after, "Edit notes");

        Assert.AreEqual("first", stack.Undo()!.Slides[0].Notes);
        Assert.IsTrue(stack.CanRedo);
        Assert.AreEqual("changed", stack.Redo()!.Slides[0].Notes);
    }

    [TestMethod]
    [Ignore("Gap C419: undo stack is a stub")]
    public void Undo_on_an_empty_stack_returns_null_AUTH_067()
    {
        IDocumentUndoStack stack = new DocumentUndoStack();
        stack.Reset("p1");

        Assert.IsFalse(stack.CanUndo);
        Assert.IsNull(stack.Undo());
    }

    [TestMethod]
    public void ReflowSplitCombinePreserve_split_keeps_the_left_id_and_adds_a_right_slide_in_the_same_group_AUTH_036()
    {
        PresentationProject project = TwoSlides();

        ReflowEditResult result = new ReflowEditService().InsertSlideBreak(project, "s1", "Line one".Length);

        Assert.HasCount(3, result.Project.Slides);
        Assert.AreEqual("s1", result.Project.Slides[0].Id);
        Assert.AreEqual("s2", result.Project.Slides[^1].Id);
        Assert.AreEqual("verse", result.Project.Slides[1].Section);
        Assert.AreEqual("first", result.Project.Slides[0].Notes);
        Assert.IsEmpty(result.Warnings);
    }

    [TestMethod]
    public void ReflowSplitCombinePreserve_combine_keeps_first_id_and_warns_on_dropped_metadata_AC_010()
    {
        PresentationProject project = TwoSlides();

        ReflowEditResult result = new ReflowEditService().CombineWithPrevious(project, "s2");

        Assert.AreSequenceEqual(new string[] { "s1" }, result.Project.Slides.Select(slide => slide.Id));
        Assert.AreEqual("first", result.Project.Slides[0].Notes);
        Assert.IsNotEmpty(result.Warnings, "notes and actions of s2 collide and must never drop silently");
    }

    [TestMethod]
    [Ignore("Gap C424: hot key uniqueness is not built")]
    public void Hot_key_conflict_without_confirm_is_rejected_and_changes_nothing_AUTH_062()
    {
        PresentationProject project = TwoSlides();
        project.Slides[0].HotKey = "A";

        HotKeyAssignResult result = SlideHotKeyPolicy.TryAssign(project, "s2", "a", reassignConfirmed: false);

        Assert.AreEqual(HotKeyAssignOutcome.Rejected, result.Outcome);
        Assert.AreEqual("A", project.Slides[0].HotKey);
        Assert.IsNull(project.Slides[1].HotKey);
    }

    [TestMethod]
    [Ignore("Gap C424: hot key uniqueness is not built")]
    public void Hot_key_reassign_after_confirm_clears_the_old_holder_AUTH_062()
    {
        PresentationProject project = TwoSlides();
        project.Slides[0].HotKey = "A";

        HotKeyAssignResult result = SlideHotKeyPolicy.TryAssign(project, "s2", "A", reassignConfirmed: true);

        Assert.AreEqual(new HotKeyAssignResult(HotKeyAssignOutcome.Reassigned, "s1"), result);
        Assert.IsNull(project.Slides[0].HotKey);
        Assert.AreEqual("A", project.Slides[1].HotKey);
    }

    [TestMethod]
    [Ignore("Gap C426: arrangement occurrence key is not built")]
    public void Arrangement_occurrence_keys_distinguish_repeated_groups_AUTH_041()
    {
        var first = new ArrangementOccurrenceKey("arr", 1, 0, null);
        var repeat = new ArrangementOccurrenceKey("arr", 3, 0, null);

        Assert.AreNotEqual(repeat.Format(), first.Format());
        Assert.IsTrue(ArrangementOccurrenceKey.TryParse(repeat.Format(), out ArrangementOccurrenceKey parsed));
        Assert.AreEqual(repeat, parsed);
    }

    [TestMethod]
    [Ignore("Gap C405/C402: persistence timing policy is a stub")]
    public void Structural_mutations_persist_immediately_and_scene_mutations_debounce_AUTH_004()
    {
        Assert.IsTrue(DocumentMutationPolicy.PersistsImmediately(DocumentMutationCategory.Structural, hasSavePath: true));
        Assert.IsFalse(DocumentMutationPolicy.PersistsImmediately(DocumentMutationCategory.Scene, hasSavePath: true));
        Assert.IsTrue(DocumentMutationPolicy.PersistsImmediately(DocumentMutationCategory.ThemeApply, hasSavePath: true, fromThemeLibrary: true));
        Assert.IsFalse(DocumentMutationPolicy.PersistsImmediately(DocumentMutationCategory.Structural, hasSavePath: false));
    }
}
