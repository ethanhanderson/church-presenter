using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Content;

namespace ChurchPresenter.App.Tests.Services.Show.Sidebar;

/// <summary>Playlist item commands of <see cref="SidebarCatalogCommands"/> (LIB-009, LIB-063, LIB-065, LIB-066, LIB-069, LIB-047).</summary>
[ReferenceArea(ReferenceAreas.ContentManagement)]
[TestClass]
public sealed class SidebarItemCommandsTests
{
    private static async Task<(SidebarHarness H, string Playlist)> NewPlaylistAsync()
    {
        var h = await SidebarHarness.CreateAsync();
        var playlist = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Set", default));
        return (h, playlist);
    }

    /// <summary>Adds cues named 0..count-1 and returns their ids in order.</summary>
    private static async Task<List<string>> AddCuesAsync(SidebarHarness h, string playlist, int count)
    {
        var ids = new List<string>();
        for (var i = 0; i < count; i++)
            ids.Add(SidebarHarness.Id(await h.Commands.AddCueAsync(playlist, i.ToString(), null, default)));
        return ids;
    }

    private static List<string?> Labels(SidebarHarness h, string playlist) => h.Playlist(playlist).Items.Select(i => i.Label).ToList();

    // Adding rows

    [TestMethod]
    public async Task LIB_052_add_header_placeholder_and_cue_persist_their_kind_and_default_labels()
    {
        var (h, p) = await NewPlaylistAsync();

        var header = SidebarHarness.Id(await h.Commands.AddHeaderAsync(p, "Worship", null, default));
        var placeholder = SidebarHarness.Id(await h.Commands.AddPlaceholderAsync(p, "", null, default));
        var cue = SidebarHarness.Id(await h.Commands.AddCueAsync(p, "  ", null, default));

        var items = (await h.ReloadAsync()).Playlists.Single().Items;
        Assert.AreSequenceEqual(new (string? ItemId, PlaylistItemKind ItemKind, string? Label)[] { (header, PlaylistItemKind.Header, (string?)"Worship"), (placeholder, PlaylistItemKind.Placeholder, "Placeholder"), (cue, PlaylistItemKind.Cue, "Cue") }, items.Select(i => (i.ItemId, i.ItemKind, i.Label)));
        Assert.IsEmpty(items[2].Actions!, "a new cue has no actions (LIB-009a)");
    }

    [TestMethod]
    public async Task LIB_063_insert_index_null_appends_and_an_out_of_range_index_is_clamped()
    {
        var (h, p) = await NewPlaylistAsync();
        await AddCuesAsync(h, p, 2);

        await h.Commands.AddHeaderAsync(p, "mid", 1, default);
        await h.Commands.AddHeaderAsync(p, "start", -5, default);
        await h.Commands.AddHeaderAsync(p, "end", 99, default);
        await h.Commands.AddHeaderAsync(p, "appended", null, default);

        Assert.AreSequenceEqual(new string[] { "start", "0", "mid", "1", "end", "appended" }, Labels(h, p));
    }

    [TestMethod]
    [DataRow("http://example.com/live", true)]
    [DataRow("https://example.com/live.m3u8", true)]
    [DataRow("HTTPS://EXAMPLE.COM/x", true)]
    [DataRow("rtsp://cam.local:554/stream", true)]
    [DataRow("rtmp://ingest.example/app/key", true)]
    [DataRow("srt://host:9000?mode=caller", true)]
    [DataRow("  https://example.com/trimmed  ", true)]
    [DataRow("ftp://example.com/x", false)]
    [DataRow("file:///C:/video.mp4", false)]
    [DataRow("javascript:alert(1)", false)]
    [DataRow("mailto:someone@example.com", false)]
    [DataRow("example.com/stream", false)]
    [DataRow("/relative/path", false)]
    [DataRow("http://", false)]
    [DataRow("not a url", false)]
    [DataRow("", false)]
    [DataRow("   ", false)]
    public async Task LIB_009b_stream_url_table_for_add_and_set(string url, bool valid)
    {
        var (h, p) = await NewPlaylistAsync();
        var existing = SidebarHarness.Id(await h.Commands.AddVideoStreamAsync(p, "Seed", "https://seed.example/s", null, default));

        var video = await h.Commands.AddVideoStreamAsync(p, "V", url, null, default);
        var audio = await h.Commands.AddAudioStreamAsync(p, "A", url, null, default);
        var set = await h.Commands.SetStreamUrlAsync(p, existing, url, default);

        foreach (var result in new[] { video, audio, set })
        {
            Assert.AreEqual(valid, result.Success);
            if (!valid)
                Assert.AreEqual(SidebarCommandError.InvalidUrl, result.Error);
        }

        Assert.HasCount(valid ? 3 : 1, h.Playlist(p).Items);
        Assert.AreEqual(valid ? url.Trim() : "https://seed.example/s", h.Playlist(p).Items[0].Url);
    }

    [TestMethod]
    public async Task LIB_009b_streams_get_default_labels_and_kinds()
    {
        var (h, p) = await NewPlaylistAsync();

        await h.Commands.AddVideoStreamAsync(p, "", "https://a.example/v", null, default);
        await h.Commands.AddAudioStreamAsync(p, " ", "https://a.example/a", null, default);

        Assert.AreSequenceEqual(new (PlaylistItemKind ItemKind, string? Label)[] { (PlaylistItemKind.VideoStream, (string?)"Video Stream"), (PlaylistItemKind.AudioStream, "Audio Stream") }, h.Playlist(p).Items.Select(i => (i.ItemKind, i.Label)));
    }

    [TestMethod]
    public async Task LIB_063_add_media_accepts_a_media_bin_id_or_a_file_path_and_rejects_the_rest()
    {
        var (h, p) = await NewPlaylistAsync();
        var file = Path.Combine(h.Root, "clip.mp4");
        await File.WriteAllTextAsync(file, "x");
        var getRootItemsAsyncResult = new[]
        {
            new MediaLibraryItem { Id = "cue-1", Name = "Intro Loop", Path = "Media/Files/intro.mp4", Duration = 90.5 },
        };
        h.Media.GetRootItemsAsyncHandler = _ => Task.FromResult<IReadOnlyList<MediaLibraryItem>>(getRootItemsAsyncResult);

        var byId = SidebarHarness.Id(await h.Commands.AddMediaAsync(p, "cue-1", null, null, default));
        var byPath = SidebarHarness.Id(await h.Commands.AddMediaAsync(p, file, "My Clip", null, default));

        var items = h.Playlist(p).Items;
        Assert.IsTrue(
            items.Single(i => i.ItemId == byId) is PresentationRefDto i
            && i.ItemKind == PlaylistItemKind.MediaReference && i.Label == "Intro Loop" && i.Path == "Media/Files/intro.mp4" && i.DurationMs == 90500);
        Assert.IsTrue(items.Single(i => i.ItemId == byPath) is PresentationRefDto byPathItem && (byPathItem.Label == "My Clip" && byPathItem.Path == file && byPathItem.DurationMs == null));
        var before = DiskSnapshotOf(h);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.AddMediaAsync(p, "no-such-cue", null, null, default)).Error);
        Assert.AreEqual(SidebarCommandError.InvalidTarget, (await h.Commands.AddMediaAsync(p, " ", null, null, default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.AddMediaAsync("nope", "cue-1", null, null, default)).Error);
        Assert.AreEqual(before, DiskSnapshotOf(h));
    }

    private static string DiskSnapshotOf(SidebarHarness h) => SidebarCatalogCommandsTests.DiskSnapshot(h);

    [TestMethod]
    public async Task Add_commands_on_an_unknown_playlist_fail_with_NotFound()
    {
        var h = await SidebarHarness.CreateAsync();

        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.AddHeaderAsync("x", "H", null, default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.AddPlaceholderAsync("x", "H", null, default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.AddCueAsync("x", "H", null, default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.AddVideoStreamAsync("x", "H", "https://a.example/s", null, default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.AddAudioStreamAsync("x", "H", "https://a.example/s", null, default)).Error);
    }

    // Rename, hide, color, remove

    [TestMethod]
    public async Task Rename_item_changes_the_label_and_keeps_the_id_and_rejects_presentations_and_blank_names()
    {
        var (h, p) = await NewPlaylistAsync();
        var path = h.WritePresentation("Song");
        await h.AddLibraryAsync("Songs", path);
        var cue = SidebarHarness.Id(await h.Commands.AddCueAsync(p, "Old", null, default));
        h.Playlist(p).Items.Add(PresentationRefDto.CreatePresentationOccurrence(path, "Song", DateTime.UtcNow.ToString("O")));
        var presentation = h.Playlist(p).Items[1].ItemId!;
        var before = DiskSnapshotOf(h);

        Assert.AreEqual(SidebarCommandError.NameEmpty, (await h.Commands.RenameItemAsync(p, cue, "  ", default)).Error);
        Assert.AreEqual(SidebarCommandError.InvalidTarget, (await h.Commands.RenameItemAsync(p, presentation, "X", default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.RenameItemAsync(p, "nope", "X", default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.RenameItemAsync("nope", cue, "X", default)).Error);
        Assert.AreEqual(before, DiskSnapshotOf(h));

        var ok = await h.Commands.RenameItemAsync(p, cue, " New ", default);

        Assert.AreSequenceEqual(new string[] { cue }, ok.AffectedIds);
        Assert.IsTrue(h.Playlist(p).Items[0] is PresentationRefDto i && (i.ItemId == cue && i.Label == "New" && i.Title == "New"));
    }

    [TestMethod]
    public async Task LIB_066_set_items_hidden_keeps_item_ids_stable()
    {
        var (h, p) = await NewPlaylistAsync();
        var ids = await AddCuesAsync(h, p, 4);

        var hide = await h.Commands.SetItemsHiddenAsync(p, new[] { ids[1], ids[3], ids[1] }, true, default);

        Assert.AreSequenceEqual(new string[] { ids[1], ids[3] }, hide.AffectedIds);
        var items = (await h.ReloadAsync()).Playlists.Single().Items;
        Assert.AreSequenceEqual(ids, items.Select(i => i.ItemId));
        Assert.AreSequenceEqual(new bool[] { false, true, false, true }, items.Select(i => i.Hidden));

        await h.Commands.SetItemsHiddenAsync(p, new[] { ids[1] }, false, default);
        Assert.AreSequenceEqual(new bool[] { false, false, false, true }, (await h.ReloadAsync()).Playlists.Single().Items.Select(i => i.Hidden));
    }

    [TestMethod]
    public async Task Set_hidden_remove_and_move_fail_as_a_whole_when_one_id_is_unknown()
    {
        var (h, p) = await NewPlaylistAsync();
        var ids = await AddCuesAsync(h, p, 3);
        var before = DiskSnapshotOf(h);
        var mixed = new[] { ids[0], "ghost" };

        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.SetItemsHiddenAsync(p, mixed, true, default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.RemoveItemsAsync(p, mixed, default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.MoveItemsAsync(p, mixed, 0, default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.DuplicateItemsAsync(p, mixed, default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.SetItemsHiddenAsync("nope", ids, true, default)).Error);

        Assert.AreEqual(before, DiskSnapshotOf(h));
    }

    [TestMethod]
    public async Task An_empty_id_list_succeeds_with_no_change_and_no_save()
    {
        var (h, p) = await NewPlaylistAsync();
        await AddCuesAsync(h, p, 2);
        var before = DiskSnapshotOf(h);
        h.Events.Clear();

        var result = await h.Commands.RemoveItemsAsync(p, Array.Empty<string>(), default);

        Assert.IsTrue(result.Success);
        Assert.IsEmpty(result.AffectedIds);
        Assert.AreEqual(before, DiskSnapshotOf(h));
        Assert.IsEmpty(h.Events);
    }

    [TestMethod]
    public async Task LIB_065_header_color_is_stored_in_uppercase_and_cleared_by_null()
    {
        var (h, p) = await NewPlaylistAsync();
        var header = SidebarHarness.Id(await h.Commands.AddHeaderAsync(p, "H", null, default));
        var cue = SidebarHarness.Id(await h.Commands.AddCueAsync(p, "C", null, default));

        Assert.IsTrue((await h.Commands.SetHeaderColorAsync(p, header, "#a1b2c3", default)).Success);
        Assert.AreEqual("#A1B2C3", h.Playlist(p).Items[0].Color);
        Assert.AreEqual("#A1B2C3", (await h.ReloadAsync()).Playlists.Single().Items[0].Color);

        Assert.IsTrue((await h.Commands.SetHeaderColorAsync(p, header, null, default)).Success);
        Assert.IsNull(h.Playlist(p).Items[0].Color);

        var before = DiskSnapshotOf(h);
        Assert.AreEqual(SidebarCommandError.InvalidTarget, (await h.Commands.SetHeaderColorAsync(p, cue, "#FFFFFF", default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.SetHeaderColorAsync(p, "nope", "#FFFFFF", default)).Error);
        foreach (var bad in new[] { "red", "#FFF", "#GGGGGG", "FFFFFF", "#FFFFFFF", "" })
            Assert.AreEqual(SidebarCommandError.InvalidColor, (await h.Commands.SetHeaderColorAsync(p, header, bad, default)).Error, bad);
        Assert.AreEqual(before, DiskSnapshotOf(h));
    }

    [TestMethod]
    public async Task LIB_019_remove_items_removes_only_the_occurrences_and_keeps_the_presentation_file()
    {
        var (h, p) = await NewPlaylistAsync();
        var path = h.WritePresentation("Song");
        await h.AddLibraryAsync("Songs", path);
        h.Playlist(p).Items.Add(PresentationRefDto.CreatePresentationOccurrence(path, "Song", DateTime.UtcNow.ToString("O")));
        h.Playlist(p).Items.Add(PresentationRefDto.CreatePresentationOccurrence(path, "Song", DateTime.UtcNow.ToString("O")));
        var first = h.Playlist(p).Items[0].ItemId!;
        var second = h.Playlist(p).Items[1].ItemId!;
        await h.Catalog.SaveAsync();

        var result = await h.Commands.RemoveItemsAsync(p, new[] { first }, default);

        Assert.AreSequenceEqual(new string[] { first }, result.AffectedIds);
        Assert.AreSequenceEqual(new string[] { second }, (await h.ReloadAsync()).Playlists.Single().Items.Select(i => i.ItemId));
        Assert.IsTrue(Directory.Exists(h.Paths.ResolvePresentationPath(path)));
    }

    // Moving and duplicating

    [TestMethod]
    [DataRow(new[] { 4, 5 }, 0, new[] { 4, 5, 0, 1, 2, 3 })]
    [DataRow(new[] { 0, 1 }, 6, new[] { 2, 3, 4, 5, 0, 1 })]
    [DataRow(new[] { 1, 3 }, 3, new[] { 0, 2, 1, 3, 4, 5 })]
    [DataRow(new[] { 0, 5 }, 3, new[] { 1, 2, 0, 5, 3, 4 })]
    [DataRow(new[] { 2 }, 2, new[] { 0, 1, 2, 3, 4, 5 })]
    [DataRow(new[] { 2 }, 3, new[] { 0, 1, 2, 3, 4, 5 })]
    [DataRow(new[] { 2, 3 }, 2, new[] { 0, 1, 2, 3, 4, 5 })]
    [DataRow(new[] { 2, 3 }, 3, new[] { 0, 1, 2, 3, 4, 5 })]
    [DataRow(new[] { 2, 3 }, 4, new[] { 0, 1, 2, 3, 4, 5 })]
    [DataRow(new[] { 3, 1 }, 0, new[] { 1, 3, 0, 2, 4, 5 })]
    [DataRow(new[] { 0 }, 99, new[] { 1, 2, 3, 4, 5, 0 })]
    [DataRow(new[] { 5 }, -3, new[] { 5, 0, 1, 2, 3, 4 })]
    public async Task LIB_069_move_items_uses_original_coordinates_and_keeps_the_relative_order(int[] moved, int insertIndex, int[] expected)
    {
        var (h, p) = await NewPlaylistAsync();
        var ids = await AddCuesAsync(h, p, 6);

        var result = await h.Commands.MoveItemsAsync(p, moved.Select(i => ids[i]).ToArray(), insertIndex, default);

        Assert.IsTrue(result.Success);
        Assert.AreSequenceEqual(expected.Select(i => ids[i]), h.Playlist(p).Items.Select(i => i.ItemId));
        Assert.AreSequenceEqual(expected.Select(i => ids[i]), (await h.ReloadAsync()).Playlists.Single().Items.Select(i => i.ItemId));
    }

    [TestMethod]
    public async Task Duplicate_items_inserts_copies_after_the_last_selected_row_with_new_ids()
    {
        var (h, p) = await NewPlaylistAsync();
        var ids = await AddCuesAsync(h, p, 4);
        await h.Commands.SetItemsHiddenAsync(p, new[] { ids[0] }, true, default);

        var result = await h.Commands.DuplicateItemsAsync(p, new[] { ids[2], ids[0] }, default);

        Assert.HasCount(2, result.AffectedIds);
        Assert.IsEmpty(result.AffectedIds.Intersect(ids));
        var items = (await h.ReloadAsync()).Playlists.Single().Items;
        Assert.AreSequenceEqual(new string[] { "0", "1", "2", "0", "2", "3" }, items.Select(i => i.Label));
        Assert.AreAllDistinct(items.Select(i => i.ItemId));
        Assert.IsTrue(items[3].Hidden, "a copy keeps the hidden flag");
        Assert.AreEqual(result.AffectedIds[0], items[3].ItemId);
    }

    // Actions

    [TestMethod]
    public async Task LIB_009a_actions_can_be_added_to_header_and_cue_rows_and_removed_by_action_id()
    {
        var (h, p) = await NewPlaylistAsync();
        var header = SidebarHarness.Id(await h.Commands.AddHeaderAsync(p, "H", null, default));
        var cue = SidebarHarness.Id(await h.Commands.AddCueAsync(p, "C", null, default));

        await h.Commands.AddItemActionAsync(p, cue, new SlideActionDefinition { Id = "a", Type = "clearAll" }, default);
        await h.Commands.AddItemActionAsync(p, cue, new SlideActionDefinition { Id = "a", Type = "message", Value = "Hi" }, default);
        await h.Commands.AddItemActionAsync(p, header, new SlideActionDefinition { Id = "", Type = "startTimer", Value = "t" }, default);

        var cueActions = h.Playlist(p).Items[1].Actions!;
        Assert.AreSequenceEqual(new string[] { "clearAll", "message" }, cueActions.Select(a => a.Type));
        Assert.AreAllDistinct(cueActions.Select(a => a.Id), "a duplicate action id gets a new id");
        Assert.ContainsSingle(a => !string.IsNullOrEmpty(a.Id), h.Playlist(p).Items[0].Actions!);

        Assert.IsTrue((await h.Commands.RemoveItemActionAsync(p, cue, "a", default)).Success);
        Assert.AreSequenceEqual(new string[] { "message" }, h.Playlist(p).Items[1].Actions!.Select(a => a.Type));
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.RemoveItemActionAsync(p, cue, "a", default)).Error);
    }

    [TestMethod]
    public async Task Actions_are_rejected_on_other_row_kinds()
    {
        var (h, p) = await NewPlaylistAsync();
        var placeholder = SidebarHarness.Id(await h.Commands.AddPlaceholderAsync(p, "P", null, default));
        var stream = SidebarHarness.Id(await h.Commands.AddVideoStreamAsync(p, "S", "https://a.example/s", null, default));
        var before = DiskSnapshotOf(h);
        var action = new SlideActionDefinition { Id = "a", Type = "clearAll" };

        foreach (var id in new[] { placeholder, stream })
        {
            Assert.AreEqual(SidebarCommandError.InvalidTarget, (await h.Commands.AddItemActionAsync(p, id, action, default)).Error);
            Assert.AreEqual(SidebarCommandError.InvalidTarget, (await h.Commands.RemoveItemActionAsync(p, id, "a", default)).Error);
        }

        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.AddItemActionAsync(p, "nope", action, default)).Error);
        Assert.AreEqual(before, DiskSnapshotOf(h));
    }

    [TestMethod]
    public async Task Set_stream_url_rejects_rows_that_are_not_streams()
    {
        var (h, p) = await NewPlaylistAsync();
        var cue = SidebarHarness.Id(await h.Commands.AddCueAsync(p, "C", null, default));

        Assert.AreEqual(SidebarCommandError.InvalidTarget, (await h.Commands.SetStreamUrlAsync(p, cue, "https://a.example/s", default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.SetStreamUrlAsync(p, "nope", "https://a.example/s", default)).Error);
    }

    // Placeholders

    [TestMethod]
    public async Task LIB_047_link_placeholder_replaces_it_with_a_presentation_at_the_same_index_and_a_new_id()
    {
        var (h, p) = await NewPlaylistAsync();
        var path = h.WritePresentation("Song");
        var library = await h.AddLibraryAsync("Songs", path);
        library.Presentations[0].ArrangementId = "short";
        await h.Commands.AddCueAsync(p, "Before", null, default);
        var placeholder = SidebarHarness.Id(await h.Commands.AddPlaceholderAsync(p, "Message", null, default));
        await h.Commands.AddCueAsync(p, "After", null, default);

        var result = await h.Commands.LinkPlaceholderAsync(p, placeholder, path, default);

        var newId = SidebarHarness.Id(result);
        Assert.AreNotEqual(placeholder, newId);
        var items = (await h.ReloadAsync()).Playlists.Single().Items;
        Assert.AreSequenceEqual(new PlaylistItemKind[] { PlaylistItemKind.Cue, PlaylistItemKind.PresentationReference, PlaylistItemKind.Cue }, items.Select(i => i.ItemKind));
        Assert.IsTrue(items[1] is PresentationRefDto i && (i.ItemId == newId && i.Path == path && i.ArrangementId == "short"));
        Assert.DoesNotContain(i => i.ItemId == placeholder, items);
    }

    [TestMethod]
    public async Task Link_placeholder_fails_for_other_kinds_and_unknown_presentations_without_changes()
    {
        var (h, p) = await NewPlaylistAsync();
        var path = h.WritePresentation("Song");
        await h.AddLibraryAsync("Songs", path);
        var cue = SidebarHarness.Id(await h.Commands.AddCueAsync(p, "C", null, default));
        var placeholder = SidebarHarness.Id(await h.Commands.AddPlaceholderAsync(p, "P", null, default));
        var before = DiskSnapshotOf(h);

        Assert.AreEqual(SidebarCommandError.InvalidTarget, (await h.Commands.LinkPlaceholderAsync(p, cue, path, default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.LinkPlaceholderAsync(p, placeholder, "ghost.cpres", default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.LinkPlaceholderAsync(p, "nope", path, default)).Error);
        Assert.AreEqual(before, DiskSnapshotOf(h));
    }

    // I6

    [TestMethod]
    public async Task I6_item_ids_are_unique_and_stable_across_move_hide_rename_and_color_with_a_fixed_seed_loop()
    {
        var (h, p) = await NewPlaylistAsync();
        var header = SidebarHarness.Id(await h.Commands.AddHeaderAsync(p, "H", null, default));
        var originals = (await AddCuesAsync(h, p, 7)).Append(header).ToHashSet();
        var random = new Random(20260901);

        for (var step = 0; step < 150; step++)
        {
            var items = h.Playlist(p).Items;
            var pick = items[random.Next(items.Count)].ItemId!;
            var many = items.Where(_ => random.Next(3) == 0).Select(i => i.ItemId!).Append(pick).Distinct().ToArray();
            switch (random.Next(7))
            {
                case 0: await h.Commands.MoveItemsAsync(p, many, random.Next(-2, items.Count + 3), default); break;
                case 1: await h.Commands.SetItemsHiddenAsync(p, many, random.Next(2) == 0, default); break;
                case 2: await h.Commands.RenameItemAsync(p, pick, $"label {step}", default); break;
                case 3: await h.Commands.SetHeaderColorAsync(p, header, step % 2 == 0 ? "#00ff00" : null, default); break;
                case 4: await h.Commands.AddCueAsync(p, "extra", random.Next(0, items.Count + 1), default); break;
                case 5: await h.Commands.DuplicateItemsAsync(p, many, default); break;
                default: await h.Commands.RemoveItemsAsync(p, many.Where(id => !originals.Contains(id)).ToArray(), default); break;
            }

            var ids = h.Playlist(p).Items.Select(i => i.ItemId).ToList();
            Assert.AreAllDistinct(ids, $"step {step}");
            Assert.Contains(header, ids, "no step removes the original header");
        }

        var reloaded = (await h.ReloadAsync()).Playlists.Single().Items.Select(i => i.ItemId).ToList();
        Assert.AreSequenceEqual(h.Playlist(p).Items.Select(i => i.ItemId), reloaded);
    }

    [TestMethod]
    public async Task I6_a_single_row_keeps_its_id_through_every_in_place_edit()
    {
        var (h, p) = await NewPlaylistAsync();
        var header = SidebarHarness.Id(await h.Commands.AddHeaderAsync(p, "H", null, default));
        await AddCuesAsync(h, p, 3);

        await h.Commands.RenameItemAsync(p, header, "Renamed", default);
        await h.Commands.SetHeaderColorAsync(p, header, "#123456", default);
        await h.Commands.SetItemsHiddenAsync(p, new[] { header }, true, default);
        await h.Commands.MoveItemsAsync(p, new[] { header }, 4, default);
        await h.Commands.AddItemActionAsync(p, header, new SlideActionDefinition { Id = "a", Type = "clearAll" }, default);

        var row = (await h.ReloadAsync()).Playlists.Single().Items.Single(i => i.ItemId == header);
        Assert.IsTrue(row is PresentationRefDto i && (i.Label == "Renamed" && i.Color == "#123456" && i.Hidden && i.Actions!.Count == 1));
        Assert.AreEqual(header, h.Playlist(p).Items.Last().ItemId);
    }
}
