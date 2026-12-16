using ChurchPresenter.App.Tests.Reference;

namespace ChurchPresenter.App.Tests.Structure;

/// <summary>
/// Structural verifiers for the bounded slide deck image cache. They read host source text, so they run without WinUI.
/// Enforces INVARIANTS.md I179 together with <c>DeckThumbnailResidencyTests</c> (the eviction policy itself).
/// </summary>
[ReferenceArea(ReferenceAreas.ShowWorkflow)]
[TestClass]
public sealed class DeckThumbnailCacheStructureTests
{
    private static readonly string HostRoot = Path.Combine("apps", "windows", "ChurchPresenter");

    [TestMethod]
    public void I179_the_cache_keeps_one_display_copy_and_no_pixel_buffer()
    {
        string cache = Read(Path.Combine("Services", "Show", "SlideDeckThumbnailCache.cs"));

        Assert.DoesNotContain("byte[]", cache, "the deck image cache keeps only the display source; a pixel buffer is a second copy (I179)");
        Assert.Contains("DeckThumbnailResidency", cache, "the deck image cache must charge every image to the residency budget (I179)");
    }

    [TestMethod]
    public void I179_the_warm_pins_the_shown_and_live_cards_and_runs_at_low_priority()
    {
        string service = Read(Path.Combine("Services", "Show", "ShowDeckThumbnailService.cs"));

        Assert.Contains("_thumbnailCache.PinKeys(", service, "the shown deck's images must be pinned before a warm (I179)");
        Assert.Contains("LivePresentationPath", service, "the live presentation's images must stay pinned while it is live (I179)");
        Assert.DoesNotContain("DispatcherQueuePriority.Normal", service, "the deck warm must not compete with takes and input (I179)");
        Assert.DoesNotContain("DispatcherQueuePriority.High", service, "the deck warm must not compete with takes and input (I179)");
    }

    [TestMethod]
    public void I179_bitmap_memory_is_reported_to_the_garbage_collector()
    {
        string snapshot = Read(Path.Combine("Services", "Show", "DeckThumbnailPixelSnapshot.cs"));

        Assert.Contains("GC.AddMemoryPressure", snapshot, "native bitmap bytes must be reported, or dropped images wait for a collection that never comes (I179)");
        Assert.Contains("GC.RemoveMemoryPressure", snapshot, "every reported bitmap must be released again (I179)");
    }

    [TestMethod]
    public void I179_deck_cards_are_built_only_for_the_viewport_and_the_used_view()
    {
        string deck = Read(Path.Combine("Features", "Show", "Deck", "ShowDeckContentPresenter.xaml"));

        Assert.DoesNotContain("<GridView", deck, "a GridView inside the deck's ScrollViewer has scrolling disabled and builds every card; use ItemsRepeater (I179)");
        Assert.DoesNotContain("<ListView", deck, "a ListView inside the deck's ScrollViewer has scrolling disabled and builds every card; use ItemsRepeater (I179)");
        Assert.DoesNotContain("ElementName=", deck, "the deck presenter has no element to name from its templates; bind the section's own width (I179)");
        Assert.AreEqual(6, CountOf(deck, "x:Load=\"{x:Bind LoadSingleDeck"), "each single-deck surface loads the first time it is shown (I179)");

        string card = Read(Path.Combine("Controls", "SlideCard", "SlideCardControl.xaml"));
        Assert.DoesNotContain("{Binding", card, "slide cards use compiled x:Bind; reflection bindings cost on every card (I179)");
    }

    private static int CountOf(string text, string value)
    {
        int count = 0;
        for (int i = text.IndexOf(value, StringComparison.Ordinal); i >= 0; i = text.IndexOf(value, i + value.Length, StringComparison.Ordinal))
            count++;

        return count;
    }

    private static string Read(string relative) =>
        File.ReadAllText(Path.Combine(RepoLocator.Root, HostRoot, relative)).Replace("\r\n", "\n", StringComparison.Ordinal);
}
