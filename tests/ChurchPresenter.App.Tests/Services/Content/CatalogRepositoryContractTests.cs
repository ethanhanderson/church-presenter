using ChurchPresenter.Core.Cpres;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Content;

/// <summary>
/// Data-layer contracts of the content-root JSON store (the app's database): <see cref="ICatalogService"/>,
/// <see cref="ILibraryRegistryService"/>, <see cref="IPlaylistRegistryService"/>, <see cref="IContentStore"/>.
/// Real temp file system, fresh service instances for every read-back. I56, I67, I68.
/// </summary>
[TestClass]
public sealed class CatalogRepositoryContractTests
{
    [TestMethod]
    public async Task I67_catalog_save_is_visible_to_a_fresh_instance_with_order_ids_and_duplicates()
    {
        var f = await ContentRootFixture.CreateAsync();
        var library = await f.AddLibraryAsync("Hymns", "Amazing Grace", "Be Thou My Vision");
        var songPath = library.Presentations[0].Path;
        var first = await f.AddMixedPlaylistAsync("Sunday", songPath);
        var second = await f.AddMixedPlaylistAsync("Wednesday", songPath);

        var reloaded = await f.ReloadAsync();

        Assert.IsTrue(Sequences.ContainsInOrder(reloaded.Playlists.Select(p => p.Id), [first.Id, second.Id]));
        var sunday = reloaded.Playlists.Single(p => p.Id == first.Id);
        Assert.AreSequenceEqual(first.Items.Select(i => i.ItemId), sunday.Items.Select(i => i.ItemId));
        Assert.AreEqual(2, sunday.Items.Count(i => i.Path == songPath), "duplicate occurrences are valid rows (I6)");
        Assert.AreSequenceEqual(
            library.Presentations.Select(p => p.Path),
            reloaded.Libraries.Single(l => l.Id == library.Id).Presentations.Select(p => p.Path),
            SequenceOrder.InAnyOrder);
    }

    [TestMethod]
    public async Task I67_one_save_publishes_exactly_one_CatalogRefreshed_after_the_files_are_written()
    {
        var f = await ContentRootFixture.CreateAsync();
        f.Catalog.Catalog.Playlists.Add(new PlaylistDto { Id = Guid.NewGuid().ToString(), Name = "Easter" });
        var visibleAtPublish = false;
        f.Bus.Changed += (_, change) =>
        {
            if (change.Kind == ContentChangeKind.CatalogRefreshed)
                visibleAtPublish = File.ReadAllText(f.Paths.GetPlaylistsIndexPath()).Contains("Easter");
        };
        f.Events.Clear();

        await f.Catalog.SaveAsync();

        Assert.ContainsSingle(f.Events.Where(e => e.Kind == ContentChangeKind.CatalogRefreshed));
        Assert.IsTrue(visibleAtPublish, "the event is published after the last write");
    }

    [TestMethod]
    public async Task ExternalSync_load_writes_no_file_and_publishes_nothing()
    {
        var f = await ContentRootFixture.CreateAsync();
        await f.AddLibraryAsync("Hymns", "Holy Holy Holy");
        var index = f.Paths.GetLibrariesIndexPath();
        var before = File.GetLastWriteTimeUtc(index);
        f.Events.Clear();

        var fresh = f.NewCatalog();
        await fresh.LoadAsync(ContentMaintenanceTrigger.ExternalSync);

        Assert.AreEqual(before, File.GetLastWriteTimeUtc(index));
        Assert.IsEmpty(f.Events);
        Assert.Contains(l => l.Name == "Hymns", fresh.Catalog.Libraries);
    }

    [TestMethod]
    [DataRow(ContentMaintenanceTrigger.Startup)]
    [DataRow(ContentMaintenanceTrigger.Default)]
    public async Task I67_I68_catalog_repair_never_moves_the_Configurations_folder_so_a_shared_config_save_survives_the_next_load(
        ContentMaintenanceTrigger trigger)
    {
        // Configurations/Manifest.json has the same name as a presentation manifest.json on a case-insensitive file system.
        var f = await ContentRootFixture.CreateAsync();
        var shared = f.NewSharedConfig();
        await shared.LoadAsync();
        shared.UpdateOutput(o => o.Looks.Add(new OutputLookDefinition { Id = "look-music-copy", Name = "Music copy" }));
        await shared.SaveAsync();
        Assert.IsTrue(File.Exists(f.Paths.GetConfigurationsManifestPath()));

        await f.NewCatalog().LoadAsync(trigger);

        var fresh = f.NewSharedConfig();
        await fresh.LoadAsync();
        Assert.ContainsSingle(look => look.Id == "look-music-copy" && look.Name == "Music copy", fresh.Output.Looks);
        Assert.IsTrue(File.Exists(f.Paths.GetSharedConfigPath("Output")));
        Assert.IsEmpty(Directory.GetDirectories(f.Paths.GetPresentationsRootDirectory(), "Configurations*", SearchOption.AllDirectories));
        var log = await new ContentMaintenanceLogService(f.Paths, NullLogger<ContentMaintenanceLogService>.Instance).ReadRecentEntriesAsync();
        Assert.DoesNotContain(entry => entry.EventType == "orphan-bundle-moved", log);
    }

    [TestMethod]
    public async Task I68_catalog_repair_still_moves_a_readable_orphan_presentation_folder_into_Presentations()
    {
        var f = await ContentRootFixture.CreateAsync();
        var orphan = TestPresentationBundles.WriteBundle(f.Root, "Orphan Song", "Orphan Song", "orphan-1");

        await f.NewCatalog().LoadAsync(ContentMaintenanceTrigger.Startup);

        Assert.IsFalse(Directory.Exists(orphan));
        Assert.IsTrue(CpresStoragePaths.IsFolderDocument(Path.Combine(f.Paths.GetPresentationsRootDirectory(), "Orphan Song")));
    }

    [TestMethod]
    public async Task Removing_a_playlist_and_saving_deletes_its_folder_and_index_entry_and_keeps_the_presentation()
    {
        var f = await ContentRootFixture.CreateAsync();
        var library = await f.AddLibraryAsync("Hymns", "Doxology");
        var playlist = await f.AddMixedPlaylistAsync("Temp", library.Presentations[0].Path);
        var playlistFolder = Path.GetDirectoryName(Directory.GetFiles(f.Paths.GetPlaylistsRootDirectory(), "Playlist.json", SearchOption.AllDirectories).Single(p => File.ReadAllText(p).Contains(playlist.Id)))!;

        f.Catalog.Catalog.Playlists.RemoveAll(p => p.Id == playlist.Id);
        await f.Catalog.SaveAsync();

        Assert.IsFalse(Directory.Exists(playlistFolder));
        Assert.DoesNotContain(playlist.Id, File.ReadAllText(f.Paths.GetPlaylistsIndexPath()));
        Assert.ContainsSingle((await f.ReloadAsync()).Libraries.Single(l => l.Id == library.Id).Presentations);
    }

    [TestMethod]
    public async Task I56_renaming_a_library_renames_its_folder_and_keeps_its_id()
    {
        var f = await ContentRootFixture.CreateAsync();
        var library = await f.AddLibraryAsync("Old Name", "Rock of Ages");

        f.Catalog.Catalog.Libraries.Single(l => l.Id == library.Id).Name = "New Name";
        await f.Catalog.SaveAsync();

        var root = f.Paths.GetLibrariesRootDirectory();
        Assert.IsTrue(Directory.Exists(Path.Combine(root, "New Name")));
        Assert.IsFalse(Directory.Exists(Path.Combine(root, "Old Name")));
        Assert.AreEqual(library.Id, Assert.ContainsSingle(l => l.Name == "New Name", (await f.ReloadAsync()).Libraries).Id);
        Assert.DoesNotContain(library.Id, Directory.GetDirectories(root).Select(Path.GetFileName), "ids live only in JSON (I56)");
    }

    [TestMethod]
    public async Task I67_registry_save_appends_a_new_entry_and_load_by_id_returns_it_with_a_fresh_instance()
    {
        var f = await ContentRootFixture.CreateAsync();
        var registry = new PlaylistRegistryService(f.Paths, NullLogger<PlaylistRegistryService>.Instance);
        await registry.SaveAsync(new PlaylistManifest { Id = "p-1", Name = "First" });
        await registry.SaveAsync(new PlaylistManifest { Id = "p-2", Name = "First", Items = [PresentationRefDto.CreateHeader("H")] });

        var fresh = new PlaylistRegistryService(f.Paths, NullLogger<PlaylistRegistryService>.Instance);
        var index = await fresh.LoadIndexAsync();
        var loaded = await fresh.LoadAsync("p-2");

        Assert.AreSequenceEqual(new[] { "p-1", "p-2" }, index.Entries.Select(e => e.Id).TakeLast(2));
        Assert.AreEqual("First_2", index.Entries.Single(e => e.Id == "p-2").FolderName, "a name collision gets _2 (LIB-007)");
        Assert.ContainsSingle(i => i.Label == "H", loaded!.Items);
        Assert.IsNull((await fresh.LoadAsync("missing")));
    }

    [TestMethod]
    public async Task Registry_delete_removes_the_folder_and_entry_and_never_touches_presentations_or_media()
    {
        var f = await ContentRootFixture.CreateAsync();
        var library = await f.AddLibraryAsync("Seasonal", "Joy to the World");
        var media = Path.Combine(f.Paths.GetMediaRootDirectory(), "loop.mp4");
        await File.WriteAllTextAsync(media, "video");
        var presentationFolders = Directory.GetDirectories(f.Paths.GetPresentationsRootDirectory());
        var registry = new LibraryRegistryService(f.Paths, NullLogger<LibraryRegistryService>.Instance);

        await registry.DeleteAsync(library.Id);

        Assert.IsNull((await registry.LoadAsync(library.Id)));
        Assert.IsFalse(Directory.Exists(Path.Combine(f.Paths.GetLibrariesRootDirectory(), "Seasonal")));
        Assert.AreSequenceEqual(presentationFolders, Directory.GetDirectories(f.Paths.GetPresentationsRootDirectory()), SequenceOrder.InAnyOrder);
        Assert.IsTrue(File.Exists(media), "I52");
    }

    [TestMethod]
    public async Task I63_TryWriteJsonAsync_failure_leaves_the_old_file_unchanged()
    {
        var f = await ContentRootFixture.CreateAsync();
        var path = Path.Combine(f.Root, "probe.json");
        await File.WriteAllTextAsync(path, """{"value":"old"}""");
        var store = ContentStoreDefaults.Instance;

        var act = () => store.TryWriteJsonAsync(path, new ThrowingValue(), new System.Text.Json.JsonSerializerOptions());

        await Assert.ThrowsAsync<InvalidOperationException>(act);
        Assert.AreEqual("""{"value":"old"}""", (await File.ReadAllTextAsync(path)));
        Assert.IsEmpty(Directory.GetFiles(f.Root, "*.tmp"));
    }

    [TestMethod]
    [Ignore("Gap C304: IContentStore.WriteJsonAsync (registries, Configurations, MachineState) writes in place, so a failed write truncates the file.")]
    public async Task I63_WriteJsonAsync_failure_leaves_the_old_file_unchanged()
    {
        var f = await ContentRootFixture.CreateAsync();
        var path = Path.Combine(f.Root, "probe.json");
        await File.WriteAllTextAsync(path, """{"value":"old"}""");

        var act = () => ContentStoreDefaults.Instance.WriteJsonAsync(path, new ThrowingValue(), new System.Text.Json.JsonSerializerOptions());

        await Assert.ThrowsAsync<Exception>(act);
        Assert.AreEqual("""{"value":"old"}""", (await File.ReadAllTextAsync(path)));
    }

    [TestMethod]
    [Ignore("Gap C336: CatalogService.SaveAsync logs a failed manifest write and still reports success.")]
    public async Task Catalog_save_reports_a_failed_manifest_write_to_the_caller()
    {
        var f = await ContentRootFixture.CreateAsync();
        var library = await f.AddLibraryAsync("Locked", "Be Still");
        var manifest = Directory.GetFiles(f.Paths.GetLibrariesRootDirectory(), "Library.json", SearchOption.AllDirectories)
            .Single(p => File.ReadAllText(p).Contains(library.Id));
        File.Delete(manifest);
        Directory.CreateDirectory(manifest); // A folder where the file must go makes the write fail.
        f.Catalog.Catalog.Libraries.Single(l => l.Id == library.Id).Description = "changed";

        var act = () => f.Catalog.SaveAsync();

        await Assert.ThrowsAsync<Exception>(act);
    }

    /// <summary>A value whose serialization throws midway, to simulate a failed write.</summary>
    private sealed class ThrowingValue
    {
        public string First => "written";

        public string Second => throw new InvalidOperationException("Simulated serializer failure.");
    }
}
