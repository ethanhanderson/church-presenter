using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Content;
using ChurchPresenter.Models.Show.Sidebar;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Show.Sidebar;

/// <summary>Library, folder, and playlist commands of <see cref="SidebarCatalogCommands"/> against a real temp content root.</summary>
[ReferenceArea(ReferenceAreas.ContentManagement)]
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
        foreach (var dir in new[] { h.Paths.Object.GetPlaylistsRootDirectory(), h.Paths.Object.GetLibrariesRootDirectory() })
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*.json", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
                parts.Add(file + "\n" + File.ReadAllText(file));
        }

        return string.Join("\n----\n", parts) + "\nMEM:" + System.Text.Json.JsonSerializer.Serialize(h.Catalog.Catalog);
    }

    // Libraries

    [Fact]
    public async Task LIB_056_create_library_generates_unique_default_names_and_persists()
    {
        var h = await NewAsync();

        var first = SidebarHarness.Id(await h.Commands.CreateLibraryAsync(null, default));
        var second = SidebarHarness.Id(await h.Commands.CreateLibraryAsync("  ", default));
        var named = SidebarHarness.Id(await h.Commands.CreateLibraryAsync("  Songs  ", default));

        var libraries = (await h.ReloadAsync()).Libraries;
        libraries.Single(l => l.Id == first).Name.Should().Be("New Library");
        libraries.Single(l => l.Id == second).Name.Should().Be("New Library 2");
        libraries.Single(l => l.Id == named).Name.Should().Be("Songs");
    }

    [Fact]
    public async Task LIB_045_rename_library_collision_appends_a_counter_and_a_blank_name_fails()
    {
        var h = await NewAsync();
        var a = SidebarHarness.Id(await h.Commands.CreateLibraryAsync("Songs", default));
        var b = SidebarHarness.Id(await h.Commands.CreateLibraryAsync("Sermons", default));

        var renamed = await h.Commands.RenameLibraryAsync(b, "songs", default);
        var same = await h.Commands.RenameLibraryAsync(a, "Songs", default);

        renamed.Success.Should().BeTrue();
        h.Catalog.Catalog.Libraries.Single(l => l.Id == b).Name.Should().Be("songs_2");
        same.Success.Should().BeTrue();
        h.Catalog.Catalog.Libraries.Single(l => l.Id == a).Name.Should().Be("Songs");
    }

    [Fact]
    public async Task Rename_library_failures_return_their_codes_and_change_nothing()
    {
        var h = await NewAsync();
        var a = SidebarHarness.Id(await h.Commands.CreateLibraryAsync("Songs", default));
        var before = DiskSnapshot(h);
        h.Events.Clear();

        (await h.Commands.RenameLibraryAsync(a, "   ", default)).Error.Should().Be(SidebarCommandError.NameEmpty);
        (await h.Commands.RenameLibraryAsync("nope", "X", default)).Error.Should().Be(SidebarCommandError.NotFound);

        DiskSnapshot(h).Should().Be(before);
        h.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task LIB_060_reorder_library_uses_insertion_positions_in_the_original_list()
    {
        var h = await NewAsync();
        var a = SidebarHarness.Id(await h.Commands.CreateLibraryAsync("A", default));
        var b = SidebarHarness.Id(await h.Commands.CreateLibraryAsync("B", default));
        var c = SidebarHarness.Id(await h.Commands.CreateLibraryAsync("C", default));
        List<string> Names() => h.Catalog.Catalog.Libraries.Select(l => l.Name).ToList();

        await h.Commands.ReorderLibraryAsync(a, 2, default);
        Names().Should().Equal("B", "A", "C");
        await h.Commands.ReorderLibraryAsync(c, 0, default);
        Names().Should().Equal("C", "B", "A");
        await h.Commands.ReorderLibraryAsync(c, 1, default);
        Names().Should().Equal("C", "B", "A");
        await h.Commands.ReorderLibraryAsync(c, 99, default);
        Names().Should().Equal("B", "A", "C");
        await h.Commands.ReorderLibraryAsync(b, -4, default);
        Names().Should().Equal("B", "A", "C");
        (await h.Commands.ReorderLibraryAsync("nope", 0, default)).Error.Should().Be(SidebarCommandError.NotFound);

        (await h.ReloadAsync()).Libraries.Select(l => l.Name).Should().Equal("B", "A", "C");
    }

    [Fact]
    public async Task LIB_069_reorder_library_presentation_persists_the_library_order()
    {
        var h = await NewAsync();
        var paths = new[] { h.WritePresentation("One"), h.WritePresentation("Two"), h.WritePresentation("Three") };
        var library = await h.AddLibraryAsync("Songs", paths);

        var result = await h.Commands.ReorderLibraryPresentationAsync(library.Id, paths[0], 3, default);

        result.Success.Should().BeTrue();
        (await h.ReloadAsync()).Libraries.Single(l => l.Id == library.Id).Presentations.Select(p => p.Path)
            .Should().Equal(paths[1], paths[2], paths[0]);
        (await h.Commands.ReorderLibraryPresentationAsync(library.Id, "missing.cpres", 0, default)).Error.Should().Be(SidebarCommandError.NotFound);
    }

    [Fact]
    public async Task LIB_005_delete_library_deletes_its_presentations_and_removes_them_from_playlists()
    {
        var h = await NewAsync();
        var path = h.WritePresentation("Doomed");
        var library = await h.AddLibraryAsync("Songs", path);
        var playlist = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Set", default));
        h.Playlist(playlist).Items.Add(PresentationRefDto.CreatePresentationOccurrence(path, "Doomed", DateTime.UtcNow.ToString("O")));
        await h.Catalog.SaveAsync();
        var absolute = h.Paths.Object.ResolvePresentationPath(path);

        var result = await h.Commands.DeleteLibraryAsync(library.Id, default);

        result.Success.Should().BeTrue();
        Directory.Exists(absolute).Should().BeFalse("the graph-safe delete removes the owned presentation");
        var reloaded = await h.ReloadAsync();
        reloaded.Libraries.Should().NotContain(l => l.Id == library.Id);
        reloaded.Playlists.Single(p => p.Id == playlist).Items.Should().BeEmpty();
        (await h.Commands.DeleteLibraryAsync(library.Id, default)).Error.Should().Be(SidebarCommandError.NotFound);
    }

    // Folders

    [Fact]
    public async Task LIB_055_create_folder_persists_in_catalog_folders()
    {
        var h = await NewAsync();

        var root = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, null, default));
        var other = SidebarHarness.Id(await h.Commands.CreateFolderAsync("", null, default));
        var nested = SidebarHarness.Id(await h.Commands.CreateFolderAsync(root, "  Kids ", default));

        var folders = (await h.ReloadAsync()).Folders;
        folders.Single(f => f.Id == root).Name.Should().Be("New Folder");
        folders.Single(f => f.Id == other).Name.Should().Be("New Folder 2");
        folders.Single(f => f.Id == nested).Should().Match<PlaylistFolderDto>(f => f.Name == "Kids" && f.ParentFolderId == root);
    }

    [Fact]
    public async Task Create_folder_with_an_unknown_parent_fails_and_changes_nothing()
    {
        var h = await NewAsync();
        var before = DiskSnapshot(h);

        var result = await h.Commands.CreateFolderAsync("ghost", "X", default);

        result.Error.Should().Be(SidebarCommandError.NotFound);
        DiskSnapshot(h).Should().Be(before);
    }

    [Fact]
    public async Task LIB_045_rename_folder_checks_siblings_only()
    {
        var h = await NewAsync();
        var a = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "Services", default));
        var b = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "Events", default));
        var nested = SidebarHarness.Id(await h.Commands.CreateFolderAsync(a, "Events", default));

        (await h.Commands.RenameFolderAsync(b, "services", default)).Success.Should().BeTrue();
        h.Catalog.Catalog.Folders.Single(f => f.Id == b).Name.Should().Be("services_2");
        (await h.Commands.RenameFolderAsync(nested, " ", default)).Error.Should().Be(SidebarCommandError.NameEmpty);
        (await h.Commands.RenameFolderAsync("nope", "X", default)).Error.Should().Be(SidebarCommandError.NotFound);
    }

    [Fact]
    public async Task LIB_060_move_folder_into_itself_or_a_descendant_returns_CycleDetected()
    {
        var h = await NewAsync();
        var a = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "A", default));
        var b = SidebarHarness.Id(await h.Commands.CreateFolderAsync(a, "B", default));
        var c = SidebarHarness.Id(await h.Commands.CreateFolderAsync(b, "C", default));
        var d = SidebarHarness.Id(await h.Commands.CreateFolderAsync(c, "D", default));
        var before = DiskSnapshot(h);
        h.Events.Clear();

        (await h.Commands.MoveFolderAsync(a, a, 0, default)).Error.Should().Be(SidebarCommandError.CycleDetected);
        (await h.Commands.MoveFolderAsync(a, b, 0, default)).Error.Should().Be(SidebarCommandError.CycleDetected);
        (await h.Commands.MoveFolderAsync(a, d, 0, default)).Error.Should().Be(SidebarCommandError.CycleDetected, "deep descendants count");
        (await h.Commands.MoveFolderAsync(b, d, 0, default)).Error.Should().Be(SidebarCommandError.CycleDetected);

        DiskSnapshot(h).Should().Be(before, "a rejected move writes nothing");
        h.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task LIB_060_move_folder_to_a_new_parent_or_the_root_and_to_an_insertion_index()
    {
        var h = await NewAsync();
        var a = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "A", default));
        var b = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "B", default));
        var c = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "C", default));

        await h.Commands.MoveFolderAsync(a, null, 3, default);
        RootOrder(h).Should().Equal("B", "C", "A");
        await h.Commands.MoveFolderAsync(c, null, 0, default);
        RootOrder(h).Should().Equal("C", "B", "A");
        await h.Commands.MoveFolderAsync(c, b, 0, default);
        RootOrder(h).Should().Equal("B", "A");
        ChildrenOf(h, b).Should().Equal("C");
        await h.Commands.MoveFolderAsync(c, null, 1, default);
        RootOrder(h).Should().Equal("B", "C", "A");
        (await h.Commands.MoveFolderAsync(a, "ghost", 0, default)).Error.Should().Be(SidebarCommandError.NotFound);
        (await h.Commands.MoveFolderAsync("ghost", null, 0, default)).Error.Should().Be(SidebarCommandError.NotFound);

        (await h.ReloadAsync()).Folders.Single(f => f.Id == c).ParentFolderId.Should().BeNull();
    }

    [Fact]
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

        result.Success.Should().BeTrue();
        var reloaded = await h.ReloadAsync();
        reloaded.Folders.Select(f => f.Id).Should().Equal(keepFolder);
        reloaded.Playlists.Select(p => p.Id).Should().Equal(safe);
        Directory.Exists(h.Paths.Object.ResolvePresentationPath(path)).Should().BeTrue("a folder delete never deletes a presentation file");
        reloaded.Libraries.Single(l => l.Id == library.Id).Presentations.Should().ContainSingle(p => p.Path == path);
        (await h.Commands.DeleteFolderAsync(outer, default)).Error.Should().Be(SidebarCommandError.NotFound);
    }

    [Fact]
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
        catalog.Folders.Should().HaveCount(4);
        catalog.Folders.Select(f => f.Id).Should().OnlyHaveUniqueItems();
        var copy = catalog.Folders.Single(f => f.Id == copyId);
        copy.Name.Should().Be("Outer Copy");
        copy.ParentFolderId.Should().BeNull();
        var copyInner = catalog.Folders.Single(f => f.ParentFolderId == copyId);
        copyInner.Id.Should().NotBe(inner);
        copyInner.Name.Should().Be("Inner");
        var copiedPlaylist = catalog.Playlists.Single(p => p.FolderId == copyInner.Id);
        copiedPlaylist.Id.Should().NotBe(playlist);
        copiedPlaylist.Items.Select(i => i.ItemId).Should().NotIntersectWith(originalItemIds);
        copiedPlaylist.Items.Select(i => i.ItemId).Should().OnlyHaveUniqueItems();
        copiedPlaylist.Items.Select(i => i.ItemKind).Should().Equal(PlaylistItemKind.Header, PlaylistItemKind.PresentationReference);
        copiedPlaylist.Items[1].Should().Match<PresentationRefDto>(i => i.Path == path && i.ArrangementId == "short");
        catalog.Playlists.Single(p => p.Id == playlist).FolderId.Should().Be(inner, "the original is unchanged");
        (await h.Commands.DuplicateFolderAsync("nope", default)).Error.Should().Be(SidebarCommandError.NotFound);
    }

    // Playlists

    [Fact]
    public async Task LIB_056_create_playlist_in_a_folder_or_at_the_root_with_unique_default_names()
    {
        var h = await NewAsync();
        var folder = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "Services", default));

        var a = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, null, default));
        var b = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(folder, "", default));
        var c = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(folder, "Sunday", default));
        var d = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(folder, "sunday", default));

        var playlists = (await h.ReloadAsync()).Playlists;
        playlists.Single(p => p.Id == a).Should().Match<PlaylistDto>(p => p.Name == "New Playlist" && p.FolderId == null);
        playlists.Single(p => p.Id == b).Should().Match<PlaylistDto>(p => p.Name == "New Playlist 2" && p.FolderId == folder);
        playlists.Single(p => p.Id == c).Name.Should().Be("Sunday");
        playlists.Single(p => p.Id == d).Name.Should().Be("sunday_2");
        (await h.Commands.CreatePlaylistAsync("ghost", "X", default)).Error.Should().Be(SidebarCommandError.NotFound);
    }

    [Fact]
    public async Task Rename_and_delete_playlist_report_their_failures()
    {
        var h = await NewAsync();
        var id = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Old", default));
        var before = DiskSnapshot(h);

        (await h.Commands.RenamePlaylistAsync(id, "", default)).Error.Should().Be(SidebarCommandError.NameEmpty);
        (await h.Commands.RenamePlaylistAsync("nope", "X", default)).Error.Should().Be(SidebarCommandError.NotFound);
        (await h.Commands.DeletePlaylistAsync("nope", default)).Error.Should().Be(SidebarCommandError.NotFound);
        DiskSnapshot(h).Should().Be(before);

        (await h.Commands.RenamePlaylistAsync(id, "New", default)).Success.Should().BeTrue();
        h.Playlist(id).Name.Should().Be("New");
    }

    [Fact]
    public async Task LIB_CON_003_delete_playlist_never_deletes_library_presentations()
    {
        var h = await NewAsync();
        var path = h.WritePresentation("Keeper");
        await h.AddLibraryAsync("Songs", path);
        var id = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Set", default));
        h.Playlist(id).Items.Add(PresentationRefDto.CreatePresentationOccurrence(path, "Keeper", DateTime.UtcNow.ToString("O")));
        await h.Catalog.SaveAsync();

        (await h.Commands.DeletePlaylistAsync(id, default)).Success.Should().BeTrue();

        Directory.Exists(h.Paths.Object.ResolvePresentationPath(path)).Should().BeTrue();
        (await h.ReloadAsync()).Playlists.Should().BeEmpty();
    }

    [Fact]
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
        copy.Name.Should().Be("Set Copy");
        copy.FolderId.Should().Be(folder);
        copy.IsTemplate.Should().BeFalse();
        copy.Items.Select(i => i.ItemId).Should().NotIntersectWith(original.Items.Select(i => i.ItemId));
        copy.Items[0].Should().Match<PresentationRefDto>(i => i.Path == path && i.ArrangementId == "acoustic" && i.DestinationLayerId == "Announcements" && i.Notes == "slow");
        copy.Items[1].Hidden.Should().BeTrue();
        catalog.Playlists.IndexOf(catalog.Playlists.Single(p => p.Id == copyId)).Should().Be(catalog.Playlists.IndexOf(original) + 1);
        (await h.Commands.DuplicatePlaylistAsync("nope", default)).Error.Should().Be(SidebarCommandError.NotFound);
    }

    [Fact]
    public async Task LIB_060_move_playlist_between_folders_and_to_an_insertion_index()
    {
        var h = await NewAsync();
        var folder = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "F", default));
        var p1 = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "P1", default));
        var p2 = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "P2", default));
        var p3 = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "P3", default));

        await h.Commands.MovePlaylistAsync(p1, null, 3, default);
        RootOrder(h).Should().Equal("F", "P2", "P3", "P1");
        await h.Commands.MovePlaylistAsync(p3, null, 0, default);
        RootOrder(h).Should().Equal("F", "P3", "P2", "P1");
        await h.Commands.MovePlaylistAsync(p2, folder, 0, default);
        ChildrenOf(h, folder).Should().Equal("P2");
        await h.Commands.MovePlaylistAsync(p1, folder, 0, default);
        ChildrenOf(h, folder).Should().Equal("P1", "P2");
        await h.Commands.MovePlaylistAsync(p1, null, 0, default);
        h.Playlist(p1).FolderId.Should().BeNull();
        (await h.Commands.MovePlaylistAsync(p1, "ghost", 0, default)).Error.Should().Be(SidebarCommandError.NotFound);
        (await h.Commands.MovePlaylistAsync("ghost", null, 0, default)).Error.Should().Be(SidebarCommandError.NotFound);

        (await h.ReloadAsync()).Playlists.Single(p => p.Id == p2).FolderId.Should().Be(folder);
    }

    [Fact]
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
        templatePlaylist.IsTemplate.Should().BeTrue();
        templatePlaylist.Name.Should().Be("Weekly Template");
        TemplateShape(templatePlaylist).Should().Be(templateBefore, "creating from a template does not change it");
        var fresh = catalog.Playlists.Single(p => p.Id == created);
        fresh.IsTemplate.Should().BeFalse();
        fresh.FolderId.Should().Be(folder);
        fresh.Name.Should().Be("New Playlist");
        fresh.Items.Select(i => (i.ItemKind, i.Label)).Should().Equal(
            (PlaylistItemKind.Header, (string?)"Worship"),
            (PlaylistItemKind.Placeholder, "Message"),
            (PlaylistItemKind.Cue, "Lights"));
        var allIds = catalog.Playlists.Where(p => p.Id != created).SelectMany(p => p.Items).Select(i => i.ItemId);
        fresh.Items.Select(i => i.ItemId).Should().NotIntersectWith(allIds);
        catalog.Playlists.Single(p => p.Id == weekly).IsTemplate.Should().BeFalse("the source playlist is unchanged");
        SidebarProjection.BuildOutline(catalog).PlaylistRoots.SelectMany(n => new[] { n }.Concat(n.Children)).Should().NotContain(n => n.Id == template);
    }

    [Fact]
    public async Task Template_commands_report_invalid_targets_and_blank_names_without_changing_anything()
    {
        var h = await NewAsync();
        var weekly = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Weekly", default));
        var before = DiskSnapshot(h);

        (await h.Commands.SavePlaylistAsTemplateAsync(weekly, " ", default)).Error.Should().Be(SidebarCommandError.NameEmpty);
        (await h.Commands.SavePlaylistAsTemplateAsync("nope", "T", default)).Error.Should().Be(SidebarCommandError.NotFound);
        (await h.Commands.CreatePlaylistFromTemplateAsync("nope", null, null, default)).Error.Should().Be(SidebarCommandError.NotFound);
        (await h.Commands.CreatePlaylistFromTemplateAsync(weekly, null, null, default)).Error.Should().Be(SidebarCommandError.InvalidTarget);
        var template = SidebarHarness.Id(await h.Commands.SavePlaylistAsTemplateAsync(weekly, "T", default));
        before = DiskSnapshot(h);
        (await h.Commands.CreatePlaylistFromTemplateAsync(template, "ghost", null, default)).Error.Should().Be(SidebarCommandError.NotFound);

        DiskSnapshot(h).Should().Be(before);
    }

    [Fact]
    public async Task Every_successful_command_publishes_one_change_with_the_sidebar_source_and_a_failure_publishes_none()
    {
        var h = await NewAsync();
        h.Events.Clear();

        var id = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Set", default));
        h.Events.Should().Contain(e => e.Source == SidebarCatalogCommands.ChangeSource && e.Kind == ChurchPresenter.Models.Content.ContentChangeKind.CatalogRefreshed && e.SubjectId == id);
        SidebarCatalogCommands.ChangeSource.Should().Be("SidebarCatalogCommands");

        h.Events.Clear();
        await h.Commands.RenamePlaylistAsync("nope", "X", default);
        h.Events.Where(e => e.Source == SidebarCatalogCommands.ChangeSource).Should().BeEmpty();
    }

    [Fact]
    public async Task Concurrent_commands_do_not_interleave_their_saves()
    {
        var h = await NewAsync();
        var id = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Set", default));

        var results = await Task.WhenAll(Enumerable.Range(0, 24).Select(i => h.Commands.AddCueAsync(id, $"Cue {i}", null, default)));

        results.Should().OnlyContain(r => r.Success);
        var items = (await h.ReloadAsync()).Playlists.Single().Items;
        items.Should().HaveCount(24);
        items.Select(i => i.ItemId).Should().OnlyHaveUniqueItems();
        items.Select(i => i.Label).Should().BeEquivalentTo(Enumerable.Range(0, 24).Select(i => $"Cue {i}"));
    }
}
