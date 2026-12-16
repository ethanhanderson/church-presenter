
using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Content;

/// <summary>Content root and layout folders under LocalAppData (see <see cref="ContentDirectoryService"/>).</summary>
[TestClass]
public sealed class ContentDirectoryServiceTests
{
    [TestMethod]
    public void GetAppDataDirectory_ends_with_ChurchPresenter_under_LocalAppData()
    {
        var svc = new ContentDirectoryService(NullLogger<ContentDirectoryService>.Instance);
        var dir = svc.GetAppDataDirectory();

        Assert.Contains("ChurchPresenter", dir);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.StartsWith(local, dir);
    }

    [TestMethod]
    public async Task EnsureDocumentsLayoutAsync_creates_library_playlist_and_presentation_trees()
    {
        var svc = new ContentDirectoryService(NullLogger<ContentDirectoryService>.Instance);
        var root = svc.GetDocumentsDataDirectory();

        await svc.EnsureDocumentsLayoutAsync();

        Assert.IsTrue(Directory.Exists(Path.Combine(root, "Libraries")));
        Assert.IsTrue(Directory.Exists(Path.Combine(root, "Playlists")));
        Assert.IsTrue(Directory.Exists(Path.Combine(root, "Presentations")));
        Assert.IsTrue(Directory.Exists(Path.Combine(root, "Presentations", "songs")));
        Assert.IsTrue(Directory.Exists(Path.Combine(root, "Themes")));
        Assert.IsTrue(Directory.Exists(Path.Combine(root, "Media", "Files")));
    }

    [TestMethod]
    public void ResolvePresentationPath_combines_relative_paths_with_documents_root()
    {
        var svc = new ContentDirectoryService(NullLogger<ContentDirectoryService>.Instance);

        var resolved = svc.ResolvePresentationPath(Path.Combine("Presentations", "songs", "demo.cpres"));

        Assert.AreEqual(Path.Combine(svc.GetDocumentsDataDirectory(), "Presentations", "songs", "demo.cpres"), resolved);
    }

    [TestMethod]
    public void ResolvePresentationPath_preserves_absolute_paths()
    {
        var svc = new ContentDirectoryService(NullLogger<ContentDirectoryService>.Instance);
        var absolute = Path.Combine(Path.GetTempPath(), "church-presenter-tests", "demo.cpres");

        var resolved = svc.ResolvePresentationPath(absolute);

        Assert.AreEqual(Path.GetFullPath(absolute), resolved);
    }

    [TestMethod]
    public void ToContentRelativePath_returns_relative_path_for_local_content_file()
    {
        var svc = new ContentDirectoryService(NullLogger<ContentDirectoryService>.Instance);
        var localFile = Path.Combine(svc.GetDocumentsDataDirectory(), "Presentations", "demo.cpres");

        var relative = svc.ToContentRelativePath(localFile);

        Assert.AreEqual("Presentations/demo.cpres", relative);
    }

    [TestMethod]
    public void GetLibraryMetadataPath_builds_per_library_file_path()
    {
        var svc = new ContentDirectoryService(NullLogger<ContentDirectoryService>.Instance);

        var path = svc.GetLibraryMetadataPath("main");

        Assert.AreEqual(Path.Combine(svc.GetDocumentsDataDirectory(), "libraries", "main", "library.json"), path);
    }

    [TestMethod]
    public void GetThemeFilePath_builds_canonical_theme_manifest_path()
    {
        var svc = new ContentDirectoryService(NullLogger<ContentDirectoryService>.Instance);

        var path = svc.GetThemeFilePath("theme-1");

        Assert.AreEqual(Path.Combine(svc.GetDocumentsDataDirectory(), "Themes", "theme-1.json"), path);
    }
}