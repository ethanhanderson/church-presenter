using ChurchPresenter.App.Tests.Reference;

using FluentAssertions;

namespace ChurchPresenter.App.Tests.Structure;

/// <summary>
/// Structural verifiers for the Show sidebar skeleton. They read source text, so they run without WinUI.
/// Enforces INVARIANTS.md I2 and I3.
/// </summary>
[ReferenceArea(ReferenceAreas.ContentManagement)]
public sealed class SidebarStructureTests
{
    private static readonly string[] SidebarFolders =
    {
        Path.Combine("apps", "windows", "ChurchPresenter", "Features", "Show", "Sidebar"),
        Path.Combine("apps", "windows", "ChurchPresenter", "ViewModels", "Show", "Sidebar"),
    };

    private static readonly string[] ForbiddenInSidebar = { "App.Services", "CuePipelineRuntime" };

    [Fact]
    public void I3_sidebar_sources_do_not_resolve_services_or_touch_the_pipeline_runtime()
    {
        var files = SidebarFolders
            .Select(folder => Path.Combine(RepoLocator.Root, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories))
            .Where(file => file.EndsWith(".cs", StringComparison.Ordinal) || file.EndsWith(".xaml", StringComparison.Ordinal))
            .ToList();

        files.Should().NotBeEmpty("the sidebar folders must exist, or this check proves nothing");
        FindViolations(files.ToDictionary(file => file, File.ReadAllText), ForbiddenInSidebar)
            .Should().BeEmpty("sidebar views and view models get services by constructor injection (LIB-077, I3)");
    }

    [Fact]
    public void I3_detector_reports_a_forbidden_token()
    {
        var sources = new Dictionary<string, string> { ["Fake.cs"] = "var x = App.Services.GetService<object>();" };
        FindViolations(sources, ForbiddenInSidebar).Should().ContainSingle().Which.Should().Contain("Fake.cs");
    }

    [Fact]
    public void I2_application_project_does_not_reference_Microsoft_UI()
    {
        var appDir = Path.Combine(RepoLocator.Root, "apps", "windows", "ChurchPresenter.Application");
        var sep = Path.DirectorySeparatorChar;
        var files = Directory.EnumerateFiles(appDir, "*.*", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{sep}obj{sep}") && !file.Contains($"{sep}bin{sep}") && !file.Contains($"{sep}bin_cursor{sep}"))
            .Where(file => file.EndsWith(".cs", StringComparison.Ordinal) || file.EndsWith(".csproj", StringComparison.Ordinal))
            .ToList();

        FindViolations(files.ToDictionary(file => file, File.ReadAllText), new[] { "Microsoft.UI", "Microsoft.WindowsAppSDK" })
            .Should().BeEmpty("ChurchPresenter.Application must not reference WinUI (I2, REQ-WIN-018)");
    }


    private static readonly string[] ForbiddenWrites =
    {
        "_catalog.SaveAsync", "Catalog.SaveAsync", ".Libraries.Add(", ".Libraries.Remove", ".Libraries.Insert(", ".Libraries.Clear(",
        ".Playlists.Add(", ".Playlists.Remove", ".Playlists.Insert(", ".Playlists.Clear(", ".Folders.Add(", ".Folders.Remove",
        "ILocalCollectionService", "ICollectionPackageService", "Registry",
    };

    [Fact]
    public void I4_sidebar_sources_do_not_write_the_catalog_or_call_registry_services()
    {
        var files = SidebarFolders
            .Select(folder => Path.Combine(RepoLocator.Root, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            .ToList();

        files.Should().NotBeEmpty();
        FindViolations(files.ToDictionary(file => file, File.ReadAllText), ForbiddenWrites)
            .Should().BeEmpty("every sidebar catalog change goes through ISidebarCatalogCommands (I4)");
    }

    [Fact]
    public void I4_detector_reports_a_direct_catalog_write()
    {
        var sources = new Dictionary<string, string> { ["Fake.cs"] = "await _catalog.SaveAsync();" };
        FindViolations(sources, ForbiddenWrites).Should().ContainSingle();
    }

    private static List<string> FindViolations(IReadOnlyDictionary<string, string> sources, IReadOnlyList<string> tokens) =>
        sources
            .SelectMany(source => tokens
                .Where(token => source.Value.Contains(token, StringComparison.Ordinal))
                .Select(token => $"{source.Key}: {token}"))
            .ToList();
}
