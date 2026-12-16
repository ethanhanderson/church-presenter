using System.IO.Compression;
using System.Text;

using ChurchPresenter.App.Tests.TestSupport;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Content;

/// <summary>
/// A real temp content root (the app's JSON database) with real registries, a real catalog, and real package services.
/// Only <see cref="IContentDirectoryService"/> is a path table (see <see cref="TestContentPaths"/>), not the unit under test.
/// </summary>
internal sealed class ContentRootFixture
{
    private ContentRootFixture(string root, FakeContentDirectoryService paths)
    {
        Root = root;
        Paths = paths;
    }

    public string Root { get; }

    public FakeContentDirectoryService Paths { get; }

    public ContentChangeBus Bus { get; } = new(NullLogger<ContentChangeBus>.Instance);

    public List<ContentChangeEvent> Events { get; } = new();

    public CatalogService Catalog { get; private set; } = null!;

    public static async Task<ContentRootFixture> CreateAsync()
    {
        var root = NewTempPath();
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        var fixture = new ContentRootFixture(root, paths);
        fixture.Bus.Changed += (_, change) => fixture.Events.Add(change);
        fixture.Catalog = fixture.NewCatalog();
        await fixture.Catalog.LoadAsync();
        return fixture;
    }

    public static string NewTempPath(string? extension = null) =>
        Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N") + (extension ?? string.Empty));

    /// <summary>A fresh catalog over the same files, so a test proves the disk and not the memory.</summary>
    public CatalogService NewCatalog() => new(
        Paths,
        new LibraryRegistryService(Paths, NullLogger<LibraryRegistryService>.Instance),
        new PlaylistRegistryService(Paths, NullLogger<PlaylistRegistryService>.Instance),
        new CpresDocumentService(NullLogger<CpresDocumentService>.Instance),
        new ContentMaintenanceLogService(Paths, NullLogger<ContentMaintenanceLogService>.Instance),
        NullLogger<CatalogService>.Instance,
        Bus);

    public async Task<CatalogDto> ReloadAsync()
    {
        var fresh = NewCatalog();
        await fresh.LoadAsync(ContentMaintenanceTrigger.ExternalSync);
        return fresh.Catalog;
    }

    public CollectionPackageService NewPackageService(CatalogService? catalog = null)
    {
        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var projects = new PresentationProjectService(Paths, cpres, NullLogger<PresentationProjectService>.Instance);
        var documents = new PresentationDocumentService(Paths, cpres, projects, NullLogger<PresentationDocumentService>.Instance);
        return new CollectionPackageService(Paths, catalog ?? Catalog, documents, cpres, NullLogger<CollectionPackageService>.Instance, contentChanges: Bus);
    }

    public SupportPackageService NewSupportService() => new(Paths, contentChanges: Bus);

    public SharedConfigService NewSharedConfig() => new(Paths, NullLogger<SharedConfigService>.Instance);

    public MachineStateService NewMachineState() => new(Paths, NullLogger<MachineStateService>.Instance);

    /// <summary>Writes a presentation bundle and returns its content-relative path.</summary>
    public string WritePresentation(string title) =>
        Paths.ToContentRelativePath(
            TestPresentationBundles.WriteBundle(Paths.GetPresentationsDirectory(), title + ".cpres", title, Guid.NewGuid().ToString("N")));

    /// <summary>Adds a library with the given presentations, saves, and reloads so paths are the migrated folder paths.</summary>
    public async Task<LibraryDto> AddLibraryAsync(string name, params string[] titles)
    {
        foreach (var title in titles)
            WritePresentation(title);
        await Catalog.LoadAsync();
        var refs = Catalog.Catalog.Libraries
            .SelectMany(l => l.Presentations)
            .Where(p => titles.Contains(p.Title, StringComparer.OrdinalIgnoreCase))
            .GroupBy(p => p.Path, StringComparer.OrdinalIgnoreCase)
            .Select(g => PresentationRefDto.CreatePresentationOccurrence(g.Key, g.First().Title, DateTime.UtcNow.ToString("O")))
            .ToList();
        foreach (var library in Catalog.Catalog.Libraries)
            library.Presentations.RemoveAll(p => refs.Any(r => string.Equals(r.Path, p.Path, StringComparison.OrdinalIgnoreCase)));
        var created = new LibraryDto { Id = Guid.NewGuid().ToString(), Name = name, Presentations = refs };
        Catalog.Catalog.Libraries.Add(created);
        await Catalog.SaveAsync();
        return created;
    }

    /// <summary>Adds a playlist with one presentation occurrence twice, a header, a placeholder, and a video stream.</summary>
    public async Task<PlaylistDto> AddMixedPlaylistAsync(string name, string presentationPath)
    {
        var playlist = new PlaylistDto
        {
            Id = Guid.NewGuid().ToString(),
            Name = name,
            Items =
            [
                PresentationRefDto.CreateHeader("Welcome"),
                PresentationRefDto.CreatePresentationOccurrence(presentationPath, "Song", DateTime.UtcNow.ToString("O")),
                PresentationRefDto.CreatePlaceholder("Sermon", "TBD"),
                PresentationRefDto.CreatePresentationOccurrence(presentationPath, "Song", DateTime.UtcNow.ToString("O")),
            ],
        };
        Catalog.Catalog.Playlists.Add(playlist);
        await Catalog.SaveAsync();
        return playlist;
    }

    public static string ReadEntry(string archivePath, string entryName)
    {
        using var zip = ZipFile.OpenRead(archivePath);
        var entry = zip.GetEntry(entryName) ?? throw new InvalidOperationException($"No entry {entryName}.");
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    public static IReadOnlyList<string> EntryNames(string archivePath)
    {
        using var zip = ZipFile.OpenRead(archivePath);
        return zip.Entries.Select(e => e.FullName).ToList();
    }

    /// <summary>Copies an archive and replaces one entry's bytes (keeps the manifest), to plant a tampered entry.</summary>
    public static string WithReplacedEntry(string archivePath, string entryName, string newContent)
    {
        var copy = NewTempPath(Path.GetExtension(archivePath));
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.Copy(archivePath, copy);
        using var zip = ZipFile.Open(copy, ZipArchiveMode.Update);
        zip.GetEntry(entryName)?.Delete();
        using (var writer = new StreamWriter(zip.CreateEntry(entryName).Open(), new UTF8Encoding(false)))
            writer.Write(newContent);
        return copy;
    }

    /// <summary>Builds a playlist package by hand so a test can plant rows the writer would never produce.</summary>
    public static string WriteRawPlaylistPackage(string playlistJson)
    {
        var path = NewTempPath(".cpplaylist");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var fs = File.Create(path);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        void Write(string name, string content)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
            writer.Write(content);
        }

        Write("manifest.json", """{"formatVersion":"1.0.0","packageType":"playlist","name":"Raw","exportedAt":"2026-01-01T00:00:00.0000000Z"}""");
        Write("playlist.json", playlistJson);
        return path;
    }
}
