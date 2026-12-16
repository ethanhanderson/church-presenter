using ChurchPresenter.App.Tests.Reference;

namespace ChurchPresenter.App.Tests.Structure;

/// <summary>
/// Structural verifiers for the first-open content entrance: the only entrance in the host is <c>ContentEntrance</c>, which the
/// session gate allows once per page per launch; every shell page calls it; lists show their items in place. They read host
/// source text, so they run without WinUI. Enforces INVARIANTS.md I176 (the gate itself: <c>FirstOpenGateTests</c>).
/// </summary>
[ReferenceArea(ReferenceAreas.ShowWorkflow)]
[TestClass]
public sealed class EntranceStructureTests
{
    private static readonly string HostRoot = Path.Combine("apps", "windows", "ChurchPresenter");
    private static readonly string EntranceFile = Path.Combine("Controls", "Common", "ContentEntrance.cs");

    // Entrances that would replay on every page build or navigation, outside the gate.
    private static readonly string[] UngatedEntranceTokens =
    {
        "EntranceThemeTransition",
        "EntranceNavigationTransitionInfo",
    };

    // Each shell page, the file that starts its entrance, and the text that names its gate key.
    private static readonly (string Page, string File, string Call)[] PageEntrances =
    {
        ("Show", Path.Combine("Views", "Show", "ShowPage.xaml.cs"), "ContentEntrance.RunOnFirstOpen(\n            FirstOpenKeys.Show,"),
        ("Editor", Path.Combine("Features", "Editor", "EditorWorkspacePage.xaml.cs"), "RunFirstOpenEntrance(ChurchPresenter.Services.Shell.FirstOpenKeys.Editor,"),
        ("Theme Library", Path.Combine("Features", "Editor", "Shells", "Theme", "ThemeEditorPage.xaml.cs"), "RunFirstOpenEntrance(ChurchPresenter.Services.Shell.FirstOpenKeys.ThemeLibrary,"),
        ("Reflow", Path.Combine("Views", "Reflow", "ReflowPage.xaml.cs"), "ChurchPresenter.Services.Shell.FirstOpenKeys.Reflow,"),
        ("Settings", Path.Combine("Views", "Settings", "SettingsPage.xaml.cs"), "ChurchPresenter.Services.Shell.FirstOpenKeys.Settings,"),
    };

    [TestMethod]
    public void I176_no_entrance_plays_outside_the_first_open_gate()
    {
        var sources = HostSources("*.cs").Concat(HostSources("*.xaml"))
            .Where(source => !source.Key.EndsWith(EntranceFile, StringComparison.Ordinal))
            .ToDictionary(source => source.Key, source => source.Value);

        Assert.IsNotEmpty(sources, "the host sources must exist, or this check proves nothing");
        Assert.IsEmpty(FindViolations(sources, UngatedEntranceTokens), "content enters only through ContentEntrance, once per page per launch (I176)");
    }

    [TestMethod]
    public void I176_detector_reports_an_ungated_entrance()
    {
        var sources = new Dictionary<string, string> { ["Fake.xaml"] = "<StackPanel.ChildrenTransitions><EntranceThemeTransition /></StackPanel.ChildrenTransitions>" };
        Assert.Contains("Fake.xaml", Assert.ContainsSingle(FindViolations(sources, UngatedEntranceTokens)));
    }

    [TestMethod]
    public void I176_every_shell_page_starts_its_first_open_entrance()
    {
        string root = Path.Combine(RepoLocator.Root, HostRoot);
        foreach ((string page, string file, string call) in PageEntrances)
        {
            string text = File.ReadAllText(Path.Combine(root, file)).ReplaceLineEndings("\n");
            Assert.Contains(call, text, $"the {page} page starts its first-open entrance with its own gate key (I176)");
        }

        string shellHost = File.ReadAllText(Path.Combine(root, "Features", "Editor", "Shells", "EditorShellHost.xaml.cs"));
        Assert.Contains("ContentEntrance.RunOnFirstOpen(", shellHost, "the shared Editor host runs the entrance through the gate");
    }

    [TestMethod]
    public void I176_lists_show_their_items_in_place()
    {
        string appXaml = File.ReadAllText(Path.Combine(RepoLocator.Root, HostRoot, "App.xaml"));

        foreach (string list in new[] { "ListView", "GridView" })
        {
            string style = $"<Style TargetType=\"{list}\">";
            int start = appXaml.IndexOf(style, StringComparison.Ordinal);
            Assert.IsGreaterThanOrEqualTo(0, start, $"App.xaml has the implicit {list} style");
            int end = appXaml.IndexOf("</Style>", start, StringComparison.Ordinal);
            Assert.Contains(
                "Property=\"ItemContainerTransitions\" Value=\"{StaticResource ListItemContainerTransitions}\"",
                appXaml[start..end],
                $"the implicit {list} style replaces the default item entrance (I176)");
        }
    }

    private static Dictionary<string, string> HostSources(string pattern)
    {
        string root = Path.Combine(RepoLocator.Root, HostRoot);
        char sep = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{sep}obj{sep}", StringComparison.Ordinal) && !file.Contains($"{sep}bin{sep}", StringComparison.Ordinal)
                && !file.Contains($"{sep}bin_cursor{sep}", StringComparison.Ordinal))
            .ToDictionary(file => file, File.ReadAllText);
    }

    private static List<string> FindViolations(IReadOnlyDictionary<string, string> sources, IReadOnlyList<string> tokens) =>
        sources
            .SelectMany(source => tokens
                .Where(token => source.Value.Contains(token, StringComparison.Ordinal))
                .Select(token => $"{source.Key}: {token}"))
            .ToList();
}
