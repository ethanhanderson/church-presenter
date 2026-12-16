using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Content;
using ChurchPresenter.Models.Show.Sidebar;

namespace ChurchPresenter.App.Tests.Services.Show.Sidebar;

/// <summary>Library, folder, and playlist commands of <see cref="SidebarCatalogCommands"/> against a real temp content root.</summary>
[ReferenceArea(ReferenceAreas.ContentManagement)]
[TestClass]
public sealed class SidebarCatalogCommandsTests
{
    private static async Task<SidebarHarness> NewAsync() => await SidebarHarness.CreateAsync();

    private static IReadOnlyList<string> RootOrder(SidebarHarness h) =>
        SidebarProjection.BuildOutline(h.Catalog.Catalog).PlaylistRoots.Select(n => n.Name).ToList();

    private static IReadOnlyList<string> ChildrenOf(SidebarHarness h, string folderId) =>
        Flatten(SidebarProjection.BuildOutline(h.Catalog.Catalog).PlaylistRoots).Single(n => n.Id == folderId).Children.Select(n => n.Name).ToList();

    private static IEnumerable<SidebarOutlineNode> Flatten(IEnumerable<SidebarOutlineNode> nodes) =>
        nodes.SelectMany(n => new[] { n }.Concat(Flatten(n.Children)));

    /// <summary>A playlist's content without <c>updatedAt</c>, which every catalog save rewrites for all playlists.</summary>
    private static string TemplateShape(PlaylistDto playlist) =>
        System.Text.Json.JsonSerializer.Serialize(new { playlist.Id, playlist.Name, playlist.IsTemplate, playlist.FolderId, playlist.Items });

    /// <summary>All registry files as bytes, so a test can prove that a failed command wrote nothing.</summary>
    internal static string DiskSnapshot(SidebarHarness h)
    {
        var parts = new List<string>();
        foreach (var dir in new[] { h.Paths.GetPlaylistsRootDirectory(), h.Paths.GetLibrariesRootDirectory() })
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*.json", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
                parts.Add(file + "\n" + File.ReadAllText(file));
        }

        return string.Join("\n----\n", parts) + "\nMEM:" + System.Text.Json.JsonSerializer.Serialize(h.Catalog.Catalog);
    }

    // Libraries

    [TestMethod]
    public async Task LIB_056_create_library_generates_unique_default_names_and_persists()
    {
        var h = await NewAsync();

        var first = SidebarHarness.Id(await h.Commands.CreateLibraryAsync(null, default));
        var second = SidebarHarness.Id(await h.Commands.CreateLibraryAsync("  ", default));
        var named = SidebarHarness.Id(await h.Commands.CreateLibraryAsync("  Songs  ", default));

        var libraries = (await h.ReloadAsync()).Libraries;
        Assert.AreEqual("New Library", libraries.Single(l => l.Id == first).Name);
        Assert.AreEqual("New Library 2", libraries.Single(l => l.Id == second).Name);
        Assert.AreEqual("Songs", libraries.Single(l => l.Id == named).Name);
    }

    [TestMethod]
    public async Task LIB_045_rename_library_collision_appends_a_counter_and_a_blank_name_fails()
    {
        var h = await NewAsync();
        var a = SidebarHarness.Id(await h.Commands.CreateLibraryAsync("Songs", default));
        var b = SidebarHarness.Id(await h.Commands.CreateLibraryAsync("Sermons", default));

        var renamed = await h.Commands.RenameLibraryAsync(b, "songs", default);
        var same = await h.Commands.RenameLibraryAsync(a, "Songs", default);

        Assert.IsTrue(renamed.Success);
        Assert.AreEqual("songs_2", h.Catalog.Catalog.Libraries.Single(l => l.Id == b).Name);
        Assert.IsTrue(same.Success);
        Assert.AreEqual("Songs", h.Catalog.Catalog.Libraries.Single(l => l.Id == a).Name);
    }

    [TestMethod]
    public async Task Rename_library_failures_return_their_codes_and_change_nothing()
    {
        var h = await NewAsync();
        var a = SidebarHarness.Id(await h.Commands.CreateLibraryAsync("Songs", default));
        var before = DiskSnapshot(h);
        h.Events.Clear();

        Assert.AreEqual(SidebarCommandError.NameEmpty, (await h.Commands.RenameLibraryAsync(a, "   ", default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.RenameLibraryAsync("nope", "X", default)).Error);

        Assert.AreEqual(before, DiskSnapshot(h));
        Assert.IsEmpty(h.Events);
    }

    [TestMethod]
    public async Task LIB_060_reorder_library_uses_insertion_positions_in_the_original_list()
    {
        var h = await NewAsync();
        var a = SidebarHarness.Id(await h.Commands.CreateLibraryAsync("A", default));
        var b = SidebarHarness.Id(await h.Commands.CreateLibraryAsync("B", default));
        var c = SidebarHarness.Id(await h.Commands.CreateLibraryAsync("C", default));
        List<string> Names() => h.Catalog.Catalog.Libraries.Select(l => l.Name).ToList();

        await h.Commands.ReorderLibraryAsync(a, 2, default);
        Assert.AreSequenceEqual(new string[] { "B", "A", "C" }, Names());
        await h.Commands.ReorderLibraryAsync(c, 0, default);
        Assert.AreSequenceEqual(new string[] { "C", "B", "A" }, Names());
        await h.Commands.ReorderLibraryAsync(c, 1, default);
        Assert.AreSequenceEqual(new string[] { "C", "B", "A" }, Names());
        await h.Commands.ReorderLibraryAsync(c, 99, default);
        Assert.AreSequenceEqual(new string[] { "B", "A", "C" }, Names());
        await h.Commands.ReorderLibraryAsync(b, -4, default);
        Assert.AreSequenceEqual(new string[] { "B", "A", "C" }, Names());
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.ReorderLibraryAsync("nope", 0, default)).Error);

        Assert.AreSequenceEqual(new string[] { "B", "A", "C" }, (await h.ReloadAsync()).Libraries.Select(l => l.Name));
    }

    [TestMethod]
    public async Task LIB_069_reorder_library_presentation_persists_the_library_order()
    {
        var h = await NewAsync();
        var paths = new[] { h.WritePresentation("One"), h.WritePresentation("Two"), h.WritePresentation("Three") };
        var library = await h.AddLibraryAsync("Songs", paths);

        var result = await h.Commands.ReorderLibraryPresentationAsync(library.Id, paths[0], 3, default);

        Assert.IsTrue(result.Success);
        Assert.AreSequenceEqual(new string[] { paths[1], paths[2], paths[0] }, (await h.ReloadAsync()).Libraries.Single(l => l.Id == library.Id).Presentations.Select(p => p.Path));
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.ReorderLibraryPresentationAsync(library.Id, "missing.cpres", 0, default)).Error);
    }

    [TestMethod]
    public async Task LIB_005_delete_library_deletes_its_presentations_and_removes_them_from_playlists()
    {
        var h = await NewAsync();
        var path = h.WritePresentation("Doomed");
        var library = await h.AddLibraryAsync("Songs", path);
        var playlist = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Set", default));
        h.Playlist(playlist).Items.Add(PresentationRefDto.CreatePresentationOccurrence(path, "Doomed", DateTime.UtcNow.ToString("O")));
        await h.Catalog.SaveAsync();
        var absolute = h.Paths.ResolvePresentationPath(path);

        var result = await h.Commands.DeleteLibraryAsync(library.Id, default);

        Assert.IsTrue(result.Success);
        Assert.IsFalse(Directory.Exists(absolute), "the graph-safe delete removes the owned presentation");
        var reloaded = await h.ReloadAsync();
        Assert.DoesNotContain(l => l.Id == library.Id, reloaded.Libraries);
        Assert.IsEmpty(reloaded.Playlists.Single(p => p.Id == playlist).Items);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.DeleteLibraryAsync(library.Id, default)).Error);
    }

    // Folders

    [TestMethod]
    public async Task LIB_055_create_folder_persists_in_catalog_folders()
    {
        var h = await NewAsync();

        var root = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, null, default));
        var other = SidebarHarness.Id(await h.Commands.CreateFolderAsync("", null, default));
        var nested = SidebarHarness.Id(await h.Commands.CreateFolderAsync(root, "  Kids ", default));

        var folders = (await h.ReloadAsync()).Folders;
        Assert.AreEqual("New Folder", folders.Single(f => f.Id == root).Name);
        Assert.AreEqual("New Folder 2", folders.Single(f => f.Id == other).Name);
        Assert.IsTrue(folders.Single(f => f.Id == nested) is PlaylistFolderDto f && (f.Name == "Kids" && f.ParentFolderId == root));
    }

    [TestMethod]
    public async Task Create_folder_with_an_unknown_parent_fails_and_changes_nothing()
    {
        var h = await NewAsync();
        var before = DiskSnapshot(h);

        var result = await h.Commands.CreateFolderAsync("ghost", "X", default);

        Assert.AreEqual(SidebarCommandError.NotFound, result.Error);
        Assert.AreEqual(before, DiskSnapshot(h));
    }

    [TestMethod]
    public async Task LIB_045_rename_folder_checks_siblings_only()
    {
        var h = await NewAsync();
        var a = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "Services", default));
        var b = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "Events", default));
        var nested = SidebarHarness.Id(await h.Commands.CreateFolderAsync(a, "Events", default));

        Assert.IsTrue((await h.Commands.RenameFolderAsync(b, "services", default)).Success);
        Assert.AreEqual("services_2", h.Catalog.Catalog.Folders.Single(f => f.Id == b).Name);
        Assert.AreEqual(SidebarCommandError.NameEmpty, (await h.Commands.RenameFolderAsync(nested, " ", default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.RenameFolderAsync("nope", "X", default)).Error);
    }

    [TestMethod]
    public async Task LIB_060_move_folder_into_itself_or_a_descendant_returns_CycleDetected()
    {
        var h = await NewAsync();
        var a = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "A", default));
        var b = SidebarHarness.Id(await h.Commands.CreateFolderAsync(a, "B", default));
        var c = SidebarHarness.Id(await h.Commands.CreateFolderAsync(b, "C", default));
        var d = SidebarHarness.Id(await h.Commands.CreateFolderAsync(c, "D", default));
        var before = DiskSnapshot(h);
        h.Events.Clear();

        Assert.AreEqual(SidebarCommandError.CycleDetected, (await h.Commands.MoveFolderAsync(a, a, 0, default)).Error);
        Assert.AreEqual(SidebarCommandError.CycleDetected, (await h.Commands.MoveFolderAsync(a, b, 0, default)).Error);
        Assert.AreEqual(SidebarCommandError.CycleDetected, (await h.Commands.MoveFolderAsync(a, d, 0, default)).Error, "deep descendants count");
        Assert.AreEqual(SidebarCommandError.CycleDetected, (await h.Commands.MoveFolderAsync(b, d, 0, default)).Error);

        Assert.AreEqual(before, DiskSnapshot(h), "a rejected move writes nothing");
        Assert.IsEmpty(h.Events);
    }

    [TestMethod]
    public async Task LIB_060_move_folder_to_a_new_parent_or_the_root_and_to_an_insertion_index()
    {
        var h = await NewAsync();
        var a = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "A", default));
        var b = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "B", default));
        var c = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "C", default));

        await h.Commands.MoveFolderAsync(a, null, 3, default);
        Assert.AreSequenceEqual(new string[] { "B", "C", "A" }, RootOrder(h));
        await h.Commands.MoveFolderAsync(c, null, 0, default);
        Assert.AreSequenceEqual(new string[] { "C", "B", "A" }, RootOrder(h));
        await h.Commands.MoveFolderAsync(c, b, 0, default);
        Assert.AreSequenceEqual(new string[] { "B", "A" }, RootOrder(h));
        Assert.AreSequenceEqual(new string[] { "C" }, ChildrenOf(h, b));
        await h.Commands.MoveFolderAsync(c, null, 1, default);
        Assert.AreSequenceEqual(new string[] { "B", "C", "A" }, RootOrder(h));
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.MoveFolderAsync(a, "ghost", 0, default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.MoveFolderAsync("ghost", null, 0, default)).Error);

        Assert.IsNull((await h.ReloadAsync()).Folders.Single(f => f.Id == c).ParentFolderId);
    }

    [TestMethod]
    public async Task LIB_061_delete_folder_removes_nested_playlists_and_keeps_library_presentations()
    {
        var h = await NewAsync();
        var path = h.WritePresentation("Keeper");
        var library = await h.AddLibraryAsync("Songs", path);
        var outer = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "Outer", default));
        var inner = SidebarHarness.Id(await h.Commands.CreateFolderAsync(outer, "Inner", default));
        var keepFolder = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "Keep", default));
        var deep = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(inner, "Deep", default));
        var shallow = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(outer, "Shallow", default));
        var safe = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(keepFolder, "Safe", default));
        h.Playlist(deep).Items.Add(PresentationRefDto.CreatePresentationOccurrence(path, "Keeper", DateTime.UtcNow.ToString("O")));
        await h.Catalog.SaveAsync();

        var result = await h.Commands.DeleteFolderAsync(outer, default);

        Assert.IsTrue(result.Success);
        var reloaded = await h.ReloadAsync();
        Assert.AreSequenceEqual(new string[] { keepFolder }, reloaded.Folders.Select(f => f.Id));
        Assert.AreSequenceEqual(new string[] { safe }, reloaded.Playlists.Select(p => p.Id));
        Assert.IsTrue(Directory.Exists(h.Paths.ResolvePresentationPath(path)), "a folder delete never deletes a presentation file");
        Assert.ContainsSingle(p => p.Path == path, reloaded.Libraries.Single(l => l.Id == library.Id).Presentations);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.DeleteFolderAsync(outer, default)).Error);
    }

    [TestMethod]
    public async Task LIB_061_duplicate_folder_copies_the_subtree_with_new_ids()
    {
        var h = await NewAsync();
        var path = h.WritePresentation("Song");
        await h.AddLibraryAsync("Songs", path);
        var outer = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "Outer", default));
        var inner = SidebarHarness.Id(await h.Commands.CreateFolderAsync(outer, "Inner", default));
        var playlist = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(inner, "Set", default));
        await h.Commands.AddHeaderAsync(playlist, "Head", null, default);
        h.Playlist(playlist).Items.Add(PresentationRefDto.CreatePresentationOccurrence(path, "Song", DateTime.UtcNow.ToString("O")));
        h.Playlist(playlist).Items[1].ArrangementId = "short";
        await h.Catalog.SaveAsync();
        var originalItemIds = h.Playlist(playlist).Items.Select(i => i.ItemId).ToList();

        var copyId = SidebarHarness.Id(await h.Commands.DuplicateFolderAsync(outer, default));

        var catalog = await h.ReloadAsync();
        Assert.HasCount(4, catalog.Folders);
        Assert.AreAllDistinct(catalog.Folders.Select(f => f.Id));
        var copy = catalog.Folders.Single(f => f.Id == copyId);
        Assert.AreEqual("Outer Copy", copy.Name);
        Assert.IsNull(copy.ParentFolderId);
        var copyInner = catalog.Folders.Single(f => f.ParentFolderId == copyId);
        Assert.AreNotEqual(inner, copyInner.Id);
        Assert.AreEqual("Inner", copyInner.Name);
        var copiedPlaylist = catalog.Playlists.Single(p => p.FolderId == copyInner.Id);
        Assert.AreNotEqual(playlist, copiedPlaylist.Id);
        Assert.IsEmpty(copiedPlaylist.Items.Select(i => i.ItemId).Intersect(originalItemIds));
        Assert.AreAllDistinct(copiedPlaylist.Items.Select(i => i.ItemId));
        Assert.AreSequenceEqual(new PlaylistItemKind[] { PlaylistItemKind.Header, PlaylistItemKind.PresentationReference }, copiedPlaylist.Items.Select(i => i.ItemKind));
        Assert.IsTrue(copiedPlaylist.Items[1] is PresentationRefDto i && (i.Path == path && i.ArrangementId == "short"));
        Assert.AreEqual(inner, catalog.Playlists.Single(p => p.Id == playlist).FolderId, "the original is unchanged");
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.DuplicateFolderAsync("nope", default)).Error);
    }

    // Playlists

    [TestMethod]
    public async Task LIB_056_create_playlist_in_a_folder_or_at_the_root_with_unique_default_names()
    {
        var h = await NewAsync();
        var folder = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "Services", default));

        var a = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, null, default));
        var b = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(folder, "", default));
        var c = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(folder, "Sunday", default));
        var d = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(folder, "sunday", default));

        var playlists = (await h.ReloadAsync()).Playlists;
        Assert.IsTrue(playlists.Single(p => p.Id == a) is PlaylistDto p && (p.Name == "New Playlist" && p.FolderId == null));
        Assert.IsTrue(playlists.Single(p => p.Id == b) is PlaylistDto secondPlaylist && (secondPlaylist.Name == "New Playlist 2" && secondPlaylist.FolderId == folder));
        Assert.AreEqual("Sunday", playlists.Single(p => p.Id == c).Name);
        Assert.AreEqual("sunday_2", playlists.Single(p => p.Id == d).Name);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.CreatePlaylistAsync("ghost", "X", default)).Error);
    }

    [TestMethod]
    public async Task Rename_and_delete_playlist_report_their_failures()
    {
        var h = await NewAsync();
        var id = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Old", default));
        var before = DiskSnapshot(h);

        Assert.AreEqual(SidebarCommandError.NameEmpty, (await h.Commands.RenamePlaylistAsync(id, "", default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.RenamePlaylistAsync("nope", "X", default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.DeletePlaylistAsync("nope", default)).Error);
        Assert.AreEqual(before, DiskSnapshot(h));

        Assert.IsTrue((await h.Commands.RenamePlaylistAsync(id, "New", default)).Success);
        Assert.AreEqual("New", h.Playlist(id).Name);
    }

    [TestMethod]
    public async Task LIB_CON_003_delete_playlist_never_deletes_library_presentations()
    {
        var h = await NewAsync();
        var path = h.WritePresentation("Keeper");
        await h.AddLibraryAsync("Songs", path);
        var id = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Set", default));
        h.Playlist(id).Items.Add(PresentationRefDto.CreatePresentationOccurrence(path, "Keeper", DateTime.UtcNow.ToString("O")));
        await h.Catalog.SaveAsync();

        Assert.IsTrue((await h.Commands.DeletePlaylistAsync(id, default)).Success);

        Assert.IsTrue(Directory.Exists(h.Paths.ResolvePresentationPath(path)));
        Assert.IsEmpty((await h.ReloadAsync()).Playlists);
    }

    [TestMethod]
    public async Task LIB_038_duplicate_playlist_copies_items_with_new_item_ids_and_the_same_refs_and_overrides()
    {
        var h = await NewAsync();
        var path = h.WritePresentation("Song");
        await h.AddLibraryAsync("Songs", path);
        var folder = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "F", default));
        var id = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(folder, "Set", default));
        var occurrence = PresentationRefDto.CreatePresentationOccurrence(path, "Song", DateTime.UtcNow.ToString("O"));
        occurrence.ArrangementId = "acoustic";
        occurrence.DestinationLayerId = "Announcements";
        occurrence.Notes = "slow";
        h.Playlist(id).Items.Add(occurrence);
        await h.Commands.AddCueAsync(id, "Lights", null, default);
        await h.Commands.SetItemsHiddenAsync(id, new[] { h.Playlist(id).Items[1].ItemId! }, true, default);

        var copyId = SidebarHarness.Id(await h.Commands.DuplicatePlaylistAsync(id, default));

        var catalog = await h.ReloadAsync();
        var original = catalog.Playlists.Single(p => p.Id == id);
        var copy = catalog.Playlists.Single(p => p.Id == copyId);
        Assert.AreEqual("Set Copy", copy.Name);
        Assert.AreEqual(folder, copy.FolderId);
        Assert.IsFalse(copy.IsTemplate);
        Assert.IsEmpty(copy.Items.Select(i => i.ItemId).Intersect(original.Items.Select(i => i.ItemId)));
        Assert.IsTrue(copy.Items[0] is PresentationRefDto i && (i.Path == path && i.ArrangementId == "acoustic" && i.DestinationLayerId == "Announcements" && i.Notes == "slow"));
        Assert.IsTrue(copy.Items[1].Hidden);
        Assert.AreEqual(catalog.Playlists.IndexOf(original) + 1, catalog.Playlists.IndexOf(catalog.Playlists.Single(p => p.Id == copyId)));
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.DuplicatePlaylistAsync("nope", default)).Error);
    }

    [TestMethod]
    public async Task LIB_060_move_playlist_between_folders_and_to_an_insertion_index()
    {
        var h = await NewAsync();
        var folder = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "F", default));
        var p1 = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "P1", default));
        var p2 = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "P2", default));
        var p3 = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "P3", default));

        await h.Commands.MovePlaylistAsync(p1, null, 3, default);
        Assert.AreSequenceEqual(new string[] { "F", "P2", "P3", "P1" }, RootOrder(h));
        await h.Commands.MovePlaylistAsync(p3, null, 0, default);
        Assert.AreSequenceEqual(new string[] { "F", "P3", "P2", "P1" }, RootOrder(h));
        await h.Commands.MovePlaylistAsync(p2, folder, 0, default);
        Assert.AreSequenceEqual(new string[] { "P2" }, ChildrenOf(h, folder));
        await h.Commands.MovePlaylistAsync(p1, folder, 0, default);
        Assert.AreSequenceEqual(new string[] { "P1", "P2" }, ChildrenOf(h, folder));
        await h.Commands.MovePlaylistAsync(p1, null, 0, default);
        Assert.IsNull(h.Playlist(p1).FolderId);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.MovePlaylistAsync(p1, "ghost", 0, default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.MovePlaylistAsync("ghost", null, 0, default)).Error);

        Assert.AreEqual(folder, (await h.ReloadAsync()).Playlists.Single(p => p.Id == p2).FolderId);
    }

    [TestMethod]
    public async Task LIB_053_template_round_trip_leaves_the_template_unchanged_and_makes_a_new_weekly_playlist()
    {
        var h = await NewAsync();
        var folder = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "Services", default));
        var weekly = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Weekly", default));
        await h.Commands.AddHeaderAsync(weekly, "Worship", null, default);
        await h.Commands.AddPlaceholderAsync(weekly, "Message", null, default);
        await h.Commands.AddCueAsync(weekly, "Lights", null, default);

        var template = SidebarHarness.Id(await h.Commands.SavePlaylistAsTemplateAsync(weekly, "Weekly Template", default));
        var templateBefore = TemplateShape(h.Playlist(template));
        var created = SidebarHarness.Id(await h.Commands.CreatePlaylistFromTemplateAsync(template, folder, null, default));

        var catalog = await h.ReloadAsync();
        var templatePlaylist = catalog.Playlists.Single(p => p.Id == template);
        Assert.IsTrue(templatePlaylist.IsTemplate);
        Assert.AreEqual("Weekly Template", templatePlaylist.Name);
        Assert.AreEqual(templateBefore, TemplateShape(templatePlaylist), "creating from a template does not change it");
        var fresh = catalog.Playlists.Single(p => p.Id == created);
        Assert.IsFalse(fresh.IsTemplate);
        Assert.AreEqual(folder, fresh.FolderId);
        Assert.AreEqual("New Playlist", fresh.Name);
        Assert.AreSequenceEqual(new (PlaylistItemKind ItemKind, string? Label)[] { (PlaylistItemKind.Header, (string?)"Worship"), (PlaylistItemKind.Placeholder, "Message"), (PlaylistItemKind.Cue, "Lights") }, fresh.Items.Select(i => (i.ItemKind, i.Label)));
        var allIds = catalog.Playlists.Where(p => p.Id != created).SelectMany(p => p.Items).Select(i => i.ItemId);
        Assert.IsEmpty(fresh.Items.Select(i => i.ItemId).Intersect(allIds));
        Assert.IsFalse(catalog.Playlists.Single(p => p.Id == weekly).IsTemplate, "the source playlist is unchanged");
        Assert.DoesNotContain(n => n.Id == template, SidebarProjection.BuildOutline(catalog).PlaylistRoots.SelectMany(n => new[] { n }.Concat(n.Children)));
    }

    [TestMethod]
    public async Task Template_commands_report_invalid_targets_and_blank_names_without_changing_anything()
    {
        var h = await NewAsync();
        var weekly = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Weekly", default));
        var before = DiskSnapshot(h);

        Assert.AreEqual(SidebarCommandError.NameEmpty, (await h.Commands.SavePlaylistAsTemplateAsync(weekly, " ", default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.SavePlaylistAsTemplateAsync("nope", "T", default)).Error);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.CreatePlaylistFromTemplateAsync("nope", null, null, default)).Error);
        Assert.AreEqual(SidebarCommandError.InvalidTarget, (await h.Commands.CreatePlaylistFromTemplateAsync(weekly, null, null, default)).Error);
        var template = SidebarHarness.Id(await h.Commands.SavePlaylistAsTemplateAsync(weekly, "T", default));
        before = DiskSnapshot(h);
        Assert.AreEqual(SidebarCommandError.NotFound, (await h.Commands.CreatePlaylistFromTemplateAsync(template, "ghost", null, default)).Error);

        Assert.AreEqual(before, DiskSnapshot(h));
    }

    [TestMethod]
    public async Task Every_successful_command_publishes_one_change_with_the_sidebar_source_and_a_failure_publishes_none()
    {
        var h = await NewAsync();
        h.Events.Clear();

        var id = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Set", default));
        Assert.Contains(e => e.Source == SidebarCatalogCommands.ChangeSource && e.Kind == ChurchPresenter.Models.Content.ContentChangeKind.CatalogRefreshed && e.SubjectId == id, h.Events);
        Assert.AreEqual("SidebarCatalogCommands", SidebarCatalogCommands.ChangeSource);

        h.Events.Clear();
        await h.Commands.RenamePlaylistAsync("nope", "X", default);
        Assert.IsEmpty(h.Events.Where(e => e.Source == SidebarCatalogCommands.ChangeSource));
    }

    [TestMethod]
    public async Task Concurrent_commands_do_not_interleave_their_saves()
    {
        var h = await NewAsync();
        var id = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Set", default));

        var results = await Task.WhenAll(Enumerable.Range(0, 24).Select(i => h.Commands.AddCueAsync(id, $"Cue {i}", null, default)));

        Assert.IsNotEmpty(results);
        Assert.IsTrue(results.All(r => r.Success));
        var items = (await h.ReloadAsync()).Playlists.Single().Items;
        Assert.HasCount(24, items);
        Assert.AreAllDistinct(items.Select(i => i.ItemId));
        Assert.AreSequenceEqual(Enumerable.Range(0, 24).Select(i => $"Cue {i}"), items.Select(i => i.Label), SequenceOrder.InAnyOrder);
    }
}
