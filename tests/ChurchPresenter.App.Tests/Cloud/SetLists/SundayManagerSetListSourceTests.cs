using ChurchPresenter.Backend.Layers;
using ChurchPresenter.Cloud.Model;
using ChurchPresenter.Cloud.Remote;
using ChurchPresenter.Cloud.SetLists;

namespace ChurchPresenter.App.Tests.Cloud.SetLists;

[TestClass]
public sealed class SundayManagerSetListSourceTests
{
    private static readonly Guid S1 = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    private static readonly Guid S2 = Guid.Parse("a0000000-0000-0000-0000-000000000002");
    private static readonly Guid S3 = Guid.Parse("a0000000-0000-0000-0000-000000000003");

    private static (int, int, int, int) Counts(SetListPullResult r) => (r.Matched, r.Created, r.Missing, r.Ambiguous);

    [TestMethod]
    public async Task A_first_pull_creates_the_playlist_creates_songs_from_lyrics_and_links_them()
    {
        var kit = await SetListKit.CreateAsync();
        var library = await kit.AddLibraryAsync("Songs");
        kit.SetSongs(kit.Song(S1, 0, "Amazing Grace", "Amazing grace"), kit.Song(S2, 1, "How Great", "How great is our God"));

        var result = await kit.Source.PullSetAsync(SetListKit.SetId, library);

        Assert.AreEqual((0, 2, 0, 0), Counts(result));
        var playlist = await kit.PlaylistAsync(result.PlaylistId);
        Assert.AreEqual("Worship Team 2026-11-22", playlist.Name);
        CollectionAssert.AreEqual(new[] { "Amazing Grace", "How Great" }, playlist.Items.Select(i => i.Title).ToArray());
        Assert.AreEqual(SetListKit.SetId.ToString(), playlist.ExternalSet!.SetId);
        Assert.AreEqual(SetListKit.GroupId.ToString(), playlist.ExternalSet.GroupId);
        Assert.AreEqual("2026-11-22", playlist.ExternalSet.ServiceDate);
        Assert.IsNotNull(playlist.ExternalSet.SyncedAt);
        Assert.IsNull(playlist.ExternalSet.RemoteVersion);
        Assert.HasCount(2, kit.Gateway.Upserts);
        Assert.IsTrue(kit.Gateway.Upserts.All(u => u.Status == "linked" && u.LocalPresentationId is not null && u.LocalUpdatedAt is not null));
        Assert.HasCount(2, kit.Catalog.Catalog.Libraries.Single(l => l.Id == library).Presentations);
    }

    [TestMethod]
    public async Task A_song_with_empty_lyrics_and_no_match_stays_as_a_missing_row_after_a_reload()
    {
        var kit = await SetListKit.CreateAsync();
        var library = await kit.AddLibraryAsync("Songs");
        kit.SetSongs(kit.Song(S1, 0, "No Words", "  "), kit.Song(S2, 1, "Has Words", "la"));

        var result = await kit.Source.PullSetAsync(SetListKit.SetId, library);

        Assert.AreEqual((0, 1, 1, 0), Counts(result));
        var playlist = await kit.PlaylistAsync(result.PlaylistId);
        Assert.HasCount(2, playlist.Items);
        Assert.AreEqual("No Words", playlist.Items[0].Title);
        Assert.IsFalse(kit.Catalog.Catalog.Libraries.Any(l => l.Presentations.Any(p => p.Title == "No Words")));
        Assert.HasCount(1, kit.Gateway.Upserts);
    }

    [TestMethod]
    public async Task Title_match_prefers_the_target_library_then_other_libraries_by_name_and_counts_ambiguity()
    {
        var kit = await SetListKit.CreateAsync();
        var target = await kit.AddLibraryAsync("Zebra");
        var alpha = await kit.AddLibraryAsync("Alpha");
        await kit.AddPresentationAsync("Grace", alpha);
        await kit.AddPresentationAsync("grace ", target);
        kit.SetSongs(kit.Song(S1, 0, " GRACE", "words"));

        var result = await kit.Source.PullSetAsync(SetListKit.SetId, target);

        Assert.AreEqual((1, 0, 0, 1), Counts(result));
        var targetPath = kit.Catalog.Catalog.Libraries.Single(l => l.Id == target).Presentations.Single().Path;
        var item = (await kit.PlaylistAsync(result.PlaylistId)).Items.Single();
        Assert.AreEqual(targetPath, item.Path);
        Assert.IsEmpty(kit.Gateway.Upserts);
    }

    [TestMethod]
    public async Task The_other_library_with_the_smaller_name_is_used_when_the_target_has_no_match()
    {
        var kit = await SetListKit.CreateAsync();
        var target = await kit.AddLibraryAsync("Target");
        var beta = await kit.AddLibraryAsync("Beta");
        var alpha = await kit.AddLibraryAsync("Alpha");
        await kit.AddPresentationAsync("Song", beta);
        await kit.AddPresentationAsync("Song", alpha);
        kit.SetSongs(kit.Song(S1, 0, "Song", ""));

        var result = await kit.Source.PullSetAsync(SetListKit.SetId, target);

        Assert.AreEqual(1, result.Ambiguous);
        var alphaPath = kit.Catalog.Catalog.Libraries.Single(l => l.Id == alpha).Presentations.Single().Path;
        Assert.AreEqual(alphaPath, (await kit.PlaylistAsync(result.PlaylistId)).Items.Single().Path);
    }

    [TestMethod]
    public async Task A_presenter_link_wins_over_a_title_match()
    {
        var kit = await SetListKit.CreateAsync();
        var library = await kit.AddLibraryAsync("Songs");
        await kit.AddPresentationAsync("Song", library);
        var linkedId = await kit.AddPresentationAsync("Renamed Locally", library);
        kit.Gateway.Links.Add(new PresenterLink(Guid.NewGuid(), SetListKit.GroupId, S1, linkedId, "linked", null));
        kit.SetSongs(kit.Song(S1, 0, "Song", "words"));

        var result = await kit.Source.PullSetAsync(SetListKit.SetId, library);

        Assert.AreEqual((1, 0, 0, 0), Counts(result));
        Assert.AreEqual("Renamed Locally", (await kit.PlaylistAsync(result.PlaylistId)).Items.Single().Title);
    }

    [TestMethod]
    public async Task A_repull_rebuilds_in_set_order_keeps_operator_items_after_and_drops_removed_songs()
    {
        var kit = await SetListKit.CreateAsync();
        var library = await kit.AddLibraryAsync("Songs");
        kit.SetSongs(kit.Song(S1, 0, "One", "1"), kit.Song(S2, 1, "Two", "2"), kit.Song(S3, 2, "Three", "3"));
        var first = await kit.Source.PullSetAsync(SetListKit.SetId, library);

        var playlist = await kit.PlaylistAsync(first.PlaylistId);
        playlist.Items.Add(PresentationRefDto.CreateHeader("Offering"));
        playlist.Items.Insert(0, PresentationRefDto.CreatePlaceholder("Welcome"));
        await kit.Catalog.SaveAsync();
        kit.SetSongs(kit.Song(S3, 0, "Three", "3"), kit.Song(S1, 1, "One", "1"));

        var second = await kit.Source.PullSetAsync(SetListKit.SetId, library);

        Assert.AreEqual(first.PlaylistId, second.PlaylistId);
        Assert.AreEqual((2, 0, 0, 0), Counts(second));
        var items = (await kit.PlaylistAsync(second.PlaylistId)).Items;
        CollectionAssert.AreEqual(new[] { "Three", "One", "Welcome", "Offering" }, items.Select(i => i.DisplayTitle).ToArray());
        Assert.HasCount(1, kit.Catalog.Catalog.Playlists.Where(p => p.ExternalSet?.SetId == SetListKit.SetId.ToString()).ToList());
    }

    [TestMethod]
    public async Task A_repull_never_recreates_or_overwrites_a_linked_presentation()
    {
        var kit = await SetListKit.CreateAsync();
        var library = await kit.AddLibraryAsync("Songs");
        kit.SetSongs(kit.Song(S1, 0, "One", "original lyrics"));
        await kit.Source.PullSetAsync(SetListKit.SetId, library);

        var path = kit.Catalog.Catalog.Libraries.Single(l => l.Id == library).Presentations.Single().Path;
        var project = kit.Projects.Open(path);
        project.Slides[0].Notes = "operator edit";
        kit.Projects.Save(project, path);
        kit.SetSongs(kit.Song(S1, 0, "One", "changed lyrics at the source"));

        var again = await kit.Source.PullSetAsync(SetListKit.SetId, library);

        Assert.AreEqual((1, 0, 0, 0), Counts(again));
        Assert.HasCount(1, kit.Gateway.Upserts);
        Assert.AreEqual("operator edit", kit.Projects.Open(path).Slides[0].Notes);
        Assert.HasCount(1, kit.Catalog.Catalog.Libraries.Single(l => l.Id == library).Presentations);
    }

    [TestMethod]
    public async Task A_repull_keeps_every_field_of_a_set_item_that_stays_and_only_moves_it()
    {
        var kit = await SetListKit.CreateAsync();
        var library = await kit.AddLibraryAsync("Songs");
        kit.SetSongs(kit.Song(S1, 0, "One", "1"), kit.Song(S2, 1, "Two", "2"));
        var first = await kit.Source.PullSetAsync(SetListKit.SetId, library);
        var playlist = await kit.PlaylistAsync(first.PlaylistId);
        var two = playlist.Items.Single(i => i.Title == "Two");
        two.Notes = "play softly";
        two.ArrangementId = "arr-acoustic";
        two.Hidden = true;
        two.DestinationLayerId = "layer-7";
        await kit.Catalog.SaveAsync();
        kit.SetSongs(kit.Song(S2, 0, "Two", "2"), kit.Song(S1, 1, "One", "1"));

        await kit.Source.PullSetAsync(SetListKit.SetId, library);

        var items = (await kit.PlaylistAsync(first.PlaylistId)).Items;
        CollectionAssert.AreEqual(new[] { "Two", "One" }, items.Select(i => i.Title).ToArray());
        Assert.AreEqual(("play softly", "arr-acoustic", true, "layer-7"), (items[0].Notes, items[0].ArrangementId, items[0].Hidden, items[0].DestinationLayerId));
        Assert.AreEqual(two.ItemId, items[0].ItemId);
    }

    [TestMethod]
    public async Task A_link_to_a_presentation_absent_on_this_pc_is_never_overwritten()
    {
        var kit = await SetListKit.CreateAsync();
        var library = await kit.AddLibraryAsync("Songs");
        var otherPcLink = new PresenterLink(Guid.NewGuid(), SetListKit.GroupId, S1, "id-that-exists-on-another-pc", "linked", null);
        kit.Gateway.Links.Add(otherPcLink);
        kit.SetSongs(kit.Song(S1, 0, "One", "1"));

        var result = await kit.Source.PullSetAsync(SetListKit.SetId, library);

        Assert.AreEqual((0, 1, 0, 0), Counts(result));
        Assert.IsEmpty(kit.Gateway.Upserts);
        Assert.AreEqual(otherPcLink, kit.Gateway.Links.Single());
        Assert.HasCount(1, (await kit.PlaylistAsync(result.PlaylistId)).Items);
    }

    [TestMethod]
    public async Task RemoteVersion_is_left_unchanged_and_SyncedAt_moves_on_a_repull()
    {
        var kit = await SetListKit.CreateAsync();
        var library = await kit.AddLibraryAsync("Songs");
        kit.SetSongs(kit.Song(S1, 0, "One", "1"));
        var first = await kit.Source.PullSetAsync(SetListKit.SetId, library);
        var playlist = await kit.PlaylistAsync(first.PlaylistId);
        playlist.ExternalSet!.RemoteVersion = 7;
        playlist.ExternalSet.SyncedAt = "2000-01-01T00:00:00.0000000+00:00";
        await kit.Catalog.SaveAsync();

        await kit.Source.PullSetAsync(SetListKit.SetId, library);

        var link = (await kit.PlaylistAsync(first.PlaylistId)).ExternalSet!;
        Assert.AreEqual(7, link.RemoteVersion);
        Assert.AreNotEqual("2000-01-01T00:00:00.0000000+00:00", link.SyncedAt);
    }

    [TestMethod]
    public async Task An_unknown_library_or_set_is_refused_before_any_change()
    {
        var kit = await SetListKit.CreateAsync();
        var library = await kit.AddLibraryAsync("Songs");
        kit.SetSongs(kit.Song(S1, 0, "One", "1"));

        await Assert.ThrowsExactlyAsync<ArgumentException>(() => kit.Source.PullSetAsync(SetListKit.SetId, "missing"));
        var ex = await Assert.ThrowsExactlyAsync<CloudException>(() => kit.Source.PullSetAsync(Guid.NewGuid(), library));

        Assert.IsInstanceOfType<CloudFailure.InvalidArgument>(ex.Failure);
        await kit.Catalog.LoadAsync();
        Assert.IsEmpty(kit.Catalog.Catalog.Playlists);
        Assert.IsEmpty(kit.Gateway.Upserts);
    }

    [TestMethod]
    public async Task Groups_and_upcoming_sets_come_from_the_gateway_by_service_date()
    {
        var kit = await SetListKit.CreateAsync();
        kit.Gateway.Sets.Add(new ExternalSet(Guid.NewGuid(), SetListKit.GroupId, new DateOnly(2026, 11, 8), null));
        kit.Gateway.Sets.Add(new ExternalSet(Guid.NewGuid(), SetListKit.GroupId, new DateOnly(2026, 11, 29), null));

        var groups = await kit.Source.ListGroupsAsync();
        var sets = await kit.Source.ListUpcomingSetsAsync(SetListKit.GroupId, new DateOnly(2026, 11, 15));

        Assert.AreEqual("Worship Team", groups.Single().Name);
        CollectionAssert.AreEqual(new[] { new DateOnly(2026, 11, 22), new DateOnly(2026, 11, 29) }, sets.Select(s => s.ServiceDate).ToArray());
    }
}
