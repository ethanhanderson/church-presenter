using System.Text.Json;

using ChurchPresenter.App.Tests.Structure;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Themes;

/// <summary>Tests for <see cref="ThemeDocumentService"/> and <c>ThemeLibraryService.DeleteThemeAsync</c> (I143, I73). They use the real library and a temp content root.</summary>
[TestClass]
public sealed class ThemeDocumentServiceTests
{
    private static readonly JsonSerializerOptions JsonOptions = PresentationJsonSerialization.CreateOptions();

    private static async Task<(ThemeLibraryService Real, CountingLibrary Counting, ThemeDocumentService Service, string Root)> CreateAsync()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        var real = new ThemeLibraryService(paths, NullLogger<ThemeLibraryService>.Instance);
        var counting = new CountingLibrary(real);
        return (real, counting, new ThemeDocumentService(counting), root);
    }

    private static ThemeTemplate Seed(string id, string name) => new()
    {
        Id = id,
        Name = name,
        Slides = { new ThemeTemplateSlide { Id = id + "-s1", Name = "Verse", Roles = { "verse" }, Background = new SolidSlideBackground { Color = "#101010" } } },
    };

    [TestMethod]
    public async Task OpenAsync_returns_baseline_and_working_projection_and_throws_for_a_missing_theme()
    {
        var (real, _, service, _) = await CreateAsync();
        await real.SaveThemeAsync(Seed("t1", "One"));

        ThemeDocument doc = await service.OpenAsync("t1", CancellationToken.None);

        Assert.AreEqual("t1", doc.ThemeId);
        Assert.AreEqual("One", doc.Baseline.Name);
        Assert.AreEqual("theme:t1", doc.Working.SourcePath);
        Assert.AreEqual("t1-s1", doc.Working.Slides[0].Id);
        await Assert.ThrowsExactlyAsync<KeyNotFoundException>(() => service.OpenAsync("missing", CancellationToken.None));
    }

    [TestMethod]
    public async Task CommitAsync_saves_once_through_the_library_and_returns_the_new_baseline()
    {
        var (real, library, service, _) = await CreateAsync();
        await real.SaveThemeAsync(Seed("t1", "One"));
        ThemeDocument doc = await service.OpenAsync("t1", CancellationToken.None);
        doc.Working.Manifest.Title = "Renamed";

        ThemeDocument saved = await service.CommitAsync(doc, doc.Working, CancellationToken.None);

        Assert.AreEqual(1, library.SaveThemeCount);
        Assert.AreEqual(0, library.SaveCount);
        Assert.AreEqual(0, library.DeleteCount);
        Assert.AreEqual("Renamed", saved.Baseline.Name);
        Assert.AreEqual("Renamed", (await real.LoadThemeAsync("t1"))!.Name);
        Assert.AreEqual("Renamed", saved.Working.Manifest.Title);
    }

    [TestMethod]
    public async Task CommitAsync_throws_when_the_library_save_fails_so_the_caller_stays_dirty()
    {
        var (real, _, _, _) = await CreateAsync();
        await real.SaveThemeAsync(Seed("t1", "One"));
        var failing = new ThemeDocumentService(new CountingLibrary(real) { FailSave = true });
        ThemeDocument doc = await failing.OpenAsync("t1", CancellationToken.None);
        doc.Working.Manifest.Title = "Lost";

        await Assert.ThrowsAsync<IOException>(() => failing.CommitAsync(doc, doc.Working, CancellationToken.None));
        Assert.AreEqual("One", (await real.LoadThemeAsync("t1"))!.Name);
    }

    [TestMethod]
    public async Task Create_duplicate_and_delete_go_through_the_library_and_leave_the_source_theme_unchanged()
    {
        var (real, library, service, _) = await CreateAsync();

        ThemeDocument created = await service.CreateAsync(null, "", CancellationToken.None);
        Assert.AreEqual("16:9", created.Baseline.AspectRatio);
        Assert.AreEqual(1920, created.Baseline.BaseSize.Width);
        Assert.HasCount(1, created.Baseline.Slides);
        Assert.IsFalse(string.IsNullOrWhiteSpace(created.Baseline.Name));
        string createdJson = JsonSerializer.Serialize(created.Baseline.Slides, JsonOptions);

        ThemeDocument copy = await service.DuplicateAsync(created.ThemeId, CancellationToken.None);
        Assert.AreNotEqual(created.ThemeId, copy.ThemeId);
        Assert.AreEqual(created.Baseline.Name + " Copy", copy.Baseline.Name);
        Assert.AreNotEqual(created.Baseline.Slides[0].Id, copy.Baseline.Slides[0].Id);
        ThemeTemplate source = (await real.LoadThemeAsync(created.ThemeId))!;
        Assert.AreEqual(created.Baseline.Name, source.Name);
        Assert.AreEqual(createdJson, JsonSerializer.Serialize(source.Slides, JsonOptions));

        await service.DeleteAsync(copy.ThemeId, CancellationToken.None);
        Assert.AreEqual(1, library.DeleteCount);
        Assert.IsNull(await real.LoadThemeAsync(copy.ThemeId));
        Assert.IsNotNull(await real.LoadThemeAsync(created.ThemeId));
    }

    [TestMethod]
    public async Task CreateAsync_uses_the_base_size_of_the_aspect_ratio()
    {
        var (_, _, service, _) = await CreateAsync();
        ThemeDocument doc = await service.CreateAsync("Wide", "4:3", CancellationToken.None);
        Assert.AreEqual("Wide", doc.Baseline.Name);
        Assert.AreEqual(1440, doc.Baseline.BaseSize.Width);
    }

    [TestMethod]
    public async Task CreateFromSlideAsync_saves_a_theme_built_from_the_slide_and_leaves_the_slide_unchanged()
    {
        var (_, _, service, _) = await CreateAsync();
        var slide = new PresentationSlide { Id = "p1", SectionLabel = "Verse", LayoutType = "verse" };
        slide.Layers.Add(new TextLayer { Id = "l1", Content = "Hello" });
        string before = JsonSerializer.Serialize(slide, JsonOptions);

        ThemeDocument doc = await service.CreateFromSlideAsync("From slide", slide, "16:9", CancellationToken.None);

        Assert.AreEqual("From slide", doc.Baseline.Name);
        Assert.IsNotNull(doc.Baseline.Slides[0].Layers.OfType<TextLayer>().Single().TextBinding);
        Assert.AreEqual(before, JsonSerializer.Serialize(slide, JsonOptions));
    }

    [TestMethod]
    public async Task DeleteThemeAsync_removes_the_file_and_index_entry_and_keeps_other_themes()
    {
        var (real, _, _, root) = await CreateAsync();
        await real.SaveThemeAsync(Seed("a", "Alpha"));
        await real.SaveThemeAsync(Seed("b", "Beta"));

        await real.DeleteThemeAsync("a");

        Assert.IsNull(await real.LoadThemeAsync("a"));
        Assert.IsFalse(File.Exists(Path.Combine(root, "Themes", "a.json")));
        IReadOnlyList<ThemeTemplate> remaining = await real.LoadAsync();
        CollectionAssert.AreEqual(new[] { "b" }, remaining.Select(t => t.Id).ToArray());

        await real.DeleteThemeAsync("a");
        await real.DeleteThemeAsync("never-existed");
        Assert.HasCount(1, await real.LoadAsync());
    }

    [TestMethod]
    public void Service_sources_hold_no_live_dispatch_and_no_file_path_service_I143_I73()
    {
        string folder = Path.Combine(RepoLocator.Root, "apps", "windows", "ChurchPresenter.Application", "Services", "Themes");
        string[] forbidden = ["ICueDispatcher", "CuePipelineRuntime", "LayerRouter", "IContentDirectoryService", "IContentStore", "File.Write", "File.Delete", "System.IO"];
        foreach (string name in new[] { "ThemeDocumentProjection.cs", "IThemeDocumentService.cs" })
        {
            foreach (string line in File.ReadLines(Path.Combine(folder, name)))
            {
                string trimmed = line.TrimStart();
                if (trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("*", StringComparison.Ordinal))
                    continue;
                foreach (string token in forbidden)
                    Assert.DoesNotContain(token, line, $"{name}: {token}");
            }
        }
    }

    private sealed class CountingLibrary(IThemeLibraryService inner) : IThemeLibraryService
    {
        public int SaveThemeCount { get; private set; }

        public int SaveCount { get; private set; }

        public int DeleteCount { get; private set; }

        public bool FailSave { get; init; }

        public Task<IReadOnlyList<ThemeTemplate>> LoadAsync(CancellationToken cancellationToken = default) => inner.LoadAsync(cancellationToken);

        public Task<ThemeTemplate?> LoadThemeAsync(string themeId, CancellationToken cancellationToken = default) => inner.LoadThemeAsync(themeId, cancellationToken);

        public Task SaveAsync(IReadOnlyCollection<ThemeTemplate> themes, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return inner.SaveAsync(themes, cancellationToken);
        }

        public Task SaveThemeAsync(ThemeTemplate theme, CancellationToken cancellationToken = default)
        {
            SaveThemeCount++;
            return FailSave ? Task.FromException(new IOException("disk full")) : inner.SaveThemeAsync(theme, cancellationToken);
        }

        public Task DeleteThemeAsync(string themeId, CancellationToken cancellationToken = default)
        {
            DeleteCount++;
            return inner.DeleteThemeAsync(themeId, cancellationToken);
        }
    }
}
