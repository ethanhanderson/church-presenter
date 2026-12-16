using ChurchPresenter.Models.Editor;
using ChurchPresenter.Services.Editor;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Editor;

/// <summary>Structural deck operations and save guards (AUTH-004, AUTH-008, REQ-EDT-010, EDT §9, I71).</summary>
[TestCategory("spec-design-authoring")]
[TestClass]
public sealed class EditorMutationStructuralTests
{
    private const string Path = @"C:\tmp\structural.cpres";

    [TestMethod]
    public void AddSlide_inserts_a_blank_transparent_slide_and_selects_it_AUTH_008()
    {
        (EditorMutationService mutation, EditorSessionService session, _) = Create();

        EditorMutationResult? result = mutation.AddSlide();

        Assert.IsTrue(result!.Changed);
        PresentationSlide added = session.Project!.Slides[^1];
        Assert.IsEmpty(added.Layers);
        Assert.IsExactInstanceOfType<TransparentSlideBackground>(added.Background);
        Assert.AreEqual(added.Id, session.ActiveSlideId);
        Assert.AreEqual(added.Id, result.SelectedSlideId);
    }

    [TestMethod]
    public void AddSlideAfterActiveSlide_keeps_the_section_of_the_anchor()
    {
        (EditorMutationService mutation, EditorSessionService session, _) = Create();
        session.Project!.Slides[0].Section = "chorus";

        mutation.AddSlideAfterActiveSlide();

        Assert.HasCount(3, session.Project.Slides);
        Assert.AreEqual("chorus", session.Project.Slides[1].Section);
        Assert.AreEqual(session.Project.Slides[1].Id, session.ActiveSlideId);
    }

    [TestMethod]
    public void ReorderLayers_ignores_unknown_ids_and_keeps_unlisted_layers_after_listed_ones_AUTH_023()
    {
        (EditorMutationService mutation, EditorSessionService session, _) = Create();
        ShapeLayer a = PresentationModelUtilities.CreateShapeLayer();
        ShapeLayer b = PresentationModelUtilities.CreateShapeLayer();
        ShapeLayer c = PresentationModelUtilities.CreateShapeLayer();
        mutation.CommitActiveSlideMutation(slide => slide.Layers.AddRange([a, b, c]));

        mutation.ReorderLayers([c.Id, "unknown"]);

        Assert.AreSequenceEqual(new string[] { c.Id, a.Id, b.Id }, session.ActiveSlide!.Layers.Select(layer => layer.Id));
    }

    [TestMethod]
    [Ignore("Gap C402: AddSlide only marks dirty; structural ops must persist immediately")]
    public void StructuralSlidePersistImmediate_AddSlide_commits_when_a_path_exists_AUTH_004()
    {
        (EditorMutationService mutation, _, FakePresentationCommitService commit) = Create();

        mutation.AddSlide();

        Assert.ContainsSingle(call => Equals(call.PresentationPath, Path), commit.CommitAsyncCalls);
    }

    [TestMethod]
    [Ignore("Gap C428: zero-size slideSize is not rejected")]
    public async Task SaveProjectAsync_rejects_a_zero_size_slide_and_writes_nothing_EDT_9()
    {
        (EditorMutationService mutation, EditorSessionService session, FakePresentationCommitService commit) = Create();
        session.Project!.Manifest.SlideSize = new SlideSizeDto { Width = 0, Height = 1080 };

        Func<Task> save = () => mutation.SaveProjectAsync(session.Project, Path, null);

        await Assert.ThrowsAsync<ArgumentException>(save);
        Assert.IsEmpty(commit.Invocations);
    }

    private static (EditorMutationService Mutation, EditorSessionService Session, FakePresentationCommitService Commit) Create()
    {
        var first = new PresentationSlide { Id = "slide-1" };
        var second = new PresentationSlide { Id = "slide-2" };
        var project = new PresentationProject { Slides = [first, second] };
        PresentationModelUtilities.ReconcileArrangement(project);

        var session = new EditorSessionService();
        session.Load(project, Path, first.Id);

        var commit = new FakePresentationCommitService();
        var mutation = new EditorMutationService(commit, session, NullLogger<EditorMutationService>.Instance);
        return (mutation, session, commit);
    }
}
