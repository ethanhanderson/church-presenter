using System.Reflection;

using ChurchPresenter.App.Tests.Structure;
using ChurchPresenter.Services.Editor;

namespace ChurchPresenter.App.Tests.Services.Authoring;

/// <summary>
/// Source-scanning and reflection verifiers for authoring invariants I70, I73, and I77.
/// Comment lines are ignored so contracts may name the forbidden types.
/// </summary>
[TestCategory("spec-design-authoring")]
[TestClass]
public sealed class AuthoringStructureTests
{
    private static readonly string[] HostAuthoringFolders =
    {
        Path.Combine("apps", "windows", "ChurchPresenter", "Features", "Editor"),
        Path.Combine("apps", "windows", "ChurchPresenter", "ViewModels", "Editor"),
        Path.Combine("apps", "windows", "ChurchPresenter", "Controls", "Editor"),
        Path.Combine("apps", "windows", "ChurchPresenter", "Views", "Reflow"),
        Path.Combine("apps", "windows", "ChurchPresenter", "ViewModels", "Reflow"),
        Path.Combine("apps", "windows", "ChurchPresenter", "Views", "Themes"),
        Path.Combine("apps", "windows", "ChurchPresenter", "ViewModels", "Themes"),
    };

    private static readonly string[] ApplicationAuthoringFolders =
    {
        Path.Combine("apps", "windows", "ChurchPresenter.Application", "Services", "Documents"),
        Path.Combine("apps", "windows", "ChurchPresenter.Application", "Services", "Editor"),
        Path.Combine("apps", "windows", "ChurchPresenter.Application", "Services", "Authoring"),
        Path.Combine("apps", "windows", "ChurchPresenter.Application", "Services", "Themes"),
    };

    /// <summary>Direct file or package writes. Presentation bytes go through Application document services (I70).</summary>
    private static readonly string[] ForbiddenHostWrites =
    {
        "File.Write", "File.Create(", "File.Copy(", "File.Move(", "File.Delete(", "ZipArchive", "ZipFile.",
        "StreamWriter", "FileStream", "_projects.Save(", "Directory.Delete(",
    };

    /// <summary>Old violations (file name: token). The icon engine caches rendered icons, not presentations. See CAVEATS C431.</summary>
    private static readonly HashSet<string> HostWriteBaseline = new(StringComparer.Ordinal)
    {
        "NucleoUiCompositionIconEngine.cs: File.Create(",
        "NucleoUiCompositionIconEngine.cs: FileStream",
    };

    /// <summary>Live output entry points. Authoring code never holds them (I73); Editor Show goes through the Show browse service.</summary>
    private static readonly string[] ForbiddenLiveTokens = { "ICueDispatcher", "CuePipelineRuntime" };

    /// <summary>
    /// No old violations. A future timeline service implementation (AUTH-053) dispatches by design; give it its own folder
    /// outside these scans or add it here with a reason.
    /// </summary>
    private static readonly HashSet<string> LiveTokenBaseline = new(StringComparer.Ordinal);

    [TestMethod]
    public void I70_host_authoring_sources_do_not_write_files_directly()
    {
        Dictionary<string, string> sources = ReadSources(HostAuthoringFolders);

        Assert.IsNotEmpty(sources, "the authoring folders must exist, or this check proves nothing");
        Assert.IsEmpty(FindViolations(sources, ForbiddenHostWrites)
            .Where(violation => !HostWriteBaseline.Contains(violation)), "presentation bytes are written only by Application document services (I70, AUTH-002)");
    }

    [TestMethod]
    public void I70_detector_reports_a_direct_write()
    {
        var sources = new Dictionary<string, string> { [Path.Combine("x", "Fake.cs")] = "    File.WriteAllText(path, json);" };

        Assert.AreEqual("Fake.cs: File.Write", Assert.ContainsSingle(FindViolations(sources, ForbiddenHostWrites)));
    }

    [TestMethod]
    public void I73_authoring_sources_do_not_hold_live_dispatch()
    {
        Dictionary<string, string> sources = ReadSources(HostAuthoringFolders.Concat(ApplicationAuthoringFolders));

        Assert.IsEmpty(FindViolations(sources, ForbiddenLiveTokens)
            .Where(violation => !LiveTokenBaseline.Contains(violation)), "document edits never take, clear, or replace live output (I73, AUTH-038, REQ-EDT-001)");
    }

    [TestMethod]
    public void I73_detector_ignores_comments_and_reports_code()
    {
        var sources = new Dictionary<string, string>
        {
            ["Comment.cs"] = "/// Never calls <c>ICueDispatcher</c>.\n// ICueDispatcher in a note",
            ["Code.cs"] = "private readonly ICueDispatcher _dispatcher;",
        };

        Assert.AreSequenceEqual(new string[] { "Code.cs: ICueDispatcher" }, FindViolations(sources, ForbiddenLiveTokens));
    }

    [TestMethod]
    [DataRow(typeof(IEditorCanvasViewportService))]
    [DataRow(typeof(IEditorCanvasGeometryService))]
    public void I77_viewport_and_geometry_services_take_no_document_types(Type service)
    {
        Type[] documentTypes =
        [
            typeof(PresentationProject), typeof(PresentationSlide), typeof(SlideLayer), typeof(LayerTransformModel),
        ];

        Assert.IsEmpty(service.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .SelectMany(method => method.GetParameters().Select(parameter => (method.Name, parameter.ParameterType)))
            .Where(entry => documentTypes.Any(type => type.IsAssignableFrom(entry.ParameterType) || entry.ParameterType.IsAssignableTo(type))), "zoom, pan, fit, and chrome math never reach the document (I77, REQ-EDT-006, REQ-SEL-004)");
    }

    private static Dictionary<string, string> ReadSources(IEnumerable<string> folders)
    {
        var sep = Path.DirectorySeparatorChar;
        return folders
            .Select(folder => Path.Combine(RepoLocator.Root, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            .Where(file => !file.Contains($"{sep}obj{sep}") && !file.Contains($"{sep}bin{sep}"))
            .ToDictionary(file => file, File.ReadAllText);
    }

    private static List<string> FindViolations(IReadOnlyDictionary<string, string> sources, IReadOnlyList<string> tokens) =>
        sources
            .SelectMany(source =>
            {
                string code = string.Join('\n', source.Value.Split('\n').Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));
                return tokens
                    .Where(token => code.Contains(token, StringComparison.Ordinal))
                    .Select(token => $"{Path.GetFileName(source.Key)}: {token}");
            })
            .ToList();
}
