
using ChurchPresenter.App.Tests.TestSupport;
using ChurchPresenter.Backend.Commands;
using ChurchPresenter.Backend.Pipeline.Commands;
using ChurchPresenter.Services.Automation.Macros;
using ChurchPresenter.Services.Show.Take;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Show.Browse;

/// <summary>
/// Covers the Application service that backs the active Show browse/go-live shell slice.
/// </summary>
[TestClass]
public sealed class ShowContentBrowseServiceTests
{
    [TestMethod]
    public async Task InitializeAsync_loads_workspace_catalog_and_projects_selected_playlist()
    {
        CatalogDto catalog = new()
        {
            Libraries =
            [
                new LibraryDto
                {
                    Id = "library-1",
                    Name = "Library",
                    Presentations = [new PresentationRefDto { Path = "Presentations/song.cpres", Title = "Song" }],
                },
            ],
            Playlists =
            [
                new PlaylistDto
                {
                    Id = "playlist-1",
                    Name = "Sunday",
                    Items = [new PresentationRefDto { Path = "Presentations/service.cpres", Title = "Service Song" }],
                },
            ],
        };
        FakeWorkspaceService workspace = new()
        {
            Workspace = new WorkspaceDto
            {
                SelectedPlaylistId = "playlist-1",
                SelectedPresentationPath = "Presentations/service.cpres",
            },
        };
        PresentationDocument document = CreateDocument("C:/content/Presentations/service.cpres", "Service Song");
        FakeShowSessionCache sessionCache = new();
        sessionCache.GetOrLoadHandler = pathArg => Equals(pathArg, "Presentations/service.cpres") ? document : null;

        ShowContentBrowseService service = CreateService(
            catalog,
            workspace,
            sessionCache: sessionCache);

        ShowContentBrowseSnapshot snapshot = await service.InitializeAsync();

        Assert.AreEqual("playlist:playlist-1", snapshot.SelectedSourceKey);
        Assert.AreEqual("C:/content/Presentations/service.cpres", snapshot.SelectedPresentationPath);
        Assert.ContainsSingle(item => item.Title == "Service Song" && item.IsSelected, snapshot.Presentations);
        Assert.HasCount(2, snapshot.Slides);
        Assert.AreEqual("1. Verse", snapshot.Slides[0].Title);
        Assert.ContainsSingle(call => (call.Single().Path == "Presentations/service.cpres"), sessionCache.SetSessionOrderCalls);
    }

    [TestMethod]
    public async Task TakeSlideLiveAsync_takes_through_the_take_port_as_the_operator_then_prefetches_and_selects()
    {
        CatalogDto catalog = new()
        {
            Playlists =
            [
                new PlaylistDto
                {
                    Id = "playlist-1",
                    Name = "Sunday",
                    Items = [new PresentationRefDto { Path = "Presentations/service.cpres", Title = "Service Song" }],
                },
            ],
        };
        FakeWorkspaceService workspace = new();
        PresentationDocument document = CreateDocument("C:/content/Presentations/service.cpres", "Service Song");
        FakeShowSessionCache sessionCache = new();
        sessionCache.GetOrLoadHandler = pathArg => Equals(pathArg, "Presentations/service.cpres") ? document : null;
        RecordingPresentationTake take = new();

        ShowContentBrowseService service = CreateService(catalog, workspace, sessionCache: sessionCache, presentationTake: take);

        bool result = await service.TakeSlideLiveAsync("Presentations/service.cpres", "slide-2");

        Assert.IsTrue(result);
        SlideTakeRequest request = Assert.ContainsSingle(take.Requests);
        Assert.AreEqual(document.SourcePath, request.PresentationPath);
        Assert.AreEqual("slide-2", request.SlideId);
        Assert.IsNull(request.TargetLayer);
        Assert.AreEqual(LiveCommandSourceKind.Operator, request.Source.Kind);
        Assert.IsTrue(request.RunSlideActions);
        Assert.ContainsSingle(call => Equals(call.CurrentPath, document.SourcePath) && Equals(call.LookAhead, 2), sessionCache.SchedulePrefetchCalls);
        Assert.AreEqual(document.SourcePath, workspace.Workspace.SelectedPresentationPath);
        Assert.AreEqual(1, workspace.SaveCount);
    }

    [TestMethod]
    public async Task TakeSlideLiveAsync_returns_false_and_changes_no_selection_when_the_port_rejects_the_take()
    {
        FakeWorkspaceService workspace = new();
        PresentationDocument document = CreateDocument("C:/content/Presentations/service.cpres", "Service Song");
        FakeShowSessionCache sessionCache = new();
        sessionCache.GetOrLoadHandler = pathArg => Equals(pathArg, "Presentations/service.cpres") ? document : null;
        RecordingPresentationTake take = new() { Result = new SlideTakeResult(SlideTakeError.Rejected, "Take rejected.") };

        ShowContentBrowseService service = CreateService(new CatalogDto(), workspace, sessionCache: sessionCache, presentationTake: take);
        int savesBefore = workspace.SaveCount;

        bool result = await service.TakeSlideLiveAsync("Presentations/service.cpres", "slide-2");

        Assert.IsFalse(result);
        Assert.IsEmpty(sessionCache.SchedulePrefetchCalls);
        Assert.AreEqual(savesBefore, workspace.SaveCount);
    }

    [TestMethod]
    public async Task SearchAsync_scans_catalog_presentations_and_slide_text()
    {
        CatalogDto catalog = new()
        {
            Libraries =
            [
                new LibraryDto
                {
                    Id = "library-1",
                    Name = "Library",
                    Presentations =
                    [
                        new PresentationRefDto { Path = "Presentations/amazing.cpres", Title = "Hymn" },
                        new PresentationRefDto { Path = "Presentations/other.cpres", Title = "Other" },
                    ],
                },
            ],
        };
        PresentationDocument match = CreateDocument("C:/content/Presentations/amazing.cpres", "Hymn");
        match.Project!.Slides[0].Layers.Add(new TextLayer { Id = "text-1", Content = "Amazing grace" });
        PresentationDocument other = CreateDocument("C:/content/Presentations/other.cpres", "Other");
        FakePresentationDocumentService presentationDocuments = new();
        var previousOpen = presentationDocuments.OpenHandler;
        presentationDocuments.OpenHandler = pathArg => Equals(pathArg, "Presentations/amazing.cpres") ? match : previousOpen is { } previousOpenHandler ? previousOpenHandler(pathArg) : default!;
        var previousOpen2 = presentationDocuments.OpenHandler;
        presentationDocuments.OpenHandler = pathArg => Equals(pathArg, "Presentations/other.cpres") ? other : previousOpen2 is { } previousOpen2Handler ? previousOpen2Handler(pathArg) : default!;

        ShowContentBrowseService service = CreateService(
            catalog,
            new FakeWorkspaceService(),
            sessionCache: new FakeShowSessionCache(),
            presentationDocuments: presentationDocuments);

        ShowContentBrowseSnapshot snapshot = await service.SearchAsync("grace");

        Assert.ContainsSingle(item => item.Path == "Presentations/amazing.cpres", snapshot.Presentations);
        Assert.AreEqual("C:/content/Presentations/amazing.cpres", snapshot.SelectedPresentationPath);
        Assert.HasCount(2, snapshot.Slides);
        Assert.Contains("Search found 1 presentation", snapshot.StatusMessage);
    }

    private static ShowContentBrowseService CreateService(
        CatalogDto catalog,
        IWorkspaceService workspace,
        IShowSessionCache? sessionCache = null,
        IPresentationTakeService? presentationTake = null,
        IPresentationDocumentService? presentationDocuments = null)
    {
        FakeCatalogService catalogService = new();
        catalogService.Catalog = catalog;
        catalogService.LoadAsyncHandler = _ => Task.CompletedTask;

        return new ShowContentBrowseService(
            catalogService,
            workspace,
            sessionCache ?? new FakeShowSessionCache(),
            presentationDocuments ?? new FakePresentationDocumentService(),
            presentationTake ?? new RecordingPresentationTake(),
            NullLogger<ShowContentBrowseService>.Instance);
    }

    /// <summary>Take port double: records each request and answers <see cref="Result"/>.</summary>
    private sealed class RecordingPresentationTake : IPresentationTakeService
    {
        public SlideTakeResult Result { get; init; } = new(SlideTakeError.None);

        public List<SlideTakeRequest> Requests { get; } = [];

        public Task<SlideTakeResult> TakeSlideAsync(SlideTakeRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return Task.FromResult(Result);
        }

        public Task<SlideTakeResult> TakeReferenceAsync(PresentationRef presentation, SlideRef slide, ChurchPresenter.Backend.Layers.LayerId? targetLayer, LiveCommandSource source, string? correlationId, bool runSlideActions, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private static PresentationDocument CreateDocument(string sourcePath, string title)
    {
        PresentationSlide firstSlide = new() { Id = "slide-1", SectionLabel = "Verse" };
        PresentationSlide secondSlide = new() { Id = "slide-2", SectionLabel = "Chorus" };

        return new PresentationDocument
        {
            SourcePath = sourcePath,
            Manifest = new PresentationManifestDto { Title = title },
            Slides =
            [
                new SlideDto { Id = "slide-1", SectionLabel = "Verse" },
                new SlideDto { Id = "slide-2", SectionLabel = "Chorus" },
            ],
            Project = new PresentationProject
            {
                Manifest = new PresentationManifest { Title = title },
                Slides = [firstSlide, secondSlide],
                SourcePath = sourcePath,
            },
        };
    }

    private sealed class FakeWorkspaceService : IWorkspaceService
    {
        public WorkspaceDto Workspace { get; set; } = new();

        public int SaveCount { get; private set; }

        public Task LoadAsync() => Task.CompletedTask;

        public Task SaveAsync()
        {
            SaveCount++;
            return Task.CompletedTask;
        }

        public void Update(Action<WorkspaceDto> mutator)
        {
            mutator(Workspace);
        }
    }
}
