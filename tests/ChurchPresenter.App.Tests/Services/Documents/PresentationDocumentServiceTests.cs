using System.Text.Json;

using ChurchPresenter.Core.Cpres;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Documents;

/// <summary>Verifies the Show-facing presentation document model can open stored catalog paths and expose slide content for display.</summary>
[TestClass]
public sealed class PresentationDocumentServiceTests
{
    [TestMethod]
    public void Open_resolves_relative_paths_against_documents_directory_and_returns_display_document()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var relativePath = Path.Combine("presentations", "songs", "fixture.cpres");
        var absolutePath = Path.GetFullPath(Path.Combine(root, relativePath));
        Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);

        var bundleState = new BundleSaveState
        {
            ManifestJson = """{"formatVersion":"1.0.0","presentationId":"fixture-id","title":"Fixture","createdAt":"2025-01-01T00:00:00.000Z","updatedAt":"2025-01-01T00:00:00.000Z","media":[],"fonts":[]}""",
            SlidesJson = """[{"id":"slide-1","type":"content","layers":[{"id":"layer-1","type":"text","content":"Hello church"}]}]""",
            ArrangementJson = """{"order":["slide-1"],"sections":[]}""",
            Themes = Array.Empty<ThemeFileEntry>(),
            Media = Array.Empty<MediaFileRef>(),
            Fonts = Array.Empty<FontFileRef>(),
        };

        var bundleService = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        bundleService.Save(absolutePath, bundleState);

        var paths = new FakeContentDirectoryService();
        paths.ResolvePresentationPathHandler = path => Path.IsPathRooted(path)
                ? Path.GetFullPath(path)
                : Path.GetFullPath(Path.Combine(root, path));

        var projects = new PresentationProjectService(
            paths,
            bundleService,
            NullLogger<PresentationProjectService>.Instance);

        var svc = new PresentationDocumentService(
            paths,
            bundleService,
            projects,
            NullLogger<PresentationDocumentService>.Instance);

        var doc = svc.Open(relativePath);

        Assert.AreEqual(absolutePath, doc.SourcePath);
        Assert.AreEqual("Fixture", doc.Manifest.Title);
        Assert.ContainsSingle(doc.Slides);
        Assert.AreEqual("content", doc.Slides[0].Type);
        Assert.AreEqual(JsonValueKind.Array, doc.Slides[0].Layers.ValueKind);
        Assert.AreEqual("Hello church", doc.Slides[0].Layers.EnumerateArray().Single().GetProperty("content").GetString());
    }

    [TestMethod]
    public void Open_defaults_missing_layers_to_empty_array_for_display_bindings()
    {
        var paths = new FakeContentDirectoryService();
        paths.ResolvePresentationPathHandler = path => Path.GetFullPath(path);

        var cpres = new FakeCpresDocumentService();
        var openResult = new ParsedBundle
            {
                ManifestJson = """{"formatVersion":"1.0.0","presentationId":"fixture-id","title":"Fixture","media":[],"fonts":[]}""",
                SlidesJson = """[{"id":"slide-1","type":"blank"}]""",
                ArrangementJson = """{"order":["slide-1"],"sections":[]}""",
                Themes = Array.Empty<ThemeFileEntry>(),
            };
        cpres.OpenHandler = pathArg => Equals(pathArg, @"C:\fixture.cpres") ? openResult : default!;

        var projects = new PresentationProjectService(
            paths,
            cpres,
            NullLogger<PresentationProjectService>.Instance);

        var svc = new PresentationDocumentService(
            paths,
            cpres,
            projects,
            NullLogger<PresentationDocumentService>.Instance);

        var doc = svc.Open(@"C:\fixture.cpres");

        Assert.ContainsSingle(doc.Slides);
        Assert.AreEqual(JsonValueKind.Array, doc.Slides[0].Layers.ValueKind);
        Assert.AreEqual(0, doc.Slides[0].Layers.GetArrayLength());
    }
}