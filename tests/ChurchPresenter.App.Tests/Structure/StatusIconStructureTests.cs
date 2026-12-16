using ChurchPresenter.App.Tests.Reference;
using ChurchPresenter.Services.Show;

namespace ChurchPresenter.App.Tests.Structure;

/// <summary>
/// Structural verifiers for the status icons (<c>OperatorAlertIndicator</c>): an issue the operator must act on shows as one
/// icon in the place where its action happened, and no global alert bar is left. They read host source text, so they run
/// without WinUI. Enforces INVARIANTS.md I175.
/// </summary>
[ReferenceArea(ReferenceAreas.ShowWorkflow)]
[TestClass]
public sealed class StatusIconStructureTests
{
    private static readonly string HostRoot = Path.Combine("apps", "windows", "ChurchPresenter");

    // An informational path into a status icon, or a global alert bar that came back: the old severity enum, an Info
    // notice, a free-severity Show, a bar that opens on a quiet status string, or the removed bars' automation ids.
    private static readonly string[] GlobalOrInformationalTokens =
    {
        "SidebarNoticeSeverity",
        "Notifier.Info(",
        "Notifier.Show(",
        "nameof(ShowViewModel.StatusMessage)",
        "nameof(EditorWorkspaceViewModel.StatusMessage)",
        "ShowStatusNotice",
        "ShowSidebarNotice",
        "EditorAlertNotice",
    };

    // Each area's one icon: the view file that hosts it and the text that gives it the area's slot.
    private static readonly Dictionary<OperatorAlertArea, (string File, string Binding)> AreaIcons = new()
    {
        [OperatorAlertArea.ShowDeck] = (Path.Combine("Features", "Show", "Deck", "ShowDeckView.xaml"), "Slot=\"{x:Bind ViewModel.Alerts.ShowDeck, Mode=OneWay}\""),
        [OperatorAlertArea.ShowSidebar] = (Path.Combine("Features", "Show", "Sidebar", "ShowSidebarView.xaml.cs"), "SidebarAlert.Slot = notifier.Slot;"),
        [OperatorAlertArea.MediaDrawer] = (Path.Combine("Features", "Show", "MediaDrawer", "MediaDrawerView.xaml"), "Slot=\"{x:Bind ViewModel.Alerts.MediaDrawer, Mode=OneWay}\""),
        [OperatorAlertArea.ShowControls] = (Path.Combine("Features", "Show", "Output", "ShowOutputColumnView.xaml"), "Slot=\"{x:Bind ViewModel.Alerts.ShowControls, Mode=OneWay}\""),
        [OperatorAlertArea.Looks] = ("MainWindow.xaml.cs", "LooksAlert.Slot = _show.Alerts.Looks;"),
    };

    [TestMethod]
    public void I175_no_global_bar_and_no_informational_path_remain()
    {
        var sources = HostSources("*.cs").Concat(HostSources("*.xaml")).ToDictionary(source => source.Key, source => source.Value);

        Assert.IsNotEmpty(sources, "the host sources must exist, or this check proves nothing");
        Assert.IsEmpty(FindViolations(sources, GlobalOrInformationalTokens), "only an OperatorAlert lights a status icon, and no global bar remains (I175)");
    }

    [TestMethod]
    public void I175_detector_reports_an_informational_notice()
    {
        var sources = new Dictionary<string, string> { ["Fake.cs"] = "_runner.Notifier.Info(\"Copied.\");" };
        Assert.Contains("Fake.cs", Assert.ContainsSingle(FindViolations(sources, GlobalOrInformationalTokens)));
    }

    [TestMethod]
    public void I175_every_area_has_exactly_one_icon()
    {
        CollectionAssert.AreEquivalent(Enum.GetValues<OperatorAlertArea>(), AreaIcons.Keys.ToArray(), "a new area needs one icon in its place");
        var xaml = HostSources("*.xaml");

        foreach ((OperatorAlertArea area, (string file, string binding)) in AreaIcons)
        {
            string text = File.ReadAllText(Path.Combine(RepoLocator.Root, HostRoot, file));
            Assert.Contains(binding, text, $"{file} hosts the {area} icon");
            var others = xaml.Where(source => source.Value.Contains($"Alerts.{area}", StringComparison.Ordinal)
                && !source.Key.EndsWith(file, StringComparison.Ordinal)).Select(source => source.Key).ToList();
            Assert.IsEmpty(others, $"the {area} issue shows in one place only (I175)");
        }
    }

    // An Editor failure written only to the quiet status string: nothing shows it, so the operator never sees it.
    private static readonly string[] SilentEditorFailureTokens =
    {
        "StatusMessage = $\"Could not",
        "StatusMessage = \"Could not",
        "StatusMessage = $\"Editor could not",
    };

    [TestMethod]
    public void I175_editor_failures_reach_the_editor_icon()
    {
        var sources = HostSources("*.cs")
            .Where(source => source.Key.Contains(Path.Combine("ViewModels", "Editor"), StringComparison.Ordinal)
                || source.Key.Contains(Path.Combine("Features", "Editor"), StringComparison.Ordinal))
            .ToDictionary(source => source.Key, source => source.Value);

        Assert.IsNotEmpty(sources, "the Editor sources must exist, or this check proves nothing");
        Assert.IsEmpty(FindViolations(sources, SilentEditorFailureTokens), "an Editor failure goes through EditorWorkspaceViewModel.ReportAlert (I175)");
    }

    [TestMethod]
    public void I175_detector_reports_a_silent_editor_failure()
    {
        var sources = new Dictionary<string, string> { ["Fake.cs"] = "StatusMessage = $\"Could not save: {ex.Message}\";" };
        Assert.Contains("Fake.cs", Assert.ContainsSingle(FindViolations(sources, SilentEditorFailureTokens)));
    }

    [TestMethod]
    public void I175_editor_icon_shows_on_both_editor_pages()
    {
        string root = Path.Combine(RepoLocator.Root, HostRoot);
        string chrome = File.ReadAllText(Path.Combine(root, "Controls", "Editor", "EditorCanvasViewChromeBar.xaml"));
        string canvas = File.ReadAllText(Path.Combine(root, "Features", "Editor", "Canvas", "EditorCanvasHost.xaml"));
        string host = File.ReadAllText(Path.Combine(root, "Features", "Editor", "Shells", "EditorShellHost.xaml"));

        Assert.Contains("Slot=\"{Binding AlertSlot}\"", chrome, "the canvas chrome bar shows the Editor view model's own slot");
        Assert.Contains("EditorCanvasViewChromeBar", canvas, "the canvas host has the chrome bar");
        Assert.Contains("EditorCanvasHost", host, "the shared Editor host has the canvas");
        foreach (string page in new[] { Path.Combine("Features", "Editor", "EditorWorkspacePage.xaml"), Path.Combine("Features", "Editor", "Shells", "Theme", "ThemeEditorPage.xaml") })
            Assert.Contains("EditorShellHost", File.ReadAllText(Path.Combine(root, page)), $"{page} hosts EditorShellHost, so it shows the Editor icon");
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
