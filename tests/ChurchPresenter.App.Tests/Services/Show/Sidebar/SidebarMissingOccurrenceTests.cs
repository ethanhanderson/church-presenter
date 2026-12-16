using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Content;
using ChurchPresenter.Models.Show.Sidebar;

namespace ChurchPresenter.App.Tests.Services.Show.Sidebar;

/// <summary>
/// I7 and LIB-062a: a playlist occurrence is never removed by load, repair, or save. Only an explicit delete removes it.
/// Every test here uses real files in a temp content root and fresh services for the reload.
/// </summary>
[ReferenceArea(ReferenceAreas.ContentManagement)]
[TestClass]
public sealed class SidebarMissingOccurrenceTests
{
    private const string MissingPath = "Presentations/Does Not Exist";

    private static async Task<(SidebarHarness H, string PlaylistId, string RealPath)> SeedAsync()
    {
        var h = await SidebarHarness.CreateAsync();
        var real = h.WritePresentation("Real Song");
        await h.AddLibraryAsync("Songs", real);
        var playlistId = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Sunday", default));
        var playlist = h.Playlist(playlistId);
        playlist.Items.Add(PresentationRefDto.CreatePresentationOccurrence(real, "Real Song", DateTime.UtcNow.ToString("O")));
        playlist.Items.Add(new PresentationRefDto { ItemId = "zz5", Path = MissingPath, Title = "Ghost", Kind = PlaylistCatalogItemKinds.Presentation });
        playlist.Items.Add(PresentationRefDto.CreateHeader("Closing"));
        await h.Catalog.SaveAsync();
        return (h, playlistId, real);
    }

    private static string[] LabelsOf(CatalogDto catalog, string playlistId) =>
        catalog.Playlists.Single(p => p.Id == playlistId).Items.Select(i => i.DisplayTitle).ToArray();

    [TestMethod]
    public async Task I7_a_missing_presentation_occurrence_survives_reload_a_sidebar_command_and_a_second_reload_in_order()
    {
        var (h, playlistId, _) = await SeedAsync();

        // Fresh service, full startup load (which also persists the normalized catalog).
        var startup = h.NewCatalog();
        await startup.LoadAsync();
        Assert.AreSequenceEqual(new string[] { "Real Song", "Ghost", "Closing" }, LabelsOf(startup.Catalog, playlistId));

        // A sidebar command on the fresh service: reorder, then save.
        var commands = h.NewCommands(startup);
        var moved = await commands.MoveItemsAsync(playlistId, new[] { "zz5" }, 0, default);
        Assert.IsTrue(moved.Success);

        var reloaded = await h.ReloadAsync();
        Assert.AreSequenceEqual(new string[] { "Ghost", "Real Song", "Closing" }, LabelsOf(reloaded, playlistId));
        var ghost = reloaded.Playlists.Single(p => p.Id == playlistId).Items.First();
        Assert.AreEqual("zz5", ghost.ItemId);
        Assert.AreEqual(MissingPath, ghost.Path);

        var onDisk = await File.ReadAllTextAsync(h.Paths.GetPlaylistManifestPath(await FolderNameAsync(h, playlistId)));
        Assert.Contains("zz5", onDisk);
        Assert.Contains(MissingPath, onDisk);
    }

    [TestMethod]
    public async Task I7_only_an_explicit_remove_command_deletes_the_missing_occurrence()
    {
        var (h, playlistId, _) = await SeedAsync();
        var fresh = h.NewCatalog();
        await fresh.LoadAsync();

        var result = await h.NewCommands(fresh).RemoveItemsAsync(playlistId, new[] { "zz5" }, default);

        Assert.IsTrue(result.Success);
        Assert.AreSequenceEqual(new string[] { "Real Song", "Closing" }, LabelsOf(await h.ReloadAsync(), playlistId));
    }

    [TestMethod]
    public async Task I7_a_missing_row_with_a_blank_path_is_kept_too()
    {
        var (h, playlistId, _) = await SeedAsync();
        h.Playlist(playlistId).Items.Add(new PresentationRefDto { ItemId = "blank1", Path = "", Title = "Blank", Kind = PlaylistCatalogItemKinds.Presentation });
        await h.Catalog.SaveAsync();

        Assert.Contains(i => i.ItemId == "blank1", (await h.ReloadAsync()).Playlists.Single(p => p.Id == playlistId).Items);
    }

    [TestMethod]
    public async Task LIB_006_a_library_row_without_a_file_is_dropped_because_library_lists_come_from_disk_discovery()
    {
        var h = await SidebarHarness.CreateAsync();
        var real = h.WritePresentation("Kept");
        var library = await h.AddLibraryAsync("Songs", real, MissingPath);

        var reloaded = await h.ReloadAsync();

        Assert.AreSequenceEqual(new string[] { real }, reloaded.Libraries.Single(l => l.Id == library.Id).Presentations.Select(p => p.Path));
    }

    [TestMethod]
    public async Task LIB_064_the_projection_marks_the_missing_occurrence_as_IsMissing_and_keeps_it_in_order()
    {
        var (h, playlistId, real) = await SeedAsync();
        var reloaded = await h.ReloadAsync();

        var snapshot = SidebarProjection.BuildItems(
            reloaded,
            new SidebarSourceRef(SidebarSourceKind.Playlist, playlistId),
            null,
            path => File.Exists(Path.Combine(h.Root, path)) || Directory.Exists(Path.Combine(h.Root, path)));

        var rows = snapshot.Rows;
        Assert.AreSequenceEqual(reloaded.Playlists.Single(p => p.Id == playlistId).Items.Select(i => i.ItemId), rows.Select(r => r.RowId));
        Assert.IsTrue(rows.Single(r => r.RowId == "zz5").IsMissing);
        Assert.IsFalse(rows.First().IsMissing);
        Assert.IsFalse(string.IsNullOrEmpty(real));
    }

    private static async Task<string> FolderNameAsync(SidebarHarness h, string playlistId)
    {
        var index = await new PlaylistRegistryService(h.Paths, Microsoft.Extensions.Logging.Abstractions.NullLogger<PlaylistRegistryService>.Instance).LoadIndexAsync();
        return index.Entries.Single(e => e.Id == playlistId).FolderName!;
    }
}
