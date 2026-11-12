using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Content;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Show.Sidebar;

/// <summary>Relink command of <see cref="SidebarCatalogCommands"/> (LIB-070, LIB-062a).</summary>
[ReferenceArea(ReferenceAreas.ContentManagement)]
public sealed class SidebarRelinkTests
{
    private static async Task<(SidebarHarness H, string Playlist)> NewPlaylistAsync()
    {
        var h = await SidebarHarness.CreateAsync();
        return (h, SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Set", default)));
    }

    [Fact]
    public async Task LIB_070_relink_media_points_the_row_at_the_new_file_and_keeps_the_item_id_and_label()
    {
        var (h, p) = await NewPlaylistAsync();
        var oldFile = Path.Combine(h.Root, "old.mp4");
        var newFile = Path.Combine(h.Root, "new.mp4");
        await File.WriteAllTextAsync(oldFile, "x");
        await File.WriteAllTextAsync(newFile, "y");
        var id = SidebarHarness.Id(await h.Commands.AddMediaAsync(p, oldFile, "Loop", null, default));
        File.Delete(oldFile);

        var result = await h.Commands.RelinkItemAsync(p, id, newFile, default);

        result.Success.Should().BeTrue();
        result.AffectedIds.Should().Equal(id);
        var row = (await h.ReloadAsync()).Playlists.Single(x => x.Id == p).Items.Single();
        row.ItemId.Should().Be(id);
        row.Label.Should().Be("Loop");
        row.Path.Should().Be(newFile);
    }

    [Fact]
    public async Task LIB_070_relink_a_missing_presentation_occurrence_keeps_its_id_and_position()
    {
        var (h, p) = await NewPlaylistAsync();
        var real = h.WritePresentation("Found");
        h.Playlist(p).Items.Add(new PresentationRefDto { ItemId = "g1", Path = "Presentations/Gone", Title = "Gone", Kind = PlaylistCatalogItemKinds.Presentation });
        h.Playlist(p).Items.Add(PresentationRefDto.CreateHeader("After"));
        await h.Catalog.SaveAsync();

        var result = await h.Commands.RelinkItemAsync(p, "g1", real, default);

        result.Success.Should().BeTrue();
        var items = (await h.ReloadAsync()).Playlists.Single(x => x.Id == p).Items;
        items.Select(i => i.ItemId).First().Should().Be("g1");
        items[0].Path.Should().Be(real);
        items.Should().HaveCount(2);
    }

    [Fact]
    public async Task LIB_070_relink_to_a_path_that_does_not_exist_fails_with_SourceMissing_and_changes_nothing()
    {
        var (h, p) = await NewPlaylistAsync();
        var file = Path.Combine(h.Root, "a.mp4");
        await File.WriteAllTextAsync(file, "x");
        var id = SidebarHarness.Id(await h.Commands.AddMediaAsync(p, file, null, null, default));
        h.Events.Clear();

        var media = await h.Commands.RelinkItemAsync(p, id, Path.Combine(h.Root, "nope.mp4"), default);
        media.Error.Should().Be(SidebarCommandError.SourceMissing);

        h.Playlist(p).Items.Add(new PresentationRefDto { ItemId = "g1", Path = "Presentations/Gone", Kind = PlaylistCatalogItemKinds.Presentation });
        var pres = await h.Commands.RelinkItemAsync(p, "g1", "Presentations/Also Gone", default);
        pres.Error.Should().Be(SidebarCommandError.SourceMissing);

        h.Playlist(p).Items.Single(i => i.ItemId == id).Path.Should().Be(file);
        h.Playlist(p).Items.Single(i => i.ItemId == "g1").Path.Should().Be("Presentations/Gone");
        h.Events.Should().BeEmpty("a failed command publishes nothing");
    }

    [Fact]
    public async Task LIB_070_relink_rejects_other_kinds_and_unknown_ids()
    {
        var (h, p) = await NewPlaylistAsync();
        var file = Path.Combine(h.Root, "a.mp4");
        await File.WriteAllTextAsync(file, "x");
        var header = SidebarHarness.Id(await h.Commands.AddHeaderAsync(p, "H", null, default));
        var cue = SidebarHarness.Id(await h.Commands.AddCueAsync(p, "C", null, default));
        var stream = SidebarHarness.Id(await h.Commands.AddVideoStreamAsync(p, "S", "https://x.example/s", null, default));

        foreach (var id in new[] { header, cue, stream })
            (await h.Commands.RelinkItemAsync(p, id, file, default)).Error.Should().Be(SidebarCommandError.InvalidTarget);

        (await h.Commands.RelinkItemAsync(p, "missing", file, default)).Error.Should().Be(SidebarCommandError.NotFound);
        (await h.Commands.RelinkItemAsync("nope", header, file, default)).Error.Should().Be(SidebarCommandError.NotFound);
    }
}
