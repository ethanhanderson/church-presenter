using System.Text.Json;

using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Content;

namespace ChurchPresenter.App.Tests.Services.Show.Sidebar;

/// <summary>Catalog schema for the sidebar rebuild: folders, folderId, hidden, and the seven item kinds (LIB-009, LIB-055, LIB-066).</summary>
[ReferenceArea(ReferenceAreas.ContentManagement)]
[TestClass]
public sealed class SidebarSchemaTests
{
    private static readonly string[] KindLiterals =
        { "presentation", "media", "header", "placeholder", "cue", "videoStream", "audioStream" };

    [TestMethod]
    public void Old_catalog_without_folders_folderId_or_hidden_loads()
    {
        const string json = """
            {
              "libraries": [ { "id": "lib1", "name": "Songs", "presentations": [ { "path": "a.cpres", "title": "A" } ] } ],
              "playlists": [ { "id": "pl1", "name": "Sunday", "items": [ { "itemId": "i1", "path": "a.cpres", "title": "A" } ] } ]
            }
            """;

        var catalog = JsonSerializer.Deserialize<CatalogDto>(json)!;

        Assert.IsEmpty(catalog.Folders);
        Assert.IsNull(catalog.Playlists.Single().FolderId);
        Assert.IsFalse(catalog.Playlists.Single().Items.Single().Hidden);
    }

    [TestMethod]
    [DataRow("presentation", PlaylistItemKind.PresentationReference)]
    [DataRow("media", PlaylistItemKind.MediaReference)]
    [DataRow("header", PlaylistItemKind.Header)]
    [DataRow("placeholder", PlaylistItemKind.Placeholder)]
    [DataRow("cue", PlaylistItemKind.Cue)]
    [DataRow("videoStream", PlaylistItemKind.VideoStream)]
    [DataRow("audioStream", PlaylistItemKind.AudioStream)]
    public void Kind_literal_round_trips_through_json(string literal, PlaylistItemKind expected)
    {
        var playlist = new PlaylistDto { Id = "pl1", Items = { new PresentationRefDto { ItemId = "i1", Kind = literal } } };

        var json = JsonSerializer.Serialize(new CatalogDto { Playlists = { playlist } });
        var item = JsonSerializer.Deserialize<CatalogDto>(json)!.Playlists.Single().Items.Single();

        Assert.AreEqual(expected, item.ItemKind);
        Assert.AreEqual(literal, item.ResolvedKind);
        Assert.AreEqual(literal, PlaylistItemKindLiterals.ToLiteral(expected));
    }

    [TestMethod]
    public void Seven_kinds_have_literals_and_ExternalPlan_has_none()
    {
        Assert.AreSequenceEqual(KindLiterals, PlaylistItemKindLiterals.PersistedKinds.Select(PlaylistItemKindLiterals.ToLiteral));
        Assert.Throws<ArgumentOutOfRangeException>(() => PlaylistItemKindLiterals.ToLiteral(PlaylistItemKind.ExternalPlanReference));
    }

    [TestMethod]
    public void Missing_kind_reads_as_presentation()
    {
        var item = JsonSerializer.Deserialize<PresentationRefDto>("""{ "path": "a.cpres" }""")!;

        Assert.AreEqual(PlaylistItemKind.PresentationReference, item.ItemKind);
        Assert.AreEqual("presentation", item.ResolvedKind);
    }

    [TestMethod]
    public void Hidden_is_omitted_when_false_and_written_when_true()
    {
        Assert.DoesNotContain("\"hidden\"", JsonSerializer.Serialize(new PresentationRefDto { Kind = "cue" }));
        Assert.Contains("\"hidden\":true", JsonSerializer.Serialize(new PresentationRefDto { Kind = "cue", Hidden = true }));
    }

    [TestMethod]
    public void Folders_and_folderId_round_trip()
    {
        var catalog = new CatalogDto
        {
            Folders = { new PlaylistFolderDto { Id = "f1", Name = "Sundays" }, new PlaylistFolderDto { Id = "f2", Name = "May", ParentFolderId = "f1" } },
            Playlists = { new PlaylistDto { Id = "pl1", FolderId = "f2" } },
        };

        var back = JsonSerializer.Deserialize<CatalogDto>(JsonSerializer.Serialize(catalog))!;

        Assert.AreSequenceEqual(new string?[] { null, "f1" }, back.Folders.Select(folder => folder.ParentFolderId));
        Assert.AreEqual("f2", back.Playlists.Single().FolderId);
    }
}
