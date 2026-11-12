using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Content;
using ChurchPresenter.Models.Show.Sidebar;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Show.Sidebar;

/// <summary>
/// I7 and LIB-062a: a playlist occurrence is never removed by load, repair, or save. Only an explicit delete removes it.
/// Every test here uses real files in a temp content root and fresh services for the reload.
/// </summary>
[ReferenceArea(ReferenceAreas.ContentManagement)]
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

    [Fact]
    public async Task I7_a_missing_presentation_occurrence_survives_reload_a_sidebar_command_and_a_second_reload_in_order()
    {
        var (h, playlistId, _) = await SeedAsync();

        // Fresh service, full startup load (which also persists the normalized catalog).
        var startup = h.NewCatalog();
        await startup.LoadAsync();
        LabelsOf(startup.Catalog, playlistId).Should().Equal("Real Song", "Ghost", "Closing");

        // A sidebar command on the fresh service: reorder, then save.
        var commands = h.NewCommands(startup);
        var moved = await commands.MoveItemsAsync(playlistId, new[] { "zz5" }, 0, default);
        moved.Success.Should().BeTrue();

        var reloaded = await h.ReloadAsync();
        LabelsOf(reloaded, playlistId).Should().Equal("Ghost", "Real Song", "Closing");
        var ghost = reloaded.Playlists.Single(p => p.Id == playlistId).Items.First();
        ghost.ItemId.Should().Be("zz5");
        ghost.Path.Should().Be(MissingPath);

        var onDisk = await File.ReadAllTextAsync(h.Paths.Object.GetPlaylistManifestPath(await FolderNameAsync(h, playlistId)));
        onDisk.Should().Contain("zz5").And.Contain(MissingPath);
    }

    [Fact]
    public async Task I7_only_an_explicit_remove_command_deletes_the_missing_occurrence()
    {
        var (h, playlistId, _) = await SeedAsync();
        var fresh = h.NewCatalog();
        await fresh.LoadAsync();

        var result = await h.NewCommands(fresh).RemoveItemsAsync(playlistId, new[] { "zz5" }, default);

        result.Success.Should().BeTrue();
        LabelsOf(await h.ReloadAsync(), playlistId).Should().Equal("Real Song", "Closing");
    }

    [Fact]
    public async Task I7_a_missing_row_with_a_blank_path_is_kept_too()
    {
        var (h, playlistId, _) = await SeedAsync();
        h.Playlist(playlistId).Items.Add(new PresentationRefDto { ItemId = "blank1", Path = "", Title = "Blank", Kind = PlaylistCatalogItemKinds.Presentation });
        await h.Catalog.SaveAsync();

        (await h.ReloadAsync()).Playlists.Single(p => p.Id == playlistId).Items.Should().Contain(i => i.ItemId == "blank1");
    }

    [Fact]
    public async Task LIB_006_a_library_row_without_a_file_is_dropped_because_library_lists_come_from_disk_discovery()
    {
        var h = await SidebarHarness.CreateAsync();
        var real = h.WritePresentation("Kept");
        var library = await h.AddLibraryAsync("Songs", real, MissingPath);

        var reloaded = await h.ReloadAsync();

        reloaded.Libraries.Single(l => l.Id == library.Id).Presentations.Select(p => p.Path).Should().Equal(real);
    }

    [Fact]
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
        rows.Select(r => r.RowId).Should().Equal(reloaded.Playlists.Single(p => p.Id == playlistId).Items.Select(i => i.ItemId));
        rows.Single(r => r.RowId == "zz5").IsMissing.Should().BeTrue();
        rows.First().IsMissing.Should().BeFalse();
        real.Should().NotBeNullOrEmpty();
    }

    private static async Task<string> FolderNameAsync(SidebarHarness h, string playlistId)
    {
        var index = await new PlaylistRegistryService(h.Paths.Object, Microsoft.Extensions.Logging.Abstractions.NullLogger<PlaylistRegistryService>.Instance).LoadIndexAsync();
        return index.Entries.Single(e => e.Id == playlistId).FolderName!;
    }
}
