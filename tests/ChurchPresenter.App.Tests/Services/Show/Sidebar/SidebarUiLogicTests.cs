using ChurchPresenter.Backend.Content;
using ChurchPresenter.Models.Show.Sidebar;

namespace ChurchPresenter.App.Tests.Services.Show.Sidebar;

/// <summary>Tests for the WinUI-free sidebar helpers (LIB-060, LIB-062, LIB-067, LIB-069, LIB-070, LIB-072, LIB-075).</summary>
[TestClass]
public sealed class SidebarUiLogicTests
{
    private sealed class Vm(string key) { public string Key { get; } = key; public string Text { get; set; } = ""; }

    private static SidebarSyncStats Sync(List<Vm> target, params string[] keys) =>
        SidebarListSync.Sync(target, keys, k => k, v => v.Key, (k, _) => new Vm(k), (v, k, _) => v.Text = k);

    [TestMethod]
    public void LIB_075_sync_keeps_surviving_instances_and_never_clears()
    {
        var a = new Vm("a"); var b = new Vm("b"); var c = new Vm("c");
        var target = new List<Vm> { a, b, c };

        var stats = Sync(target, "c", "a", "d");

        Assert.AreSequenceEqual(new string[] { "c", "a", "d" }, target.Select(v => v.Key));
        Assert.AreSame(c, target[0]);
        Assert.AreSame(a, target[1]);
        Assert.AreEqual(1, stats.Removed);
        Assert.AreEqual(1, stats.Inserted);
    }

    [TestMethod]
    public void LIB_075_sync_uses_the_move_callback_for_a_reorder()
    {
        var target = new List<Vm> { new("a"), new("b"), new("c") };
        var moves = new List<(int, int)>();
        SidebarListSync.Sync(target, new[] { "c", "a", "b" }, k => k, v => v.Key, (k, _) => new Vm(k), (_, _, _) => { },
            (from, to) => { moves.Add((from, to)); var v = target[from]; target.RemoveAt(from); target.Insert(to, v); });

        Assert.IsNotEmpty(moves);
        Assert.AreSequenceEqual(new string[] { "c", "a", "b" }, target.Select(v => v.Key));
    }

    [TestMethod]
    public void Selection_click_ctrl_shift_range_anchor_all_and_clear()
    {
        var m = new SidebarSelectionModel();
        m.SetOrder(new[] { "1", "2", "3", "4", "5" });

        m.Click("2");
        Assert.AreSequenceEqual(new string[] { "2" }, m.SelectedIds);
        m.CtrlClick("4");
        Assert.AreSequenceEqual(new string[] { "2", "4" }, m.SelectedIds);
        m.CtrlClick("2");
        Assert.AreSequenceEqual(new string[] { "4" }, m.SelectedIds);
        m.Click("2");
        m.ShiftClick("5");
        Assert.AreSequenceEqual(new string[] { "2", "3", "4", "5" }, m.SelectedIds);
        Assert.AreEqual("2", m.Anchor);
        m.ShiftClick("1");
        Assert.AreSequenceEqual(new string[] { "1", "2" }, m.SelectedIds);
        m.SelectAll();
        Assert.AreEqual(5, m.Count);
        m.Clear();
        Assert.AreEqual(0, m.Count);
        Assert.IsNull(m.Anchor);
    }

    [TestMethod]
    public void Selection_move_and_reconcile_after_refresh()
    {
        var m = new SidebarSelectionModel();
        m.SetOrder(new[] { "1", "2", "3" });
        m.Click("2");
        m.Move(1, extend: false);
        Assert.AreSequenceEqual(new string[] { "3" }, m.SelectedIds);
        m.Move(1, extend: false);
        Assert.AreSequenceEqual(new string[] { "3" }, m.SelectedIds);
        m.Move(-1, extend: true);
        Assert.AreSequenceEqual(new string[] { "2", "3" }, m.SelectedIds);
        m.SetOrder(new[] { "1", "3" });
        Assert.AreSequenceEqual(new string[] { "3" }, m.SelectedIds);
    }

    [TestMethod]
    public void LIB_062_header_text_uses_the_singular_for_exactly_one()
    {
        var pl = new SidebarSourceRef(SidebarSourceKind.Playlist, "p");
        var lib = new SidebarSourceRef(SidebarSourceKind.Library, "l");
        Assert.AreEqual("1 ITEM", SidebarHeaderText.Format(new SidebarItemsSnapshot(lib, Array.Empty<SidebarItemRow>(), 1, 0, 1), false));
        Assert.AreEqual("0 ITEMS", SidebarHeaderText.Format(new SidebarItemsSnapshot(lib, Array.Empty<SidebarItemRow>(), 0, 0, 0), false));
        Assert.AreEqual("1 ITEM • 1 MINUTE", SidebarHeaderText.Format(new SidebarItemsSnapshot(pl, Array.Empty<SidebarItemRow>(), 1, 1, 1), false));
        Assert.AreEqual("2 ITEMS • 1 MINUTE", SidebarHeaderText.Format(new SidebarItemsSnapshot(pl, Array.Empty<SidebarItemRow>(), 2, 1, 2), false));
        Assert.AreEqual("1 OF 5 ITEMS", SidebarHeaderText.Format(new SidebarItemsSnapshot(pl, Array.Empty<SidebarItemRow>(), 5, 0, 1), true));
        Assert.AreEqual("1 OF 1 ITEM", SidebarHeaderText.Format(new SidebarItemsSnapshot(pl, Array.Empty<SidebarItemRow>(), 1, 0, 1), true));
    }

    [TestMethod]
    [DataRow("Old", "  ", null)]
    [DataRow("Old", "Old", null)]
    [DataRow("Old", " New ", "New")]
    public void LIB_068_rename_rule(string old, string entered, string? expected) =>
        Assert.AreEqual(expected, SidebarHeaderText.NormalizeRename(old, entered));

    [TestMethod]
    public void LIB_069_insert_index_from_pointer_uses_row_halves()
    {
        var rows = new[] { (0d, 30d), (30d, 30d), (60d, 30d) };
        Assert.AreEqual(0, SidebarInsertMath.InsertIndexFromPointer(5, rows));
        Assert.AreEqual(1, SidebarInsertMath.InsertIndexFromPointer(20, rows));
        Assert.AreEqual(2, SidebarInsertMath.InsertIndexFromPointer(50, rows));
        Assert.AreEqual(3, SidebarInsertMath.InsertIndexFromPointer(500, rows));
    }

    [TestMethod]
    public void LIB_069_multi_row_library_reorder_plan_keeps_order()
    {
        var order = new[] { "a", "b", "c", "d", "e" };
        var plan = SidebarInsertMath.PlanSequentialMoves(order, new[] { "b", "d" }, 0);
        Assert.AreSequenceEqual(new (string Id, int InsertIndex)[] { ("b", 0), ("d", 1) }, plan);

        var plan2 = SidebarInsertMath.PlanSequentialMoves(order, new[] { "a", "b" }, 5);
        var list = order.ToList();
        foreach (var (id, at) in plan2)
        {
            var cur = list.IndexOf(id); list.RemoveAt(cur); list.Insert(at > cur ? at - 1 : at, id);
        }

        Assert.AreSequenceEqual(new string[] { "c", "d", "e", "a", "b" }, list);
    }

    [TestMethod]
    public void LIB_069_no_op_move_is_detected()
    {
        var order = new[] { "a", "b", "c" };
        Assert.IsTrue(SidebarInsertMath.IsNoOpMove(order, new[] { "b" }, 1));
        Assert.IsTrue(SidebarInsertMath.IsNoOpMove(order, new[] { "b" }, 2));
        Assert.IsFalse(SidebarInsertMath.IsNoOpMove(order, new[] { "b" }, 0));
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

    [TestMethod]
    public void LIB_060_folder_cannot_drop_into_itself_or_a_descendant()
    {
        var folder = new SidebarDragPayload(SidebarDragKind.OutlineNode, NodeKind: SidebarOutlineNodeKind.Folder, NodeId: "F1");
        Assert.IsFalse(Eval(folder, new SidebarDropTarget(SidebarDropArea.OutlineFolder, "F2", "Sub")).IsAllowed);
        Assert.IsFalse(Eval(folder, new SidebarDropTarget(SidebarDropArea.OutlineFolder, "F1", "Folder")).IsAllowed);
        Assert.AreEqual("Not allowed", Eval(folder, new SidebarDropTarget(SidebarDropArea.OutlineFolder, "F2", "Sub")).Caption);
    }

    [TestMethod]
    public void LIB_060_playlist_drops_into_a_folder_and_library_reorders()
    {
        var playlist = new SidebarDragPayload(SidebarDragKind.OutlineNode, NodeKind: SidebarOutlineNodeKind.Playlist, NodeId: "P2");
        Assert.AreEqual("Move to Folder", Eval(playlist, new SidebarDropTarget(SidebarDropArea.OutlineFolder, "F1", "Folder")).Caption);
        var lib = new SidebarDragPayload(SidebarDragKind.OutlineNode, NodeKind: SidebarOutlineNodeKind.Library, NodeId: "L1");
        Assert.AreEqual(SidebarDropOperation.Reorder, Eval(lib, new SidebarDropTarget(SidebarDropArea.OutlineLibrary, "L2", "Lib 2", SidebarDropPosition.After)).Operation);
        Assert.IsFalse(Eval(lib, new SidebarDropTarget(SidebarDropArea.OutlineFolder, "F1", "Folder")).IsAllowed);
    }

    [TestMethod]
    public void LIB_060_rows_move_copy_add_and_captions()
    {
        var rows = new SidebarDragPayload(SidebarDragKind.ItemRows, new SidebarSourceRef(SidebarSourceKind.Library, "L1"),
            new[] { PlaylistItemKind.PresentationReference });
        Assert.AreEqual("Move to Lib 2", Eval(rows, new SidebarDropTarget(SidebarDropArea.OutlineLibrary, "L2", "Lib 2")).Caption);
        Assert.AreEqual("Copy to Lib 2", Eval(rows, new SidebarDropTarget(SidebarDropArea.OutlineLibrary, "L2", "Lib 2"), ctrl: true).Caption);
        Assert.IsFalse(Eval(rows, new SidebarDropTarget(SidebarDropArea.OutlineLibrary, "L1", "Lib 1")).IsAllowed);
        Assert.AreEqual("Add to Plan A", Eval(rows, new SidebarDropTarget(SidebarDropArea.OutlinePlaylist, "P1", "Plan A")).Caption);
    }

    [TestMethod]
    public void LIB_072_reorder_is_off_while_filtering_and_headers_do_not_drop_on_libraries()
    {
        var src = new SidebarSourceRef(SidebarSourceKind.Playlist, "P1");
        var rows = new SidebarDragPayload(SidebarDragKind.ItemRows, src, new[] { PlaylistItemKind.PresentationReference });
        Assert.IsTrue(Eval(rows, new SidebarDropTarget(SidebarDropArea.ItemsList), src).IsAllowed);
        Assert.IsFalse(Eval(rows, new SidebarDropTarget(SidebarDropArea.ItemsList), src, filter: true).IsAllowed);
        var headers = new SidebarDragPayload(SidebarDragKind.ItemRows, src, new[] { PlaylistItemKind.Header });
        Assert.IsFalse(Eval(headers, new SidebarDropTarget(SidebarDropArea.OutlineLibrary, "L1", "Lib 1")).IsAllowed);
    }

    [TestMethod]
    public void LIB_047_and_050_placeholder_link_and_file_drops()
    {
        var src = new SidebarSourceRef(SidebarSourceKind.Playlist, "P1");
        var one = new SidebarDragPayload(SidebarDragKind.ItemRows, src, new[] { PlaylistItemKind.PresentationReference });
        Assert.AreEqual(SidebarDropOperation.Link, Eval(one, new SidebarDropTarget(SidebarDropArea.ItemsPlaceholderRow, "x", "Hymn")).Operation);
        var files = new SidebarDragPayload(SidebarDragKind.ExternalFiles, HasPresentationFiles: true);
        Assert.AreEqual(SidebarDropOperation.Import, Eval(files, new SidebarDropTarget(SidebarDropArea.OutlineLibrary, "L1", "Lib 1")).Operation);
        var media = new SidebarDragPayload(SidebarDragKind.ExternalFiles, HasMediaFiles: true);
        Assert.IsTrue(Eval(media, new SidebarDropTarget(SidebarDropArea.ItemsList), src).IsAllowed);
        Assert.IsFalse(Eval(media, new SidebarDropTarget(SidebarDropArea.ItemsList), new SidebarSourceRef(SidebarSourceKind.Library, "L1")).IsAllowed);
    }

    [TestMethod]
    public void LIB_060_outline_move_math_counts_only_siblings_of_the_same_kind()
    {
        var o = Outline();
        // Playlist P2 dropped before folder F1: playlists go after folders, so index 0 among playlists.
        Assert.AreEqual(new SidebarOutlineMove(null, 0), SidebarOutlineQueries.ResolveMove(o, SidebarOutlineNodeKind.Playlist, new SidebarDropTarget(SidebarDropArea.OutlineFolder, "F1", "Folder", SidebarDropPosition.Before)));
        // Playlist P2 into folder F1: F1 holds one playlist.
        Assert.AreEqual(new SidebarOutlineMove("F1", 1), SidebarOutlineQueries.ResolveMove(o, SidebarOutlineNodeKind.Playlist, new SidebarDropTarget(SidebarDropArea.OutlineFolder, "F1", "Folder", SidebarDropPosition.Into)));
        // Playlist after P1 (inside F1).
        Assert.AreEqual(new SidebarOutlineMove("F1", 1), SidebarOutlineQueries.ResolveMove(o, SidebarOutlineNodeKind.Playlist, new SidebarDropTarget(SidebarDropArea.OutlinePlaylist, "P1", "Plan A", SidebarDropPosition.After)));
        // Folder next to a root playlist goes to the end of the folders.
        Assert.AreEqual(new SidebarOutlineMove(null, 1), SidebarOutlineQueries.ResolveMove(o, SidebarOutlineNodeKind.Folder, new SidebarDropTarget(SidebarDropArea.OutlinePlaylist, "P2", "Plan B", SidebarDropPosition.Before)));
        Assert.AreEqual(1, SidebarOutlineQueries.LibraryInsertIndex(o, "L2", SidebarDropPosition.Before));
        Assert.AreEqual(2, SidebarOutlineQueries.LibraryInsertIndex(o, "L2", SidebarDropPosition.After));
        Assert.AreEqual(1, SidebarOutlineQueries.CountPlaylistsInside(o, "F1"));
    }

    [TestMethod]
    public void LIB_070_row_menu_model_per_kind_and_intersection()
    {
        Assert.AreSequenceEqual(new[] { SidebarRowCommand.AddTo, SidebarRowCommand.MoveTo }, SidebarRowMenuModel.CommandsFor(true, PlaylistItemKind.PresentationReference).Take(2));
        Assert.Contains(SidebarRowCommand.ChangeColor, SidebarRowMenuModel.CommandsFor(false, PlaylistItemKind.Header));
        Assert.Contains(SidebarRowCommand.RemoveAction, SidebarRowMenuModel.CommandsFor(false, PlaylistItemKind.Cue));
        Assert.Contains(SidebarRowCommand.LinkPresentation, SidebarRowMenuModel.CommandsFor(false, PlaylistItemKind.Placeholder));
        Assert.DoesNotContain(SidebarRowCommand.Rename, SidebarRowMenuModel.CommandsFor(false, PlaylistItemKind.PresentationReference));

        var mixed = SidebarRowMenuModel.CommonCommands(false, new[] { PlaylistItemKind.Header, PlaylistItemKind.Cue });
        Assert.ContainsAll(new[] { SidebarRowCommand.ToggleHidden, SidebarRowCommand.AddAction, SidebarRowCommand.Delete }, mixed);
        Assert.DoesNotContain(SidebarRowCommand.ChangeColor, mixed);
        Assert.IsEmpty(SidebarRowMenuModel.CommonCommands(false, Array.Empty<PlaylistItemKind>()));
        Assert.IsTrue(SidebarRowMenuModel.IsSingleRowOnly(SidebarRowCommand.Rename));
        Assert.IsFalse(SidebarRowMenuModel.IsSingleRowOnly(SidebarRowCommand.Delete));
    }

    [TestMethod]
    public void Add_action_catalog_offers_clear_and_skips_empty_groups()
    {
        var groups = SidebarActionCatalog.Build(new ShowControlsSnapshot());
        Assert.AreSequenceEqual(new string[] { "Clear" }, groups.Select(g => g.Title));
        Assert.ContainsAll(new[] { "clearPresentation", "clearAll" }, groups[0].Choices.Select(c => c.Create().Type));

        var withTimer = SidebarActionCatalog.Build(new ShowControlsSnapshot { Timers = new[] { new ShowTimerPanelItem { Id = "t1", Name = "Service" } } });
        Assert.Contains("Timer", withTimer.Select(g => g.Title));
        Assert.AreEqual("t1", withTimer.First(g => g.Title == "Timer").Choices.First().Create().Value);
    }

    [TestMethod]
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
        Assert.Contains("L1", owners.LibraryIds);
        Assert.Contains("P1", owners.PlaylistIds);
        Assert.IsEmpty(SidebarLiveMarker.Resolve(catalog, null, p => p).LibraryIds);
    }

    [TestMethod]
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
        Assert.AreEqual(2, impact.PresentationCount);
        Assert.AreSequenceEqual(new (string PlaylistName, int Occurrences)[] { ("Sunday", 2) }, impact.PlaylistOccurrences);
        Assert.Contains("2 presentation", impact.ToMessage("Songs"));
        Assert.Contains("Sunday (2)", impact.ToMessage("Songs"));
        Assert.Contains("cannot be undone", impact.ToMessage("Songs"));
    }

    [TestMethod]
    public async Task LIB_064_path_cache_answers_at_once_then_reports_a_missing_file()
    {
        var gate = new TaskCompletionSource();
        var cache = new SidebarPathExistenceCache(_ => false);
        cache.Changed += (_, _) => gate.TrySetResult();

        Assert.IsTrue(cache.Exists("x"), "a first answer must not block on disk");
        await gate.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.IsFalse(cache.Exists("x"));
    }

    [TestMethod]
    public void Target_choices_group_playlists_by_folder_path()
    {
        var list = SidebarTargetChoices.Playlists(Outline());
        Assert.Contains(new SidebarPlaylistChoice(null, "P2", "Plan B"), list);
        Assert.Contains(new SidebarPlaylistChoice("Folder", "P1", "Plan A"), list);
    }
}
