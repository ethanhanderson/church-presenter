using System.IO.Compression;
using System.Text.Json;

using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Content;
using ChurchPresenter.Core.Cpres;

using FluentAssertions;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Show.Sidebar;

/// <summary>Disk round trips for the sidebar schema fields (LIB-052, LIB-055, LIB-065, LIB-066). No mocks of the registry or file system.</summary>
[ReferenceArea(ReferenceAreas.ContentManagement)]
public sealed class SidebarPersistenceTests
{
    [Fact]
    public async Task LIB_055_folders_and_folderId_round_trip_through_a_fresh_service_instance()
    {
        var h = await SidebarHarness.CreateAsync();
        var parent = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "Services", default));
        var child = SidebarHarness.Id(await h.Commands.CreateFolderAsync(parent, "Sunday", default));
        var playlist = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(child, "Morning", default));

        var reloaded = await h.ReloadAsync();

        reloaded.Folders.Select(f => (f.Id, f.Name, f.ParentFolderId)).Should().Equal(
            (parent, "Services", (string?)null),
            (child, "Sunday", parent));
        reloaded.Playlists.Single(p => p.Id == playlist).FolderId.Should().Be(child);
    }

    [Fact]
    public async Task A_write_is_visible_to_the_next_read_from_disk()
    {
        var h = await SidebarHarness.CreateAsync();
        var id = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Alpha", default));
        (await h.ReloadAsync()).Playlists.Should().ContainSingle(p => p.Id == id && p.Name == "Alpha");

        await h.Commands.RenamePlaylistAsync(id, "Beta", default);
        (await h.ReloadAsync()).Playlists.Should().ContainSingle(p => p.Id == id && p.Name == "Beta");

        await h.Commands.DeletePlaylistAsync(id, default);
        (await h.ReloadAsync()).Playlists.Should().BeEmpty();
    }

    [Fact]
    public async Task LIB_055_folder_list_is_stored_in_the_playlists_index_and_folderId_in_the_playlist_manifest()
    {
        var h = await SidebarHarness.CreateAsync();
        var folder = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "Services", default));
        var playlist = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(folder, "Morning", default));

        using var index = JsonDocument.Parse(await File.ReadAllTextAsync(h.PlaylistsIndexPath));
        var folders = index.RootElement.GetProperty("folders");
        folders.GetArrayLength().Should().Be(1);
        folders[0].GetProperty("id").GetString().Should().Be(folder);
        folders[0].GetProperty("name").GetString().Should().Be("Services");
        folders[0].TryGetProperty("parentFolderId", out _).Should().BeFalse("a root folder omits the parent");

        var entry = index.RootElement.GetProperty("entries").EnumerateArray().Single(e => e.GetProperty("id").GetString() == playlist);
        var manifestPath = h.Paths.Object.GetPlaylistManifestPath(entry.GetProperty("folderName").GetString()!);
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(manifestPath));
        manifest.RootElement.GetProperty("folderId").GetString().Should().Be(folder);
    }

    [Fact]
    public async Task LIB_052_every_item_kind_and_its_optional_fields_round_trip()
    {
        var h = await SidebarHarness.CreateAsync();
        var playlist = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Set", default));
        var header = SidebarHarness.Id(await h.Commands.AddHeaderAsync(playlist, "Worship", null, default));
        await h.Commands.SetHeaderColorAsync(playlist, header, "#aa00ff", default);
        await h.Commands.AddItemActionAsync(playlist, header, new SlideActionDefinition { Id = "a1", Type = "startTimer", Value = "t1" }, default);
        var placeholder = SidebarHarness.Id(await h.Commands.AddPlaceholderAsync(playlist, "Message", null, default));
        var cue = SidebarHarness.Id(await h.Commands.AddCueAsync(playlist, "Lights", null, default));
        var video = SidebarHarness.Id(await h.Commands.AddVideoStreamAsync(playlist, "Cam", "rtsp://cam.local/stream", null, default));
        var audio = SidebarHarness.Id(await h.Commands.AddAudioStreamAsync(playlist, "Radio", "https://radio.example/live", null, default));
        var mediaFile = Path.Combine(h.Root, "loop.mp4");
        await File.WriteAllTextAsync(mediaFile, "x");
        var media = SidebarHarness.Id(await h.Commands.AddMediaAsync(playlist, mediaFile, "Loop", null, default));
        await h.Commands.SetItemsHiddenAsync(playlist, new[] { cue }, true, default);

        var items = (await h.ReloadAsync()).Playlists.Single(p => p.Id == playlist).Items;

        items.Select(i => i.ItemId).Should().Equal(header, placeholder, cue, video, audio, media);
        items.Select(i => i.ItemKind).Should().Equal(
            PlaylistItemKind.Header,
            PlaylistItemKind.Placeholder,
            PlaylistItemKind.Cue,
            PlaylistItemKind.VideoStream,
            PlaylistItemKind.AudioStream,
            PlaylistItemKind.MediaReference);
        items[0].Color.Should().Be("#AA00FF");
        items[0].Actions.Should().ContainSingle(a => a.Id == "a1" && a.Type == "startTimer" && a.Value == "t1");
        items[2].Hidden.Should().BeTrue();
        items[2].Actions.Should().NotBeNull().And.BeEmpty();
        items[3].Url.Should().Be("rtsp://cam.local/stream");
        items[4].Url.Should().Be("https://radio.example/live");
        items[5].Path.Should().Be(mediaFile);
        items[5].Label.Should().Be("Loop");
    }

    [Fact]
    public async Task Old_content_root_without_the_new_fields_loads_unchanged_and_is_not_rewritten_by_loading()
    {
        var h = await SidebarHarness.CreateAsync();
        var folderName = "Sunday";
        Directory.CreateDirectory(Path.Combine(h.Paths.Object.GetPlaylistsRootDirectory(), folderName));
        await File.WriteAllTextAsync(h.PlaylistsIndexPath, """
            { "schemaVersion": 1, "entries": [ { "id": "pl1", "name": "Sunday", "createdAt": "2026-01-01T00:00:00.0000000Z", "folderName": "Sunday" } ] }
            """);
        var manifestPath = h.Paths.Object.GetPlaylistManifestPath(folderName);
        await File.WriteAllTextAsync(manifestPath, """
            { "schemaVersion": 1, "id": "pl1", "name": "Sunday", "createdAt": "2026-01-01T00:00:00.0000000Z",
              "items": [ { "itemId": "i1", "kind": "header", "label": "Welcome", "title": "Welcome" } ] }
            """);
        var indexBefore = await File.ReadAllBytesAsync(h.PlaylistsIndexPath);
        var manifestBefore = await File.ReadAllBytesAsync(manifestPath);

        var catalog = await h.ReloadAsync();

        catalog.Folders.Should().BeEmpty();
        var playlist = catalog.Playlists.Single();
        playlist.FolderId.Should().BeNull();
        playlist.Items.Single().Should().Match<PresentationRefDto>(i => i.ItemId == "i1" && !i.Hidden && i.Color == null && i.Url == null);
        (await File.ReadAllBytesAsync(h.PlaylistsIndexPath)).Should().Equal(indexBefore);
        (await File.ReadAllBytesAsync(manifestPath)).Should().Equal(manifestBefore);
    }

    [Fact]
    public async Task A_full_load_of_an_old_root_does_not_introduce_folder_or_hidden_fields()
    {
        var h = await SidebarHarness.CreateAsync();
        var created = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Plain", default));
        await h.Commands.AddHeaderAsync(created, "Intro", null, default);

        await h.NewCatalog().LoadAsync();

        var index = await File.ReadAllTextAsync(h.PlaylistsIndexPath);
        index.Should().NotContain("folders");
        var folderName = JsonDocument.Parse(index).RootElement.GetProperty("entries")[0].GetProperty("folderName").GetString()!;
        var manifest = await File.ReadAllTextAsync(h.Paths.Object.GetPlaylistManifestPath(folderName));
        manifest.Should().NotContain("folderId").And.NotContain("hidden");
    }

    [Fact]
    public async Task LIB_055_an_unknown_folderId_survives_loading_and_reads_as_the_root()
    {
        var h = await SidebarHarness.CreateAsync();
        var id = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Lost", default));
        h.Playlist(id).FolderId = "does-not-exist";
        await h.Catalog.SaveAsync();

        var catalog = await h.ReloadAsync();

        catalog.Playlists.Single().FolderId.Should().Be("does-not-exist");
        SidebarProjection.BuildOutline(catalog).PlaylistRoots.Should().ContainSingle(n => n.Id == id);
    }

    [Fact]
    public async Task Cue_stream_and_media_rows_survive_a_full_catalog_load()
    {
        var h = await SidebarHarness.CreateAsync();
        var playlist = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Set", default));
        await h.Commands.AddCueAsync(playlist, "Cue", null, default);
        await h.Commands.AddVideoStreamAsync(playlist, "Cam", "https://cam.example/s", null, default);

        await h.NewCatalog().LoadAsync();

        (await h.ReloadAsync()).Playlists.Single().Items.Should().HaveCount(2);
    }

    [Fact]
    public async Task REQ_003a_export_strips_stream_credentials_and_writes_the_folder_path_and_import_recreates_folders()
    {
        var h = await SidebarHarness.CreateAsync();
        var outer = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "Services", default));
        var inner = SidebarHarness.Id(await h.Commands.CreateFolderAsync(outer, "Sunday", default));
        var playlist = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(inner, "Morning", default));
        await h.Commands.AddHeaderAsync(playlist, "Welcome", null, default);
        await h.Commands.AddVideoStreamAsync(playlist, "Cam", "rtsp://user:secret@cam.local/stream", null, default);
        var package = Path.Combine(h.Root, "morning.cpplaylist");
        var service = CreatePackageService(h);

        await service.ExportPlaylistAsync(playlist, package);

        string json;
        using (var archive = ZipFile.OpenRead(package))
        using (var reader = new StreamReader(archive.GetEntry("playlist.json")!.Open()))
            json = await reader.ReadToEndAsync();
        json.Should().NotContain("secret").And.NotContain("user:");
        using (var doc = JsonDocument.Parse(json))
        {
            doc.RootElement.GetProperty("folderPath").EnumerateArray().Select(e => e.GetString()).Should().Equal("Services", "Sunday");
            doc.RootElement.TryGetProperty("folderId", out _).Should().BeFalse("folder ids are not exported");
        }

        var other = await SidebarHarness.CreateAsync();
        var imported = await CreatePackageService(other).ImportPlaylistAsync(package);
        var catalog = await other.ReloadAsync();

        var landed = catalog.Playlists.Single(p => p.Id == imported.PlaylistId);
        catalog.Folders.Select(f => f.Name).Should().Equal("Services", "Sunday");
        var sunday = catalog.Folders.Single(f => f.Name == "Sunday");
        landed.FolderId.Should().Be(sunday.Id);
        sunday.ParentFolderId.Should().Be(catalog.Folders.Single(f => f.Name == "Services").Id);
        landed.Items.Last().Url.Should().Be("rtsp://cam.local/stream");
    }

    [Fact]
    public async Task Import_reuses_an_existing_folder_with_the_same_name_and_rejects_a_bad_stream_scheme()
    {
        var h = await SidebarHarness.CreateAsync();
        var folder = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "Services", default));
        var playlist = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(folder, "Morning", default));
        var package = Path.Combine(h.Root, "m.cpplaylist");
        var service = CreatePackageService(h);
        await service.ExportPlaylistAsync(playlist, package);

        var imported = await service.ImportPlaylistAsync(package);

        h.Catalog.Catalog.Folders.Should().ContainSingle();
        h.Playlist(imported.PlaylistId).FolderId.Should().Be(folder);

        var bad = Path.Combine(h.Root, "bad.cpplaylist");
        File.Copy(package, bad);
        using (var archive = ZipFile.Open(bad, ZipArchiveMode.Update))
        {
            archive.GetEntry("playlist.json")!.Delete();
            var entry = archive.CreateEntry("playlist.json");
            await using var writer = new StreamWriter(entry.Open());
            await writer.WriteAsync("""{"id":"x","name":"Bad","items":[{"itemId":"v","kind":"videoStream","label":"V","url":"ftp://host/x"}]}""");
        }

        var act = () => service.ImportPlaylistAsync(bad);
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    private static CollectionPackageService CreatePackageService(SidebarHarness h)
    {
        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var projects = new PresentationProjectService(h.Paths.Object, cpres, NullLogger<PresentationProjectService>.Instance);
        var documents = new PresentationDocumentService(h.Paths.Object, cpres, projects, NullLogger<PresentationDocumentService>.Instance);
        return new CollectionPackageService(h.Paths.Object, h.Catalog, documents, cpres, NullLogger<CollectionPackageService>.Instance);
    }
}
