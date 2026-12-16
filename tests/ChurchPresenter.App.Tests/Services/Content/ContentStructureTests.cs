using System.Text.RegularExpressions;

using ChurchPresenter.App.Tests.Structure;

namespace ChurchPresenter.App.Tests.Services.Content;

/// <summary>
/// Source-scanning verifiers for the content, package, settings, and Core areas. They read source text, so they run without
/// WinUI. Each rule has a detector test that proves it can fail. Enforces I50, I53, I60, I62, I63.
/// </summary>
[TestClass]
public sealed class ContentStructureTests
{
    private static readonly string AppDir = Path.Combine("apps", "windows", "ChurchPresenter.Application");
    private static readonly string CoreDir = Path.Combine("apps", "windows", "ChurchPresenter.Core");

    private static readonly string[] PackageWriters =
    {
        Path.Combine(AppDir, "Services", "Content", "CollectionPackageService.cs"),
        Path.Combine(AppDir, "Services", "Content", "AtomicZipFile.cs"),
        Path.Combine(AppDir, "Services", "Support", "SupportPackageService.cs"),
        Path.Combine(AppDir, "Services", "Support", "SupportExportSanitizer.cs"),
    };

    private static readonly string[] MachineStateTokens = { "GetMachineState", "IMachineStateService", "MachineStateService" };

    private static readonly string[] CatalogTokens =
    {
        "ICatalogService", "ILocalCollectionService", "ICollectionPackageService", "ICpresDocumentService", "IPresentationDocumentService",
        "IPresentationProjectService", "ILibraryRegistryService", "IPlaylistRegistryService",
    };

    private static readonly string[] NetworkTokens = { "HttpClient", "System.Net.Http", "WebClient", "System.Net.Sockets" };

    private static readonly string[] InPlaceWriteTokens = { "FileMode.Create", "File.Create(", "File.WriteAll", "ZipArchiveMode.Create", "File.OpenWrite(" };

    /// <summary>Writers that use a temp-then-swap pattern (I63).</summary>
    private static readonly string[] AtomicWriters =
    {
        "CpresBundleWriter.cs", "CpresFolderWriter.cs", "AtomicZipFile.cs",
    };

    /// <summary>Baseline of known in-place writers (C302, C304). Only NEW files with an in-place write fail.</summary>
    private static readonly string[] InPlaceWriteBaseline =
    {
        "CollectionPackageService.cs", "ContentBootstrapService.cs", "ContentDirectoryService.cs", "ContentRootMediaMigrationService.cs",
        "ContentStore.cs", "SupportPackageService.cs", "MachineStateService.cs", "SettingsHealthService.cs",
    };

    [TestMethod]
    public void I50_package_writers_never_read_MachineState()
    {
        Assert.IsEmpty(FindViolations(Read(PackageWriters), MachineStateTokens), "portable packages never read machine-local state (REQ-CNT-001, cpsupport REQ-004)");
    }

    [TestMethod]
    public void I62_support_package_service_depends_on_no_catalog_or_presentation_service()
    {
        Assert.IsEmpty(FindViolations(Read(new[] { Path.Combine(AppDir, "Services", "Support", "SupportPackageService.cs") }), CatalogTokens), "cpsupport DAT-002: support packages never depend on presentation, library, or playlist packages");
    }

    [TestMethod]
    public void I60_core_and_package_services_use_no_network_client()
    {
        var files = SourceFiles(CoreDir)
            .Concat(SourceFiles(Path.Combine(AppDir, "Services", "Content")))
            .Concat(SourceFiles(Path.Combine(AppDir, "Services", "Support")));

        Assert.IsEmpty(FindViolations(Read(files), NetworkTokens), "opening or importing any package needs no network (SVC-001, I60)");
    }

    [TestMethod]
    public void I53_no_foreign_format_writer_exists()
    {
        var pattern = new Regex(@"class\s+\w*(ProPresenter|Pptx|PowerPoint)\w*(Writer|Exporter|Export|Serializer)\b");
        var files = SourceFiles(AppDir).Concat(SourceFiles(CoreDir));

        Assert.IsEmpty(Read(files).Where(kv => pattern.IsMatch(kv.Value)).Select(kv => kv.Key), "native formats are the only write formats (REQ-CNT-015)");
    }

    [TestMethod]
    public void I63_no_new_in_place_file_writer_in_content_settings_support_or_core()
    {
        var files = SourceFiles(CoreDir)
            .Concat(SourceFiles(Path.Combine(AppDir, "Services", "Content")))
            .Concat(SourceFiles(Path.Combine(AppDir, "Services", "Support")))
            .Concat(SourceFiles(Path.Combine(AppDir, "Services", "Settings")));

        Assert.IsEmpty(FindViolations(Read(files), InPlaceWriteTokens)
            .Where(v => !AtomicWriters.Concat(InPlaceWriteBaseline).Any(name => v.Contains(Path.DirectorySeparatorChar + name + ":", StringComparison.Ordinal))), "new writers use AtomicZipFile or IContentStore.TryWriteJsonAsync (I63); old ones are listed in C302/C304");
    }

    [TestMethod]
    public void Detectors_report_each_forbidden_token()
    {
        var sources = new Dictionary<string, string>
        {
            [Path.Combine("x", "Fake.cs")] = "var dir = paths.GetMachineStateDirectory(); new HttpClient(); File.Create(p); ICatalogService c;",
        };

        Assert.ContainsSingle(FindViolations(sources, MachineStateTokens));
        Assert.ContainsSingle(FindViolations(sources, NetworkTokens));
        Assert.ContainsSingle(FindViolations(sources, CatalogTokens));
        Assert.Contains("Fake.cs:", Assert.ContainsSingle(FindViolations(sources, InPlaceWriteTokens)));
    }

    private static IEnumerable<string> SourceFiles(string relativeDir)
    {
        var dir = Path.Combine(RepoLocator.Root, relativeDir);
        var sep = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}") && !f.Contains($"{sep}bin_cursor{sep}"));
    }

    private static Dictionary<string, string> Read(IEnumerable<string> files) =>
        files.Select(f => Path.IsPathRooted(f) ? f : Path.Combine(RepoLocator.Root, f))
            .Where(File.Exists)
            .Distinct()
            .ToDictionary(f => f, File.ReadAllText);

    /// <summary>Returns "path: token" for each file that contains a token outside a comment line.</summary>
    private static List<string> FindViolations(IReadOnlyDictionary<string, string> sources, IReadOnlyList<string> tokens)
    {
        var violations = new List<string>();
        foreach (var (path, text) in sources)
        {
            var code = string.Join('\n', text.Split('\n').Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));
            var hit = tokens.FirstOrDefault(t => code.Contains(t, StringComparison.Ordinal));
            if (hit != null)
                violations.Add($"{path}: {hit}");
        }

        return violations;
    }
}
