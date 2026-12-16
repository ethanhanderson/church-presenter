using ChurchPresenter.Backend.Pipeline.Commands;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Documents;

/// <summary>Authoring save publishes one change and touches no live output (AUTH-006, REQ-EDT-020, I72, I73).</summary>
[TestCategory("spec-design-authoring")]
[TestClass]
public sealed class PresentationCommitServiceTests
{
    private const string PresentationPath = "Presentations/Song";

    [TestMethod]
    public async Task CommitAsync_saves_once_invalidates_cues_once_and_publishes_one_presentation_change_AUTH_006()
    {
        Harness harness = new();
        PresentationProject project = harness.Project;

        PresentationCommitResult result = await harness.Service.CommitAsync(project, PresentationPath, "slide-1");

        Assert.ContainsSingle(call => Equals(call.Project, project) && Equals(call.Path, PresentationPath), harness.Projects.SaveCalls);
        Assert.ContainsSingle(call => Equals(call, PresentationPath), harness.Cues.InvalidatePresentationCuesCalls);
        Assert.Contains(
            Assert.ContainsSingle(harness.Published).Kind,
            new[] { ContentChangeKind.PresentationUpdated, ContentChangeKind.PresentationChanged });
        Assert.AreSame(project, result.Project);
    }

    [TestMethod]
    public async Task CommitAsync_publishes_the_content_relative_subject_and_its_source()
    {
        Harness harness = new();

        await harness.Service.CommitAsync(harness.Project, PresentationPath);

        ContentChangeEvent change = harness.Published.Single();
        Assert.AreEqual("rel/Song", change.SubjectId);
        Assert.AreEqual(nameof(PresentationCommitService), change.Source);
    }

    [TestMethod]
    public async Task CommitAsync_with_a_blank_path_throws_before_any_write()
    {
        Harness harness = new();

        Func<Task> act = () => harness.Service.CommitAsync(harness.Project, " ");

        await Assert.ThrowsAsync<ArgumentException>(act);
        Assert.IsEmpty(harness.Projects.SaveCalls);
        Assert.IsEmpty(harness.Published);
    }

    [TestMethod]
    public void I73_commit_service_has_no_live_dispatch_dependency()
    {
        Assert.DoesNotContain(typeof(ICueDispatcher), typeof(PresentationCommitService).GetConstructors()
            .SelectMany(constructor => constructor.GetParameters())
            .Select(parameter => parameter.ParameterType));
    }

    [TestMethod]
    [Ignore("Gap C428: zero-size slideSize is not rejected")]
    public async Task CommitAsync_rejects_zero_size_slide_and_keeps_the_previous_file_EDT_9()
    {
        Harness harness = new();
        harness.Project.Manifest.SlideSize = new SlideSizeDto { Width = 1920, Height = 0 };

        Func<Task> act = () => harness.Service.CommitAsync(harness.Project, PresentationPath);

        await Assert.ThrowsAsync<ArgumentException>(act);
        Assert.IsEmpty(harness.Projects.SaveCalls);
    }

    private sealed class Harness
    {
        public Harness()
        {
            Project = new PresentationProject { Slides = [new PresentationSlide { Id = "slide-1" }] };
            Content.ResolvePresentationPathHandler = _ => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cp-commit-tests-missing", "Song");
            Content.ToContentRelativePathHandler = _ => "rel/Song";
            Documents.OpenHandler = pathArg => Equals(pathArg, PresentationPath) ? new PresentationDocument { Project = Project } : default!;
            Bus.PublishHandler = changeArg => { Published.Add(changeArg); };
            Service = new PresentationCommitService(
                Content,
                Projects,
                Documents,
                new FakeShowSessionCache(),
                Cues,
                new FakeWorkspaceService(),
                new FakeActivePresentationService(),
                NullLogger<PresentationCommitService>.Instance,
                Bus);
        }

        public PresentationProject Project { get; }

        public FakeContentDirectoryService Content { get; } = new();

        public FakePresentationProjectService Projects { get; } = new();

        public FakePresentationDocumentService Documents { get; } = new();

        public FakeCuePreparationService Cues { get; } = new();

        public FakeContentChangeBus Bus { get; } = new();

        public List<ContentChangeEvent> Published { get; } = [];

        public PresentationCommitService Service { get; }
    }
}
