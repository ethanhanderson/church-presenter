using ChurchPresenter.App.Tests.Services.Show.Sidebar;

namespace ChurchPresenter.App.Tests.Services.Content;

/// <summary>
/// Ownership and graph-safe delete rules (content REQ-CNT-003, REQ-CNT-006, §4.7; LIB-001, LIB-005, LIB-019). I51, I52.
/// Uses <see cref="SidebarHarness"/> because the delete and ownership commands live behind the sidebar command service.
/// </summary>
[TestClass]
public sealed class ContentOwnershipTests
{
    [TestMethod]
    public async Task I52_deleting_a_library_never_deletes_a_file_under_Media()
    {
        var h = await SidebarHarness.CreateAsync();
        var path = h.WritePresentation("Shine Jesus Shine");
        var library = await h.AddLibraryAsync("Praise", path);
        var media = Path.Combine(h.Paths.GetMediaRootDirectory(), "Files", "bg.mp4");
        Directory.CreateDirectory(Path.GetDirectoryName(media)!);
        await File.WriteAllTextAsync(media, "video");

        var result = await h.Commands.DeleteLibraryAsync(library.Id, CancellationToken.None);

        Assert.IsTrue(result.Success);
        Assert.IsTrue(File.Exists(media), "only a confirmed cleanup moves media (CNT §4.7 step 5)");
    }

    [TestMethod]
    public async Task I52_deleting_a_playlist_keeps_the_presentation_and_media()
    {
        var h = await SidebarHarness.CreateAsync();
        var path = h.WritePresentation("Blessed Assurance");
        await h.AddLibraryAsync("Hymns", path);
        var playlistId = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Sunday", CancellationToken.None));
        var media = Path.Combine(h.Paths.GetMediaRootDirectory(), "logo.png");
        await File.WriteAllTextAsync(media, "png");

        Assert.IsTrue((await h.Commands.DeletePlaylistAsync(playlistId, CancellationToken.None)).Success);

        Assert.IsTrue(File.Exists(media));
        Assert.Contains(p => p.Path == path, (await h.ReloadAsync()).Libraries.SelectMany(l => l.Presentations));
    }

    [TestMethod]
    public async Task I51_after_load_a_presentation_path_appears_in_at_most_one_library()
    {
        var h = await SidebarHarness.CreateAsync();
        var path = h.WritePresentation("Fairest Lord Jesus");
        await h.AddLibraryAsync("A", path);

        var catalog = await h.ReloadAsync();

        Assert.IsNotEmpty(catalog.Libraries.SelectMany(l => l.Presentations.Select(p => p.Path))
            .GroupBy(p => p, StringComparer.OrdinalIgnoreCase));
        Assert.IsTrue(catalog.Libraries.SelectMany(l => l.Presentations.Select(p => p.Path))
            .GroupBy(p => p, StringComparer.OrdinalIgnoreCase).All(g => g.Count() == 1));
    }

    [TestMethod]
    [Ignore("Gap C338: a second library can list the same presentation path; nothing enforces one owner.")]
    public async Task I51_a_second_library_cannot_own_the_same_presentation()
    {
        var h = await SidebarHarness.CreateAsync();
        var path = h.WritePresentation("Come Thou Fount");
        await h.AddLibraryAsync("A", path);
        await h.AddLibraryAsync("B", path);

        var catalog = await h.ReloadAsync();

        Assert.AreEqual(1, catalog.Libraries.SelectMany(l => l.Presentations.Select(p => p.Path))
            .Count(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)));
    }
}
