using System.Text.Json;

using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Content;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Services.Show.Sidebar;

/// <summary>Catalog schema for the sidebar rebuild: folders, folderId, hidden, and the seven item kinds (LIB-009, LIB-055, LIB-066).</summary>
[ReferenceArea(ReferenceAreas.ContentManagement)]
public sealed class SidebarSchemaTests
{
    private static readonly string[] KindLiterals =
        { "presentation", "media", "header", "placeholder", "cue", "videoStream", "audioStream" };

    [Fact]
    public void Old_catalog_without_folders_folderId_or_hidden_loads()
    {
        const string json = """
            {
              "libraries": [ { "id": "lib1", "name": "Songs", "presentations": [ { "path": "a.cpres", "title": "A" } ] } ],
              "playlists": [ { "id": "pl1", "name": "Sunday", "items": [ { "itemId": "i1", "path": "a.cpres", "title": "A" } ] } ]
            }
            """;

        var catalog = JsonSerializer.Deserialize<CatalogDto>(json)!;

        catalog.Folders.Should().BeEmpty();
        catalog.Playlists.Single().FolderId.Should().BeNull();
        catalog.Playlists.Single().Items.Single().Hidden.Should().BeFalse();
    }

    [Theory]
    [InlineData("presentation", PlaylistItemKind.PresentationReference)]
    [InlineData("media", PlaylistItemKind.MediaReference)]
    [InlineData("header", PlaylistItemKind.Header)]
    [InlineData("placeholder", PlaylistItemKind.Placeholder)]
    [InlineData("cue", PlaylistItemKind.Cue)]
    [InlineData("videoStream", PlaylistItemKind.VideoStream)]
    [InlineData("audioStream", PlaylistItemKind.AudioStream)]
    public void Kind_literal_round_trips_through_json(string literal, PlaylistItemKind expected)
    {
        var playlist = new PlaylistDto { Id = "pl1", Items = { new PresentationRefDto { ItemId = "i1", Kind = literal } } };

        var json = JsonSerializer.Serialize(new CatalogDto { Playlists = { playlist } });
        var item = JsonSerializer.Deserialize<CatalogDto>(json)!.Playlists.Single().Items.Single();

        item.ItemKind.Should().Be(expected);
        item.ResolvedKind.Should().Be(literal);
        PlaylistItemKindLiterals.ToLiteral(expected).Should().Be(literal);
    }

    [Fact]
    public void Seven_kinds_have_literals_and_ExternalPlan_has_none()
    {
        PlaylistItemKindLiterals.PersistedKinds.Select(PlaylistItemKindLiterals.ToLiteral)
            .Should().Equal(KindLiterals);
        FluentActions.Invoking(() => PlaylistItemKindLiterals.ToLiteral(PlaylistItemKind.ExternalPlanReference))
            .Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Missing_kind_reads_as_presentation()
    {
        var item = JsonSerializer.Deserialize<PresentationRefDto>("""{ "path": "a.cpres" }""")!;

        item.ItemKind.Should().Be(PlaylistItemKind.PresentationReference);
        item.ResolvedKind.Should().Be("presentation");
    }

    [Fact]
    public void Hidden_is_omitted_when_false_and_written_when_true()
    {
        JsonSerializer.Serialize(new PresentationRefDto { Kind = "cue" }).Should().NotContain("\"hidden\"");
        JsonSerializer.Serialize(new PresentationRefDto { Kind = "cue", Hidden = true }).Should().Contain("\"hidden\":true");
    }

    [Fact]
    public void Folders_and_folderId_round_trip()
    {
        var catalog = new CatalogDto
        {
            Folders = { new PlaylistFolderDto { Id = "f1", Name = "Sundays" }, new PlaylistFolderDto { Id = "f2", Name = "May", ParentFolderId = "f1" } },
            Playlists = { new PlaylistDto { Id = "pl1", FolderId = "f2" } },
        };

        var back = JsonSerializer.Deserialize<CatalogDto>(JsonSerializer.Serialize(catalog))!;

        back.Folders.Select(folder => folder.ParentFolderId).Should().Equal(null, "f1");
        back.Playlists.Single().FolderId.Should().Be("f2");
    }
}
