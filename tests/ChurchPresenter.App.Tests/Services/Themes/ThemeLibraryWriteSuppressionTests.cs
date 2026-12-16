using ChurchPresenter.App.Tests.Structure;

using Microsoft.Extensions.Logging.Abstractions;

namespace ChurchPresenter.App.Tests.Services.Themes;

/// <summary>A theme save registers its files with the write suppressor, so the watcher never reloads the open theme (C456).</summary>
[TestClass]
public sealed class ThemeLibraryWriteSuppressionTests
{
    private static ThemeTemplate Seed(string id) => new()
    {
        Id = id,
        Name = id,
        Slides = { new ThemeTemplateSlide { Id = id + "-s1", Name = "Verse", Background = new SolidSlideBackground { Color = "#101010" } } },
    };

    [TestMethod]
    public async Task SaveThemeAsync_suppresses_the_theme_file_and_the_index()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        var suppressor = new ContentWriteSuppressor();
        var library = new ThemeLibraryService(paths, ContentStoreDefaults.Instance, NullLogger<ThemeLibraryService>.Instance, suppressor);

        await library.SaveThemeAsync(Seed("t1"));

        Assert.IsTrue(suppressor.IsSuppressed(paths.GetThemeFilePath("t1")));
        Assert.IsTrue(suppressor.IsSuppressed(paths.GetThemesIndexPath()));
    }

    [TestMethod]
    public async Task DeleteThemeAsync_suppresses_the_theme_file_and_the_index()
    {
        string root = Path.Combine(Path.GetTempPath(), "church-presenter-tests", Guid.NewGuid().ToString("N"));
        var paths = TestContentPaths.Create(root);
        await paths.EnsureDocumentsLayoutAsync();
        var plain = new ThemeLibraryService(paths, NullLogger<ThemeLibraryService>.Instance);
        await plain.SaveThemeAsync(Seed("t1"));
        var suppressor = new ContentWriteSuppressor();
        var library = new ThemeLibraryService(paths, ContentStoreDefaults.Instance, NullLogger<ThemeLibraryService>.Instance, suppressor);

        await library.DeleteThemeAsync("t1");

        Assert.IsTrue(suppressor.IsSuppressed(paths.GetThemeFilePath("t1")));
        Assert.IsTrue(suppressor.IsSuppressed(paths.GetThemesIndexPath()));
    }
}
