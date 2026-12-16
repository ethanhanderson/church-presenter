using System.Text.Json;
using System.Text.Json.Serialization;

using ChurchPresenter.App.Tests.TestSupport;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Content;

[TestClass]
public sealed class ContentBootstrapServiceTests
{
    /// <summary>Matches <see cref="ContentBootstrapService"/> JSON options so migration reads the same shape tests write.</summary>
    private static JsonSerializerOptions MigrationJsonOptions() =>
        new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

    [TestMethod]
    public async Task InitializeAsync_migrates_legacy_aggregate_catalog_into_library_and_playlist_registries()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var jsonOptions = MigrationJsonOptions();

        await File.WriteAllTextAsync(
            paths.GetLibrariesJsonPath(),
            JsonSerializer.Serialize(
                new[]
                {
                    new LibraryDto
                    {
                        Id = "library-1",
                        Name = "Songs",
                        Presentations = new List<PresentationRefDto>
                        {
                            new() { Path = "Presentations/alpha.cpres", Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
                        },
                    },
                },
                jsonOptions));

        await File.WriteAllTextAsync(
            paths.GetPlaylistsJsonPath(),
            JsonSerializer.Serialize(
                new[]
                {
                    new PlaylistDto
                    {
                        Id = "playlist-1",
                        Name = "Sunday",
                        Items = new List<PresentationRefDto>
                        {
                            new() { Path = "Presentations/alpha.cpres", Title = "Alpha", UpdatedAt = "2026-01-01T00:00:00.000Z" },
                        },
                    },
                },
                jsonOptions));

        var migratedLibraries = JsonSerializer.Deserialize<List<LibraryDto>>(
                await File.ReadAllTextAsync(paths.GetLibrariesJsonPath()),
                MigrationJsonOptions());
        Assert.IsNotNull(migratedLibraries);
        Assert.ContainsSingle(migratedLibraries);
        var migratedPlaylists = JsonSerializer.Deserialize<List<PlaylistDto>>(
                await File.ReadAllTextAsync(paths.GetPlaylistsJsonPath()),
                MigrationJsonOptions());
        Assert.IsNotNull(migratedPlaylists);
        Assert.ContainsSingle(migratedPlaylists);

        var bootstrap = TestServiceFactory.CreateContentBootstrapService(paths);

        await bootstrap.InitializeAsync();

        Assert.IsTrue(File.Exists(paths.GetMigrationLastRunPath()));
        Assert.Contains("\"succeeded\": true", File.ReadAllText(paths.GetMigrationLastRunPath()));

        Assert.IsTrue(File.Exists(paths.GetLibrariesIndexPath()));
        Assert.IsTrue(File.Exists(paths.GetPlaylistsIndexPath()));
        Assert.Contains("Songs", File.ReadAllText(paths.GetLibraryManifestPath("Songs")));
        Assert.Contains("Sunday", File.ReadAllText(paths.GetPlaylistManifestPath("Sunday")));
        Assert.IsFalse(File.Exists(paths.GetLibrariesJsonPath()));
        Assert.IsFalse(File.Exists(paths.GetPlaylistsJsonPath()));
    }

    [TestMethod]
    public async Task InitializeAsync_migrates_legacy_appdata_catalog_when_aggregate_files_are_missing()
    {
        var docRoot = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var appData = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(docRoot, appData);
        await paths.EnsureDocumentsLayoutAsync();

        var jsonOptions = MigrationJsonOptions();
        var legacy = new CatalogDto
        {
            Libraries =
            [
                new LibraryDto { Id = "legacy-lib", Name = "From Legacy", Presentations = [] },
            ],
            Playlists = [],
        };
        var catalogPath = Path.Combine(appData, "catalog.json");
        await File.WriteAllTextAsync(
            catalogPath,
            JsonSerializer.Serialize(legacy, jsonOptions));

        Assert.IsNotNull(JsonSerializer.Deserialize<CatalogDto>(await File.ReadAllTextAsync(catalogPath), jsonOptions));

        var bootstrap = TestServiceFactory.CreateContentBootstrapService(paths);

        await bootstrap.InitializeAsync();

        Assert.IsTrue(File.Exists(paths.GetLibrariesIndexPath()));
        Assert.IsTrue(File.Exists(paths.GetLibraryManifestPath("From Legacy")));
        Assert.Contains("From Legacy", File.ReadAllText(paths.GetLibraryManifestPath("From Legacy")));
    }

    [TestMethod]
    public async Task InitializeAsync_leaves_empty_content_directory_without_catalog_files()
    {
        var docRoot = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(docRoot);
        await paths.EnsureDocumentsLayoutAsync();

        var bootstrap = TestServiceFactory.CreateContentBootstrapService(paths);

        await bootstrap.InitializeAsync();

        Assert.IsFalse(File.Exists(paths.GetLibrariesJsonPath()));
        Assert.IsFalse(File.Exists(paths.GetPlaylistsJsonPath()));
    }

    [TestMethod]
    public async Task InitializeAsync_updates_root_manifest_schema_and_last_migrated_timestamp()
    {
        var docRoot = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(docRoot);
        await paths.EnsureDocumentsLayoutAsync();

        var bootstrap = TestServiceFactory.CreateContentBootstrapService(paths);

        await bootstrap.InitializeAsync();

        var manifest = JsonSerializer.Deserialize<ContentRootManifest>(
            await File.ReadAllTextAsync(paths.GetContentRootManifestPath()),
            MigrationJsonOptions());

        Assert.IsNotNull(manifest);
        Assert.AreEqual(3, manifest!.SchemaVersion);
        Assert.IsFalse(string.IsNullOrWhiteSpace(manifest.LastMigratedAt));
        Assert.AreEqual("onedrive-documents", manifest.PortableRootKind);
        Assert.IsNotEmpty(manifest.ResetWorkflow);
    }

    [TestMethod]
    public async Task InitializeAsync_imports_legacy_theme_file_into_canonical_theme_storage()
    {
        var docRoot = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(docRoot);
        await paths.EnsureDocumentsLayoutAsync();

        Directory.CreateDirectory(Path.GetDirectoryName(paths.GetThemesJsonPath())!);
        await File.WriteAllTextAsync(
            paths.GetThemesJsonPath(),
            JsonSerializer.Serialize(
                new ThemeLibraryFile
                {
                    Themes =
                    [
                        new ThemeTemplate
                        {
                            Id = "theme-legacy",
                            Name = "Legacy Theme",
                            Slides = [],
                        },
                    ],
                },
                MigrationJsonOptions()));

        var bootstrap = TestServiceFactory.CreateContentBootstrapService(paths);

        await bootstrap.InitializeAsync();

        Assert.IsTrue(File.Exists(paths.GetThemesIndexPath()));
        Assert.IsTrue(File.Exists(paths.GetThemeFilePath("theme-legacy")));
        Assert.IsFalse(File.Exists(paths.GetThemesJsonPath()));
    }

    [TestMethod]
    public async Task InitializeAsync_creates_missing_content_directory_and_leaves_it_empty_when_no_catalog_exists()
    {
        var docRoot = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(docRoot);
        Directory.Delete(docRoot, recursive: true);

        var bootstrap = TestServiceFactory.CreateContentBootstrapService(paths);

        await bootstrap.InitializeAsync();

        Assert.IsTrue(Directory.Exists(paths.GetLibrariesRootDirectory()));
        Assert.IsTrue(Directory.Exists(paths.GetPlaylistsRootDirectory()));
        Assert.IsTrue(Directory.Exists(paths.GetPresentationsRootDirectory()));
        Assert.IsFalse(File.Exists(paths.GetLibrariesJsonPath()));
        Assert.IsFalse(File.Exists(paths.GetPlaylistsJsonPath()));
    }
}