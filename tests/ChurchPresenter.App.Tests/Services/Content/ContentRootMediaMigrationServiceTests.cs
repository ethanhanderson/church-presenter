using System.Text.Json;

using ChurchPresenter.App.Tests.TestSupport;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Content;

[TestClass]
public sealed class ContentRootMediaMigrationServiceTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    [TestMethod]
    public async Task RunAsync_bulk_rewrites_media_index_themes_and_referenced_presentations()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var mediaFilePath = Path.Combine(paths.GetManagedMediaFilesDirectory(), "walkin.mp4");
        Directory.CreateDirectory(Path.GetDirectoryName(mediaFilePath)!);
        await File.WriteAllTextAsync(mediaFilePath, "media");

        var mediaIndex = new MediaLibraryIndex
        {
            Items =
            [
                new MediaLibraryItem
                {
                    Id = "media-1",
                    Name = "Walk In",
                    Path = "Media/Files/walkin.mp4",
                    Type = "video",
                    CueDefaults = new MediaCueDefaults
                    {
                        Target = "slideBackgroundMedia",
                        Transition = new SlideTransition { Type = "Fade", Duration = 0 },
                    },
                },
            ],
        };

        await WriteJsonAsync(paths.GetMediaIndexPath(), mediaIndex);

        var themeLibrary = new ThemeLibraryService(paths, NullLogger<ThemeLibraryService>.Instance);
        await themeLibrary.SaveAsync(
            [
                new ThemeTemplate
                {
                    Id = "theme-1",
                    Name = "Song Theme",
                    Slides =
                    [
                        new ThemeTemplateSlide
                        {
                            Id = "theme-slide-1",
                            Name = "Verse",
                            MediaCues =
                            [
                                new SlideMediaCue
                                {
                                    Id = "theme-cue-1",
                                    MediaId = "Media/Files/walkin.mp4",
                                    MediaType = "video",
                                    Target = "slideBackgroundMedia",
                                },
                            ],
                        },
                    ],
                },
            ]);

        var libraryRegistry = new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance);
        await libraryRegistry.SaveAsync(new LibraryManifest
        {
            Id = "library-1",
            Name = "Songs",
            CreatedAt = "2026-01-01T00:00:00.000Z",
            Presentations =
            [
                new PresentationRefDto
                {
                    Path = @"Presentations\song-a.cpres",
                    Title = "Song A",
                    UpdatedAt = "2026-01-01T00:00:00.000Z",
                },
            ],
        });

        var cpres = new CpresDocumentService(NullLogger<CpresDocumentService>.Instance);
        var projectService = new PresentationProjectService(
            paths,
            cpres,
            NullLogger<PresentationProjectService>.Instance);

        projectService.Save(
            new PresentationProject
            {
                Manifest = new PresentationManifest
                {
                    PresentationId = "song-a",
                    Title = "Song A",
                    CreatedAt = "2026-01-01T00:00:00.000Z",
                    UpdatedAt = "2026-01-01T00:00:00.000Z",
                },
                Slides =
                [
                    new PresentationSlide
                    {
                        Id = "slide-1",
                        MediaCues =
                        [
                            new SlideMediaCue
                            {
                                Id = "cue-1",
                                MediaId = "Media/Files/walkin.mp4",
                                MediaType = "video",
                                Target = "slideBackgroundMedia",
                            },
                        ],
                    },
                ],
                Arrangement = new PresentationArrangement
                {
                    Order = ["slide-1"],
                },
            },
            "Presentations/song-a.cpres");

        var service = CreateService(paths);

        var result = await service.RunAsync();

        Assert.IsEmpty(result.Issues);
        Assert.Contains(path => path.EndsWith("Media/Index.json", StringComparison.OrdinalIgnoreCase), result.RewrittenPaths);
        Assert.Contains(path => path.EndsWith("Themes/Index.json", StringComparison.OrdinalIgnoreCase), result.RewrittenPaths);
        Assert.Contains(path => path.EndsWith("Themes/theme-1.json", StringComparison.OrdinalIgnoreCase), result.RewrittenPaths);
        Assert.Contains(path => path.EndsWith("Presentations/song-a.cpres", StringComparison.OrdinalIgnoreCase), result.RewrittenPaths);

        var rewrittenIndex = await ReadJsonAsync<MediaLibraryIndex>(paths.GetMediaIndexPath());
        Assert.ContainsSingle(rewrittenIndex.Items);
        Assert.AreEqual("mediaUnderlay", rewrittenIndex.Items[0].CueDefaults.Target);
        Assert.IsNotNull(rewrittenIndex.Items[0].CueDefaults.Transition);
        Assert.AreEqual("fade", rewrittenIndex.Items[0].CueDefaults.Transition!.Type);

        var rewrittenTheme = (await themeLibrary.LoadAsync()).Single();
        Assert.AreEqual("Walk In", rewrittenTheme.Slides.Single().MediaCues!.Single().DisplayName);
        Assert.AreEqual("mediaUnderlay", rewrittenTheme.Slides.Single().MediaCues!.Single().Target);

        var reopenedProject = projectService.Open("Presentations/song-a.cpres");
        Assert.AreEqual("Walk In", reopenedProject.Slides.Single().MediaCues.Single().DisplayName);
        Assert.AreEqual("mediaUnderlay", reopenedProject.Slides.Single().MediaCues.Single().Target);

        var rewrittenLibrary = await libraryRegistry.LoadAsync("library-1");
        Assert.IsNotNull(rewrittenLibrary);
        Assert.AreEqual("Presentations/song-a.cpres", rewrittenLibrary!.Presentations.Single().Path);
    }

    [TestMethod]
    public async Task RunAsync_reports_missing_presentations_and_unresolved_cue_metadata()
    {
        var root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();

        var libraryRegistry = new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance);
        await libraryRegistry.SaveAsync(new LibraryManifest
        {
            Id = "library-1",
            Name = "Songs",
            CreatedAt = "2026-01-01T00:00:00.000Z",
            Presentations =
            [
                new PresentationRefDto
                {
                    Path = "Presentations/existing.cpres",
                    Title = "Existing",
                    UpdatedAt = "2026-01-01T00:00:00.000Z",
                },
                new PresentationRefDto
                {
                    Path = "Presentations/missing.cpres",
                    Title = "Missing",
                    UpdatedAt = "2026-01-01T00:00:00.000Z",
                },
            ],
        });

        var projectService = new PresentationProjectService(
            paths,
            new CpresDocumentService(NullLogger<CpresDocumentService>.Instance),
            NullLogger<PresentationProjectService>.Instance);

        projectService.Save(
            new PresentationProject
            {
                Manifest = new PresentationManifest
                {
                    PresentationId = "existing",
                    Title = "Existing",
                    CreatedAt = "2026-01-01T00:00:00.000Z",
                    UpdatedAt = "2026-01-01T00:00:00.000Z",
                },
                Slides =
                [
                    new PresentationSlide
                    {
                        Id = "slide-1",
                        MediaCues =
                        [
                            new SlideMediaCue
                            {
                                Id = "cue-1",
                                MediaId = "Media/Files/unknown.mp4",
                                MediaType = "video",
                                Target = "mediaUnderlay",
                            },
                        ],
                    },
                ],
                Arrangement = new PresentationArrangement
                {
                    Order = ["slide-1"],
                },
            },
            "Presentations/existing.cpres");

        var service = CreateService(paths);

        var result = await service.RunAsync();

        Assert.Contains("presentation-missing", result.Issues.Select(issue => issue.Code));
        Assert.Contains("cue-display-name-unresolved", result.Issues.Select(issue => issue.Code));
        Assert.Contains("cue-media-reference-missing", result.Issues.Select(issue => issue.Code));
    }

    private static ContentRootMediaMigrationService CreateService(IContentDirectoryService paths)
    {
        var libraryRegistry = new LibraryRegistryService(paths, NullLogger<LibraryRegistryService>.Instance);
        var playlistRegistry = new PlaylistRegistryService(paths, NullLogger<PlaylistRegistryService>.Instance);
        var projectService = new PresentationProjectService(
            paths,
            new CpresDocumentService(NullLogger<CpresDocumentService>.Instance),
            NullLogger<PresentationProjectService>.Instance);
        var themeLibrary = new ThemeLibraryService(paths, NullLogger<ThemeLibraryService>.Instance);

        return new ContentRootMediaMigrationService(
            paths,
            libraryRegistry,
            playlistRegistry,
            projectService,
            themeLibrary,
            NullLogger<ContentRootMediaMigrationService>.Instance);
    }

    private static async Task WriteJsonAsync<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(value, JsonOptions));
    }

    private static async Task<T> ReadJsonAsync<T>(string path)
    {
        var json = await File.ReadAllTextAsync(path);
        return JsonSerializer.Deserialize<T>(json, JsonOptions)!;
    }
}