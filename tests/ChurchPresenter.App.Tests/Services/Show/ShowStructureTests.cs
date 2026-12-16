using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.App.Tests.Structure;

namespace ChurchPresenter.App.Tests.Services.Show;

/// <summary>
/// Source-scanning verifiers for the Show operator areas (stage, overlays, Show Controls, Settings).
/// Enforces I110, I115, I118 (Show Controls host part), and I125. They read source text, so they run without WinUI.
/// </summary>
[ReferenceArea(ReferenceAreas.ShowWorkflow)]
[TestClass]
public sealed class ShowStructureTests
{
    private static readonly string[] PixelOrNetworkTokens = { "RenderTargetBitmap", "HttpClient", "OcrEngine", "Windows.Media.Ocr" };
    private static readonly string[] ViewTimerTokens = { "DispatcherTimer" };
    private static readonly string[] ShowControlsForbidden = { "App.Services", "CuePipelineRuntime", "LayerRouter", "new LiveCommandExecutor" };

    [TestMethod]
    public void I110_stage_and_overlay_providers_never_read_pixels_or_the_network()
    {
        Dictionary<string, string> sources = Read(".cs",
            Path.Combine("apps", "windows", "ChurchPresenter.Application", "Backend", "Stage"),
            Path.Combine("apps", "windows", "ChurchPresenter.Application", "Backend", "Overlays"));

        Assert.IsNotEmpty(sources);
        Assert.IsEmpty(FindViolations(sources, PixelOrNetworkTokens), "stage current/next come from the arrangement, never pixels or an external feed (I110)");
    }

    [TestMethod]
    public void I115_show_controls_and_show_view_models_hold_no_dispatcher_timer()
    {
        Dictionary<string, string> sources = Read(".cs",
            Path.Combine("apps", "windows", "ChurchPresenter", "Features", "Show", "ShowControls"),
            Path.Combine("apps", "windows", "ChurchPresenter", "ViewModels", "Show"));

        Assert.IsNotEmpty(sources);
        Assert.IsEmpty(FindViolations(sources, ViewTimerTokens), "timer values come from the runtime timer service only (I115)");
    }

    [TestMethod]
    public void I118_show_controls_panels_use_injected_services_and_the_dispatcher_only()
    {
        Dictionary<string, string> sources = Read(".cs",
            Path.Combine("apps", "windows", "ChurchPresenter", "Features", "Show", "ShowControls"));

        Assert.IsNotEmpty(sources);
        Assert.IsEmpty(FindViolations(sources, ShowControlsForbidden), "Show Controls change live state only through ICueDispatcher (I118, REQ-STG-070)");
    }

    [TestMethod]
    public void I125_settings_pages_use_settings_cards_and_no_toggle_on_off_content()
    {
        string folder = Path.Combine("apps", "windows", "ChurchPresenter", "Views", "Settings");
        Dictionary<string, string> xaml = Read(".xaml", folder);
        var detailPages = xaml.Where(p => Path.GetFileName(p.Key) is "SettingsGeneralPage.xaml" or "SettingsMediaPage.xaml" or "SettingsIntegrationsPage.xaml")
            .ToList();

        Assert.IsNotEmpty(detailPages);
        Assert.IsEmpty(detailPages.Where(p => !p.Value.Contains("SettingsCard", StringComparison.Ordinal) && !p.Value.Contains("SettingsExpander", StringComparison.Ordinal))
            .Select(p => p.Key), "Settings pages follow the WinUI Gallery SettingsCard pattern (I125)");
        Assert.IsEmpty(FindViolations(xaml, new[] { "OnContent=", "OffContent=" }), "toggles do not repeat On/Off text (I125)");
    }

    [TestMethod]
    public void Detector_reports_each_forbidden_token_with_its_file()
    {
        var sources = new Dictionary<string, string>
        {
            ["Stage.cs"] = "var bitmap = new RenderTargetBitmap();",
            ["Panel.cs"] = "var timer = new DispatcherTimer(); var s = App.Services;",
        };

        Assert.StartsWith("Stage.cs", Assert.ContainsSingle(FindViolations(sources, PixelOrNetworkTokens)));
        Assert.StartsWith("Panel.cs", Assert.ContainsSingle(FindViolations(sources, ViewTimerTokens)));
        Assert.StartsWith("Panel.cs", Assert.ContainsSingle(FindViolations(sources, ShowControlsForbidden)));
    }

    internal static Dictionary<string, string> Read(string extension, params string[] folders)
    {
        string sep = Path.DirectorySeparatorChar.ToString();
        return folders
            .Select(folder => Path.Combine(RepoLocator.Root, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*" + extension, SearchOption.AllDirectories))
            .Where(file => !file.Contains($"{sep}Sidebar{sep}", StringComparison.Ordinal)
                && !file.Contains($"{sep}obj{sep}", StringComparison.Ordinal)
                && !file.Contains($"{sep}bin{sep}", StringComparison.Ordinal))
            .ToDictionary(file => file, File.ReadAllText);
    }

    internal static List<string> FindViolations(IReadOnlyDictionary<string, string> sources, IReadOnlyList<string> tokens) =>
        sources
            .SelectMany(source => tokens
                .Where(token => source.Value.Contains(token, StringComparison.Ordinal))
                .Select(token => $"{source.Key}: {token}"))
            .ToList();
}
