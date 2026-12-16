using System.Text.RegularExpressions;

using ChurchPresenter.App.Tests.Structure;

namespace ChurchPresenter.App.Tests.Services.Pipeline;

/// <summary>
/// Source-scanning verifiers for the live pipeline and output skeleton (INVARIANTS I10, I11, I12, I23, I26).
/// Known old violations sit in a baseline so only new ones fail; CAVEATS lists the baseline entries.
/// </summary>
[TestClass]
public sealed class PipelineStructureTests
{
    private static readonly string AppDir = Path.Combine("apps", "windows", "ChurchPresenter.Application");
    private static readonly string HostDir = Path.Combine("apps", "windows", "ChurchPresenter");

    /// <summary>I26 baseline: <c>LiveVideoTransportKind.Syphon</c> (CAVEATS C122).</summary>
    private static readonly string[] I26Baseline = { "MediaContracts.cs" };

    [TestMethod]
    public void I10_only_the_runtime_calls_ReplaceLayerPayloadAsync()
    {
        Assert.IsEmpty(FindTokenFiles(Sources(AppDir, HostDir), new Regex(@"\bReplaceLayerPayloadAsync\("))
            .Where(file => Path.GetFileName(file) != "CuePipelineRuntime.cs"), "a content change never replaces a live payload; only explicit retake/recovery commands do (I10)");
    }

    [TestMethod]
    public void I11_host_sources_outside_Hosting_do_not_reference_runtime_router_or_executor()
    {
        string hostingDir = Path.Combine(RepoLocator.Root, HostDir, "Hosting") + Path.DirectorySeparatorChar;
        Assert.IsEmpty(FindTokenFiles(Sources(HostDir), I11Pattern)
            .Where(file => !file.StartsWith(hostingDir, StringComparison.OrdinalIgnoreCase)), "hosts express intent through ICueDispatcher only (I11)");
    }

    [TestMethod]
    public void I12_only_the_routing_folder_creates_layer_slots()
    {
        string routingDir = Path.Combine(RepoLocator.Root, AppDir, "Backend", "Pipeline", "Routing") + Path.DirectorySeparatorChar;
        Assert.IsEmpty(FindTokenFiles(Sources(AppDir), new Regex(@"\bnew LayerSlot\b"))
            .Where(file => !file.StartsWith(routingDir, StringComparison.OrdinalIgnoreCase)), "only LayerRouter and LiveSessionSnapshot create slot values (I12)");
    }

    [TestMethod]
    public void I23_only_ProgramRenderService_creates_a_LayerStackHost()
    {
        Assert.IsNotEmpty(FindTokenFiles(Sources(HostDir), new Regex(@"\bnew LayerStackHost\b"))
            .Select(Path.GetFileName), "each screen has exactly one canonical layer stack (I23)");
        Assert.IsTrue(FindTokenFiles(Sources(HostDir), new Regex(@"\bnew LayerStackHost\b"))
            .Select(Path.GetFileName).All(name => name == "ProgramRenderService.cs"), "each screen has exactly one canonical layer stack (I23)");
    }

    [TestMethod]
    public void I26_no_new_Syphon_or_licensing_type_in_application_or_host()
    {
        string[] sources = Sources(AppDir, HostDir);
        Assert.IsEmpty(FindTokenFiles(sources, new Regex(@"Syphon"))
            .Where(file => !I26Baseline.Contains(Path.GetFileName(file))), "transports are Windows-only; no Syphon (I26)");
        Assert.IsEmpty(FindTokenFiles(sources, LicensingTypePattern), "no licensing, seats, or entitlement objects (I26)");
    }

    [TestMethod]
    public void Detectors_report_a_deliberate_break()
    {
        Dictionary<string, string> fake = new()
        {
            ["Views/Fake.cs"] = "var r = _runtime as CuePipelineRuntime; await x.ReplaceLayerPayloadAsync(a, b); var s = new LayerSlot { };",
            ["Fake2.cs"] = "public sealed class SeatLicense { } enum LiveVideoTransportKind { Syphon }",
        };

        Assert.ContainsSingle(Match(fake, I11Pattern));
        Assert.ContainsSingle(Match(fake, new Regex(@"\bReplaceLayerPayloadAsync\(")));
        Assert.ContainsSingle(Match(fake, new Regex(@"\bnew LayerSlot\b")));
        Assert.ContainsSingle(Match(fake, LicensingTypePattern));
        Assert.ContainsSingle(Match(fake, new Regex(@"Syphon")));
    }

    private static readonly Regex I11Pattern = new(@"\b(CuePipelineRuntime|LayerRouter|LiveCommandExecutor)\b");

    private static readonly Regex LicensingTypePattern =
        new(@"\b(class|record|enum|interface|struct)\s+\w*(License|Seat|Entitlement)\w*");

    private static string[] Sources(params string[] relativeDirs)
    {
        char sep = Path.DirectorySeparatorChar;
        return relativeDirs
            .Select(dir => Path.Combine(RepoLocator.Root, dir))
            .SelectMany(dir => Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories))
            .Where(file => file.EndsWith(".cs", StringComparison.Ordinal) || file.EndsWith(".xaml", StringComparison.Ordinal))
            .Where(file => !file.Contains($"{sep}obj{sep}") && !file.Contains($"{sep}bin{sep}") && !file.Contains($"{sep}bin_cursor{sep}"))
            .ToArray();
    }

    private static List<string> FindTokenFiles(IEnumerable<string> files, Regex pattern)
    {
        List<string> found = files.Where(file => pattern.IsMatch(File.ReadAllText(file))).ToList();
        return found;
    }

    private static List<string> Match(IReadOnlyDictionary<string, string> sources, Regex pattern) =>
        sources.Where(source => pattern.IsMatch(source.Value)).Select(source => source.Key).ToList();
}
