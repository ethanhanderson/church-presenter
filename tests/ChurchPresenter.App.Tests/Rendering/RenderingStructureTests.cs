using System.Text.RegularExpressions;

using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.Structure;

namespace ChurchPresenter.App.Tests.Rendering;

/// <summary>
/// Source-scanning verifiers for the rendering skeleton (INVARIANTS I30, I33, I34, I35, I46, I47).
/// They read source text, so they run without WinUI. Known old violations sit in a baseline list
/// (CAVEATS C226, C227, C239); only new violations fail.
/// </summary>
[ReferenceArea(ReferenceAreas.Rendering)]
[TestClass]
public sealed class RenderingStructureTests
{
    private static readonly string Windows = Path.Combine("apps", "windows");
    private static readonly string AppProject = Path.Combine(Windows, "ChurchPresenter.Application");
    private static readonly string HostProject = Path.Combine(Windows, "ChurchPresenter");

    private static readonly Regex NewSlideScene = new(@"new\s+SlideScene\s*(\{|\(|$)", RegexOptions.Multiline);
    private static readonly Regex CompilerImplementation = new(@"(class|record)\s+\w+[^{;]*:\s*[^{;]*\bISlideSceneCompiler\b");
    private static readonly Regex CompilerRegistration = new(@"Add(Singleton|Scoped|Transient)\s*<\s*ISlideSceneCompiler\b");
    private static readonly Regex NewLayerStackHost = new(@"new\s+LayerStackHost\s*\(");
    private static readonly Regex NewMediaPlayer = new(@"new\s+(Windows\.Media\.Playback\.)?MediaPlayer\s*\(");
    private static readonly Regex NewRenderProfile = new(@"new\s+RenderProfile\s*\(");
    private static readonly Regex Viewbox = new(@"<Viewbox\b|new\s+Viewbox\s*\(");
    private static readonly Regex EditorAdornerTokens = new(@"\b\w*(Adorner|SelectionHandle|SnapGuide|Ruler|OperatorNotes|SpeakerNotes)\w*\b|Controls\.Editor");

    // C239: overlay (Messages) and mask scenes are built outside the compiler; they are not slide scenes.
    private static readonly string[] SlideSceneProducerBaseline = { "OverlaySceneFactory.cs", "MaskAssetCatalog.cs" };

    // C227: thumbnail paths build profiles directly instead of through RenderProfileResolver.
    private static readonly string[] RenderProfileBaseline = { "ThumbnailEngine.cs", "DeckThumbnailRasterMetrics.cs" };

    // C226: the deck card wraps its card (and the slide raster) in a Viewbox.
    private static readonly string[] ViewboxBaseline = { "SlideCardControl.xaml" };

    [TestMethod]
    public void I30_exactly_one_scene_compiler_type_and_one_registration()
    {
        Dictionary<string, string> sources = ReadSources(Windows, ".cs");

        Assert.AreSequenceEqual(new[] { "SlideSceneCompiler.cs" }, sources.Where(pair => CompilerImplementation.IsMatch(pair.Value)).Select(pair => Path.GetFileName(pair.Key)), "one compiler implementation serves every intent (REQ-RND-005, I30)");
        Assert.AreEqual(1, sources.Sum(pair => CompilerRegistration.Matches(pair.Value).Count), "exactly one ISlideSceneCompiler registration (rendering spec coverage)");
    }

    [TestMethod]
    public void I30_only_the_compiler_folder_creates_slide_scenes()
    {
        string compilerFolder = Path.Combine(RepoLocator.Root, AppProject, "Backend", "Rendering");
        Dictionary<string, string> sources = ReadSources(Windows, ".cs")
            .Where(pair => !pair.Key.StartsWith(compilerFolder, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(pair => pair.Key, pair => pair.Value);

        Assert.IsEmpty(FindViolations(sources, NewSlideScene, SlideSceneProducerBaseline), "SlideScene comes from the one scene compiler (I30)");
    }

    [TestMethod]
    public void I33_scene_types_never_reference_editor_adorners_or_operator_notes()
    {
        Assert.IsEmpty(FindViolations(ReadSources(Path.Combine(AppProject, "Backend", "Rendering"), ".cs"), EditorAdornerTokens, Array.Empty<string>()), "adorners and operator notes never enter SlideScene (REQ-RND-007, I33)");
    }

    [TestMethod]
    public void I34_only_the_program_render_service_creates_a_layer_stack_host()
    {
        Assert.IsEmpty(FindViolations(ReadSources(HostProject, ".cs"), NewLayerStackHost, new[] { "ProgramRenderService.cs" }), "one canonical compositor per logical screen (REQ-RND-008, I34)");
    }

    [TestMethod]
    public void I35_rendering_and_slide_card_host_code_never_creates_a_media_player()
    {
        string[] folders =
        {
            Path.Combine(HostProject, "Controls", "Rendering"),
            Path.Combine(HostProject, "Adapters", "Rendering"),
            Path.Combine(HostProject, "Controls", "SlideCard"),
            Path.Combine(HostProject, "Services", "SlideCard"),
        };
        Dictionary<string, string> sources = folders.SelectMany(folder => ReadSources(folder, ".cs")).ToDictionary(pair => pair.Key, pair => pair.Value);

        Assert.IsNotEmpty(sources);
        Assert.IsEmpty(FindViolations(sources, NewMediaPlayer, Array.Empty<string>()), "preview and render surfaces attach to the slot player; a second semantic player is prohibited (REQ-RND-009, I35)");
    }

    [TestMethod]
    public void I46_render_profiles_are_built_only_by_the_resolver()
    {
        Assert.IsEmpty(FindViolations(ReadSources(Windows, ".cs"), NewRenderProfile, new[] { "RenderProfileResolver.cs" }.Concat(RenderProfileBaseline).ToArray()), "profiles come from RenderProfileResolver so supersample rules live in one place (REQ-RND-002, I46)");
    }

    [TestMethod]
    public void I47_rendering_hosts_never_wrap_a_scene_raster_in_a_viewbox()
    {
        Dictionary<string, string> sources = new[] { Path.Combine(HostProject, "Controls", "Rendering"), Path.Combine(HostProject, "Controls", "SlideCard") }
            .SelectMany(folder => ReadSources(folder, ".cs", ".xaml"))
            .ToDictionary(pair => pair.Key, pair => pair.Value);

        Assert.IsEmpty(FindViolations(sources, Viewbox, ViewboxBaseline), "a Viewbox bitmap-stretches a document-sized raster (REQ-RND-004, REQ-RND-038, I47)");
    }

    [TestMethod]
    public void Detectors_report_each_forbidden_pattern_and_respect_the_baseline()
    {
        Dictionary<string, string> fake = new()
        {
            ["Fake.cs"] = "var host = new LayerStackHost(); var p = new RenderProfile(RenderIntent.Editor, a, b); var s = new SlideScene { };",
            ["Fake.xaml"] = "<Viewbox Stretch=\"Uniform\" />",
            ["Player.cs"] = "var player = new MediaPlayer();",
            ["Scene.cs"] = "public sealed class SelectionAdornerNode { }",
            ["SlideCardControl.xaml"] = "<Viewbox />",
        };

        Assert.Contains("Fake.cs", Assert.ContainsSingle(FindViolations(fake, NewLayerStackHost, Array.Empty<string>())));
        Assert.ContainsSingle(FindViolations(fake, NewRenderProfile, Array.Empty<string>()));
        Assert.ContainsSingle(FindViolations(fake, NewSlideScene, Array.Empty<string>()));
        Assert.Contains("Player.cs", Assert.ContainsSingle(FindViolations(fake, NewMediaPlayer, Array.Empty<string>())));
        Assert.Contains("Scene.cs", Assert.ContainsSingle(FindViolations(fake, EditorAdornerTokens, Array.Empty<string>())));
        Assert.Contains("Fake.xaml", Assert.ContainsSingle(FindViolations(fake, Viewbox, ViewboxBaseline)));
        Assert.IsTrue(CompilerImplementation.IsMatch("public sealed class Other : IDisposable, ISlideSceneCompiler"));
        Assert.IsTrue(CompilerRegistration.IsMatch("services.AddScoped<ISlideSceneCompiler, Other>();"));
    }

    private static Dictionary<string, string> ReadSources(string relativeFolder, params string[] extensions)
    {
        string folder = Path.Combine(RepoLocator.Root, relativeFolder);
        if (!Directory.Exists(folder))
            return new Dictionary<string, string>();

        char sep = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{sep}obj{sep}") && !file.Contains($"{sep}bin{sep}") && !file.Contains($"{sep}bin_cursor{sep}"))
            .Where(file => extensions.Any(extension => file.EndsWith(extension, StringComparison.Ordinal)))
            .ToDictionary(file => file, File.ReadAllText);
    }

    private static List<string> FindViolations(IReadOnlyDictionary<string, string> sources, Regex pattern, IReadOnlyCollection<string> baselineFileNames)
    {
        return sources
            .Where(pair => !baselineFileNames.Contains(Path.GetFileName(pair.Key), StringComparer.OrdinalIgnoreCase))
            .Where(pair => pattern.IsMatch(StripLineComments(pair.Value)))
            .Select(pair => $"{pair.Key}: {pattern.Match(StripLineComments(pair.Value)).Value}")
            .ToList();
    }

    // Doc comments may name a forbidden type to explain the rule; only code counts.
    private static string StripLineComments(string source) =>
        Regex.Replace(source, @"//.*$", string.Empty, RegexOptions.Multiline);
}
