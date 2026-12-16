using System.Text.Json;

namespace ChurchPresenter.App.Tests.Services.Media;

/// <summary>
/// Regression tests for <see cref="CuePreparationService"/>.
/// </summary>
[TestClass]
public sealed class CuePreparationServiceTests
{
    [TestMethod]
    public async Task PrepareSlideCueAsync_caches_the_prepared_slide_and_precomputes_slide_media_layers()
    {
        var path = @"C:\content\presentation.cpres";
        var document = new PresentationDocument
        {
            SourcePath = path,
            Manifest = new PresentationManifestDto { Title = "Test", PresentationId = "p1" },
            Slides =
            [
                new SlideDto
                {
                    Id = "s1",
                    Type = "blank",
                    Layers = JsonSerializer.SerializeToElement(Array.Empty<object>()),
                    MediaCues =
                    [
                        new SlideMediaCueDto
                        {
                            Id = "cue-1",
                            MediaId = "bg.png",
                            MediaType = "image",
                            Target = "mediaUnderlay",
                        },
                    ],
                },
            ],
        };

        var cache = new FakeShowSessionCache();
        cache.TryGetHandler = pathArg => Equals(pathArg, path) ? document : null;
        cache.GetOrLoadHandler = pathArg => Equals(pathArg, path) ? document : null;

        var service = new CuePreparationService(
            cache,
            new FakePresentationDocumentService(),
            new FakeMediaLibraryService());

        var prepared = await service.PrepareSlideCueAsync(path, "s1");
        var cached = service.GetPreparedSlideCue(path, "s1");

        Assert.IsNotNull(prepared);
        Assert.AreSame(document, prepared!.Presentation);
        Assert.AreEqual("s1", prepared.SlideId);
        Assert.AreEqual(0, prepared.SlideIndex);
        Assert.IsNotNull(prepared.MediaLayers.MediaUnderlay);
        Assert.AreEqual("bg.png", prepared.MediaLayers.MediaUnderlay!.MediaId);
        Assert.AreSame(prepared, cached);
    }

    [TestMethod]
    public async Task GetPreparedSlideCue_returns_null_when_the_cached_document_has_been_replaced()
    {
        var path = @"C:\content\presentation.cpres";
        var documentA = CreateDocument(path, "bg-a.png");
        var documentB = CreateDocument(path, "bg-b.png");
        var currentDocument = documentA;

        var cache = new FakeShowSessionCache();
        cache.TryGetHandler = pathArg => Equals(pathArg, path) ? currentDocument : null;
        cache.GetOrLoadHandler = pathArg => Equals(pathArg, path) ? currentDocument : null;

        var service = new CuePreparationService(
            cache,
            new FakePresentationDocumentService(),
            new FakeMediaLibraryService());

        var first = await service.PrepareSlideCueAsync(path, "s1");
        Assert.IsNotNull(first);

        currentDocument = documentB;

        Assert.IsNull(service.GetPreparedSlideCue(path, "s1"), "cached cue must be discarded when the backing document changes");
    }

    [TestMethod]
    public async Task PrepareSlideCueAsync_rebuilds_the_cached_cue_after_document_refresh()
    {
        var path = @"C:\content\presentation.cpres";
        var documentA = CreateDocument(path, "bg-a.png");
        var documentB = CreateDocument(path, "bg-b.png");
        var currentDocument = documentA;

        var cache = new FakeShowSessionCache();
        cache.TryGetHandler = pathArg => Equals(pathArg, path) ? currentDocument : null;
        cache.GetOrLoadHandler = pathArg => Equals(pathArg, path) ? currentDocument : null;

        var service = new CuePreparationService(
            cache,
            new FakePresentationDocumentService(),
            new FakeMediaLibraryService());

        var first = await service.PrepareSlideCueAsync(path, "s1");
        currentDocument = documentB;

        var second = await service.PrepareSlideCueAsync(path, "s1");

        Assert.IsNotNull(second);
        Assert.AreNotSame(first, second);
        Assert.AreSame(documentB, second!.Presentation);
        Assert.IsNotNull(second.MediaLayers.MediaUnderlay);
        Assert.AreEqual("bg-b.png", second.MediaLayers.MediaUnderlay!.MediaId);
    }

    [TestMethod]
    public async Task InvalidatePresentationCues_removes_cached_slide_entries_for_the_presentation()
    {
        var path = @"C:\content\presentation.cpres";
        var document = CreateDocument(path, "bg-a.png");

        var cache = new FakeShowSessionCache();
        cache.TryGetHandler = pathArg => Equals(pathArg, path) ? document : null;
        cache.GetOrLoadHandler = pathArg => Equals(pathArg, path) ? document : null;

        var service = new CuePreparationService(
            cache,
            new FakePresentationDocumentService(),
            new FakeMediaLibraryService());

        await service.PrepareSlideCueAsync(path, "s1");

        service.InvalidatePresentationCues(path);

        Assert.IsNull(service.GetPreparedSlideCue(path, "s1"));
    }

    [TestMethod]
    public void PrepareMediaCue_resolves_the_source_path_and_preserves_media_defaults()
    {
        var tempPath = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tempPath, "test");
            var item = new MediaLibraryItem
            {
                Id = "m1",
                Name = "Walk In",
                Path = "Media/Files/walkin.png",
                Type = "image",
                CueDefaults = new MediaCueDefaults
                {
                    Target = "mediaOverlay",
                    Fit = "contain",
                    Autoplay = true,
                    Loop = false,
                    Muted = true,
                    Transition = new SlideTransition { Type = "fade", Duration = 250 },
                },
            };

            var mediaLibrary = new FakeMediaLibraryService();
            mediaLibrary.ResolveStoredMediaPathHandler = storedPathArg => Equals(storedPathArg, item.Path) ? tempPath : default!;

            var service = new CuePreparationService(
                new FakeShowSessionCache(),
                new FakePresentationDocumentService(),
                mediaLibrary);

            var prepared = service.PrepareMediaCue(item);

            Assert.IsNotNull(prepared);
            Assert.AreEqual("mediaOverlay", prepared!.Target);
            Assert.AreEqual(tempPath, prepared.Media.ResolvedSourcePath);
            Assert.AreEqual("Walk In", prepared.Media.DisplayName);
            Assert.AreEqual("contain", prepared.Media.Fit);
            Assert.IsTrue(prepared.Media.Autoplay);
            Assert.IsFalse(prepared.Media.Loop);
            Assert.IsTrue(prepared.Media.Muted);
            Assert.IsNotNull(prepared.Media.Transition);
            Assert.AreEqual("fade", prepared.Media.Transition!.Type);
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    private static PresentationDocument CreateDocument(string path, string mediaId) =>
        new()
        {
            SourcePath = path,
            Manifest = new PresentationManifestDto { Title = "Test", PresentationId = "p1" },
            Slides =
            [
                new SlideDto
                {
                    Id = "s1",
                    Type = "blank",
                    Layers = JsonSerializer.SerializeToElement(Array.Empty<object>()),
                    MediaCues =
                    [
                        new SlideMediaCueDto
                        {
                            Id = "cue-1",
                            MediaId = mediaId,
                            MediaType = "image",
                            Target = "mediaUnderlay",
                        },
                    ],
                },
            ],
        };
}