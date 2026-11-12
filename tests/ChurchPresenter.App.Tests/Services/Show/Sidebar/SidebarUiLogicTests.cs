using ChurchPresenter.Backend.Content;
using ChurchPresenter.Models.Show.Sidebar;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Show.Sidebar;

/// <summary>Tests for the WinUI-free sidebar helpers (LIB-060, LIB-062, LIB-067, LIB-069, LIB-070, LIB-072, LIB-075).</summary>
public sealed class SidebarUiLogicTests
{
    private sealed class Vm(string key) { public string Key { get; } = key; public string Text { get; set; } = ""; }

    private static SidebarSyncStats Sync(List<Vm> target, params string[] keys) =>
        SidebarListSync.Sync(target, keys, k => k, v => v.Key, (k, _) => new Vm(k), (v, k, _) => v.Text = k);

    [Fact]
    public void LIB_075_sync_keeps_surviving_instances_and_never_clears()
    {
        var a = new Vm("a"); var b = new Vm("b"); var c = new Vm("c");
        var target = new List<Vm> { a, b, c };

        var stats = Sync(target, "c", "a", "d");

        target.Select(v => v.Key).Should().Equal("c", "a", "d");
        target[0].Should().BeSameAs(c);
        target[1].Should().BeSameAs(a);
        stats.Removed.Should().Be(1);
        stats.Inserted.Should().Be(1);
    }

    [Fact]
    public void LIB_075_sync_uses_the_move_callback_for_a_reorder()
    {
        var target = new List<Vm> { new("a"), new("b"), new("c") };
        var moves = new List<(int, int)>();
        SidebarListSync.Sync(target, new[] { "c", "a", "b" }, k => k, v => v.Key, (k, _) => new Vm(k), (_, _, _) => { },
            (from, to) => { moves.Add((from, to)); var v = target[from]; target.RemoveAt(from); target.Insert(to, v); });

        moves.Should().NotBeEmpty();
        target.Select(v => v.Key).Should().Equal("c", "a", "b");
    }

    [Fact]
    public void Selection_click_ctrl_shift_range_anchor_all_and_clear()
    {
        var m = new SidebarSelectionModel();
        m.SetOrder(new[] { "1", "2", "3", "4", "5" });

        m.Click("2");
        m.SelectedIds.Should().Equal("2");
        m.CtrlClick("4");
        m.SelectedIds.Should().Equal("2", "4");
        m.CtrlClick("2");
        m.SelectedIds.Should().Equal("4");
        m.Click("2");
        m.ShiftClick("5");
        m.SelectedIds.Should().Equal("2", "3", "4", "5");
        m.Anchor.Should().Be("2");
        m.ShiftClick("1");
        m.SelectedIds.Should().Equal("1", "2");
        m.SelectAll();
        m.Count.Should().Be(5);
        m.Clear();
        m.Count.Should().Be(0);
        m.Anchor.Should().BeNull();
    }

    [Fact]
    public void Selection_move_and_reconcile_after_refresh()
    {
        var m = new SidebarSelectionModel();
        m.SetOrder(new[] { "1", "2", "3" });
        m.Click("2");
        m.Move(1, extend: false);
        m.SelectedIds.Should().Equal("3");
        m.Move(1, extend: false);
        m.SelectedIds.Should().Equal("3");
        m.Move(-1, extend: true);
        m.SelectedIds.Should().Equal("2", "3");
        m.SetOrder(new[] { "1", "3" });
        m.SelectedIds.Should().Equal("3");
    }

    [Fact]
    public void LIB_062_and_072_header_text()
    {
        var lib = new SidebarSourceRef(SidebarSourceKind.Library, "l");
        var pl = new SidebarSourceRef(SidebarSourceKind.Playlist, "p");
        SidebarHeaderText.Format(new SidebarItemsSnapshot(lib, Array.Empty<SidebarItemRow>(), 72, 0, 72), false).Should().Be("72 ITEMS");
        SidebarHeaderText.Format(new SidebarItemsSnapshot(pl, Array.Empty<SidebarItemRow>(), 19, 24, 19), false).Should().Be("19 ITEMS • 24 MINUTES");
        SidebarHeaderText.Format(new SidebarItemsSnapshot(pl, Array.Empty<SidebarItemRow>(), 19, 0, 19), false).Should().Be("19 ITEMS");
        SidebarHeaderText.Format(new SidebarItemsSnapshot(pl, Array.Empty<SidebarItemRow>(), 19, 24, 3), true).Should().Be("3 OF 19 ITEMS");
    }

    [Fact]
    public void LIB_062_header_text_uses_the_singular_for_exactly_one()
    {
        var pl = new SidebarSourceRef(SidebarSourceKind.Playlist, "p");
        var lib = new SidebarSourceRef(SidebarSourceKind.Library, "l");
        SidebarHeaderText.Format(new SidebarItemsSnapshot(lib, Array.Empty<SidebarItemRow>(), 1, 0, 1), false).Should().Be("1 ITEM");
        SidebarHeaderText.Format(new SidebarItemsSnapshot(lib, Array.Empty<SidebarItemRow>(), 0, 0, 0), false).Should().Be("0 ITEMS");
        SidebarHeaderText.Format(new SidebarItemsSnapshot(pl, Array.Empty<SidebarItemRow>(), 1, 1, 1), false).Should().Be("1 ITEM • 1 MINUTE");
        SidebarHeaderText.Format(new SidebarItemsSnapshot(pl, Array.Empty<SidebarItemRow>(), 2, 1, 2), false).Should().Be("2 ITEMS • 1 MINUTE");
        SidebarHeaderText.Format(new SidebarItemsSnapshot(pl, Array.Empty<SidebarItemRow>(), 5, 0, 1), true).Should().Be("1 OF 5 ITEMS");
        SidebarHeaderText.Format(new SidebarItemsSnapshot(pl, Array.Empty<SidebarItemRow>(), 1, 0, 1), true).Should().Be("1 OF 1 ITEM");
    }

    [Theory]
    [InlineData("Old", "  ", null)]
    [InlineData("Old", "Old", null)]
    [InlineData("Old", " New ", "New")]
    public void LIB_068_rename_rule(string old, string entered, string? expected) =>
        SidebarHeaderText.NormalizeRename(old, entered).Should().Be(expected);

    [Fact]
    public void LIB_069_insert_index_from_pointer_uses_row_halves()
    {
        var rows = new[] { (0d, 30d), (30d, 30d), (60d, 30d) };
        SidebarInsertMath.InsertIndexFromPointer(5, rows).Should().Be(0);
        SidebarInsertMath.InsertIndexFromPointer(20, rows).Should().Be(1);
        SidebarInsertMath.InsertIndexFromPointer(50, rows).Should().Be(2);
        SidebarInsertMath.InsertIndexFromPointer(500, rows).Should().Be(3);
    }

    [Fact]
    public void LIB_069_multi_row_library_reorder_plan_keeps_order()
    {
        var order = new[] { "a", "b", "c", "d", "e" };
        var plan = SidebarInsertMath.PlanSequentialMoves(order, new[] { "b", "d" }, 0);
        plan.Should().Equal(("b", 0), ("d", 1));

        var plan2 = SidebarInsertMath.PlanSequentialMoves(order, new[] { "a", "b" }, 5);
        var list = order.ToList();
        foreach (var (id, at) in plan2)
        {
            var cur = list.IndexOf(id); list.RemoveAt(cur); list.Insert(at > cur ? at - 1 : at, id);
        }

        list.Should().Equal("c", "d", "e", "a", "b");
    }

    [Fact]
    public void LIB_069_no_op_move_is_detected()
    {
        var order = new[] { "a", "b", "c" };
        SidebarInsertMath.IsNoOpMove(order, new[] { "b" }, 1).Should().BeTrue();
        SidebarInsertMath.IsNoOpMove(order, new[] { "b" }, 2).Should().BeTrue();
        SidebarInsertMath.IsNoOpMove(order, new[] { "b" }, 0).Should().BeFalse();
    }

    private static SidebarOutlineSnapshot Outline() => new(
        new[] { new SidebarOutlineNode(SidebarOutlineNodeKind.Library, "L1", "Lib 1", Array.Empty<SidebarOutlineNode>()),
                new SidebarOutlineNode(SidebarOutlineNodeKind.Library, "L2", "Lib 2", Array.Empty<SidebarOutlineNode>()) },
        new[]
        {
            new SidebarOutlineNode(SidebarOutlineNodeKind.Folder, "F1", "Folder", new[]
            {
                new SidebarOutlineNode(SidebarOutlineNodeKind.Folder, "F2", "Sub", Array.Empty<SidebarOutlineNode>()),
                new SidebarOutlineNode(SidebarOutlineNodeKind.Playlist, "P1", "Plan A", Array.Empty<SidebarOutlineNode>()),
            }),
            new SidebarOutlineNode(SidebarOutlineNodeKind.Playlist, "P2", "Plan B", Array.Empty<SidebarOutlineNode>()),
        });

    private static SidebarDropDecision Eval(SidebarDragPayload p, SidebarDropTarget t, SidebarSourceRef? active = null, bool ctrl = false, bool filter = false) =>
        SidebarDropRules.Evaluate(p, t, Outline(), active, ctrl, filter);

    [Fact]
    public void LIB_060_folder_cannot_drop_into_itself_or_a_descendant()
    {
        var folder = new SidebarDragPayload(SidebarDragKind.OutlineNode, NodeKind: SidebarOutlineNodeKind.Folder, NodeId: "F1");
        Eval(folder, new SidebarDropTarget(SidebarDropArea.OutlineFolder, "F2", "Sub")).IsAllowed.Should().BeFalse();
        Eval(folder, new SidebarDropTarget(SidebarDropArea.OutlineFolder, "F1", "Folder")).IsAllowed.Should().BeFalse();
        Eval(folder, new SidebarDropTarget(SidebarDropArea.OutlineFolder, "F2", "Sub")).Caption.Should().Be("Not allowed");
    }

    [Fact]
    public void LIB_060_playlist_drops_into_a_folder_and_library_reorders()
    {
        var playlist = new SidebarDragPayload(SidebarDragKind.OutlineNode, NodeKind: SidebarOutlineNodeKind.Playlist, NodeId: "P2");
        Eval(playlist, new SidebarDropTarget(SidebarDropArea.OutlineFolder, "F1", "Folder")).Caption.Should().Be("Move to Folder");
        var lib = new SidebarDragPayload(SidebarDragKind.OutlineNode, NodeKind: SidebarOutlineNodeKind.Library, NodeId: "L1");
        Eval(lib, new SidebarDropTarget(SidebarDropArea.OutlineLibrary, "L2", "Lib 2", SidebarDropPosition.After)).Operation.Should().Be(SidebarDropOperation.Reorder);
        Eval(lib, new SidebarDropTarget(SidebarDropArea.OutlineFolder, "F1", "Folder")).IsAllowed.Should().BeFalse();
    }

    [Fact]
    public void LIB_060_rows_move_copy_add_and_captions()
    {
        var rows = new SidebarDragPayload(SidebarDragKind.ItemRows, new SidebarSourceRef(SidebarSourceKind.Library, "L1"),
            new[] { PlaylistItemKind.PresentationReference });
        Eval(rows, new SidebarDropTarget(SidebarDropArea.OutlineLibrary, "L2", "Lib 2")).Caption.Should().Be("Move to Lib 2");
        Eval(rows, new SidebarDropTarget(SidebarDropArea.OutlineLibrary, "L2", "Lib 2"), ctrl: true).Caption.Should().Be("Copy to Lib 2");
        Eval(rows, new SidebarDropTarget(SidebarDropArea.OutlineLibrary, "L1", "Lib 1")).IsAllowed.Should().BeFalse();
        Eval(rows, new SidebarDropTarget(SidebarDropArea.OutlinePlaylist, "P1", "Plan A")).Caption.Should().Be("Add to Plan A");
    }

    [Fact]
    public void LIB_072_reorder_is_off_while_filtering_and_headers_do_not_drop_on_libraries()
    {
        var src = new SidebarSourceRef(SidebarSourceKind.Playlist, "P1");
        var rows = new SidebarDragPayload(SidebarDragKind.ItemRows, src, new[] { PlaylistItemKind.PresentationReference });
        Eval(rows, new SidebarDropTarget(SidebarDropArea.ItemsList), src).IsAllowed.Should().BeTrue();
        Eval(rows, new SidebarDropTarget(SidebarDropArea.ItemsList), src, filter: true).IsAllowed.Should().BeFalse();
        var headers = new SidebarDragPayload(SidebarDragKind.ItemRows, src, new[] { PlaylistItemKind.Header });
        Eval(headers, new SidebarDropTarget(SidebarDropArea.OutlineLibrary, "L1", "Lib 1")).IsAllowed.Should().BeFalse();
    }

    [Fact]
    public void LIB_047_and_050_placeholder_link_and_file_drops()
    {
        var src = new SidebarSourceRef(SidebarSourceKind.Playlist, "P1");
        var one = new SidebarDragPayload(SidebarDragKind.ItemRows, src, new[] { PlaylistItemKind.PresentationReference });
        Eval(one, new SidebarDropTarget(SidebarDropArea.ItemsPlaceholderRow, "x", "Hymn")).Operation.Should().Be(SidebarDropOperation.Link);
        var files = new SidebarDragPayload(SidebarDragKind.ExternalFiles, HasPresentationFiles: true);
        Eval(files, new SidebarDropTarget(SidebarDropArea.OutlineLibrary, "L1", "Lib 1")).Operation.Should().Be(SidebarDropOperation.Import);
        var media = new SidebarDragPayload(SidebarDragKind.ExternalFiles, HasMediaFiles: true);
        Eval(media, new SidebarDropTarget(SidebarDropArea.ItemsList), src).IsAllowed.Should().BeTrue();
        Eval(media, new SidebarDropTarget(SidebarDropArea.ItemsList), new SidebarSourceRef(SidebarSourceKind.Library, "L1")).IsAllowed.Should().BeFalse();
    }

    [Fact]
    public void LIB_060_outline_move_math_counts_only_siblings_of_the_same_kind()
    {
        var o = Outline();
        // Playlist P2 dropped before folder F1: playlists go after folders, so index 0 among playlists.
        SidebarOutlineQueries.ResolveMove(o, SidebarOutlineNodeKind.Playlist, new SidebarDropTarget(SidebarDropArea.OutlineFolder, "F1", "Folder", SidebarDropPosition.Before))
            .Should().Be(new SidebarOutlineMove(null, 0));
        // Playlist P2 into folder F1: F1 holds one playlist.
        SidebarOutlineQueries.ResolveMove(o, SidebarOutlineNodeKind.Playlist, new SidebarDropTarget(SidebarDropArea.OutlineFolder, "F1", "Folder", SidebarDropPosition.Into))
            .Should().Be(new SidebarOutlineMove("F1", 1));
        // Playlist after P1 (inside F1).
        SidebarOutlineQueries.ResolveMove(o, SidebarOutlineNodeKind.Playlist, new SidebarDropTarget(SidebarDropArea.OutlinePlaylist, "P1", "Plan A", SidebarDropPosition.After))
            .Should().Be(new SidebarOutlineMove("F1", 1));
        // Folder next to a root playlist goes to the end of the folders.
        SidebarOutlineQueries.ResolveMove(o, SidebarOutlineNodeKind.Folder, new SidebarDropTarget(SidebarDropArea.OutlinePlaylist, "P2", "Plan B", SidebarDropPosition.Before))
            .Should().Be(new SidebarOutlineMove(null, 1));
        SidebarOutlineQueries.LibraryInsertIndex(o, "L2", SidebarDropPosition.Before).Should().Be(1);
        SidebarOutlineQueries.LibraryInsertIndex(o, "L2", SidebarDropPosition.After).Should().Be(2);
        SidebarOutlineQueries.CountPlaylistsInside(o, "F1").Should().Be(1);
    }

    [Fact]
    public void LIB_070_row_menu_model_per_kind_and_intersection()
    {
        SidebarRowMenuModel.CommandsFor(true, PlaylistItemKind.PresentationReference).Should().StartWith(new[] { SidebarRowCommand.AddTo, SidebarRowCommand.MoveTo });
        SidebarRowMenuModel.CommandsFor(false, PlaylistItemKind.Header).Should().Contain(SidebarRowCommand.ChangeColor);
        SidebarRowMenuModel.CommandsFor(false, PlaylistItemKind.Cue).Should().Contain(SidebarRowCommand.RemoveAction);
        SidebarRowMenuModel.CommandsFor(false, PlaylistItemKind.Placeholder).Should().Contain(SidebarRowCommand.LinkPresentation);
        SidebarRowMenuModel.CommandsFor(false, PlaylistItemKind.PresentationReference).Should().NotContain(SidebarRowCommand.Rename);

        var mixed = SidebarRowMenuModel.CommonCommands(false, new[] { PlaylistItemKind.Header, PlaylistItemKind.Cue });
        mixed.Should().Contain(new[] { SidebarRowCommand.ToggleHidden, SidebarRowCommand.AddAction, SidebarRowCommand.Delete });
        mixed.Should().NotContain(SidebarRowCommand.ChangeColor);
        SidebarRowMenuModel.CommonCommands(false, Array.Empty<PlaylistItemKind>()).Should().BeEmpty();
        SidebarRowMenuModel.IsSingleRowOnly(SidebarRowCommand.Rename).Should().BeTrue();
        SidebarRowMenuModel.IsSingleRowOnly(SidebarRowCommand.Delete).Should().BeFalse();
    }

    [Fact]
    public void Add_action_catalog_offers_clear_and_skips_empty_groups()
    {
        var groups = SidebarActionCatalog.Build(new ShowControlsSnapshot());
        groups.Select(g => g.Title).Should().Equal("Clear");
        groups[0].Choices.Select(c => c.Create().Type).Should().Contain(new[] { "clearPresentation", "clearAll" });

        var withTimer = SidebarActionCatalog.Build(new ShowControlsSnapshot { Timers = new[] { new ShowTimerPanelItem { Id = "t1", Name = "Service" } } });
        withTimer.Select(g => g.Title).Should().Contain("Timer");
        withTimer.First(g => g.Title == "Timer").Choices.First().Create().Value.Should().Be("t1");
    }

    [Fact]
    public void LIB_074_live_owners_come_from_the_live_path_not_selection()
    {
        var catalog = new CatalogDto();
        var lib = new LibraryDto { Id = "L1", Name = "L" };
        lib.Presentations.Add(new PresentationRefDto { Path = "A/song.cpres" });
        catalog.Libraries.Add(lib);
        var pl = new PlaylistDto { Id = "P1", Name = "P" };
        pl.Items.Add(PresentationRefDto.CreatePresentationOccurrence("A/song.cpres", "song", ""));
        catalog.Playlists.Add(pl);

        var owners = SidebarLiveMarker.Resolve(catalog, "a/SONG.cpres", p => p.ToLowerInvariant());
        owners.LibraryIds.Should().Contain("L1");
        owners.PlaylistIds.Should().Contain("P1");
        SidebarLiveMarker.Resolve(catalog, null, p => p).LibraryIds.Should().BeEmpty();
    }

    [Fact]
    public void LIB_005_library_delete_impact_counts_presentations_and_occurrences()
    {
        var catalog = new CatalogDto();
        var lib = new LibraryDto { Id = "L1", Name = "Songs" };
        lib.Presentations.Add(new PresentationRefDto { Path = "a" });
        lib.Presentations.Add(new PresentationRefDto { Path = "b" });
        catalog.Libraries.Add(lib);
        var pl = new PlaylistDto { Id = "P1", Name = "Sunday" };
        pl.Items.Add(PresentationRefDto.CreatePresentationOccurrence("a", "a", ""));
        pl.Items.Add(PresentationRefDto.CreatePresentationOccurrence("a", "a", ""));
        catalog.Playlists.Add(pl);

        var impact = SidebarDeleteImpact.ForLibrary(catalog, "L1", p => p);
        impact.PresentationCount.Should().Be(2);
        impact.PlaylistOccurrences.Should().Equal(("Sunday", 2));
        impact.ToMessage("Songs").Should().Contain("2 presentation").And.Contain("Sunday (2)").And.Contain("cannot be undone");
    }

    [Fact]
    public async Task LIB_064_path_cache_answers_at_once_then_reports_a_missing_file()
    {
        var gate = new TaskCompletionSource();
        var cache = new SidebarPathExistenceCache(_ => false);
        cache.Changed += (_, _) => gate.TrySetResult();

        cache.Exists("x").Should().BeTrue("a first answer must not block on disk");
        await gate.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cache.Exists("x").Should().BeFalse();
    }

    [Fact]
    public void Target_choices_group_playlists_by_folder_path()
    {
        var list = SidebarTargetChoices.Playlists(Outline());
        list.Should().Contain(new SidebarPlaylistChoice(null, "P2", "Plan B"));
        list.Should().Contain(new SidebarPlaylistChoice("Folder", "P1", "Plan A"));
    }

    [Theory]
    [InlineData(SidebarCommandError.InvalidUrl, "stream address")]
    [InlineData(SidebarCommandError.CycleDetected, "folder")]
    [InlineData(SidebarCommandError.DispatchFailed, "output")]
    public void Error_text_is_plain_language(SidebarCommandError error, string fragment) =>
        SidebarErrorText.Describe("Could not do it", error).Should().Contain(fragment).And.StartWith("Could not do it.");
}
