using ChurchPresenter.Backend.Content;

namespace ChurchPresenter.App.Tests.Services.Content;

/// <summary>
/// <c>.cplibrary</c> / <c>.cpplaylist</c> contracts (cplibrary and cpplaylist v1). I54, I55, I58, I61, I63.
/// </summary>
[TestClass]
public sealed class CollectionPackageContractTests
{
    [TestMethod]
    public async Task L_REQ_008_library_import_remaps_paths_under_Presentations_and_preview_writes_nothing()
    {
        var source = await ContentRootFixture.CreateAsync();
        var library = await source.AddLibraryAsync("Hymns", "Great Is Thy Faithfulness");
        var package = ContentRootFixture.NewTempPath(".cplibrary");
        await source.NewPackageService().ExportLibraryAsync(library.Id, package);
        var target = await ContentRootFixture.CreateAsync();
        var before = Directory.GetFileSystemEntries(target.Root, "*", SearchOption.AllDirectories).Length;

        await target.NewPackageService().PreviewLibraryImportAsync(package);
        Assert.AreEqual(before, Directory.GetFileSystemEntries(target.Root, "*", SearchOption.AllDirectories).Length, "preview writes nothing");

        var result = await target.NewPackageService().ImportLibraryAsync(package);

        var imported = (await target.ReloadAsync()).Libraries.Single(l => l.Id == result.LibraryId);
        Assert.StartsWith("Presentations", Assert.ContainsSingle(imported.Presentations).Path);
        Assert.IsFalse(Path.IsPathRooted(imported.Presentations[0].Path));
        Assert.ContainsSingle(e => e.Kind == ContentChangeKind.PackageImportCompleted, target.Events);
    }

    [TestMethod]
    public async Task P_REQ_007_playlist_import_keeps_order_and_duplicates_and_gives_new_item_ids()
    {
        var (playlist, target, result) = await ExportAndImportPlaylistAsync();

        var reloaded = await target.ReloadAsync();
        var imported = reloaded.Playlists.Single(p => p.Id == result.PlaylistId);
        Assert.AreSequenceEqual(playlist.Items.Select(i => i.ItemKind), imported.Items.Select(i => i.ItemKind));
        Assert.AreEqual(2, imported.Items.Count(i => i.ItemKind == PlaylistItemKind.PresentationReference), "duplicates keep their count");
        Assert.AreAllDistinct(imported.Items.Select(i => i.ItemId));
        Assert.IsEmpty(imported.Items.Select(i => i.ItemId).Intersect(playlist.Items.Select(i => i.ItemId)));
    }

    [TestMethod]
    [Ignore("Gap C351: CatalogService.LoadAsync puts every unassigned presentation into the auto library, so playlist-imported presentations gain a library.")]
    public async Task P_AC_009_playlist_import_adds_no_library_membership()
    {
        var (_, target, result) = await ExportAndImportPlaylistAsync();

        var reloaded = await target.ReloadAsync();

        Assert.DoesNotContain(p => result.ImportedPresentationPaths.Contains(p.Path), reloaded.Libraries.SelectMany(l => l.Presentations));
    }

    private static async Task<(PlaylistDto Playlist, ContentRootFixture Target, ImportedPlaylistPackageResult Result)> ExportAndImportPlaylistAsync()
    {
        var source = await ContentRootFixture.CreateAsync();
        var library = await source.AddLibraryAsync("Hymns", "It Is Well");
        var playlist = await source.AddMixedPlaylistAsync("Sunday", library.Presentations[0].Path);
        var package = ContentRootFixture.NewTempPath(".cpplaylist");
        await source.NewPackageService().ExportPlaylistAsync(playlist.Id, package);
        var target = await ContentRootFixture.CreateAsync();
        var result = await target.NewPackageService().ImportPlaylistAsync(package);
        return (playlist, target, result);
    }

    [TestMethod]
    public async Task I55_playlist_export_strips_stream_credentials_and_holds_no_machine_state_entry()
    {
        var source = await ContentRootFixture.CreateAsync();
        var playlist = new PlaylistDto
        {
            Id = Guid.NewGuid().ToString(),
            Name = "Streams",
            Items = [new PresentationRefDto { ItemId = Guid.NewGuid().ToString("N"), Kind = "videoStream", Label = "Cam", Url = "rtmp://user:secret@host/live" }],
        };
        source.Catalog.Catalog.Playlists.Add(playlist);
        await source.Catalog.SaveAsync();
        var package = ContentRootFixture.NewTempPath(".cpplaylist");

        await source.NewPackageService().ExportPlaylistAsync(playlist.Id, package);

        Assert.DoesNotContain("secret", ContentRootFixture.ReadEntry(package, "playlist.json"));
        Assert.DoesNotContain(n => n.StartsWith("MachineState", StringComparison.OrdinalIgnoreCase), ContentRootFixture.EntryNames(package));
    }

    [TestMethod]
    [Ignore("Gap C311: CreateUniqueCatalogId keeps the package library id when no local library has it.")]
    public async Task I61_library_import_never_reuses_the_package_library_id()
    {
        var source = await ContentRootFixture.CreateAsync();
        var library = await source.AddLibraryAsync("Hymns", "Crown Him");
        var package = ContentRootFixture.NewTempPath(".cplibrary");
        await source.NewPackageService().ExportLibraryAsync(library.Id, package);
        var target = await ContentRootFixture.CreateAsync();

        var result = await target.NewPackageService().ImportLibraryAsync(package);

        Assert.AreNotEqual(library.Id, result.LibraryId);
    }

    [TestMethod]
    [Ignore("Gap C314: PlaylistItemKindLiterals.Parse reads an unknown or externalPlan kind as a presentation row.")]
    public async Task P_REQ_003_import_rejects_an_externalPlan_row_before_any_write()
    {
        var package = ContentRootFixture.WriteRawPlaylistPackage(
            """{"id":"p","name":"Raw","items":[{"itemId":"a","kind":"externalPlan","label":"Plan"}]}""");
        var target = await ContentRootFixture.CreateAsync();
        var before = target.Catalog.Catalog.Playlists.Count;

        var act = () => target.NewPackageService().ImportPlaylistAsync(package);

        await Assert.ThrowsAsync<InvalidDataException>(act);
        Assert.HasCount(before, (await target.ReloadAsync()).Playlists);
    }

    [TestMethod]
    [Ignore("Gap C302: CollectionPackageService.WritePackageAsync writes the destination in place (FileMode.Create).")]
    public async Task I63_failed_library_export_leaves_the_old_package_byte_identical()
    {
        var source = await ContentRootFixture.CreateAsync();
        var library = await source.AddLibraryAsync("Hymns", "Abide With Me");
        var package = ContentRootFixture.NewTempPath(".cplibrary");
        await source.NewPackageService().ExportLibraryAsync(library.Id, package);
        var before = await File.ReadAllBytesAsync(package);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var act = () => source.NewPackageService().ExportLibraryAsync(library.Id, package, new CollectionPackageExportOptions(), cancelled.Token);

        await Assert.ThrowsAsync<OperationCanceledException>(act);
        Assert.AreSequenceEqual(before, (await File.ReadAllBytesAsync(package)));
    }

    [TestMethod]
    [Ignore("Gap C312: export writes Presentations/<Title>.cpres (capital P); target is presentations/.")]
    public async Task L_REQ_002_embedded_presentations_live_under_lowercase_presentations()
    {
        var source = await ContentRootFixture.CreateAsync();
        var library = await source.AddLibraryAsync("Hymns", "Nearer My God");
        var package = ContentRootFixture.NewTempPath(".cplibrary");

        await source.NewPackageService().ExportLibraryAsync(library.Id, package);

        Assert.IsNotEmpty(ContentRootFixture.EntryNames(package).Where(n => n.EndsWith(".cpres", StringComparison.Ordinal)));
        Assert.IsTrue(ContentRootFixture.EntryNames(package).Where(n => n.EndsWith(".cpres", StringComparison.Ordinal)).All(n => n.StartsWith("presentations/", StringComparison.Ordinal)));
    }
}
