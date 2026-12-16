using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Content;
using ChurchPresenter.Models.Show.Sidebar;

namespace ChurchPresenter.App.Tests.Services.Show.Sidebar;

/// <summary>Contract tests for <see cref="SidebarProjection"/> (LIB-054, LIB-055, LIB-062, LIB-064, LIB-066, LIB-072).</summary>
[ReferenceArea(ReferenceAreas.ContentManagement)]
[TestClass]
public sealed class SidebarProjectionTests
{
    private static readonly Func<string, bool> AllExist = _ => true;

    private static PlaylistFolderDto Folder(string id, string? parent = null) => new() { Id = id, Name = id.ToUpperInvariant(), ParentFolderId = parent };

    private static PlaylistDto Playlist(string id, string? folder = null, bool template = false, params PresentationRefDto[] items) =>
        new() { Id = id, Name = id, FolderId = folder, IsTemplate = template, Items = items.ToList() };

    private static PresentationRefDto Row(string id, string kind, string label, string? path = null, bool hidden = false, long? durationMs = null) =>
        new() { ItemId = id, Kind = kind, Label = label, Title = label, Path = path ?? string.Empty, Hidden = hidden, DurationMs = durationMs };

    private static SidebarItemsSnapshot Items(CatalogDto catalog, string playlistId, string? filter = null, Func<string, bool>? exists = null) =>
        SidebarProjection.BuildItems(catalog, new SidebarSourceRef(SidebarSourceKind.Playlist, playlistId), filter, exists ?? AllExist);

    // Outline

    [TestMethod]
    public void LIB_054_libraries_keep_catalog_order_and_are_leaves()
    {
        var catalog = new CatalogDto
        {
            Libraries = { new LibraryDto { Id = "b", Name = "B" }, new LibraryDto { Id = "a", Name = "A" } },
        };

        var outline = SidebarProjection.BuildOutline(catalog);

        Assert.AreSequenceEqual(new string[] { "b", "a" }, outline.Libraries.Select(n => n.Id));
        Assert.IsNotEmpty(outline.Libraries);
        Assert.IsTrue(outline.Libraries.All(n => n.Kind == SidebarOutlineNodeKind.Library && n.Children.Count == 0));
    }

    [TestMethod]
    public void LIB_055_unknown_or_missing_folderId_places_the_playlist_at_the_root()
    {
        var catalog = new CatalogDto
        {
            Folders = { Folder("f1") },
            Playlists = { Playlist("inside", "f1"), Playlist("none"), Playlist("blank", ""), Playlist("ghost", "missing") },
        };

        var outline = SidebarProjection.BuildOutline(catalog);

        Assert.AreSequenceEqual(new string[] { "f1", "none", "blank", "ghost" }, outline.PlaylistRoots.Select(n => n.Id));
        Assert.AreSequenceEqual(new string[] { "inside" }, outline.PlaylistRoots[0].Children.Select(n => n.Id));
    }

    [TestMethod]
    public void LIB_055_a_folder_with_an_unknown_parent_appears_at_the_root()
    {
        var catalog = new CatalogDto { Folders = { Folder("orphan", "gone"), Folder("kid", "orphan") } };

        var outline = SidebarProjection.BuildOutline(catalog);

        Assert.AreSequenceEqual(new string[] { "orphan" }, outline.PlaylistRoots.Select(n => n.Id));
        Assert.AreSequenceEqual(new string[] { "kid" }, outline.PlaylistRoots[0].Children.Select(n => n.Id));
    }

    [TestMethod]
    public void Templates_are_not_listed_in_the_outline()
    {
        var catalog = new CatalogDto { Playlists = { Playlist("weekly"), Playlist("tmpl", template: true) } };

        Assert.AreSequenceEqual(new string[] { "weekly" }, SidebarProjection.BuildOutline(catalog).PlaylistRoots.Select(n => n.Id));
    }

    [TestMethod]
    public void Folders_and_playlists_keep_catalog_order_inside_one_parent_with_folders_first()
    {
        var catalog = new CatalogDto
        {
            Folders = { Folder("z"), Folder("a") },
            Playlists = { Playlist("p2"), Playlist("p1") },
        };

        Assert.AreSequenceEqual(new string[] { "z", "a", "p2", "p1" }, SidebarProjection.BuildOutline(catalog).PlaylistRoots.Select(n => n.Id));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(5)]
    public void LIB_060_folder_cycles_in_bad_data_do_not_hang_and_every_folder_shows_once(int cycleLength)
    {
        var catalog = new CatalogDto();
        for (var i = 0; i < cycleLength; i++)
            catalog.Folders.Add(Folder($"f{i}", $"f{(i + 1) % cycleLength}"));
        catalog.Folders.Add(Folder("tail", "f0"));
        catalog.Playlists.Add(Playlist("p", "f0"));

        var outline = SidebarProjection.BuildOutline(catalog);

        var ids = Flatten(outline.PlaylistRoots).Select(n => n.Id).ToList();
        Assert.AreAllDistinct(ids);
        Assert.AreSequenceEqual(catalog.Folders.Select(f => f.Id).Append("p"), ids, SequenceOrder.InAnyOrder);
        Assert.Contains(n => n.Id == "f0", outline.PlaylistRoots, "the first folder of the cycle becomes a root");
    }

    private static IEnumerable<SidebarOutlineNode> Flatten(IEnumerable<SidebarOutlineNode> nodes) =>
        nodes.SelectMany(n => new[] { n }.Concat(Flatten(n.Children)));

    // Items

    [TestMethod]
    public void LIB_058_a_folder_source_or_an_unknown_source_returns_an_empty_snapshot()
    {
        var catalog = new CatalogDto { Folders = { Folder("f1") }, Playlists = { Playlist("p") } };

        Assert.IsEmpty(SidebarProjection.BuildItems(catalog, new SidebarSourceRef(SidebarSourceKind.Folder, "f1"), null, AllExist).Rows);
        Assert.IsEmpty(SidebarProjection.BuildItems(catalog, new SidebarSourceRef(SidebarSourceKind.Playlist, "nope"), null, AllExist).Rows);
        Assert.IsEmpty(SidebarProjection.BuildItems(catalog, new SidebarSourceRef(SidebarSourceKind.Library, "nope"), null, AllExist).Rows);
    }

    [TestMethod]
    public void LIB_062_item_count_excludes_hidden_and_header_rows_and_minutes_round_up()
    {
        var catalog = new CatalogDto
        {
            Playlists =
            {
                Playlist("p", null, false,
                    Row("h", "header", "Head"),
                    Row("s", "presentation", "Song", "a.cpres"),
                    Row("v", "videoStream", "Cam", durationMs: 61_000),
                    Row("m", "media", "Loop", "loop.mp4", durationMs: 30_000),
                    Row("x", "cue", "Lights", hidden: true),
                    Row("ph", "placeholder", "Msg")),
            },
        };

        var snapshot = Items(catalog, "p");

        Assert.AreEqual(4, snapshot.ItemCount);
        Assert.AreEqual(2, snapshot.TotalMinutes, "91 seconds rounds up to 2 minutes");
        Assert.AreEqual(4, snapshot.ShownCount);
    }

    [TestMethod]
    public void LIB_062_minutes_are_zero_when_no_duration_is_known_and_hidden_rows_do_not_add_minutes()
    {
        var none = new CatalogDto { Playlists = { Playlist("p", null, false, Row("v", "videoStream", "Cam")) } };
        var hiddenOnly = new CatalogDto { Playlists = { Playlist("p", null, false, Row("v", "videoStream", "Cam", hidden: true, durationMs: 600_000)) } };

        Assert.AreEqual(0, Items(none, "p").TotalMinutes);
        Assert.AreEqual(0, Items(hiddenOnly, "p").TotalMinutes);
    }

    [TestMethod]
    public void LIB_062_exactly_one_minute_does_not_round_up_to_two()
    {
        var catalog = new CatalogDto { Playlists = { Playlist("p", null, false, Row("v", "videoStream", "Cam", durationMs: 60_000)) } };

        Assert.AreEqual(1, Items(catalog, "p").TotalMinutes);
    }

    [TestMethod]
    public void LIB_064_trailing_text_is_the_owning_library_for_presentations_and_hh_mm_ss_for_timed_rows()
    {
        var catalog = new CatalogDto
        {
            Libraries = { new LibraryDto { Id = "L", Name = "Songs", Presentations = { new PresentationRefDto { Path = "a.cpres", Title = "Alpha" } } } },
            Playlists =
            {
                Playlist("p", null, false,
                    Row("s", "presentation", "Alpha", "a.cpres"),
                    Row("v", "videoStream", "Cam", durationMs: 3_725_000),
                    Row("c", "cue", "Lights")),
            },
        };

        var rows = Items(catalog, "p").Rows;

        Assert.AreEqual("Songs", rows[0].TrailingText);
        Assert.AreEqual("L", rows[0].OwningLibraryId);
        Assert.AreEqual("01:02:05", rows[1].TrailingText);
        Assert.AreEqual<TimeSpan?>(TimeSpan.FromMilliseconds(3_725_000), rows[1].Duration);
        Assert.IsNull(rows[2].TrailingText);
    }

    [TestMethod]
    public void LIB_064_missing_presentation_and_media_rows_stay_in_the_list_with_IsMissing_set()
    {
        var catalog = new CatalogDto
        {
            Playlists =
            {
                Playlist("p", null, false,
                    Row("s", "presentation", "Gone", "gone.cpres"),
                    Row("ok", "presentation", "Here", "here.cpres"),
                    Row("m", "media", "Lost", "lost.mp4"),
                    Row("v", "videoStream", "Cam")),
            },
        };

        var rows = Items(catalog, "p", exists: path => path == "here.cpres").Rows;

        Assert.AreSequenceEqual(new bool[] { true, false, true, false }, rows.Select(r => r.IsMissing));
    }

    [TestMethod]
    public void LIB_066_hidden_rows_stay_in_the_list_with_IsHidden_set()
    {
        var catalog = new CatalogDto { Playlists = { Playlist("p", null, false, Row("a", "cue", "A"), Row("b", "cue", "B", hidden: true)) } };

        var rows = Items(catalog, "p").Rows;

        Assert.AreSequenceEqual(new (string RowId, bool IsHidden)[] { ("a", false), ("b", true) }, rows.Select(r => (r.RowId, r.IsHidden)));
    }

    [TestMethod]
    public void Header_rows_carry_their_color_and_other_rows_do_not()
    {
        var header = Row("h", "header", "Head");
        header.Color = "#112233";
        var cue = Row("c", "cue", "Cue");
        cue.Color = "#445566";
        var catalog = new CatalogDto { Playlists = { Playlist("p", null, false, header, cue) } };

        Assert.AreSequenceEqual(new string?[] { "#112233", null }, Items(catalog, "p").Rows.Select(r => r.HeaderColor));
    }

    [TestMethod]
    public void Library_rows_use_the_presentation_path_as_the_row_id_and_name_the_library()
    {
        var catalog = new CatalogDto
        {
            Libraries =
            {
                new LibraryDto
                {
                    Id = "L",
                    Name = "Songs",
                    Presentations = { new PresentationRefDto { Path = "a.cpres", Title = "Alpha" }, new PresentationRefDto { Path = "b.cpres", Title = "Beta" } },
                },
            },
        };

        var snapshot = SidebarProjection.BuildItems(catalog, new SidebarSourceRef(SidebarSourceKind.Library, "L"), null, p => p == "a.cpres");

        Assert.AreSequenceEqual(new string[] { "a.cpres", "b.cpres" }, snapshot.Rows.Select(r => r.RowId));
        Assert.AreSequenceEqual(new bool[] { false, true }, snapshot.Rows.Select(r => r.IsMissing));
        Assert.AreEqual("Songs", snapshot.Rows[0].OwningLibraryName);
        Assert.IsNull(snapshot.Rows[0].TrailingText, "the trailing library name is for playlists only");
        Assert.AreEqual(2, snapshot.ItemCount);
        Assert.AreEqual(0, snapshot.TotalMinutes);
    }

    [TestMethod]
    public void Row_ids_are_the_stored_item_ids_and_stay_unique_even_for_corrupt_duplicate_ids()
    {
        var catalog = new CatalogDto { Playlists = { Playlist("p", null, false, Row("same", "cue", "A"), Row("same", "cue", "B")) } };

        var ids = Items(catalog, "p").Rows.Select(r => r.RowId).ToList();

        Assert.AreAllDistinct(ids);
        Assert.AreEqual("same", ids[0]);
    }

    [TestMethod]
    public void LIB_072_filter_matches_label_title_and_library_name_and_keeps_headers_with_a_matching_row()
    {
        var catalog = new CatalogDto
        {
            Libraries = { new LibraryDto { Id = "L", Name = "Hymnal", Presentations = { new PresentationRefDto { Path = "a.cpres", Title = "Amazing" } } } },
            Playlists =
            {
                Playlist("p", null, false,
                    Row("h1", "header", "Worship"),
                    new PresentationRefDto { ItemId = "s1", Kind = "presentation", Path = "a.cpres", Title = "Amazing", Label = "Opening" },
                    Row("c1", "cue", "Lights"),
                    Row("h2", "header", "Message"),
                    Row("c2", "cue", "Camera"),
                    Row("h3", "header", "Closing")),
            },
        };

        Assert.AreSequenceEqual(new string[] { "h1", "s1" }, Items(catalog, "p", "AMAZ").Rows.Select(r => r.RowId));
        Assert.AreSequenceEqual(new string[] { "h1", "s1" }, Items(catalog, "p", "hymn").Rows.Select(r => r.RowId));
        Assert.AreSequenceEqual(new string[] { "h1", "s1" }, Items(catalog, "p", "opening").Rows.Select(r => r.RowId));
        Assert.AreSequenceEqual(new string[] { "h2", "c2" }, Items(catalog, "p", "camera").Rows.Select(r => r.RowId));
        Assert.IsEmpty(Items(catalog, "p", "zzz").Rows);
    }

    [TestMethod]
    public void LIB_072_a_header_whose_own_label_matches_but_has_no_matching_row_is_removed()
    {
        var catalog = new CatalogDto { Playlists = { Playlist("p", null, false, Row("h", "header", "Worship"), Row("c", "cue", "Lights")) } };

        Assert.IsEmpty(Items(catalog, "p", "worship").Rows);
    }

    [TestMethod]
    public void LIB_072_whitespace_or_null_filter_keeps_every_row_and_ShownCount_follows_the_filter()
    {
        var catalog = new CatalogDto
        {
            Playlists = { Playlist("p", null, false, Row("h", "header", "H"), Row("a", "cue", "Alpha"), Row("b", "cue", "Beta", hidden: true), Row("c", "cue", "Alps")) },
        };

        Assert.HasCount(4, Items(catalog, "p", "   ").Rows);
        Assert.AreEqual(2, Items(catalog, "p", null).ShownCount);
        var filtered = Items(catalog, "p", "al");
        Assert.AreEqual(2, filtered.ShownCount);
        Assert.AreEqual(2, filtered.ItemCount, "the header count does not shrink with the filter");
        Assert.AreEqual(0, Items(catalog, "p", "beta").ShownCount, "a matching hidden row stays in the list but is not counted");
        Assert.AreSequenceEqual(new string[] { "h", "b" }, Items(catalog, "p", "beta").Rows.Select(r => r.RowId));
    }
}
