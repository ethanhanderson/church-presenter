using System.IO.Compression;
using System.Text.Json;

using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Backend.Content;
using ChurchPresenter.Core.Cpres;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Show.Sidebar;

/// <summary>Disk round trips for the sidebar schema fields (LIB-052, LIB-055, LIB-065, LIB-066). No mocks of the registry or file system.</summary>
[ReferenceArea(ReferenceAreas.ContentManagement)]
[TestClass]
public sealed class SidebarPersistenceTests
{
    [TestMethod]
    public async Task LIB_055_folders_and_folderId_round_trip_through_a_fresh_service_instance()
    {
        var h = await SidebarHarness.CreateAsync();
        var parent = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "Services", default));
        var child = SidebarHarness.Id(await h.Commands.CreateFolderAsync(parent, "Sunday", default));
        var playlist = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(child, "Morning", default));

        var reloaded = await h.ReloadAsync();

        Assert.AreSequenceEqual(new (string Id, string Name, string? ParentFolderId)[] { (parent, "Services", (string?)null), (child, "Sunday", parent) }, reloaded.Folders.Select(f => (f.Id, f.Name, f.ParentFolderId)));
        Assert.AreEqual(child, reloaded.Playlists.Single(p => p.Id == playlist).FolderId);
    }

    [TestMethod]
    public async Task A_write_is_visible_to_the_next_read_from_disk()
    {
        var h = await SidebarHarness.CreateAsync();
        var id = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Alpha", default));
        Assert.ContainsSingle(p => p.Id == id && p.Name == "Alpha", (await h.ReloadAsync()).Playlists);

        await h.Commands.RenamePlaylistAsync(id, "Beta", default);
        Assert.ContainsSingle(p => p.Id == id && p.Name == "Beta", (await h.ReloadAsync()).Playlists);

        await h.Commands.DeletePlaylistAsync(id, default);
        Assert.IsEmpty((await h.ReloadAsync()).Playlists);
    }

    [TestMethod]
    public async Task LIB_055_folder_list_is_stored_in_the_playlists_index_and_folderId_in_the_playlist_manifest()
    {
        var h = await SidebarHarness.CreateAsync();
        var folder = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "Services", default));
        var playlist = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(folder, "Morning", default));

        using var index = JsonDocument.Parse(await File.ReadAllTextAsync(h.PlaylistsIndexPath));
        var folders = index.RootElement.GetProperty("folders");
        Assert.AreEqual(1, folders.GetArrayLength());
        Assert.AreEqual(folder, folders[0].GetProperty("id").GetString());
        Assert.AreEqual("Services", folders[0].GetProperty("name").GetString());
        Assert.IsFalse(folders[0].TryGetProperty("parentFolderId", out _), "a root folder omits the parent");

        var entry = index.RootElement.GetProperty("entries").EnumerateArray().Single(e => e.GetProperty("id").GetString() == playlist);
        var manifestPath = h.Paths.GetPlaylistManifestPath(entry.GetProperty("folderName").GetString()!);
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(manifestPath));
        Assert.AreEqual(folder, manifest.RootElement.GetProperty("folderId").GetString());
    }

    [TestMethod]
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

        Assert.AreSequenceEqual(new string[] { header, placeholder, cue, video, audio, media }, items.Select(i => i.ItemId));
        Assert.AreSequenceEqual(new PlaylistItemKind[] { PlaylistItemKind.Header, PlaylistItemKind.Placeholder, PlaylistItemKind.Cue, PlaylistItemKind.VideoStream, PlaylistItemKind.AudioStream, PlaylistItemKind.MediaReference }, items.Select(i => i.ItemKind));
        Assert.AreEqual("#AA00FF", items[0].Color);
        Assert.ContainsSingle(a => a.Id == "a1" && a.Type == "startTimer" && a.Value == "t1", items[0].Actions!);
        Assert.IsTrue(items[2].Hidden);
        Assert.IsNotNull(items[2].Actions);
        Assert.IsEmpty(items[2].Actions!);
        Assert.AreEqual("rtsp://cam.local/stream", items[3].Url);
        Assert.AreEqual("https://radio.example/live", items[4].Url);
        Assert.AreEqual(mediaFile, items[5].Path);
        Assert.AreEqual("Loop", items[5].Label);
    }

    [TestMethod]
    public async Task Old_content_root_without_the_new_fields_loads_unchanged_and_is_not_rewritten_by_loading()
    {
        var h = await SidebarHarness.CreateAsync();
        var folderName = "Sunday";
        Directory.CreateDirectory(Path.Combine(h.Paths.GetPlaylistsRootDirectory(), folderName));
        await File.WriteAllTextAsync(h.PlaylistsIndexPath, """
            { "schemaVersion": 1, "entries": [ { "id": "pl1", "name": "Sunday", "createdAt": "2026-01-01T00:00:00.0000000Z", "folderName": "Sunday" } ] }
            """);
        var manifestPath = h.Paths.GetPlaylistManifestPath(folderName);
        await File.WriteAllTextAsync(manifestPath, """
            { "schemaVersion": 1, "id": "pl1", "name": "Sunday", "createdAt": "2026-01-01T00:00:00.0000000Z",
              "items": [ { "itemId": "i1", "kind": "header", "label": "Welcome", "title": "Welcome" } ] }
            """);
        var indexBefore = await File.ReadAllBytesAsync(h.PlaylistsIndexPath);
        var manifestBefore = await File.ReadAllBytesAsync(manifestPath);

        var catalog = await h.ReloadAsync();

        Assert.IsEmpty(catalog.Folders);
        var playlist = catalog.Playlists.Single();
        Assert.IsNull(playlist.FolderId);
        Assert.IsTrue(playlist.Items.Single() is PresentationRefDto i && (i.ItemId == "i1" && !i.Hidden && i.Color == null && i.Url == null));
        Assert.AreSequenceEqual(indexBefore, (await File.ReadAllBytesAsync(h.PlaylistsIndexPath)));
        Assert.AreSequenceEqual(manifestBefore, (await File.ReadAllBytesAsync(manifestPath)));
    }

    [TestMethod]
    public async Task A_full_load_of_an_old_root_does_not_introduce_folder_or_hidden_fields()
    {
        var h = await SidebarHarness.CreateAsync();
        var created = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Plain", default));
        await h.Commands.AddHeaderAsync(created, "Intro", null, default);

        await h.NewCatalog().LoadAsync();

        var index = await File.ReadAllTextAsync(h.PlaylistsIndexPath);
        Assert.DoesNotContain("folders", index);
        var folderName = JsonDocument.Parse(index).RootElement.GetProperty("entries")[0].GetProperty("folderName").GetString()!;
        var manifest = await File.ReadAllTextAsync(h.Paths.GetPlaylistManifestPath(folderName));
        Assert.DoesNotContain("folderId", manifest);
        Assert.DoesNotContain("hidden", manifest);
    }

    [TestMethod]
    public async Task LIB_055_an_unknown_folderId_survives_loading_and_reads_as_the_root()
    {
        var h = await SidebarHarness.CreateAsync();
        var id = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Lost", default));
        h.Playlist(id).FolderId = "does-not-exist";
        await h.Catalog.SaveAsync();

        var catalog = await h.ReloadAsync();

        Assert.AreEqual("does-not-exist", catalog.Playlists.Single().FolderId);
        Assert.ContainsSingle(n => n.Id == id, SidebarProjection.BuildOutline(catalog).PlaylistRoots);
    }

    [TestMethod]
    public async Task Cue_stream_and_media_rows_survive_a_full_catalog_load()
    {
        var h = await SidebarHarness.CreateAsync();
        var playlist = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(null, "Set", default));
        await h.Commands.AddCueAsync(playlist, "Cue", null, default);
        await h.Commands.AddVideoStreamAsync(playlist, "Cam", "https://cam.example/s", null, default);

        await h.NewCatalog().LoadAsync();

        Assert.HasCount(2, (await h.ReloadAsync()).Playlists.Single().Items);
    }

    [TestMethod]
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
        Assert.DoesNotContain("secret", json);
        Assert.DoesNotContain("user:", json);
        using (var doc = JsonDocument.Parse(json))
        {
            Assert.AreSequenceEqual(new string[] { "Services", "Sunday" }, doc.RootElement.GetProperty("folderPath").EnumerateArray().Select(e => e.GetString()));
            Assert.IsFalse(doc.RootElement.TryGetProperty("folderId", out _), "folder ids are not exported");
        }

        var other = await SidebarHarness.CreateAsync();
        var imported = await CreatePackageService(other).ImportPlaylistAsync(package);
        var catalog = await other.ReloadAsync();

        var landed = catalog.Playlists.Single(p => p.Id == imported.PlaylistId);
        Assert.AreSequenceEqual(new string[] { "Services", "Sunday" }, catalog.Folders.Select(f => f.Name));
        var sunday = catalog.Folders.Single(f => f.Name == "Sunday");
        Assert.AreEqual(sunday.Id, landed.FolderId);
        Assert.AreEqual(catalog.Folders.Single(f => f.Name == "Services").Id, sunday.ParentFolderId);
        Assert.AreEqual("rtsp://cam.local/stream", landed.Items.Last().Url);
    }

    [TestMethod]
    public async Task Import_reuses_an_existing_folder_with_the_same_name_and_rejects_a_bad_stream_scheme()
    {
        var h = await SidebarHarness.CreateAsync();
        var folder = SidebarHarness.Id(await h.Commands.CreateFolderAsync(null, "Services", default));
        var playlist = SidebarHarness.Id(await h.Commands.CreatePlaylistAsync(folder, "Morning", default));
        var package = Path.Combine(h.Root, "m.cpplaylist");
        var service = CreatePackageService(h);
        await service.ExportPlaylistAsync(playlist, package);

        var imported = await service.ImportPlaylistAsync(package);

        Assert.ContainsSingle(h.Catalog.Catalog.Folders);
        Assert.AreEqual(folder, h.Playlist(imported.PlaylistId).FolderId);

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
        await Assert.ThrowsAsync<InvalidOperationException>(act);
    }

    private static CollectionPackageService CreatePackageService(SidebarHarness h)
    {
        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var projects = new PresentationProjectService(h.Paths, cpres, NullLogger<PresentationProjectService>.Instance);
        var documents = new PresentationDocumentService(h.Paths, cpres, projects, NullLogger<PresentationDocumentService>.Instance);
        return new CollectionPackageService(h.Paths, h.Catalog, documents, cpres, NullLogger<CollectionPackageService>.Instance);
    }
}
