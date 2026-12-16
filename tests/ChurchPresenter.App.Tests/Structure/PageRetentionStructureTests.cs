using ChurchPresenter.App.Tests.Reference;

namespace ChurchPresenter.App.Tests.Structure;

/// <summary>
/// Structural verifiers for kept shell pages: every SelectorBar page is cached by the content frame, and leaving a page stops its
/// work without throwing away its canvas image or slide card images. They read host source text, so they run without WinUI.
/// Enforces INVARIANTS.md I178 (the one-instance-per-page run check: the <c>Frame.Navigated</c> trace line).
/// </summary>
[ReferenceArea(ReferenceAreas.ShowWorkflow)]
[TestClass]
public sealed class PageRetentionStructureTests
{
    private static readonly string HostRoot = Path.Combine("apps", "windows", "ChurchPresenter");

    private static readonly string[] ShellPages =
    {
        Path.Combine("Views", "Show", "ShowPage.xaml"),
        Path.Combine("Features", "Editor", "EditorWorkspacePage.xaml"),
        Path.Combine("Features", "Editor", "Shells", "Theme", "ThemeEditorPage.xaml"),
        Path.Combine("Views", "Reflow", "ReflowPage.xaml"),
        Path.Combine("Views", "Settings", "SettingsPage.xaml"),
    };

    [TestMethod]
    public void I178_every_shell_page_is_kept_by_the_content_frame()
    {
        var missing = ShellPages
            .Where(page => !PageRootIsCached(Read(page)))
            .ToList();

        Assert.IsEmpty(missing, "these shell pages are rebuilt on every visit; set NavigationCacheMode=\"Required\" on the Page (I178)");
    }

    [TestMethod]
    public void I178_detector_reports_a_page_without_the_cache()
    {
        Assert.IsTrue(PageRootIsCached("<Page\n    x:Class=\"A.B\"\n    NavigationCacheMode=\"Required\"\n    xmlns=\"x\">"));
        Assert.IsFalse(PageRootIsCached("<Page\n    x:Class=\"A.B\"\n    xmlns=\"x\">"));
        Assert.IsFalse(PageRootIsCached("<Page x:Class=\"A.B\">\n  <Grid NavigationCacheMode=\"Required\" />"));
    }

    [TestMethod]
    public void I178_leaving_a_page_keeps_its_images()
    {
        string canvas = Read(Path.Combine("Controls", "Rendering", "Engine", "SceneCanvasView.cs"));
        string teardown = MemberBody(canvas, "public void TeardownForNavigation()");
        Assert.DoesNotContain("_image.Source = null", teardown, "the canvas must keep its image when its kept page is left (I178)");
        Assert.DoesNotContain("Dispose", teardown, "the canvas must keep its compositor when its kept page is left (I178)");

        string cards = Read(Path.Combine("Services", "SlideCard", "SlideCardPageLifecycle.cs"));
        Assert.DoesNotContain("ReleaseItems", cards, "slide cards of a kept page must keep their images on leave (I178)");
    }

    // Frames that hold kept pages, or sit inside one, and the files that navigate them.
    private static readonly string[] FrameNavigators =
    {
        Path.Combine("Hosting", "NavigationService.cs"),
        Path.Combine("Hosting", "ShellNavigation.cs"),
        Path.Combine("Features", "Show", "Deck", "Navigation", "ShowDeckContentNavigation.cs"),
        Path.Combine("Views", "Settings", "SettingsNavigation.cs"),
        Path.Combine("Views", "Settings", "SettingsPage.xaml.cs"),
    };

    [TestMethod]
    public void I178_frames_of_kept_pages_store_no_transition_to_replay()
    {
        var offenders = FrameNavigators
            .SelectMany(file => FrameNavigationsWithAStoredTransition(Read(file)).Select(call => $"{file}: {call}"))
            .ToList();

        Assert.IsEmpty(offenders, "navigate these frames with FrameSlideTransition.FrameInfo (or a suppress) and play the slide with FrameSlideTransition.Play; a stored slide replays on every return to a kept page (I178)");
    }

    [TestMethod]
    public void I178_detector_reports_a_frame_navigation_with_a_slide()
    {
        Assert.IsNotEmpty(FrameNavigationsWithAStoredTransition("frame.Navigate(page, null, NavigateForwardSlide());"));
        Assert.IsNotEmpty(FrameNavigationsWithAStoredTransition("frame.GoBack();"));
        Assert.IsNotEmpty(FrameNavigationsWithAStoredTransition("var o = new FrameNavigationOptions { TransitionInfoOverride = transition };"));
        Assert.IsEmpty(FrameNavigationsWithAStoredTransition("frame.Navigate(page, null, FrameSlideTransition.FrameInfo);"));
        Assert.IsEmpty(FrameNavigationsWithAStoredTransition("frame.GoBack(new SuppressNavigationTransitionInfo());"));
        Assert.IsEmpty(FrameNavigationsWithAStoredTransition("TransitionInfoOverride = Hosting.FrameSlideTransition.FrameInfo,"));
    }

    // The shell root frame has no back stack (IsNavigationStackEnabled = false), so its GoBack() never runs; it is exempt.
    private static IEnumerable<string> FrameNavigationsWithAStoredTransition(string source)
    {
        foreach (string raw in source.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith("///", StringComparison.Ordinal))
                continue;

            bool call = line.Contains(".Navigate(", StringComparison.Ordinal) || line.Contains(".GoBack(", StringComparison.Ordinal);
            bool option = line.Contains("TransitionInfoOverride", StringComparison.Ordinal);
            if (!call && !option)
                continue;

            if (line.Contains("shellRootFrame.GoBack()", StringComparison.Ordinal) || line.Contains("CoreWebView2", StringComparison.Ordinal)
                || line.StartsWith("public ", StringComparison.Ordinal) || line.StartsWith("internal ", StringComparison.Ordinal)
                || line.Contains("SettingsNavigation.GoBack", StringComparison.Ordinal) || line.Contains("_navigation", StringComparison.Ordinal))
                continue;

            if (!line.Contains("FrameSlideTransition.FrameInfo", StringComparison.Ordinal) && !line.Contains("SuppressNavigationTransitionInfo", StringComparison.Ordinal))
                yield return line;
        }
    }

    private static bool PageRootIsCached(string xaml)
    {
        int start = xaml.IndexOf("<Page", StringComparison.Ordinal);
        int end = start < 0 ? -1 : xaml.IndexOf('>', start);
        return end > start && xaml[start..end].Contains("NavigationCacheMode=\"Required\"", StringComparison.Ordinal);
    }

    private static string MemberBody(string source, string signature)
    {
        int start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, start, $"member not found: {signature}");
        int open = source.IndexOf('{', start);
        int depth = 0;
        for (int i = open; i < source.Length; i++)
        {
            depth += source[i] == '{' ? 1 : source[i] == '}' ? -1 : 0;
            if (depth == 0)
                return source[open..(i + 1)];
        }

        return source[open..];
    }

    private static string Read(string relative) =>
        File.ReadAllText(Path.Combine(RepoLocator.Root, HostRoot, relative)).Replace("\r\n", "\n", StringComparison.Ordinal);
}
